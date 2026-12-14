using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 「囚犯」主标签页（内置劳工系统的管理界面）。自画子标签行切换 4 张囚犯表：
    /// 总览（工作开关/动机/饭票余额/状态）、工作（1-4 优先级，只列全局允许的工种）、
    /// 日程（时间表 + 活动区）、分配（医疗/着装/饮食/药品）。
    ///
    /// 不继承 MainTabWindow_PawnTable（它的 table/CreateTable 是 private，没法换表），
    /// 自己持有一份 PawnTable 并按子标签重建。安装 Prison Labor 或关闭总开关时显示停用提示。
    ///
    /// v2.4.4：顶部新增经济概览条——在押人数 / 流通饭票 / 吃不起饭人数（红）/ 待批请求（金，
    /// 点击列出对应囚犯，选中即跳转并打开其饭票菜单）。与表格同节奏每 30 tick 重算，
    /// 文本在重算时一次成型，逐帧绘制零分配。
    /// </summary>
    public class MainTabWindow_Prisoners : MainTabWindow
    {
        private enum PrisonerTab { Overview, Work, Schedule, Assign }

        private PrisonerTab _tab = PrisonerTab.Overview;
        private PawnTable _table;
        private int _lastDirtyTick = -1;

        private const float TabBarH = 38f;
        private const float SummaryH = 26f;
        private const float BottomSpace = 53f; // 与 MainTabWindow_PawnTable 一致的底部留白

        // ===== 概览条缓存（30 tick 重算；文本一次成型，绘制零分配） =====
        private bool _sumValid;
        private string _segPrisoners = "";
        private string _segTickets = "";
        private string _segCantAfford;   // null = 没有吃不起饭的（该段不画）
        private string _segPending;      // null = 没有待批请求
        private readonly List<Pawn> _pendingPrisoners = new List<Pawn>();
        private static string _batchLabel; // v2.5.0：「批量操作」按钮文本静态缓存（语言运行期不变）

        protected override float Margin => 6f;

        private IEnumerable<Pawn> Pawns
        {
            get
            {
                var map = Find.CurrentMap;
                if (map == null) yield break;
                var list = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && !list[i].Dead)
                        yield return list[i];
            }
        }

        private PawnTableDef CurrentTableDef
        {
            get
            {
                string defName = _tab == PrisonerTab.Work ? "PPTE2_PrisonersWork"
                    : _tab == PrisonerTab.Schedule ? "PPTE2_PrisonersSchedule"
                    : _tab == PrisonerTab.Assign ? "PPTE2_PrisonersAssign"
                    : "PPTE2_PrisonersOverview";
                return DefDatabase<PawnTableDef>.GetNamedSilentFail(defName);
            }
        }

        public override Vector2 RequestedTabSize
        {
            get
            {
                if (_table == null) return Vector2.zero;
                return new Vector2(_table.Size.x + Margin * 2f,
                    _table.Size.y + SummaryH + TabBarH + BottomSpace + Margin * 2f);
            }
        }

        public override void PostOpen()
        {
            base.PostOpen();
            CreateTable();
            SetInitialSizeAndPosition();
        }

        public override void Notify_ResolutionChanged()
        {
            CreateTable();
            base.Notify_ResolutionChanged();
        }

        private void CreateTable()
        {
            var def = CurrentTableDef;
            if (def == null) { _table = null; return; }
            _table = new PawnTable(def, () => Pawns,
                UI.screenWidth - (int)(Margin * 2f),
                UI.screenHeight - 35 - (int)(SummaryH + TabBarH + BottomSpace + Margin * 2f));
        }

        public override void DoWindowContents(Rect rect)
        {
            if (!PrisonerWorkSystem.Active)
            {
                // 停用提示：装了 Prison Labor（它接管）或设置里关了总开关
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.8f, 0.8f, 0.75f);
                Widgets.Label(rect, PrisonLaborBridge.Present
                    ? "PPTE2_PrisonTabDisabledPL".Translate()
                    : "PPTE2_PrisonTabDisabledSetting".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            if (_table == null) CreateTable();
            if (_table == null) return;

            // 囚犯进出（捕获/释放/招募）后刷新行；30 tick 一次的脏检查足够（概览条同节奏重算）
            int now = Find.TickManager.TicksGame;
            if (now - _lastDirtyTick > 30)
            {
                _lastDirtyTick = now;
                _table.SetDirty();
                _sumValid = false;
            }

            DrawSummaryBar(new Rect(rect.x, rect.y, rect.width, SummaryH));
            DrawTabBar(new Rect(rect.x, rect.y + SummaryH, rect.width, TabBarH));

            var tablePos = new Vector2(rect.x, rect.y + SummaryH + TabBarH);
            _table.PawnTableOnGUI(tablePos);

            // 日程页：画左上角的时间类型选择器（与原版 Restrict 标签页一致）
            if (_tab == PrisonerTab.Schedule)
                TimeAssignmentSelector.DrawTimeAssignmentSelectorGrid(new Rect(rect.x, rect.y + SummaryH + TabBarH, 191f, 65f));
        }

        // ================= 经济概览条（v2.4.4） =================

        private void RefreshSummary()
        {
            _sumValid = true;
            _segCantAfford = null;
            _segPending = null;
            _pendingPrisoners.Clear();
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            var map = Find.CurrentMap;
            if (mgr == null || s == null || map == null)
            {
                _segPrisoners = "PPTE2_SummaryPrisoners".Translate(0);
                _segTickets = "PPTE2_SummaryTickets".Translate("0", PPTEName.Ticket);
                return;
            }

            int prisonerCount = 0;
            float tickets = 0f;
            int cantAfford = 0;
            bool checkAfford = !s.allowMealDebt && !s.freeAllFood;
            float cheapest = checkAfford ? MarketPriceHelper.CheapestChargeableBaseCostCached() : 0f;

            // v2.4.6：换用 PrisonersOfColonySpawned 缓存列表（概览统计本就只算已生成囚犯），
            // 不再每 30 tick 全量重建 PrisonersOfColony
            var prisoners = map.mapPawns.PrisonersOfColonySpawned;
            for (int i = 0; i < prisoners.Count; i++)
            {
                var p = prisoners[i];
                if (p == null || p.Dead) continue;
                prisonerCount++;
                float bal = mgr.Balance(p);
                if (bal > 0f) tickets += bal;

                var d = mgr.DataFor(p);
                if (d.ransomRequested || d.organSaleRequested || d.playerLoanRequested
                    || d.fleshSaleRequested || d.implantSaleRequested)
                    _pendingPrisoners.Add(p);

                // 与挨饿警报同一判定：饿着 + 未豁免 + 买得起的最便宜餐也超过可用余额
                if (!checkAfford || cheapest <= 0f) continue;
                if (p.needs?.food == null || p.needs.food.CurCategory < HungerCategory.Hungry) continue;
                if (s.ignoreDuringRiot && (p.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(p))) continue;
                if (mgr.IsExempt(p, FeeCategory.Food)) continue;
                float cost = Mathf.Max(cheapest * mgr.EffectiveFoodMultiplier(p), MarketPriceHelper.MinTicketCost);
                if (mgr.AvailableBalance(p) < cost) cantAfford++;
            }

            _segPrisoners = "PPTE2_SummaryPrisoners".Translate(prisonerCount);
            _segTickets = "PPTE2_SummaryTickets".Translate(tickets.ToString("0.#"), PPTEName.Ticket);
            if (cantAfford > 0)
                _segCantAfford = "PPTE2_SummaryCantAfford".Translate(cantAfford);
            if (_pendingPrisoners.Count > 0)
                _segPending = "PPTE2_SummaryPending".Translate(_pendingPrisoners.Count);
        }

        private void DrawSummaryBar(Rect rect)
        {
            if (!_sumValid) RefreshSummary();
            float x = rect.x + 4f;
            float y = rect.y + 3f;

            DrawSeg(ref x, y, _segPrisoners, Color.white);
            DrawSeg(ref x, y, _segTickets, Color.white);
            if (_segCantAfford != null)
                DrawSeg(ref x, y, _segCantAfford, new Color(1f, 0.45f, 0.4f));

            if (_segPending != null)
            {
                float w = Text.CalcSize(_segPending).x + 10f;
                var r = new Rect(x, rect.y, w, SummaryH);
                Widgets.DrawHighlightIfMouseover(r);
                GUI.color = new Color(1f, 0.85f, 0.45f); // 金色：需要玩家处理
                Widgets.Label(new Rect(x + 4f, y, w, 20f), _segPending);
                GUI.color = Color.white;
                if (Mouse.IsOver(r))
                    TooltipHandler.TipRegion(r, "PPTE2_SummaryPendingTip".Translate());
                if (Widgets.ButtonInvisible(r, false))
                    ShowPendingMenu();
            }

            // v2.5.0：右端「批量操作」按钮——打开发放/扣除/倍率的批量对话框（传入当前 Map）
            string batchLabel = _batchLabel ?? (_batchLabel = "PPTE2_BatchActions".Translate());
            float bw = Text.CalcSize(batchLabel).x + 20f;
            if (Widgets.ButtonText(new Rect(rect.xMax - bw, rect.y, bw, SummaryH), batchLabel))
            {
                var map = Find.CurrentMap;
                if (map != null) Find.WindowStack.Add(new Dialog_BatchActions(map));
            }
            Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
        }

        private static void DrawSeg(ref float x, float y, string text, Color color)
        {
            float w = Text.CalcSize(text).x;
            GUI.color = color;
            Widgets.Label(new Rect(x, y, w + 2f, 20f), text);
            GUI.color = Color.white;
            x += w + 18f;
        }

        /// <summary>待批请求浮动菜单：列出所有有待批请求的囚犯，选中跳转并打开其饭票菜单。</summary>
        private void ShowPendingMenu()
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;
            var opts = new List<FloatMenuOption>();
            var kinds = new StringBuilder();
            foreach (var p in _pendingPrisoners)
            {
                if (p == null || p.Dead) continue;
                var d = mgr.DataFor(p);
                kinds.Clear();
                if (d.ransomRequested) AppendKind(kinds, "PPTE2_PendingRansom".Translate());
                if (d.organSaleRequested) AppendKind(kinds, "PPTE2_PendingOrgan".Translate());
                if (d.fleshSaleRequested) AppendKind(kinds, "PPTE2_PendingFlesh".Translate());
                if (d.implantSaleRequested) AppendKind(kinds, "PPTE2_PendingImplant".Translate());
                if (d.playerLoanRequested) AppendKind(kinds, "PPTE2_PendingLoan".Translate());
                if (kinds.Length == 0) continue;
                var captured = p;
                string label = p.LabelShortCap + " — " + kinds;
                opts.Add(new FloatMenuOption(label, () =>
                {
                    if (captured.Spawned) CameraJumper.TryJumpAndSelect(captured);
                    Find.WindowStack.Add(new Window_PrisonerMenu(captured));
                }));
            }
            if (opts.Count > 0)
                Find.WindowStack.Add(new FloatMenu(opts));
        }

        private static void AppendKind(StringBuilder sb, string kind)
        {
            if (sb.Length > 0) sb.Append('/');
            sb.Append(kind);
        }

        // v2.4.3：子标签翻译缓存（旧实现每帧分配 string[4] + 4 次 Translate 字典查找）
        // Translate() 返回 TaggedString，缓存为其实际类型避免每帧转换
        private static TaggedString[] _tabLabels;

        private void DrawTabBar(Rect rect)
        {
            TaggedString[] labels = _tabLabels ?? (_tabLabels = new TaggedString[]
            {
                "PPTE2_SubTabOverview".Translate(),
                "PPTE2_SubTabWork".Translate(),
                "PPTE2_SubTabSchedule".Translate(),
                "PPTE2_SubTabAssign".Translate()
            });
            float tabW = 160f;
            Color gold = new Color(1f, 0.85f, 0.45f);
            for (int i = 0; i < labels.Length; i++)
            {
                var btn = new Rect(rect.x + i * tabW + 2f, rect.y, tabW - 4f, TabBarH - 6f);
                bool active = (int)_tab == i;
                Color saved = GUI.color;
                if (active) GUI.color = gold;
                if (Widgets.ButtonText(btn, labels[i]))
                {
                    _tab = (PrisonerTab)i;
                    CreateTable(); // 换表重建
                }
                GUI.color = saved;
                if (active)
                    Widgets.DrawBoxSolidWithOutline(
                        new Rect(btn.x, btn.yMax - 1f, btn.width, 3f), gold, gold, 0);
            }
            Widgets.DrawLineHorizontal(rect.x, rect.y + TabBarH - 2f, rect.width);
        }
    }
}
