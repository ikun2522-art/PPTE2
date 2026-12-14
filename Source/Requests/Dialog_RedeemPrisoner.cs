using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>派系赎回窗口：按派系列出囚犯，报价越高成功率越低。</summary>
    public class Dialog_RedeemPrisoner : Window
    {
        private readonly Building_CommsConsole console;
        private readonly Pawn caller;
        private readonly List<KeyValuePair<Faction, List<Pawn>>> groups = new List<KeyValuePair<Faction, List<Pawn>>>();
        private Pawn selected;
        private float amount;
        private Vector2 scroll;

        public override Vector2 InitialSize => new Vector2(720f, 540f);

        public Dialog_RedeemPrisoner(Building_CommsConsole console, Pawn caller)
        {
            this.console = console;
            this.caller = caller;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            var map = console?.Map;
            if (map == null) return;
            foreach (var p in map.mapPawns.PrisonersOfColony)
            {
                if (!FactionRedemptionSystem.Eligible(p)) continue;
                var idx = groups.FindIndex(kv => kv.Key == p.Faction);
                if (idx < 0) groups.Add(new KeyValuePair<Faction, List<Pawn>>(p.Faction, new List<Pawn> { p }));
                else groups[idx].Value.Add(p);
            }
            foreach (var kv in groups) kv.Value.SortBy(p => p.LabelShortCap);
            groups.SortBy(kv => kv.Key.Name);
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), "PPTE2_RedemptionTitle".Translate());
            Text.Font = GameFont.Small;
            float top = 38f;
            const float listW = 300f;
            var listRect = new Rect(0f, top, listW, inRect.height - top);
            var detailRect = new Rect(listW + 16f, top, inRect.width - listW - 16f, inRect.height - top);
            float totalH = 0f;
            foreach (var kv in groups) totalH += 26f + kv.Value.Count * 30f;
            Widgets.BeginScrollView(listRect, ref scroll, new Rect(0f, 0f, listW - 20f, Mathf.Max(totalH, listRect.height)));
            float y = 0f;
            foreach (var kv in groups)
            {
                GUI.color = new Color(0.8f, 0.8f, 0.6f);
                Widgets.Label(new Rect(0f, y, listW - 20f, 26f), kv.Key.Name);
                GUI.color = Color.white;
                y += 26f;
                foreach (var p in kv.Value)
                {
                    var r = new Rect(12f, y, listW - 32f, 30f);
                    if (p == selected) Widgets.DrawBoxSolid(r, new Color(1f, 0.85f, 0.45f, 0.25f));
                    if (Widgets.ButtonInvisible(r, true))
                    {
                        selected = p;
                        FactionRedemptionSystem.SilverRange(p, out _, out float selMax);
                        amount = selMax;
                    }
                    Widgets.Label(new Rect(r.x + 6f, r.y + 4f, r.width - 12f, 24f), p.LabelShortCap);
                    y += 30f;
                }
            }
            Widgets.EndScrollView();
            Widgets.DrawLineVertical(listW + 8f, top, inRect.height - top);

            if (selected == null)
            {
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                Widgets.Label(detailRect, "PPTE2_RedemptionSelectHint".Translate());
                GUI.color = Color.white;
                return;
            }
            if (selected.Dead || !selected.IsPrisonerOfColony) selected = null;
            if (selected == null) return;

            float dy = detailRect.y;
            Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 26f),
                "PPTE2_RedemptionPrisoner".Translate(selected.LabelShortCap, selected.Faction.Name));
            dy += 34f;
            FactionRedemptionSystem.SilverRange(selected, out float min, out float max);
            Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 24f),
                "PPTE2_RedemptionValue".Translate(selected.MarketValue.ToString("0"), min.ToString("0"), max.ToString("0")));
            dy += 32f;
            amount = Mathf.Clamp(amount, min, max);
            Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 24f),
                "PPTE2_RedemptionAmount".Translate(Mathf.RoundToInt(amount)));
            dy += 28f;
            amount = Mathf.Round(Widgets.HorizontalSlider(new Rect(detailRect.x, dy, detailRect.width - 20f, 22f), amount, min, max));
            dy += 34f;
            float chance = FactionRedemptionSystem.SuccessChance(caller, selected, amount);
            int social = caller?.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;
            Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 24f),
                "PPTE2_RedemptionChance".Translate(chance.ToStringPercent(), social));
            dy += 38f;
            var d = PrisonersPayToEat2Manager.Current?.DataFor(selected);
            if (d != null && d.redemptionInProgress)
            {
                Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 24f), "PPTE2_RedemptionInProgress".Translate());
            }
            else if (FactionRedemptionSystem.OnCooldown(selected))
            {
                GUI.color = new Color(1f, 0.6f, 0.5f);
                Widgets.Label(new Rect(detailRect.x, dy, detailRect.width, 24f),
                    "PPTE2_RedemptionCooldown".Translate((FactionRedemptionSystem.CooldownTicksRemaining(selected) / 60000f).ToString("0.#")));
                GUI.color = Color.white;
            }
            else if (Widgets.ButtonText(new Rect(detailRect.x, dy, 200f, 34f), "PPTE2_RedemptionConfirm".Translate()))
            {
                Confirm();
            }
        }

        private void Confirm()
        {
            if (caller == null || selected == null || console == null || console.Destroyed) { Close(); return; }
            if (!caller.Spawned || caller.Dead || caller.Downed) { Close(); return; }
            if (!selected.IsPrisonerOfColony || !FactionRedemptionSystem.Eligible(selected)
                || FactionRedemptionSystem.OnCooldown(selected)) { Close(); return; }
            var d = PrisonersPayToEat2Manager.Current?.DataFor(selected);
            if (d == null || d.redemptionInProgress) { Close(); return; }
            var def = FactionRedemptionSystem.RedemptionJobDef;
            if (def == null) { Close(); return; }
            d.redemptionInProgress = true;
            var job = JobMaker.MakeJob(def, console, selected);
            job.count = Mathf.RoundToInt(amount);
            job.playerForced = true;
            if (!caller.jobs.TryTakeOrderedJob(job, JobTag.Misc))
            {
                d.redemptionInProgress = false;
                Messages.Message("PPTE2_RedemptionBlocked".Translate(caller.LabelShortCap), caller, MessageTypeDefOf.RejectInput);
            }
            Close();
        }
    }
}
