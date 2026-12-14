using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>轮盘赌组织面板：右键赌桌打开，仪式窗口布局，选两名囚犯并决定装几发子弹。</summary>
    public class Window_RouletteSetup : Dialog_RitualPairSetup
    {
        private readonly Thing table;
        private int bullets = 3;

        protected override string TitleKey => "PPTE2_RoulettePanelTitle";
        protected override string HintKey => "PPTE2_RoulettePanelHint";
        protected override Texture2D IconTex => table?.def?.uiIcon;
        protected override string RulesText => "PPTE2_RoulettePanelRules".Translate();

        public Window_RouletteSetup(Pawn organizer, Thing table, Pawn presetA = null) : base(organizer)
        {
            this.table = table;
            if (presetA != null && Eligible(presetA, out _)) a = presetA;
            selectedSlot = a == null ? 0 : 1;
        }

        protected override bool Eligible(Pawn p, out string reason)
        {
            string key = RouletteTracker.IneligibilityKey(p, Find.TickManager.TicksGame);
            if (key == null) { reason = null; return true; }
            reason = key == "PPTE2_RouletteNA_Cooldown"
                ? key.Translate(p?.LabelShortCap).ToString()
                : key.Translate().ToString();
            return false;
        }

        protected override IEnumerable<string> BlockingIssues()
        {
            foreach (var issue in base.BlockingIssues()) yield return issue;
            if (RouletteTracker.MatchInProgress || ArenaFightTracker.FightInProgress)
                yield return "PPTE2_RouletteNA_InProgress".Translate();
            else if (!(table is Building_RouletteTable building) || building.Gun == null || building.Gun.Destroyed)
                yield return "PPTE2_RouletteNeedGun".Translate();
        }

        protected override void DrawOptions(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 28f),
                "PPTE2_RoulettePanelBullets".Translate(bullets));
            Text.Font = GameFont.Small;
            bullets = Mathf.RoundToInt(Widgets.HorizontalSlider(
                new Rect(rect.x, rect.y + 32f, rect.width - 8f, 24f), bullets, 1f, 5f, true, null, null, null, 1f));

            GUI.color = new Color(1f, 0.72f, 0.62f);
            Widgets.Label(new Rect(rect.x, rect.y + 60f, rect.width, 24f),
                "PPTE2_RoulettePanelRisk".Translate(bullets, 6 - bullets));
            GUI.color = new Color(0.78f, 0.78f, 0.72f);
            float h = Text.CalcHeight("PPTE2_RoulettePanelTableHint".Translate(), rect.width);
            Widgets.Label(new Rect(rect.x, rect.y + 86f, rect.width, h),
                "PPTE2_RoulettePanelTableHint".Translate());
            GUI.color = Color.white;
        }

        protected override bool TryStart()
        {
            if (!RouletteTracker.TryStartAtTable(organizer, a, b, bullets, table))
            {
                Messages.Message("PPTE2_RouletteCannotStart".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return true;
        }
    }
}
