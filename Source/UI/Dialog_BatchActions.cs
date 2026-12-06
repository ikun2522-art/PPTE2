using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 批量操作对话框（v2.5.0）：对当前地图勾选的囚犯批量发放/扣除饭票、
    /// 设置个人食物倍率 / 个人工资倍率。从「囚犯」主标签页概览条右端的
    /// 「批量操作」按钮打开（传入当前 Map）。
    ///
    /// 结果反馈：窗内一行摘要（影响 N 人）+ 一条汇总消息；不逐囚犯发消息（会刷屏）。
    /// 输入统一 float.TryParse 并显式拒绝 NaN/Infinity（v2.4.3 教训：
    /// TryParse("NaN") 会成功，NaN 余额比较恒 false 且随存档持久化）。
    /// </summary>
    public class Dialog_BatchActions : Window
    {
        private readonly Map _map;
        private readonly List<Pawn> _prisoners = new List<Pawn>();
        private readonly HashSet<Pawn> _selected = new HashSet<Pawn>();
        private Vector2 _scroll = Vector2.zero;

        private string _bufGive = "10";
        private string _bufTake = "10";
        private string _bufFoodMul = "1";
        private string _bufWageMul = "1";
        private string _result; // 最近一次执行的结果摘要（窗内底部一行）

        private const float MaxBatchAmount = 1_000_000f; // 与 Dialog_GiveTickets 一致的防手滑上限
        private const float RowH = 30f;

        public override Vector2 InitialSize => new Vector2(480f, 620f);

        public Dialog_BatchActions(Map map)
        {
            _map = map;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;

            // 快照当前地图在押囚犯（过滤 null/Dead）。forcePause 下窗口期间名单不会变。
            var list = map?.mapPawns?.PrisonersOfColony;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && !list[i].Dead)
                    _prisoners.Add(list[i]);
            _prisoners.SortBy(p => p.LabelShortCap);
        }

        public override void DoWindowContents(Rect inRect)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || _map == null) { Close(); return; }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), "PPTE2_BatchActions".Translate());
            Text.Font = GameFont.Small;
            float y = 36f;

            // ===== 全选 / 全不选 + 已选计数 =====
            if (Widgets.ButtonText(new Rect(0f, y, 110f, 28f), "PPTE2_BatchSelectAll".Translate()))
            {
                _selected.Clear();
                foreach (var p in _prisoners) _selected.Add(p);
            }
            if (Widgets.ButtonText(new Rect(118f, y, 110f, 28f), "PPTE2_BatchSelectNone".Translate()))
                _selected.Clear();
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = new Color(0.8f, 0.8f, 0.75f);
            Widgets.Label(new Rect(inRect.width - 160f, y + 3f, 160f, 22f),
                "PPTE2_BatchSelectedCount".Translate(_selected.Count, _prisoners.Count));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            y += 34f;

            // ===== 囚犯复选列表（名字 + 当前余额） =====
            const float opsH = 4f * 36f + 4f;  // 4 行操作区
            const float resultH = 26f;
            float listH = Mathf.Max(60f, inRect.height - y - opsH - resultH - 14f);
            var outRect = new Rect(0f, y, inRect.width, listH);
            var viewRect = new Rect(0f, 0f, inRect.width - 20f, _prisoners.Count * RowH);
            Widgets.BeginScrollView(outRect, ref _scroll, viewRect);
            float ry = 0f;
            foreach (var p in _prisoners)
            {
                var row = new Rect(0f, ry, viewRect.width, RowH);
                Widgets.DrawHighlightIfMouseover(row);

                bool sel = _selected.Contains(p);
                bool cur = sel;
                Widgets.Checkbox(new Vector2(row.x + 4f, row.y + 3f), ref cur, 24f);
                if (cur != sel)
                {
                    if (cur) _selected.Add(p); else _selected.Remove(p);
                }

                Widgets.Label(new Rect(row.x + 36f, row.y + 4f, row.width - 170f, 22f), p.LabelShortCap);
                float bal = mgr.Balance(p);
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = Hediff_MealTickets.ColorFor(bal); // 与余额列/菜单同一套着色
                Widgets.Label(new Rect(row.width - 126f, row.y + 4f, 120f, 22f), bal.ToString("0.##"));
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;

                // 整行（复选框以外）点击切换选中
                if (Widgets.ButtonInvisible(new Rect(row.x + 36f, row.y, row.width - 36f, RowH), false))
                {
                    if (sel) _selected.Remove(p); else _selected.Add(p);
                }
                ry += RowH;
            }
            Widgets.EndScrollView();
            y += listH + 4f;
            Widgets.DrawLineHorizontal(0f, y, inRect.width);
            y += 6f;

            // ===== 操作区：四行「标签 + 输入框 + 按钮」 =====
            DrawAmountRow(inRect, ref y, "PPTE2_BatchGiveLabel".Translate(PPTEName.Ticket), _bufGive,
                "PPTE2_BatchGive".Translate(), v => DoGiveTake(mgr, true, v), out _bufGive);
            DrawAmountRow(inRect, ref y, "PPTE2_BatchTakeLabel".Translate(PPTEName.Ticket), _bufTake,
                "PPTE2_BatchTake".Translate(), v => DoGiveTake(mgr, false, v), out _bufTake);
            DrawAmountRow(inRect, ref y, "PPTE2_BatchFoodMulLabel".Translate(), _bufFoodMul,
                "PPTE2_BatchSet".Translate(), v => DoSetMultiplier(mgr, true, v), out _bufFoodMul);
            DrawAmountRow(inRect, ref y, "PPTE2_BatchWageMulLabel".Translate(), _bufWageMul,
                "PPTE2_BatchSet".Translate(), v => DoSetMultiplier(mgr, false, v), out _bufWageMul);

            // ===== 结果摘要（一行，不刷屏） =====
            if (_result != null)
            {
                GUI.color = new Color(0.6f, 0.9f, 0.6f);
                Widgets.Label(new Rect(0f, inRect.height - resultH, inRect.width, 22f), _result);
                GUI.color = Color.white;
            }
        }

        /// <summary>一行操作：左标签、中间输入框、右执行按钮。解析失败只提示，不执行。</summary>
        private static void DrawAmountRow(Rect inRect, ref float y, string label, string buf,
            string buttonLabel, System.Action<float> onExecute, out string newBuf)
        {
            Widgets.Label(new Rect(0f, y + 4f, 170f, 24f), label);
            newBuf = Widgets.TextField(new Rect(176f, y, 100f, 30f), buf);
            if (Widgets.ButtonText(new Rect(inRect.width - 100f, y, 100f, 30f), buttonLabel))
            {
                // NaN/Infinity 显式拒绝；金额另要求 >0 且封顶（倍率在执行侧钳 0~10）
                if (!float.TryParse(newBuf ?? "", out float v) || float.IsNaN(v) || float.IsInfinity(v))
                    Messages.Message("PPTE2_InvalidNumber".Translate(), MessageTypeDefOf.RejectInput, false);
                else
                    onExecute(v);
            }
            y += 36f;
        }

        /// <summary>当前选中的存活囚犯数（无选中时提示并返回 0，调用方据此中止）。</summary>
        private int SelectedAliveCount()
        {
            int n = 0;
            foreach (var p in _prisoners)
                if (p != null && !p.Dead && _selected.Contains(p)) n++;
            if (n == 0)
                Messages.Message("PPTE2_BatchNoneSelected".Translate(), MessageTypeDefOf.RejectInput, false);
            return n;
        }

        /// <summary>批量发放/扣除：正数入账、负数出账，统一走 AddTickets（自动记流水/赊账钳制）。</summary>
        private void DoGiveTake(PrisonersPayToEat2Manager mgr, bool give, float amount)
        {
            if (amount <= 0f || amount > MaxBatchAmount)
            {
                Messages.Message("PPTE2_InvalidNumber".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            int n = SelectedAliveCount();
            if (n == 0) return;
            foreach (var p in _prisoners)
            {
                if (p == null || p.Dead || !_selected.Contains(p)) continue;
                mgr.AddTickets(p, give ? amount : -amount);
            }
            _result = "PPTE2_BatchResult".Translate(n);
            Messages.Message(
                (give ? "PPTE2_BatchGiveDone" : "PPTE2_BatchTakeDone")
                    .Translate(n, amount.ToString("0.##"), PPTEName.Ticket),
                MessageTypeDefOf.NeutralEvent, false);
        }

        /// <summary>批量设置个人食物/工资倍率（钳在 0~10，与配置囚犯窗口滑条同域）。</summary>
        private void DoSetMultiplier(PrisonersPayToEat2Manager mgr, bool food, float value)
        {
            float v = Mathf.Clamp(value, 0f, 10f);
            int n = SelectedAliveCount();
            if (n == 0) return;
            foreach (var p in _prisoners)
            {
                if (p == null || p.Dead || !_selected.Contains(p)) continue;
                var d = mgr.DataFor(p);
                if (d == null) continue;
                if (food) d.foodMultiplier = v; else d.wageMultiplier = v;
            }
            _result = "PPTE2_BatchResult".Translate(n);
            Messages.Message(
                (food ? "PPTE2_BatchFoodMulDone" : "PPTE2_BatchWageMulDone")
                    .Translate(n, v.ToString("0.##")),
                MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
