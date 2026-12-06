using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Geneva Checklist（战争罪清单，packageId ThatHitmann.GenevaChecklist）软兼容：全反射，不引用其程序集。
    ///
    /// 联动内容：本 MOD 的五种行为会登记为日内瓦战争罪（带受害者名字，罪行定义见
    /// Defs/WarCrimeDefs/PPTE2_WarCrimes.xml，仅在日内瓦清单安装后加载）：
    ///   - 器官买卖：卖器官手术成功付款时登记（一次性罪行）；
    ///   - 纵容监狱暴力：囚犯抢劫得手结算时登记（一次性罪行）；
    ///   - 强迫劳动 / 债务饥饿 / 纵容狱霸欺凌（v2.5.0）：每日巡检，持续性罪行。
    ///
    /// 持续性罪行在登记前调用其 tracker 的 HasVictimBeenRecentVictimOfCrime 做 quadrant 级去重
    /// （与日内瓦自有每日检查同一语义：同一受害者同一罪行 15 天内只记一次）。
    ///
    /// 反射目标（v1.6 程序集确认）：
    ///   GenevaChecklist.WarCrimeDef.checker（public 字段）
    ///   CrimeCheckers.Parents.CrimeChecker.RegisterCrimeAsCommited(Pawn)（public 实例方法）
    ///   GameComponent_GenevaChecklistTracker.Instance（public static 属性）
    ///   GameComponent_GenevaChecklistTracker.HasVictimBeenRecentVictimOfCrime(Pawn, WarCrimeDef)
    /// 任一解析失败（模组未装/版本大改/1.7 程序集加载失败）则整体静默停用，只记录一次日志。
    /// </summary>
    public static class GenevaBridge
    {
        public const string PackageId = "ThatHitmann.GenevaChecklist";

        // 罪行 defName（Defs/WarCrimeDefs/PPTE2_WarCrimes.xml）
        public const string CrimeOrganSale = "PPTE2_WarCrime_OrganSale";
        public const string CrimeForcedLabor = "PPTE2_WarCrime_ForcedLabor";
        public const string CrimeDebtStarvation = "PPTE2_WarCrime_DebtStarvation";
        public const string CrimePrisonerViolence = "PPTE2_WarCrime_PrisonerViolence";
        public const string CrimePrisonBoss = "PPTE2_WarCrime_PrisonBoss"; // v2.5.0 纵容狱霸欺凌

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

        /// <summary>联动是否生效（模组在场 + 设置开启 + 反射就绪）。</summary>
        public static bool Active =>
            Present
            && PrisonersPayToEat2Mod.Settings != null
            && PrisonersPayToEat2Mod.Settings.enableGenevaIntegration
            && EnsureInit();

        // ================= 反射（惰性解析一次；失败整体停用） =================

        private static bool initTried;
        private static bool initOk;
        private static MethodInfo getDefByName;      // DefDatabase<WarCrimeDef>.GetNamedSilentFail(string)
        private static FieldInfo checkerField;       // WarCrimeDef.checker
        private static MethodInfo registerVictim;    // CrimeChecker.RegisterCrimeAsCommited(Pawn)
        private static PropertyInfo trackerInstance; // GameComponent_GenevaChecklistTracker.Instance (static)
        private static MethodInfo hasRecentVictim;   // tracker.HasVictimBeenRecentVictimOfCrime(Pawn, WarCrimeDef)

        // defName -> WarCrimeDef（object 持有，避免硬引用其类型）；null 值表示该罪行查不到（不重复查询）
        private static readonly Dictionary<string, object> defCache = new Dictionary<string, object>();

        private static bool EnsureInit()
        {
            if (initTried) return initOk;
            initTried = true;
            initOk = false;
            try
            {
                var warCrimeDefType = Type.GetType("GenevaChecklist.WarCrimeDef, GenevaChecklist");
                var trackerType = Type.GetType("GenevaChecklist.GameComponent_GenevaChecklistTracker, GenevaChecklist");
                if (warCrimeDefType == null || trackerType == null) return initOk; // 程序集未加载（1.6 模组在 1.7 上可能加载失败）

                var dbType = typeof(DefDatabase<>).MakeGenericType(warCrimeDefType);
                getDefByName = dbType.GetMethod("GetNamedSilentFail", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(string) }, null);
                checkerField = warCrimeDefType.GetField("checker", BindingFlags.Public | BindingFlags.Instance);

                // RegisterCrimeAsCommited(Pawn) 声明在其 CrimeChecker 基类上（public virtual），
                // 从字段声明类型取即可，各具体 checker 继承或重写它
                var checkerBase = checkerField?.FieldType;
                registerVictim = checkerBase?.GetMethod("RegisterCrimeAsCommited", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(Pawn) }, null);

                trackerInstance = trackerType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                hasRecentVictim = trackerType.GetMethod("HasVictimBeenRecentVictimOfCrime",
                    BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { typeof(Pawn), warCrimeDefType }, null);

                initOk = getDefByName != null && checkerField != null && registerVictim != null
                    && trackerInstance != null && hasRecentVictim != null;
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] Geneva Checklist bridge init exception (integration disabled): {ex.Message}");
                initOk = false;
            }
            if (!initOk)
                Log.Warning("[PPTE2] Geneva Checklist detected but its API shape changed; war-crime integration disabled.");
            return initOk;
        }

        /// <summary>按 defName 取 WarCrimeDef（带缓存；查不到缓存 null，不重复扫库）。</summary>
        private static object GetWarCrimeDef(string defName)
        {
            if (defCache.TryGetValue(defName, out var cached)) return cached;
            object def = null;
            try { def = getDefByName.Invoke(null, new object[] { defName }); }
            catch (Exception ex) { Log.Warning($"[PPTE2] Geneva def lookup '{defName}' failed: {ex.Message}"); }
            defCache[defName] = def;
            return def;
        }

        /// <summary>一次性罪行：每次发生都登记（器官买卖付款成功、抢劫得手结算）。</summary>
        public static void RegisterCrime(string defName, Pawn victim)
        {
            if (!Active || victim == null) return;
            try
            {
                var def = GetWarCrimeDef(defName);
                if (def == null) return;
                var checker = checkerField.GetValue(def);
                if (checker == null) return;
                registerVictim.Invoke(checker, new object[] { victim });
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message($"[PPTE2] Geneva war crime registered: {defName} (victim={victim.LabelShortCap}).");
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] Geneva RegisterCrime '{defName}' failed: {ex.Message}");
            }
        }

        /// <summary>
        /// 持续性罪行（强迫劳动/债务饥饿）：借日内瓦 tracker 的 quadrant 去重，
        /// 同一受害者同一罪行 15 天内只记一次（与其自有每日罪行检查同一语义）。
        /// </summary>
        public static void RegisterOngoingCrime(string defName, Pawn victim)
        {
            if (!Active || victim == null) return;
            try
            {
                var def = GetWarCrimeDef(defName);
                if (def == null) return;
                var tracker = trackerInstance.GetValue(null);
                if (tracker == null) return;
                if (hasRecentVictim.Invoke(tracker, new object[] { victim, def }) is bool recent && recent) return;
                var checker = checkerField.GetValue(def);
                if (checker == null) return;
                registerVictim.Invoke(checker, new object[] { victim });
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message($"[PPTE2] Geneva ongoing war crime registered: {defName} (victim={victim.LabelShortCap}).");
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] Geneva RegisterOngoingCrime '{defName}' failed: {ex.Message}");
            }
        }

        /// <summary>
        /// 每日罪行巡检（Manager 在每日边界调用）：
        ///   - 强迫劳动：内置劳工系统开启且该囚犯被纳入工作编制；
        ///   - 债务饥饿：囚犯处于饥饿状态且因饭票经济吃不起饭（负债，或赊账关闭时余额买不起
        ///     全图最便宜食物）；吃饭免费豁免的囚犯不算（他们饿不是饭票造成的）。
        ///   - 纵容狱霸欺凌（v2.5.0）：图上有狱霸且当天收过保护费（任一囚犯的保护
        ///     仍在有效期内即视为当日缴过费），受害者取其中一名缴费囚犯。
        /// </summary>
        public static void DailyCheck(PrisonersPayToEat2Manager mgr)
        {
            if (!Active || mgr == null) return;
            var s = PrisonersPayToEat2Mod.Settings;
            float cheapestBase = MarketPriceHelper.CheapestChargeableBaseCostCached();

            var maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                var map = maps[m];
                if (map == null) continue;
                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead) continue;

                    // 强迫劳动（内置劳工系统对该囚犯生效）
                    if (PrisonerWorkSystem.IsWorkEnabled(pawn))
                        RegisterOngoingCrime(CrimeForcedLabor, pawn);

                    // 债务饥饿
                    var food = pawn.needs?.food;
                    if (food == null || food.CurCategory < HungerCategory.Hungry) continue;
                    if (mgr.IsExempt(pawn, FeeCategory.Food)) continue;
                    bool starvingByTickets = mgr.Balance(pawn) < -0.001f;
                    if (!starvingByTickets && !s.allowMealDebt && cheapestBase > 0f)
                    {
                        float need = Mathf.Max(cheapestBase * mgr.EffectiveFoodMultiplier(pawn),
                            MarketPriceHelper.MinTicketCost);
                        starvingByTickets = mgr.AvailableBalance(pawn) < need;
                    }
                    if (starvingByTickets)
                        RegisterOngoingCrime(CrimeDebtStarvation, pawn);
                }

                // v2.5.0 纵容狱霸欺凌：狱霸存在且当天收到了保护费才登记。
                // 保护费在每天 TicksGame%60000==4000 收取、有效期 1 天（protectionPaidUntilTick =
                // 缴费时刻 + 60000）；本巡检在每日边界（%60000==0）跑，故"protectionPaidUntilTick
                // 仍 > now"恰好等价于"最近一天内缴过费"。沿用 RegisterOngoingCrime 的
                // quadrant 去重（同一受害者 15 天内不重复）。
                var boss = mgr.GetBoss(map);
                if (boss != null)
                {
                    int now = Find.TickManager.TicksGame;
                    for (int i = 0; i < prisoners.Count; i++)
                    {
                        var payer = prisoners[i];
                        if (payer == null || payer.Dead || payer == boss) continue;
                        var pd = mgr.DataFor(payer);
                        if (pd != null && pd.protectionPaidUntilTick > now)
                        {
                            RegisterOngoingCrime(CrimePrisonBoss, payer); // 受害者取一名当日缴费囚犯
                            break; // 每图每天只记一笔（去重机制保证同一受害者 15 天一次）
                        }
                    }
                }
            }
        }
    }
}
