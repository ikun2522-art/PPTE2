using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Dubs Bad Hygiene（卫生与温控）软兼容：全部走反射，不引用 DBH 程序集。
    /// 扫描 DBH 程序集中名字含 Toilet/Shower/Wash/Bath/Sink 的 JobDriver / JobGiver / WorkGiver：
    ///   - 扣费点：JobDriver.TryMakePreToilReservations 成功后（开始使用时缴费，一次一结）；
    ///   - 禁用点：同名方法的 prefix 与 JobGiver/WorkGiver 的 postfix——余额不足时工作不派发，
    ///     囚犯只能憋着（DBH 自有憋尿事故机制）或忍着不洗；河里洗澡目标不是建筑，永远不收费。
    /// 用量取不到 DBH 真实值时退化为固定默认（马桶 5L+0.5Wd，淋浴 20L+1Wd），价格均可在设置调整。
    /// 只 patch 在各类型自身声明的方法（DeclaringType == 该类型），绝不动基类方法。
    /// </summary>
    public static class HygieneBridge
    {
        public const string PackageId = "dubwise.dubsbadhygiene";

        private static bool? _present;
        public static bool Present
        {
            get
            {
                if (_present.HasValue) return _present.Value;
                _present = false;
                foreach (var mc in LoadedModManager.RunningModsListForReading)
                    if (string.Equals(mc.PackageId, PackageId, StringComparison.OrdinalIgnoreCase))
                    { _present = true; break; }
                return _present.Value;
            }
        }

        // 兜底每次用量（取不到 DBH 真实消耗时）
        private const float ToiletWaterLiters = 5f;
        private const float ToiletPowerWd = 0.5f;
        private const float ShowerWaterLiters = 20f;
        private const float ShowerPowerWd = 1f;

        // 建筑 defName -> 每次用量（升, Wd）；反射读取一次后缓存
        private static readonly Dictionary<string, Usage> usageCache = new Dictionary<string, Usage>();
        private struct Usage { public float liters; public float wd; }

        // 拦截提示节流（每囚犯每 0.1 天最多一条）
        private static readonly Dictionary<int, int> lastBlockedMsgTick = new Dictionary<int, int>();
        private const int BlockedMsgIntervalTicks = 6000;

        // v2.4.3：拿到了"使用时收费"patch 的 JobDriver 类型（FullName）。DBH 的某些 driver 不
        // 重写 TryMakePreToilReservations（DeclaredOnly 挂不上收费 patch），但它们的 JobGiver
        // 仍挂了"余额不足就拦截"——旧实现退化成"穷人被拦、富人免费"。这些类型在派发侧补收费。
        private static readonly HashSet<string> chargedDriverTypes = new HashSet<string>();

        public static void ResetTransientState() => lastBlockedMsgTick.Clear();

        // Dev 调试（v2.4.4，见 DevDebugActions）：卫生费补丁状态只读计数
        internal static int DebugUsageCacheCount => usageCache.Count;
        internal static int DebugChargedDriverCount => chargedDriverTypes.Count;

        // ================= 安装补丁 =================

        public static void Apply(Harmony harmony)
        {
            if (!Present) return;
            try
            {
                int patched = 0, chargePatched = 0, blockPatched = 0;
                chargedDriverTypes.Clear();
                foreach (var asm in FindDbhAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException e) { types = e.Types; }
                    if (types == null) continue;

                    foreach (var t in types)
                    {
                        if (t == null || t.IsAbstract || t.Name == null) continue;
                        if (!IsHygieneLike(t.Name)) continue;

                        if (typeof(JobDriver).IsAssignableFrom(t))
                        {
                            var m = DeclaredOnly(t, "TryMakePreToilReservations");
                            if (m != null && Patch(harmony, m,
                                    new HarmonyMethod(typeof(HygieneBridge), nameof(Prefix_DriverReserve)),
                                    new HarmonyMethod(typeof(HygieneBridge), nameof(Postfix_DriverReserve))))
                            {
                                patched++;
                                chargePatched++;
                                chargedDriverTypes.Add(t.FullName);
                            }
                        }
                        else if (typeof(ThinkNode_JobGiver).IsAssignableFrom(t))
                        {
                            var m = DeclaredOnly(t, "TryGiveJob");
                            if (m != null && Patch(harmony, m, null,
                                    new HarmonyMethod(typeof(HygieneBridge), nameof(Postfix_JobGiver))))
                            { patched++; blockPatched++; }
                        }
                        else if (typeof(WorkGiver_Scanner).IsAssignableFrom(t))
                        {
                            foreach (var m in DeclaredOnlyAll(t, "JobOnThing"))
                            {
                                if (Patch(harmony, m, null,
                                        new HarmonyMethod(typeof(HygieneBridge), nameof(Postfix_WorkGiver))))
                                { patched++; blockPatched++; }
                            }
                        }
                    }
                }
                if (PrisonersPayToEat2Mod.Settings?.logVerbose == true || patched == 0)
                    Log.Message($"[PPTE2] Dubs Bad Hygiene detected; hygiene-fee patches applied to {patched} methods (charge={chargePatched}, block={blockPatched}).");
                if (patched == 0)
                    Log.Warning("[PPTE2] Dubs Bad Hygiene present but no toilet/shower job types were found by name scan; hygiene fees inactive. (DBH version may have renamed its classes.)");
            }
            catch (Exception e)
            {
                Log.Warning($"[PPTE2] HygieneBridge.Apply failed, hygiene fees disabled: {e}");
            }
        }

        private static IEnumerable<Assembly> FindDbhAssemblies()
        {
            foreach (var mc in LoadedModManager.RunningModsListForReading)
            {
                if (!string.Equals(mc.PackageId, PackageId, StringComparison.OrdinalIgnoreCase)) continue;
                var list = mc.assemblies?.loadedAssemblies;
                if (list == null) continue;
                foreach (var a in list)
                    if (a != null) yield return a;
            }
        }

        /// <summary>仅取该类型自身声明的方法（防止误 patch 基类，殃及所有 JobDriver）。</summary>
        private static MethodInfo DeclaredOnly(Type t, string name)
        {
            var m = t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            return m != null && m.DeclaringType == t ? m : null;
        }

        private static IEnumerable<MethodInfo> DeclaredOnlyAll(Type t, string name)
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (m.Name == name && m.DeclaringType == t) yield return m;
        }

        private static bool Patch(Harmony harmony, MethodInfo target, HarmonyMethod prefix, HarmonyMethod postfix)
        {
            try
            {
                harmony.Patch(target, prefix, postfix);
                if (PrisonersPayToEat2Mod.Settings?.logVerbose == true)
                    Log.Message($"[PPTE2] Hygiene fee patch: {target.DeclaringType.FullName}.{target.Name}");
                return true;
            }
            catch (Exception e)
            {
                if (PrisonersPayToEat2Mod.Settings?.logVerbose == true)
                    Log.Warning($"[PPTE2] Failed to patch {target.DeclaringType.FullName}.{target.Name}: {e.Message}");
                return false;
            }
        }

        private static bool IsHygieneLike(string typeName)
        {
            string n = typeName.ToLowerInvariant();
            return n.Contains("toilet") || n.Contains("shower") || n.Contains("bath")
                || n.Contains("wash") || n.Contains("sink") || n.Contains("latrine");
        }

        private static bool IsShowerLike(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("shower") || n.Contains("bath") || n.Contains("wash") || n.Contains("sink");
        }

        // ================= 计费与禁用判定 =================

        /// <summary>卫生费是否对该囚犯生效（开关 + 囚犯 + 未豁免）。</summary>
        public static bool FeesApply(Pawn pawn)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableHygieneFees) return false;
            if (pawn == null || !pawn.IsPrisonerOfColony) return false;
            return PrisonersPayToEat2Manager.Current?.IsExempt(pawn, FeeCategory.Hygiene) != true;
        }

        /// <summary>
        /// 估算某次使用的价格（饭票）。目标不是建筑（河里洗澡等）免费。
        /// 用量优先反射读 DBH 建筑组件的真实值，取不到用固定默认。
        /// </summary>
        public static float FeeFor(Job job, string contextName)
        {
            var building = job?.targetA.Thing as Building;
            if (building == null) return 0f;
            var s = PrisonersPayToEat2Mod.Settings;
            var usage = UsageFor(building, contextName);
            return usage.liters * s.waterPricePerLiter + usage.wd * s.powerPricePerWd;
        }

        private static Usage UsageFor(Building building, string contextName)
        {
            string key = building.def?.defName ?? "?";
            if (usageCache.TryGetValue(key, out var u)) return u;

            u = IsShowerLike(contextName) || IsShowerLike(building.def?.defName)
                ? new Usage { liters = ShowerWaterLiters, wd = ShowerPowerWd }
                : new Usage { liters = ToiletWaterLiters, wd = ToiletPowerWd };

            // 尽力反射读取 DBH 组件上的真实用量字段/属性（名字含 water/litre 或 power/wd）。
            // v2.4.3：旧实现采纳"第一个名字含关键字的数值"，会把蓄水容量(WaterCapacity)、
            // 发电功率(CompPowerTrader.PowerOutput) 误读成单次用量，收费可偏一个数量级，
            // 且误读结果按 defName 永久缓存。现在：跳过电力组件；先找"每次使用"语义的字段名，
            // 再退到排除容量/上限/输出类名字的宽泛匹配；读取来源写入 verbose 日志。
            string waterSource = null, powerSource = null;
            try
            {
                foreach (var comp in building.AllComps)
                {
                    if (comp == null) continue;
                    // CompPowerTrader 的 PowerOutput 是持续功率而非每次用量，且该组件与
                    // 用水无关——整个跳过
                    if (comp is CompPowerTrader) continue;
                    float? water = TryReadNumber(comp, true, out waterSource);
                    float? power = TryReadNumber(comp, false, out powerSource);
                    if (water.HasValue && water.Value > 0f) u.liters = water.Value;
                    if (power.HasValue && power.Value > 0f) u.wd = power.Value;
                }
            }
            catch { /* 反射失败就用默认值 */ }

            usageCache[key] = u;
            if (PrisonersPayToEat2Mod.Settings?.logVerbose == true)
                Log.Message($"[PPTE2] Hygiene usage for {key}: {u.liters}L + {u.wd}Wd per use (water: {waterSource ?? "default"}, power: {powerSource ?? "default"})");
            return u;
        }

        // "每次使用"语义的优先关键字；宽泛匹配时排除容量/上限/库存/输出类字段名
        private static readonly string[] PerUseKeywords = { "peruse", "consumption", "usage", "usecharge" };
        private static readonly string[] ExcludedKeywords = { "capacity", "max", "total", "stored", "tank", "output" };

        /// <summary>
        /// 在 comp 及其 props 上找用量数值：water=true 找水量（water/litre/liter），否则找电量
        /// （power/electric/wd）。两趟匹配：先"每次使用"语义的字段名，再排除容量类名字的宽泛匹配。
        /// outSource 记录命中位置（类型.字段名），便于排查误读。
        /// </summary>
        private static float? TryReadNumber(ThingComp comp, bool water, out string outSource)
        {
            outSource = null;
            string[] kindKeywords = water
                ? new[] { "water", "litre", "liter" }
                : new[] { "power", "electric", "wd" };
            // 第一趟：必须同时含种类关键字和"每次使用"关键字
            float? v = TryReadNumberPass(comp, kindKeywords, PerUseKeywords, requireAll: true, ref outSource);
            if (v.HasValue) return v;
            // 第二趟：含种类关键字且不含容量/上限类关键字
            v = TryReadNumberPass(comp, kindKeywords, ExcludedKeywords, requireAll: false, ref outSource);
            return v;
        }

        private static float? TryReadNumberPass(ThingComp comp, string[] kindKeywords, string[] secondKeywords,
            bool requireAll, ref string outSource)
        {
            foreach (var host in new object[] { comp, comp.props })
            {
                if (host == null) continue;
                var t = host.GetType();
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (f.FieldType != typeof(float) && f.FieldType != typeof(int)) continue;
                    if (!NameMatchesSecondPass(f.Name, kindKeywords, secondKeywords, requireAll)) continue;
                    outSource = $"{t.Name}.{f.Name}";
                    return Convert.ToSingle(f.GetValue(host));
                }
                foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (p.PropertyType != typeof(float) && p.PropertyType != typeof(int)) continue;
                    if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                    if (!NameMatchesSecondPass(p.Name, kindKeywords, secondKeywords, requireAll)) continue;
                    outSource = $"{t.Name}.{p.Name}";
                    return Convert.ToSingle(p.GetValue(host, null));
                }
            }
            return null;
        }

        /// <summary>
        /// requireAll=true：名字须同时含种类关键字与任一第二组关键字（"每次使用"语义）；
        /// requireAll=false：名字含种类关键字且不含第二组任何关键字（排除容量/上限类）。
        /// </summary>
        private static bool NameMatchesSecondPass(string name, string[] kindKeywords, string[] secondKeywords, bool requireAll)
        {
            string n = name.ToLowerInvariant();
            bool hasKind = false;
            foreach (var k in kindKeywords)
                if (n.Contains(k)) { hasKind = true; break; }
            if (!hasKind) return false;
            foreach (var k in secondKeywords)
            {
                bool has = n.Contains(k);
                if (requireAll && has) return true;
                if (!requireAll && has) return false;
            }
            return !requireAll;
        }

        private static void Charge(Pawn pawn, Job job, string contextName)
        {
            if (!FeesApply(pawn)) return;
            float cost = FeeFor(job, contextName);
            if (cost < 0.009f) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;
            mgr.PayWithSupport(pawn, cost); // 只在付得起时走到这里（禁用逻辑先行）
            if (pawn.Spawned)
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "-" + cost.ToString("0.##"), new Color(0.55f, 0.75f, 1f));
            if (PrisonersPayToEat2Mod.Settings.logVerbose)
                Log.Message($"[PPTE2] {pawn.LabelShortCap} hygiene fee {cost:0.##} tickets ({contextName}). balance={mgr.Balance(pawn):0.##}");
        }

        /// <summary>余额不足则禁用：返回 true 表示这次使用被拦下。</summary>
        private static bool ShouldBlock(Pawn pawn, Job job, string contextName)
        {
            if (!FeesApply(pawn)) return false;
            float cost = FeeFor(job, contextName);
            if (cost < 0.009f) return false; // 免费（河里/未知目标）不拦
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return false;
            float available = mgr.AvailableBalance(pawn);
            if (available >= cost) return false;
            NotifyBlocked(pawn, cost, available);
            return true;
        }

        private static void NotifyBlocked(Pawn pawn, float cost, float balance)
        {
            int now = Find.TickManager.TicksGame;
            if (lastBlockedMsgTick.TryGetValue(pawn.thingIDNumber, out int last)
                && now - last < BlockedMsgIntervalTicks) return;
            lastBlockedMsgTick[pawn.thingIDNumber] = now;
            Messages.Message("PPTE2_HygieneBlocked".Translate(pawn.LabelShortCap,
                    cost.ToString("0.##"), PPTEName.Ticket, balance.ToString("0.##")),
                pawn, MessageTypeDefOf.RejectInput);
        }

        // ================= Harmony 回调（由反射动态挂接） =================

        private static bool Prefix_DriverReserve(JobDriver __instance, ref bool __result)
        {
            try
            {
                var pawn = __instance?.pawn;
                if (ShouldBlock(pawn, __instance?.job, __instance?.GetType().Name))
                {
                    __result = false;
                    return false; // 跳过原方法：保留不住，工作失败
                }
            }
            catch (Exception e) { if (PrisonersPayToEat2Mod.Settings?.logVerbose == true) Log.Warning($"[PPTE2] hygiene block error: {e.Message}"); }
            return true;
        }

        private static void Postfix_DriverReserve(JobDriver __instance, bool __result)
        {
            try
            {
                if (!__result) return;
                Charge(__instance?.pawn, __instance?.job, __instance?.GetType().Name);
            }
            catch (Exception e) { if (PrisonersPayToEat2Mod.Settings?.logVerbose == true) Log.Warning($"[PPTE2] hygiene charge error: {e.Message}"); }
        }

        private static void Postfix_JobGiver(Pawn pawn, ref Job __result)
        {
            try
            {
                if (__result == null) return;
                if (ShouldBlock(pawn, __result, __result.def?.defName))
                {
                    __result = null;
                    return;
                }
                ChargeAtDispatchFallback(pawn, __result);
            }
            catch (Exception e) { if (PrisonersPayToEat2Mod.Settings?.logVerbose == true) Log.Warning($"[PPTE2] hygiene jobgiver error: {e.Message}"); }
        }

        private static void Postfix_WorkGiver(Pawn pawn, Thing t, ref Job __result)
        {
            try
            {
                if (__result == null) return;
                if (ShouldBlock(pawn, __result, t?.def?.defName))
                {
                    __result = null;
                    return;
                }
                ChargeAtDispatchFallback(pawn, __result);
            }
            catch (Exception e) { if (PrisonersPayToEat2Mod.Settings?.logVerbose == true) Log.Warning($"[PPTE2] hygiene workgiver error: {e.Message}"); }
        }

        /// <summary>
        /// v2.4.3：对称性回退。job 的 driver 类型没有"使用时收费"的 patch（DBH 未在该类型上
        /// 重写 TryMakePreToilReservations）时，在派发成功处直接收费——否则系统退化成
        /// "余额不足被拦、余额充足免费"的不对称状态。派发即收费对"派发了但没走到设施"的
        /// 情况会多收一次，可接受（收费远早于使用的替代方案是在所有卫生 driver 基类上动刀，
        /// 风险更大）。
        /// </summary>
        private static void ChargeAtDispatchFallback(Pawn pawn, Job job)
        {
            var dc = job?.def?.driverClass;
            if (dc == null || chargedDriverTypes.Contains(dc.FullName)) return;
            if (!IsHygieneLike(dc.Name)) return;
            Charge(pawn, job, dc.Name);
        }
    }
}
