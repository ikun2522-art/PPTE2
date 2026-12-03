using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PrisonersPayToEat2
{
    /// <summary>总览列：强制工作开关。点击在 允许/禁止 间切换（覆盖全局默认）。</summary>
    public class PawnColumnWorker_WorkToggle : PawnColumnWorker
    {
        // v2.4.4：tooltip 只在悬停时注册（静态缓存翻译），不再每帧每行无条件构造
        private static string cachedTip;

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 60);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            // v2.4.3：行刷新有最多 30 tick 滞后，死亡囚犯的复选框在滞后窗口内仍可点——
            // 对死 pawn 写 workSetting 无意义，直接不画
            if (pawn.Dead) return;
            bool enabled = PrisonerWorkSystem.IsWorkEnabled(pawn);
            var cr = new Rect(rect.x + (rect.width - 24f) / 2f, rect.y + (rect.height - 24f) / 2f, 24f, 24f);
            bool cur = enabled;
            Widgets.Checkbox(cr.position, ref cur, 24f);
            if (cur != enabled)
            {
                mgr.DataFor(pawn).workSetting = cur ? PPTE2SocialSetting.Allow : PPTE2SocialSetting.Deny;
                if (!cur) pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced); // 立即停下手头的活
                (cur ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
            }
            if (Mouse.IsOver(cr))
            {
                if (cachedTip == null) cachedTip = "PPTE2_ColWorkToggleTip".Translate();
                TooltipHandler.TipRegion(cr, cachedTip);
            }
        }

        public override int Compare(Pawn a, Pawn b) =>
            PrisonerWorkSystem.IsWorkEnabled(a).CompareTo(PrisonerWorkSystem.IsWorkEnabled(b));
    }

    /// <summary>总览列：动机条（动机系统关闭时整列隐藏）。</summary>
    public class PawnColumnWorker_Motivation : PawnColumnWorker
    {
        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 100);

        public override int GetOptimalWidth(PawnTable table) => Mathf.Max(GetMinWidth(table), 110);

        public override bool VisibleCurrently =>
            PrisonersPayToEat2Mod.Settings != null && PrisonersPayToEat2Mod.Settings.enableMotivation;

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            float level = PrisonerWorkSystem.MotivationLevel(pawn);
            if (level < 0f) return;
            var bar = rect.ContractedBy(2f, 8f);
            Widgets.FillableBar(bar, level);
            // v2.4.4：tooltip 带格式化参数，只在悬停时构造（每帧每行的两次 ToStringPercent 是白做工）
            if (Mouse.IsOver(bar))
                TooltipHandler.TipRegion(bar, "PPTE2_ColMotivationTip".Translate(
                    level.ToStringPercent(),
                    PrisonersPayToEat2Mod.Settings.motivationWorkThreshold.ToStringPercent()));
        }

        public override int Compare(Pawn a, Pawn b) =>
            PrisonerWorkSystem.MotivationLevel(a).CompareTo(PrisonerWorkSystem.MotivationLevel(b));
    }

    /// <summary>总览列：饭票余额（点击打开该囚犯的饭票菜单）。</summary>
    public class PawnColumnWorker_TicketBalance : PawnColumnWorker
    {
        // v2.4.4：单元格每帧绘制。余额文本按 pawn 缓存、值变才重格式化；
        // tooltip 悬停才注册。消除逐帧的 ToString + Translate 分配。
        private struct BalanceText { public float value; public string text; }
        private static readonly Dictionary<int, BalanceText> textCache = new Dictionary<int, BalanceText>();
        private static string cachedTip;
        private static string cachedTipTicket; // 构造 cachedTip 时用的票名（改名后重建）

        /// <summary>读档/换存档时清空文本缓存（thingIDNumber 跨存档会复用）。</summary>
        public static void ResetTransientState() => textCache.Clear();

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 100);

        public override int GetOptimalWidth(PawnTable table) => Mathf.Max(GetMinWidth(table), 110);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            var cell = rect.ContractedBy(2f, 4f);
            float bal = mgr.Balance(pawn);
            int id = pawn.thingIDNumber;
            if (!textCache.TryGetValue(id, out var bt) || bt.value != bal)
            {
                bt = new BalanceText { value = bal, text = bal.ToString("0.##") };
                textCache[id] = bt;
            }
            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false; // 防止数字换行/被裁
            Text.Anchor = TextAnchor.MiddleCenter;
            // v2.4.4：余额按 hediff 同一套颜色规则着色，一眼扫出问题囚犯
            GUI.color = Hediff_MealTickets.ColorFor(bal);
            Widgets.Label(cell, bt.text);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = prevWrap;
            if (Mouse.IsOver(rect))
            {
                Widgets.DrawHighlight(rect);
                var ticket = PPTEName.Ticket;
                if (cachedTip == null || cachedTipTicket != ticket)
                {
                    cachedTipTicket = ticket;
                    cachedTip = "PPTE2_ColBalanceTip".Translate(ticket);
                }
                TooltipHandler.TipRegion(rect, cachedTip);
            }
            if (Widgets.ButtonInvisible(rect, false))
                Find.WindowStack.Add(new Window_PrisonerMenu(pawn));
        }

        public override int Compare(Pawn a, Pawn b)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return 0;
            return mgr.Balance(a).CompareTo(mgr.Balance(b));
        }
    }

    /// <summary>总览列：当前正在做的工种（或空闲/其他）。</summary>
    public class PawnColumnWorker_WorkStatus : PawnColumnWorker
    {
        // v2.4.4：空闲文本静态缓存（旧实现每帧每行都 Translate 一次）
        private static string cachedIdle;

        private static string Status(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return "-";
            var wt = PrisonLaborBridge.CurrentWorkTypeDef(pawn);
            if (wt != null) return wt.labelShort ?? wt.defName;
            return cachedIdle ?? (cachedIdle = "PPTE2_StatusIdle".Translate());
        }

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 170);

        public override int GetOptimalWidth(PawnTable table) => Mathf.Max(GetMinWidth(table), 190);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var cell = rect.ContractedBy(2f, 4f);
            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false; // 单行显示，工种名过长时按列宽裁切而不是换行
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(cell, Status(pawn));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = prevWrap;
        }

        public override int Compare(Pawn a, Pawn b) =>
            string.CompareOrdinal(Status(a), Status(b));
    }

    /// <summary>
    /// 日程列：囚犯活动区。原版 PawnColumnWorker_AllowedArea 只给玩家派系画控件，
    /// 这里去掉派系检查（囚犯的 playerSettings/allowedAreas 本就存在，只是 UI 不给画）。
    /// </summary>
    public class PawnColumnWorker_PrisonerAllowedArea : PawnColumnWorker
    {
        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 200);
        public override int GetOptimalWidth(PawnTable table) => Mathf.Clamp(273, GetMinWidth(table), GetMaxWidth(table));
        public override int GetMinHeaderHeight(PawnTable table) => Mathf.Max(base.GetMinHeaderHeight(table), 65);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            if (pawn?.playerSettings == null) return;
            if (pawn.playerSettings.SupportsAllowedAreas)
                AreaAllowedGUI.DoAllowedAreaSelectors(rect, pawn);
        }

        public override void DoHeader(Rect rect, PawnTable table)
        {
            base.DoHeader(rect, table);
            if (Widgets.ButtonText(new Rect(rect.x, rect.y + (rect.height - 65f), Mathf.Min(rect.width, 360f), 32f),
                    "ManageAreas".Translate()))
                Find.WindowStack.Add(new Dialog_ManageAreas(Find.CurrentMap));
        }

        public override int Compare(Pawn a, Pawn b) =>
            (a.playerSettings?.AreaRestrictionInPawnCurrentMap?.ID ?? int.MinValue)
                .CompareTo(b.playerSettings?.AreaRestrictionInPawnCurrentMap?.ID ?? int.MinValue);
    }

    /// <summary>
    /// 工作页优先级列：复用原版绘制/交互，只加"全局允许工种"可见性过滤
    /// （设置里关掉的工种不占列）。
    /// </summary>
    public class PawnColumnWorker_PrisonerWorkPriority : PawnColumnWorker_WorkPriority
    {
        public override bool VisibleCurrently =>
            def.workType != null && def.workType.VisibleCurrently
            && PrisonerWorkSystem.IsAllowedWorkType(def.workType);
    }
}
