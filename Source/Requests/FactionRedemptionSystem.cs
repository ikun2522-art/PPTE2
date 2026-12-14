using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>v2.5.1：通讯台联系囚犯原派系，由派系支付白银后释放囚犯。</summary>
    public static class FactionRedemptionSystem
    {
        private static JobDef jobDef;
        public static JobDef RedemptionJobDef =>
            jobDef ?? (jobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_RedeemPrisoner"));

        public static bool Eligible(Pawn prisoner)
        {
            if (prisoner == null || prisoner.Dead || !prisoner.IsPrisonerOfColony) return false;
            if (!FactionRequestSystem.FactionEligible(prisoner)) return false;
            var f = prisoner.Faction;
            if (f.def.permanentEnemy) return false;
            return true;
        }

        public static bool OnCooldown(Pawn prisoner)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(prisoner);
            return d != null && d.redemptionCooldownUntilTick > Find.TickManager.TicksGame;
        }

        public static int CooldownTicksRemaining(Pawn prisoner)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(prisoner);
            return d == null ? 0 : Mathf.Max(0, d.redemptionCooldownUntilTick - Find.TickManager.TicksGame);
        }

        public static bool AnyEligiblePrisoner(Map map)
        {
            if (map == null) return false;
            var prisoners = map.mapPawns.PrisonersOfColony;
            for (int i = 0; i < prisoners.Count; i++)
                if (Eligible(prisoners[i])) return true;
            return false;
        }

        public static void SilverRange(Pawn prisoner, out float min, out float max)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            float value = Mathf.Max(1f, prisoner?.MarketValue ?? 0f);
            min = Mathf.Max(1f, value * s.redemptionSilverMinFactor);
            max = Mathf.Max(min, value * s.redemptionSilverMaxFactor);
        }

        public static float SuccessChance(Pawn caller, Pawn prisoner, float silverAmount)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            SilverRange(prisoner, out _, out float max);
            float fraction = max <= 0.001f ? 1f : Mathf.Clamp01(silverAmount / max);
            int social = caller?.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;
            float goodwill = prisoner?.Faction?.GoodwillWith(Faction.OfPlayer) ?? 0f;
            return Mathf.Clamp01(s.redemptionBaseChance + social * s.redemptionChancePerSocial
                + goodwill * s.redemptionChancePerGoodwill - fraction * s.redemptionAmountPenalty);
        }

        public static void Resolve(Map map, IntVec3 nearPos, Pawn caller, Pawn prisoner, int silverAmount)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            if (map == null || mgr == null || s == null || !Eligible(prisoner) || silverAmount <= 0) return;
            var d = mgr.DataFor(prisoner);
            d.redemptionInProgress = false;
            d.redemptionCooldownUntilTick = Find.TickManager.TicksGame + Mathf.RoundToInt(s.redemptionCooldownDays * 60000f);

            float chance = SuccessChance(caller, prisoner, silverAmount);
            if (!Rand.Chance(chance))
            {
                Messages.Message("PPTE2_RedemptionFailed".Translate(prisoner.LabelShortCap, prisoner.Faction.Name,
                    silverAmount), prisoner, MessageTypeDefOf.NeutralEvent);
                return;
            }

            FactionRequestSystem.DropSilver(map, nearPos, silverAmount);
            d.ransomRequested = false;
            d.organSaleRequested = false;
            mgr.RemovePrisonStartTick(prisoner.thingIDNumber);
            string factionName = prisoner.Faction.Name;
            string name = prisoner.LabelShortCap;
            GenGuest.PrisonerRelease(prisoner);
            Find.LetterStack.ReceiveLetter("PPTE2_RedemptionLetterLabel".Translate(),
                "PPTE2_RedemptionLetterText".Translate(name, factionName, silverAmount),
                LetterDefOf.PositiveEvent, new LookTargets(prisoner));
        }

        public static void SetFailBackoff(Pawn prisoner)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(prisoner);
            if (d == null) return;
            d.redemptionInProgress = false;
            d.redemptionCooldownUntilTick = Mathf.Max(d.redemptionCooldownUntilTick,
                Find.TickManager.TicksGame + 2500);
        }
    }
}
