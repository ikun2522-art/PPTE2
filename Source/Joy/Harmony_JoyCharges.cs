using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 娱乐计费：囚犯每娱乐满 1 个游戏小时计一次费（默认 50 白银×汇率，可按建筑单独定价），
    /// 娱乐工作结束时按不足一小时的零头比例补收。费用只针对"使用娱乐建筑"——散步、冥想等
    /// 无建筑娱乐免费。
    /// 赊账开启且付不起：扣成负数（与吃饭欠账同一套 pressure）；赊账关闭且余额不足：
    /// 在 <see cref="Patch_JobGiverGetJoy"/> 直接拦下娱乐工作（付不起就不去），
    /// 期间把钱花光的边界情况按实有余额补收、不扣成负数。
    /// </summary>
    public static class PrisonerJoyCharge
    {
        /// <summary>一次计费的娱乐时长：1 游戏小时（2500 tick）。</summary>
        public const int SessionTicks = 2500;

        // 每囚犯累计未结算的娱乐 tick；建筑 defName 随累计一起记（结束补收时用，建筑可能中途被拆）
        private static readonly Dictionary<int, float> accumTicks = new Dictionary<int, float>();
        private static readonly Dictionary<int, string> accumBuilding = new Dictionary<int, string>();

        // 赊账关闭时被拦截提示的节流（每囚犯每 0.1 天最多一条）
        private static readonly Dictionary<int, int> lastBlockedMsgTick = new Dictionary<int, int>();
        private const int BlockedMsgIntervalTicks = 6000;

        public static void ResetTransientState()
        {
            accumTicks.Clear();
            accumBuilding.Clear();
            lastBlockedMsgTick.Clear();
        }

        /// <summary>娱乐收费对某囚犯生效（开关 + 未被豁免）。</summary>
        public static bool FeesApply(Pawn pawn)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableJoyFees) return false;
            if (pawn == null || !pawn.IsPrisonerOfColony) return false;
            return PrisonersPayToEat2Manager.Current?.IsExempt(pawn, FeeCategory.Joy) != true;
        }

        /// <summary>某建筑一次计费的饭票价格（自定义按建筑价，否则全局默认价；白银×汇率）。</summary>
        public static float FeeFor(string buildingDefName)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            float silver = s.joyFeePerUse;
            if (!string.IsNullOrEmpty(buildingDefName) && s.customJoyFees.TryGetValue(buildingDefName, out float v))
                silver = v;
            return silver * s.silverToTicketRate;
        }

        /// <summary>娱乐 tick：累计计费时长（建筑娱乐才计费）。娱乐条本身的充能由原版
        /// JoyTickCheckEnd 完成——v2.4.1 起囚犯直接持有原版 Joy 需求（见
        /// <see cref="PrisonerJoyNeedControl"/>），不再用自定义娱乐条。</summary>
        public static void Accumulate(Pawn pawn, int delta, Building joySource)
        {
            // v2.4.5：delta<=0 的免费检查排在 FeesApply（含字典查找）之前——本方法在娱乐中的
            // 囚犯身上每 tick 触发
            if (delta <= 0) return;
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null) return;

            if (!FeesApply(pawn)) return;

            int id = pawn.thingIDNumber;
            accumTicks.TryGetValue(id, out float v);
            v += delta;
            if (joySource != null)
                accumBuilding[id] = joySource.def?.defName;

            // 每满 1 小时立刻收一次费（长时间娱乐按小时计）
            while (v >= SessionTicks)
            {
                v -= SessionTicks;
                ChargeOnce(pawn, accumBuilding.TryGetValue(id, out var dn) ? dn : null, 1f);
            }
            accumTicks[id] = v;
        }

        /// <summary>娱乐工作结束（含被打断）：按不足一小时的零头比例补收。</summary>
        public static void FinishJob(Pawn pawn)
        {
            int id = pawn.thingIDNumber;
            if (!accumTicks.TryGetValue(id, out float v))
            {
                accumBuilding.Remove(id);
                return;
            }
            string defName = accumBuilding.TryGetValue(id, out var dn) ? dn : null;
            accumTicks.Remove(id);
            accumBuilding.Remove(id);
            if (!FeesApply(pawn) || v <= 0f) return;
            ChargeOnce(pawn, defName, Mathf.Clamp01(v / SessionTicks));
        }

        private static void ChargeOnce(Pawn pawn, string buildingDefName, float fraction)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            if (mgr == null || s == null) return;

            // 无建筑娱乐（散步/冥想/望远等）免费
            float cost = buildingDefName == null ? 0f : FeeFor(buildingDefName) * fraction;
            if (cost < 0.009f) return;

            float available = mgr.AvailableBalance(pawn);
            float paid = Mathf.Min(cost, available);
            if (paid > 0.009f || s.allowMealDebt)
            {
                // 赊账开启时全额（可为负）；关闭时只收实有
                float charge = s.allowMealDebt ? cost : paid;
                mgr.PayWithSupport(pawn, charge);
                if (pawn.Spawned)
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "-" + charge.ToString("0.##"), new Color(1f, 0.7f, 0.3f));

                if (s.allowMealDebt && cost > available + 0.009f)
                {
                    if (pawn.Spawned)
                        MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "+" + (cost - available).ToString("0.##") + "!", Color.red);
                    Messages.Message("PPTE2_JoyOnCredit".Translate(pawn.LabelShortCap,
                            (cost - available).ToString("0.##"), PPTEName.Ticket),
                        pawn, MessageTypeDefOf.RejectInput);
                    var debtThought = PrisonersPayToEat2Manager.GetThought("PPTE2_MealDebt");
                    if (debtThought != null)
                        pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(debtThought);
                }
                if (s.logVerbose)
                    Log.Message($"[PPTE2] {pawn.LabelShortCap} joy fee {charge:0.##} tickets ({buildingDefName ?? "?"}, fraction={fraction:0.##}). balance={mgr.Balance(pawn):0.##}");
            }
        }

        /// <summary>赊账关闭且余额不足时的拦截提示（带节流）。</summary>
        public static void NotifyBlocked(Pawn pawn, float cost, float balance)
        {
            int now = Find.TickManager.TicksGame;
            if (lastBlockedMsgTick.TryGetValue(pawn.thingIDNumber, out int last)
                && now - last < BlockedMsgIntervalTicks) return;
            lastBlockedMsgTick[pawn.thingIDNumber] = now;
            Messages.Message("PPTE2_JoyBlocked".Translate(pawn.LabelShortCap,
                    cost.ToString("0.##"), PPTEName.Ticket, balance.ToString("0.##")),
                pawn, MessageTypeDefOf.RejectInput);
        }
    }

    /// <summary>
    /// "囚犯娱乐条"的实现：直接把原版 Joy 需求定义的 neverOnPrisoner/colonistsOnly 翻成 false
    /// （与创意工坊 Prisoner Recreation 的 XML 补丁完全等效，但可在本 MOD 设置里开关）。
    ///
    /// 为什么翻转 def 而不是补丁 Pawn_NeedsTracker.ShouldHaveNeed：原版那个方法里还有智力、
    /// 发育阶段、hediff/基因/特性禁用、意识形态等一系列其他门禁，翻转 def 让它们照常生效，
    /// 只有"囚犯身份"这一条被放开。翻转 def 也正是 Prisoner Recreation 的做法，行为一致。
    ///
    /// 注意：需求只在 AddOrRemoveNeedsAsAppropriate 时增删（pawn 生成/复活/基因变化等），
    /// 所以切换开关后现有囚犯要经 <see cref="SyncPrisoner"/> 刷新（管理器每 120 tick 的
    /// 巡检会带上，见 PrisonersPayToEat2Manager.EnsureTicketHediffs）。
    /// </summary>
    public static class PrisonerJoyNeedControl
    {
        private static NeedDef joyDef;
        private static bool applied;
        private static bool appliedValue;

        private static NeedDef JoyDef
        {
            get
            {
                // 只在拿到 def 后才缓存（defs 未加载完时 GetNamedSilentFail 返回 null，不能缓存）
                if (joyDef == null)
                    joyDef = DefDatabase<NeedDef>.GetNamedSilentFail("Joy");
                return joyDef;
            }
        }

        /// <summary>按当前设置翻转/还原原版 Joy def。Defs 加载完成后调用（PPTELateInit 与设置页）。</summary>
        public static void Apply(bool enabled)
        {
            // 装了 Prisoner Recreation 时不抢它的改动：它的 XML 补丁语义相同，直接沿用
            if (ModsConfig.IsActive("BerryRagepyre.PrisonerRecreation")) return;
            var def = JoyDef;
            if (def == null) return;
            if (applied && appliedValue == enabled) return;
            applied = true;
            appliedValue = enabled;
            def.neverOnPrisoner = !enabled;
            def.colonistsOnly = !enabled;
        }

        /// <summary>让某个囚犯的需求列表与开关同步（有无 Joy 需求不一致时重算一次）。</summary>
        public static void SyncPrisoner(Pawn pawn)
        {
            var needs = pawn?.needs;
            if (needs == null) return;
            var s = PrisonersPayToEat2Mod.Settings;
            var def = JoyDef;
            if (s == null || def == null) return;
            bool has = needs.TryGetNeed(def) != null;
            if (has != s.enablePrisonerJoyNeed) needs.AddOrRemoveNeedsAsAppropriate();
        }
    }

    public static class Harmony_JoyCharges
    {
        /// <summary>囚犯娱乐 tick：累计计费时长（娱乐条充能已由原版处理）。</summary>
        [HarmonyPatch(typeof(JoyUtility), nameof(JoyUtility.JoyTickCheckEnd))]
        public static class Patch_JoyTickCheckEnd
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn pawn, int delta, Building joySource)
            {
                if (pawn == null || !pawn.IsPrisonerOfColony) return;
                PrisonerJoyCharge.Accumulate(pawn, delta, joySource);
            }
        }

        /// <summary>娱乐工作结束（成功/中断都算）：补收零头。前缀快照，结束时 curDriver 已被清理。</summary>
        [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob))]
        public static class Patch_JoyJobEnd
        {
            [HarmonyPrefix]
            public static void Prefix(Pawn_JobTracker __instance, out JobDriver __state)
            {
                var d = __instance.curDriver;
                __state = d != null && d.pawn != null && d.pawn.IsPrisonerOfColony
                    && d.job?.def?.joyKind != null ? d : null;
            }

            [HarmonyPostfix]
            public static void Postfix(JobDriver __state)
            {
                if (__state?.pawn == null) return;
                PrisonerJoyCharge.FinishJob(__state.pawn);
            }
        }

        /// <summary>赊账关闭且付不起一次完整娱乐的费用时，直接不给派发娱乐工作。</summary>
        [HarmonyPatch(typeof(JobGiver_GetJoy), "TryGiveJob")]
        public static class Patch_JobGiverGetJoy
        {
            // v2.4.3：门禁与计费必须同标准。计费只在 JobDriver 给 JoyTickCheckEnd 传了
            // joySource（建筑）时发生；以下原版娱乐 JobDef 的 driver 都会传（已对照反编译逐一
            // 确认）。王座冥想(Meditate)、坐椅社交(SocialRelax)、散步、望远(Skygaze) 等
            // targetA 可能是建筑但 driver 不传 joySource——永远免费，绝不能拦。
            // 未列出的（MOD 新增）娱乐 job 默认放行：即使它实际收费，ChargeOnce 也只会
            // 按实有余额部分收取，不会透支——宁可少拦，不能误拦免费娱乐。
            private static readonly HashSet<string> ChargeableJoyJobs = new HashSet<string>
            {
                "Play_GameOfUr", "Play_Chess", "Play_Poker",          // JobDriver_SitFacingBuilding
                "Play_Billiards",                                     // JobDriver_PlayBilliards
                "Play_MusicalInstrument",                             // JobDriver_PlayMusicalInstrument
                "Play_Horseshoes", "Play_Hoopstone",                  // JobDriver_WatchBuilding 子类
                "WatchTelevision", "UseTelescope",                    // JobDriver_WatchBuilding 子类
                "ViewArt",                                            // JobDriver_ViewArt
                "VisitGrave",                                         // JobDriver_VisitGrave（Grave 也是 Building）
            };

            [HarmonyPostfix]
            public static void Postfix(Pawn pawn, ref Job __result)
            {
                if (__result == null) return;
                var s = PrisonersPayToEat2Mod.Settings;
                if (s == null || !s.enableJoyFees || s.allowMealDebt) return;
                if (!PrisonerJoyCharge.FeesApply(pawn)) return;

                // 只有"实际会被计费"的娱乐（白名单 driver + targetA 是建筑）才拦；
                // 其余（散步/冥想/社交等）本来免费，放行
                if (__result.def == null || !ChargeableJoyJobs.Contains(__result.def.defName)) return;
                string defName = (__result.targetA.Thing as Building)?.def?.defName;
                float cost = defName == null ? 0f : PrisonerJoyCharge.FeeFor(defName);
                if (cost < 0.009f) return; // 无建筑娱乐免费，不拦
                var mgr = PrisonersPayToEat2Manager.Current;
                if (mgr == null) return;
                float available = mgr.AvailableBalance(pawn);
                if (available >= cost) return;
                __result = null;
                PrisonerJoyCharge.NotifyBlocked(pawn, cost, available);
            }
        }
    }
}
