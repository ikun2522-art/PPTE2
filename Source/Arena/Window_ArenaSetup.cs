using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>斗兽场组织面板：从斗兽点右键打开，仪式窗口布局，选两名囚犯和赛制。</summary>
    public class Window_ArenaSetup : Dialog_RitualPairSetup
    {
        private readonly Thing spot;
        private bool deathmatch;

        protected override string TitleKey => "PPTE2_ArenaPanelTitle";
        protected override string HintKey => "PPTE2_ArenaPanelHint";
        protected override Texture2D IconTex => spot?.def?.uiIcon;
        protected override string RulesText => "PPTE2_ArenaPanelRules".Translate();

        public Window_ArenaSetup(Pawn organizer, Thing spot, Pawn presetA = null) : base(organizer)
        {
            this.spot = spot;
            if (presetA != null && Eligible(presetA, out _)) a = presetA;
            selectedSlot = a == null ? 0 : 1;
        }

        protected override bool Eligible(Pawn p, out string reason)
        {
            string key = ArenaFightTracker.IneligibilityKey(p, Find.TickManager.TicksGame);
            if (key == null) { reason = null; return true; }
            reason = key == "PPTE2_ArenaNA_Cooldown"
                ? key.Translate(p?.LabelShortCap).ToString()
                : key.Translate().ToString();
            return false;
        }

        protected override IEnumerable<string> BlockingIssues()
        {
            foreach (var issue in base.BlockingIssues()) yield return issue;
            if (ArenaFightTracker.FightInProgress)
                yield return "PPTE2_ArenaNA_InProgress".Translate();
            else if (RouletteTracker.MatchInProgress)
                yield return "PPTE2_ArenaNA_RouletteInProgress".Translate();
        }

        protected override void DrawOptions(Rect rect)
        {
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 22f),
                "PPTE2_ArenaPanelMode".Translate());

            float gap = 10f;
            float w = (rect.width - gap) / 2f;
            var spar = new Rect(rect.x, rect.y + 26f, w, 34f);
            var death = new Rect(rect.x + w + gap, rect.y + 26f, w, 34f);

            GUI.color = deathmatch ? Color.white : new Color(1f, 0.85f, 0.45f);
            if (Widgets.ButtonText(spar, "PPTE2_ArenaModeSpar".Translate())) deathmatch = false;
            GUI.color = deathmatch ? new Color(1f, 0.45f, 0.4f) : Color.white;
            if (Widgets.ButtonText(death, "PPTE2_ArenaModeDeath".Translate())) deathmatch = true;
            GUI.color = Color.white;

            string desc = deathmatch
                ? "PPTE2_ArenaPanelDeathHint".Translate()
                : "PPTE2_ArenaPanelSparHint".Translate();
            GUI.color = deathmatch ? new Color(1f, 0.55f, 0.45f) : new Color(0.75f, 0.85f, 0.75f);
            float h = Text.CalcHeight(desc, rect.width);
            Widgets.Label(new Rect(rect.x, rect.y + 70f, rect.width, h), desc);
            GUI.color = Color.white;
        }

        protected override bool TryStart()
        {
            if (!ArenaFightTracker.TryStartFight(organizer, a, b, deathmatch, spot))
            {
                Messages.Message("PPTE2_ArenaCannotStart".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return true;
        }
    }
}
