using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 情报列（F0 二五仔系统，v2.5.0）的共享可见性缓存。
    ///
    /// 5 个情报列只在"玩家有线人"时才出现（没有内鬼就看不见地下秩序）：判定 =
    /// 任一地图存在 isInformant 囚犯（<b>含已暴露</b>——暴露后「已暴露」灰标仍要有地方显示）。
    /// 判定结果缓存 2500 tick，无线人时整列隐藏、零逐帧开销。
    /// 换存档必须调 <see cref="ResetTransientState"/>（thingIDNumber 跨档复用）。
    /// </summary>
    public static class IntelColumnCache
    {
        private const int CacheTicks = 2500;
        private static int cachedTick = -1;
        private static bool cachedResult;

        public static bool AnyInformant()
        {
            var game = Current.Game;
            if (game == null) return false;
            int now = game.tickManager.TicksGame;
            // now < cachedTick：读取了更旧的存档，缓存作废重算
            if (cachedTick >= 0 && now >= cachedTick && now - cachedTick < CacheTicks) return cachedResult;
            cachedTick = now;
            cachedResult = Compute();
            return cachedResult;
        }

        private static bool Compute()
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return false;
            var maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                var map = maps[m];
                if (map == null) continue;
                var prisoners = map.mapPawns?.PrisonersOfColonySpawned;
                if (prisoners == null) continue;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var p = prisoners[i];
                    if (p == null || p.Dead) continue;
                    var d = mgr.DataFor(p);
                    if (d != null && d.isInformant) return true; // isInformant 在暴露后仍保留（仅出狱清零）
                }
            }
            return false;
        }

        /// <summary>清空可见性缓存与各列的文本缓存（读档/开新档时由 Manager 接线调用）。</summary>
        public static void ResetTransientState()
        {
            cachedTick = -1;
            cachedResult = false;
            PawnColumnWorker_DebtWeb.ClearTextCache();
        }
    }

    /// <summary>情报列公共基类：只在玩家有线人时可见 + 居中着色单行文本的绘制范式。</summary>
    public abstract class PawnColumnWorker_IntelBase : PawnColumnWorker
    {
        // 线人是情报来源：没有线人，整列对玩家不可见（缓存判定，见 IntelColumnCache）
        public override bool VisibleCurrently => IntelColumnCache.AnyInformant();

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 60);

        /// <summary>居中、单行（不换行防裁切）、着色的单元格文本（同余额列的绘制范式）。</summary>
        protected static void DrawCellLabel(Rect rect, string text, Color color)
        {
            var cell = rect.ContractedBy(2f, 4f);
            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = color;
            Widgets.Label(cell, text);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = prevWrap;
        }

        /// <summary>悬停时才注册 tooltip（翻译串由调用方缓存/构造，不在绘制热路径分配）。</summary>
        protected static void HoverTip(Rect rect, string tip)
        {
            if (Mouse.IsOver(rect))
                TooltipHandler.TipRegion(rect, tip);
        }
    }

    /// <summary>情报列：线人标记。在职线人显示「线人」（金色），已暴露显示「已暴露」（灰色）。</summary>
    public class PawnColumnWorker_InformantMark : PawnColumnWorker_IntelBase
    {
        private static readonly Color Gold = new Color(1f, 0.85f, 0.4f);
        private static readonly Color Grey = new Color(0.65f, 0.65f, 0.65f);
        private static string cachedInformant;
        private static string cachedExposed;
        private static string cachedTip;

        // 排序权重：在职线人 2，已暴露 1，普通囚犯 0
        private static int Rank(Pawn pawn)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return 0;
            var d = mgr.DataFor(pawn);
            if (d == null || !d.isInformant) return 0;
            return d.informantExposed ? 1 : 2;
        }

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            var d = mgr.DataFor(pawn);
            if (d == null || !d.isInformant) return;
            if (d.informantExposed)
                DrawCellLabel(rect, cachedExposed ?? (cachedExposed = "PPTE2_IntelExposed".Translate()), Grey);
            else
                DrawCellLabel(rect, cachedInformant ?? (cachedInformant = "PPTE2_IntelInformant".Translate()), Gold);
            HoverTip(rect, cachedTip ?? (cachedTip = "PPTE2_ColInformantMarkTip".Translate()));
        }

        public override int Compare(Pawn a, Pawn b) => Rank(a).CompareTo(Rank(b));
    }

    /// <summary>情报列：狱霸标记。现任狱霸显示「狱霸」（橙红）。</summary>
    public class PawnColumnWorker_BossMark : PawnColumnWorker_IntelBase
    {
        private static readonly Color OrangeRed = new Color(1f, 0.45f, 0.25f);
        private static string cachedBoss;
        private static string cachedTip;

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null || pawn.Dead) return;
            if (!mgr.IsBoss(pawn)) return;
            DrawCellLabel(rect, cachedBoss ?? (cachedBoss = "PPTE2_IntelBoss".Translate()), OrangeRed);
            HoverTip(rect, cachedTip ?? (cachedTip = "PPTE2_ColBossMarkTip".Translate()));
        }

        public override int Compare(Pawn a, Pawn b)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return 0;
            return mgr.IsBoss(a).CompareTo(mgr.IsBoss(b));
        }
    }

    /// <summary>
    /// 情报列：崩溃风险。当前心情与小/大崩溃阈值比较：
    /// 高于小阈值=低（绿），低于小阈值=中（黄），低于大阈值=高（红）；精神崩溃中显示「崩溃中」（红）。
    /// </summary>
    public class PawnColumnWorker_BreakRisk : PawnColumnWorker_IntelBase
    {
        private static readonly Color Green = new Color(0.6f, 0.9f, 0.6f);
        private static readonly Color Yellow = new Color(1f, 0.9f, 0.4f);
        private static readonly Color Red = new Color(1f, 0.45f, 0.4f);
        private static string cachedLow, cachedMid, cachedHigh, cachedBreaking;

        /// <summary>0=低 1=中 2=高 3=崩溃中；-1=无法评估（无心情需求）。</summary>
        private static int RiskLevel(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return -1;
            if (pawn.InMentalState) return 3;
            var mood = pawn.needs?.mood;
            var breaker = pawn.mindState?.mentalBreaker;
            if (mood == null || breaker == null) return -1;
            float cur = mood.CurLevel;
            if (cur <= breaker.BreakThresholdMajor) return 2;
            if (cur <= breaker.BreakThresholdMinor) return 1;
            return 0;
        }

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            int level = RiskLevel(pawn);
            if (level < 0) return;
            switch (level)
            {
                case 3:
                    DrawCellLabel(rect, cachedBreaking ?? (cachedBreaking = "PPTE2_BreakingNow".Translate()), Red);
                    break;
                case 2:
                    DrawCellLabel(rect, cachedHigh ?? (cachedHigh = "PPTE2_RiskHigh".Translate()), Red);
                    break;
                case 1:
                    DrawCellLabel(rect, cachedMid ?? (cachedMid = "PPTE2_RiskMid".Translate()), Yellow);
                    break;
                default:
                    DrawCellLabel(rect, cachedLow ?? (cachedLow = "PPTE2_RiskLow".Translate()), Green);
                    break;
            }
            // tooltip 带当前数值，只在悬停时构造
            if (Mouse.IsOver(rect) && pawn?.needs?.mood != null && pawn.mindState?.mentalBreaker != null)
            {
                TooltipHandler.TipRegion(rect, "PPTE2_ColBreakRiskTip".Translate(
                    pawn.needs.mood.CurLevel.ToStringPercent(),
                    pawn.mindState.mentalBreaker.BreakThresholdMinor.ToStringPercent(),
                    pawn.mindState.mentalBreaker.BreakThresholdMajor.ToStringPercent()));
            }
        }

        public override int Compare(Pawn a, Pawn b) => RiskLevel(a).CompareTo(RiskLevel(b));
    }

    /// <summary>
    /// 情报列：越狱倾向。综合原版越狱资格（<see cref="PrisonBreakUtility.CanParticipateInPrisonBreak"/>）、
    /// 移动能力与心情：无资格/瘫床=低（绿）；走得动=中（黄）；走得动且心情濒临小崩溃=高（红）。
    /// tooltip 说明依据。
    /// </summary>
    public class PawnColumnWorker_EscapeRisk : PawnColumnWorker_IntelBase
    {
        private static readonly Color Green = new Color(0.6f, 0.9f, 0.6f);
        private static readonly Color Yellow = new Color(1f, 0.9f, 0.4f);
        private static readonly Color Red = new Color(1f, 0.45f, 0.4f);
        private static string cachedLow, cachedMid, cachedHigh;

        /// <summary>0=低 1=中 2=高；-1=无法评估。</summary>
        private static int RiskLevel(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return -1;
            // 原版越狱资格：已把「不能参与越狱」的所有因素（基因、瘫痪、婴儿等）都判完了
            if (!PrisonBreakUtility.CanParticipateInPrisonBreak(pawn)) return 0;
            float moving = pawn.health?.capacities?.GetLevel(PawnCapacityDefOf.Moving) ?? 0f;
            float mood = pawn.needs?.mood?.CurLevel ?? 0.5f;
            float minorThreshold = pawn.mindState?.mentalBreaker?.BreakThresholdMinor ?? 0.3f;
            if (moving >= 0.7f && mood <= minorThreshold) return 2; // 走得动又绝望：最危险
            if (moving >= 0.4f) return 1;
            return 0;
        }

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            int level = RiskLevel(pawn);
            if (level < 0) return;
            switch (level)
            {
                case 2:
                    DrawCellLabel(rect, cachedHigh ?? (cachedHigh = "PPTE2_RiskHigh".Translate()), Red);
                    break;
                case 1:
                    DrawCellLabel(rect, cachedMid ?? (cachedMid = "PPTE2_RiskMid".Translate()), Yellow);
                    break;
                default:
                    DrawCellLabel(rect, cachedLow ?? (cachedLow = "PPTE2_RiskLow".Translate()), Green);
                    break;
            }
            if (Mouse.IsOver(rect) && pawn != null)
            {
                string canText = PrisonBreakUtility.CanParticipateInPrisonBreak(pawn)
                    ? "PPTE2_ColEscapeRiskCan".Translate()
                    : "PPTE2_ColEscapeRiskCannot".Translate();
                float moving = pawn.health?.capacities?.GetLevel(PawnCapacityDefOf.Moving) ?? 0f;
                float mood = pawn.needs?.mood?.CurLevel ?? 0f;
                TooltipHandler.TipRegion(rect, "PPTE2_ColEscapeRiskTip".Translate(
                    canText, moving.ToStringPercent(), mood.ToStringPercent()));
            }
        }

        public override int Compare(Pawn a, Pawn b) => RiskLevel(a).CompareTo(RiskLevel(b));
    }

    /// <summary>
    /// 情报列：借贷网。显示该囚犯 "欠X/放Y"（X=作为借方的未还合计，Y=作为贷方的未收合计，
    /// 数据源 = <see cref="PrisonersPayToEat2Manager.loans"/>）。无借贷显示 "-"。
    /// </summary>
    public class PawnColumnWorker_DebtWeb : PawnColumnWorker_IntelBase
    {
        private static readonly Color OweRed = new Color(1f, 0.6f, 0.5f);
        private static readonly Color LendGreen = new Color(0.6f, 0.9f, 0.6f);
        private static readonly Color Neutral = new Color(0.8f, 0.8f, 0.75f);
        private static string cachedDash;
        private static string cachedTip;

        // 文本缓存：借贷额变化才重格式化（单元格每帧绘制，避免逐帧 ToString 分配）
        private struct DebtText { public float owe; public float lend; public string text; }
        private static readonly Dictionary<int, DebtText> textCache = new Dictionary<int, DebtText>();

        /// <summary>读档/换存档时清空文本缓存（thingIDNumber 跨存档会复用）。由 IntelColumnCache 统一调用。</summary>
        public static void ClearTextCache() => textCache.Clear();

        /// <summary>该囚犯在借贷网中的角色：借方欠款合计 / 贷方未收合计。</summary>
        private static void SumLoans(PrisonersPayToEat2Manager mgr, int pawnId, out float owe, out float lend)
        {
            owe = 0f;
            lend = 0f;
            var loans = mgr.loans;
            for (int i = 0; i < loans.Count; i++)
            {
                var loan = loans[i];
                if (loan == null || loan.owed <= 0f) continue;
                if (loan.borrowerId == pawnId) owe += loan.owed;
                else if (loan.lenderId == pawnId) lend += loan.owed;
            }
        }

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 90);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            int id = pawn.thingIDNumber;
            SumLoans(mgr, id, out float owe, out float lend);
            if (owe < 0.01f && lend < 0.01f)
            {
                DrawCellLabel(rect, cachedDash ?? (cachedDash = "-"), Neutral);
                return;
            }
            if (!textCache.TryGetValue(id, out var bt) || bt.owe != owe || bt.lend != lend)
            {
                bt = new DebtText
                {
                    owe = owe,
                    lend = lend,
                    text = "PPTE2_DebtWebFormat".Translate(owe.ToString("0.##"), lend.ToString("0.##"))
                };
                textCache[id] = bt;
            }
            // 净负债（欠得多）偏红，净放出偏绿
            DrawCellLabel(rect, bt.text, owe >= lend ? OweRed : LendGreen);
            HoverTip(rect, cachedTip ?? (cachedTip = "PPTE2_ColDebtWebTip".Translate(PPTEName.Ticket)));
        }

        public override int Compare(Pawn a, Pawn b)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || a == null || b == null) return 0;
            SumLoans(mgr, a.thingIDNumber, out float oweA, out float lendA);
            SumLoans(mgr, b.thingIDNumber, out float oweB, out float lendB);
            // 按净负债排序（欠得多 - 放出多 = 债务链底端）
            return (oweA - lendA).CompareTo(oweB - lendB);
        }
    }
}
