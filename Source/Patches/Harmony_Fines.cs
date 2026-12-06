using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.5.0 U2 罚款系统：越狱 / 袭击殖民者 / 发狂三类违规自动罚款。
    /// 三个补丁为本类的嵌套 [HarmonyPatch] 类（与 Harmony_PieceRate 同风格，PatchAll 自动扫描嵌套类）。
    /// 共享入口 <see cref="Apply"/>：总开关 enableFines 关闭或金额为 0 时不生效；
    /// 罚款一律走 PrisonersPayToEat2Manager.RecordFine（扣款 + lifetimeFines + lastFineTick，
    /// 余额在赊账关闭时触底为 0）。头顶飘红色 "-X"（每次罚款都飘）；消息按 (囚犯, 罚款类型)
    /// 节流——10000 tick 内同囚犯同类型不重复发，防刷屏。
    /// </summary>
    public static class Harmony_Fines
    {
        /// <summary>罚款类型（消息节流键的一部分，也决定用哪条翻译键）。</summary>
        public enum FineKind
        {
            Escape = 0,  // 越狱（发起/响应）
            Assault = 1, // 袭击殖民者/奴隶
            Berserk = 2  // 精神崩溃发狂
        }

        // 同一囚犯同类罚款的消息节流间隔（tick）
        private const int FineMsgIntervalTicks = 10000;

        // key = pawn.thingIDNumber * 8 + (int)kind。thingIDNumber 跨存档会复用，
        // 故读档/开新档时必须清空（由 FinesBonusTracker.ResetTransientState 内联调用本类清理）。
        private static readonly Dictionary<long, int> lastFineMsgTick = new Dictionary<long, int>();

        /// <summary>读档/开新档时清空消息节流表。由 FinesBonusTracker.ResetTransientState 一并调用。</summary>
        internal static void ResetTransientState() => lastFineMsgTick.Clear();

        /// <summary>
        /// 对一名囚犯开罚单：有效性检查 → RecordFine 记账 → 头顶红字 → （节流后的）消息。
        /// 调用方只需保证金额取自正确设置项；其余守卫（总开关/金额/付费主体）都在这里。
        /// </summary>
        public static void Apply(Pawn pawn, float amount, FineKind kind)
        {
            if (amount <= 0f) return;
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableFines) return;
            // 只罚付费主体（殖民地囚犯 + 在押父母所生的婴儿；奴隶/殖民者不罚）
            if (!PrisonersPayToEat2Manager.IsTicketSubject(pawn)) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            mgr.RecordFine(pawn, amount);

            // 头顶红色 "-X"：罚款是低频事件，不做节流，每次都飘
            if (pawn.Spawned && pawn.Map != null)
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "-" + amount.ToString("0.##"), Color.red);

            // 消息节流：同一囚犯同类罚款 10000 tick 内最多一条
            int now = Find.TickManager.TicksGame;
            long key = (long)pawn.thingIDNumber * 8 + (int)kind;
            if (lastFineMsgTick.TryGetValue(key, out int last) && now - last < FineMsgIntervalTicks) return;
            lastFineMsgTick[key] = now;

            // {0}=囚犯名 {1}=金额 {2}=饭票名称（PPTEName.Ticket，玩家可自定义）
            string msgKey = kind == FineKind.Escape ? "PPTE2_FineEscapeMsg"
                          : kind == FineKind.Assault ? "PPTE2_FineAssaultMsg"
                          : "PPTE2_FineBerserkMsg";
            Messages.Message(msgKey.Translate(pawn.LabelShortCap, amount.ToString("0.##"), PPTEName.Ticket),
                pawn, MessageTypeDefOf.NegativeEvent);
        }

        /// <summary>
        /// 越狱罚款：postfix 执行时越狱 lord 已建立，对 lord 内全体付费主体罚款
        /// （发起者 + 响应越狱的其他囚犯）；lord 拿不到时只罚发起者兜底。
        /// StartPrisonBreak 有两个重载，必须用参数类型消歧（只补 Pawn 单参版本）。
        /// </summary>
        [HarmonyPatch(typeof(PrisonBreakUtility), nameof(PrisonBreakUtility.StartPrisonBreak), new Type[] { typeof(Pawn) })]
        public static class Patch_EscapeFine
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn initiator)
            {
                var settings = PrisonersPayToEat2Mod.Settings;
                if (settings == null || !settings.enableFines || settings.fineEscapeAttempt <= 0f) return;
                if (initiator == null) return;
                var lord = initiator.Map?.lordManager?.LordOf(initiator);
                if (lord == null)
                {
                    // 兜底：lord 拿不到（理论上不会发生）只罚发起者
                    Apply(initiator, settings.fineEscapeAttempt, FineKind.Escape);
                    return;
                }
                var pawns = lord.ownedPawns;
                for (int i = 0; i < pawns.Count; i++)
                    Apply(pawns[i], settings.fineEscapeAttempt, FineKind.Escape);
            }
        }

        /// <summary>
        /// 袭击罚款：囚犯主动对殖民者/奴隶发起近战攻击 job（JobDefOf.AttackMelee）时罚款。
        /// 攻击其他囚犯（斗殴/抢劫）不罚——那是社会系统的事。
        /// 注意：本补丁在所有 pawn 的每次 job 启动都会触发（热路径），判定按开销从低到高排序，
        /// 全部引用比较 / 字段读取，零分配。参数注入用位置名 __0（= newJob）与字段注入 ___pawn
        /// （Pawn_JobTracker.pawn 是 private），不按原参数名注入（AI_DEV_NOTES 第 7 节坑 10）。
        /// </summary>
        [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
        public static class Patch_AssaultFine
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn ___pawn, Job __0)
            {
                if (__0 == null || __0.def != JobDefOf.AttackMelee) return;
                var settings = PrisonersPayToEat2Mod.Settings;
                if (settings == null || !settings.enableFines || settings.fineAssaultColonist <= 0f) return;
                Pawn pawn = ___pawn;
                if (pawn == null || !PrisonersPayToEat2Manager.IsTicketSubject(pawn)) return;
                if (!(__0.targetA.Thing is Pawn target) || target == pawn) return;
                if (!target.IsColonist && !target.IsSlaveOfColony) return;
                Apply(pawn, settings.fineAssaultColonist, FineKind.Assault);
            }
        }

        /// <summary>
        /// 发狂罚款：心情引发（causedByMood == true，位置参数 __4）的暴力型精神崩溃开始时罚款。
        /// 暴力型判定用 MentalStateDef.IsAggro（探针已确认 1.7 存在该 public 属性，
        /// 覆盖 Berserk/SadisticRage/MurderousRage/Tantrum 等全部攻击型崩溃）。
        /// __result 为 false（崩溃未能实际进入，如被更高优先级状态覆盖）不罚。
        /// ___pawn 注入 MentalStateHandler 的 private pawn 字段。
        /// </summary>
        [HarmonyPatch(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState))]
        public static class Patch_BerserkFine
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn ___pawn, MentalStateDef __0, bool __4, bool __result)
            {
                if (!__result || !__4) return; // 仅"实际进入"且"心情引发"的崩溃
                var settings = PrisonersPayToEat2Mod.Settings;
                if (settings == null || !settings.enableFines || settings.fineBerserk <= 0f) return;
                var stateDef = __0;
                if (stateDef == null || !stateDef.IsAggro) return;
                Pawn pawn = ___pawn;
                if (pawn == null || !PrisonersPayToEat2Manager.IsTicketSubject(pawn)) return;
                Apply(pawn, settings.fineBerserk, FineKind.Berserk);
            }
        }
    }
}
