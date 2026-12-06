using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 总览列：收支流水（v2.5.0）。单元格紧凑显示 "收X/支Y"（收=绿、支=灰），
    /// 悬停 tooltip 显示完整三项：累计进账 / 累计支出 / 其中罚款（含货币名）。
    /// 排序按累计进账（lifetimeEarned）。
    /// </summary>
    public class PawnColumnWorker_Ledger : PawnColumnWorker
    {
        // 与 PawnColumnWorker_TicketBalance 同一套缓存思路：单元格每帧绘制，
        // 文本按 pawn（thingIDNumber）缓存、值变才重格式化；tooltip 悬停才构造。
        private struct LedgerText
        {
            public float earned;
            public float spent;
            public string earn;   // "收X" / "+X"
            public string spend;  // "支Y" / "-Y"
        }

        private static readonly Dictionary<int, LedgerText> textCache = new Dictionary<int, LedgerText>();
        private static string cachedEarnFmt;  // "收{0}" / "+{0}"（语言运行期不变，缓存一次）
        private static string cachedSpendFmt; // "支{0}" / "-{0}"

        /// <summary>读档/开新档时清空文本缓存（thingIDNumber 跨存档会复用）。由 Manager.ResetTransientState 统一接线。</summary>
        public static void ResetTransientState() => textCache.Clear();

        public override int GetMinWidth(PawnTable table) => Mathf.Max(base.GetMinWidth(table), 80);

        public override int GetOptimalWidth(PawnTable table) => Mathf.Max(GetMinWidth(table), 90);

        public override void DoCell(Rect rect, Pawn pawn, PawnTable table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            var d = mgr.DataFor(pawn);
            if (d == null) return;

            int id = pawn.thingIDNumber;
            if (!textCache.TryGetValue(id, out var lt) || lt.earned != d.lifetimeEarned || lt.spent != d.lifetimeSpent)
            {
                if (cachedEarnFmt == null) cachedEarnFmt = "PPTE2_LedgerCellEarn".Translate();
                if (cachedSpendFmt == null) cachedSpendFmt = "PPTE2_LedgerCellSpend".Translate();
                lt = new LedgerText
                {
                    earned = d.lifetimeEarned,
                    spent = d.lifetimeSpent,
                    earn = string.Format(cachedEarnFmt, d.lifetimeEarned.ToString("0.#")),
                    spend = string.Format(cachedSpendFmt, d.lifetimeSpent.ToString("0.#"))
                };
                textCache[id] = lt;
            }

            // 两段着色绘制，整体在单元格内居中：收=绿，分隔符与支=灰
            var cell = rect.ContractedBy(2f, 4f);
            float wEarn = Text.CalcSize(lt.earn).x;
            float wSlash = Text.CalcSize("/").x;
            float wSpend = Text.CalcSize(lt.spend).x;
            float total = wEarn + wSlash + wSpend;
            float x = cell.x + Mathf.Max(0f, (cell.width - total) * 0.5f);

            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false; // 防止数字换行/被裁
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.6f, 0.9f, 0.6f);
            Widgets.Label(new Rect(x, cell.y, wEarn + 2f, cell.height), lt.earn);
            x += wEarn;
            GUI.color = new Color(0.75f, 0.75f, 0.72f);
            Widgets.Label(new Rect(x, cell.y, wSlash + 2f, cell.height), "/");
            x += wSlash;
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Widgets.Label(new Rect(x, cell.y, wSpend + 2f, cell.height), lt.spend);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = prevWrap;

            // 完整流水 tooltip：进账 / 支出 / 罚款（含货币名），只在悬停时构造
            if (Mouse.IsOver(rect))
            {
                Widgets.DrawHighlight(rect);
                string ticket = PPTEName.Ticket;
                TooltipHandler.TipRegion(rect,
                    "PPTE2_LedgerEarned".Translate(d.lifetimeEarned.ToString("0.##"), ticket) + "\n"
                    + "PPTE2_LedgerSpent".Translate(d.lifetimeSpent.ToString("0.##"), ticket) + "\n"
                    + "PPTE2_LedgerFines".Translate(d.lifetimeFines.ToString("0.##"), ticket));
            }
        }

        public override int Compare(Pawn a, Pawn b)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return 0;
            float ea = mgr.DataFor(a)?.lifetimeEarned ?? 0f;
            float eb = mgr.DataFor(b)?.lifetimeEarned ?? 0f;
            return ea.CompareTo(eb);
        }
    }
}
