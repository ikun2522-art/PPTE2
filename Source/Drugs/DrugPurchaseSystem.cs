using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>v2.5.1：有化学依赖的囚犯自主寻找殖民地库存，付饭票购买并使用成瘾品。</summary>
    public static class DrugPurchaseSystem
    {
        private const int CheckStride = 1000;
        private static List<ThingDef> eligibleDefs;

        public static List<ThingDef> EligibleDefs
        {
            get
            {
                if (eligibleDefs != null) return eligibleDefs;
                eligibleDefs = new List<ThingDef>();
                foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
                {
                    if (ChemicalOf(def) == null) continue;
                    if (!def.IsDrug) continue;
                    eligibleDefs.Add(def);
                }
                eligibleDefs.Sort((a, b) => string.CompareOrdinal(a.LabelCap.ToString(), b.LabelCap.ToString()));
                return eligibleDefs;
            }
        }

        private static ChemicalDef ChemicalOf(ThingDef def)
            => def?.GetCompProperties<CompProperties_Drug>()?.chemical;

        public static float Price(Thing drug)
        {
            if (drug?.def == null) return float.MaxValue;
            return Mathf.Max(0.01f, drug.def.BaseMarketValue
                * PrisonersPayToEat2Mod.Settings.silverToTicketRate
                * PrisonersPayToEat2Mod.Settings.drugPriceMultiplier);
        }

        private static bool IsAllowed(ThingDef def)
            => ChemicalOf(def) != null && def.IsDrug
               && !PrisonersPayToEat2Mod.Settings.DisabledDrugSet.Contains(def.defName);

        private static bool WantsDrug(Pawn pawn, ThingDef def, out bool addicted)
        {
            addicted = false;
            var chemical = ChemicalOf(def);
            if (chemical == null) return false;
            foreach (var hediff in pawn.health?.hediffSet?.hediffs)
            {
                if (!(hediff is Hediff_Addiction addiction)) continue;
                addicted = true;
                if (addiction.Chemical == chemical) return true;
            }
            // 对化学品感兴趣的个性也会偶尔主动购买，但不等于已经成瘾。
            return HasTrait(pawn, "ChemicalInterest") || HasTrait(pawn, "ChemicalFascination");
        }

        private static bool HasTrait(Pawn pawn, string defName)
        {
            var def = DefDatabase<TraitDef>.GetNamedSilentFail(defName);
            return def != null && pawn.story?.traits?.HasTrait(def) == true;
        }

        public static void Tick()
        {
            var s = PrisonersPayToEat2Mod.Settings;
            var game = Current.Game;
            if (!s.enableDrugPurchases || game == null || Find.TickManager.TicksGame % CheckStride != 0) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;
            int now = Find.TickManager.TicksGame;
            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead || pawn.Downed || pawn.InMentalState || pawn.InBed()
                        || Harmony_Ingest.InPrisonBreak(pawn)) continue;
                    var d = mgr.DataFor(pawn);
                    if (d.drugPurchaseSetting == PPTE2SocialSetting.Deny) continue;
                    if (d.drugPurchaseSetting != PPTE2SocialSetting.Allow
                        && (!s.enableDrugPurchases || d.drugPurchaseSetting == PPTE2SocialSetting.Deny)) continue;
                    if (d.drugPurchaseThingId >= 0)
                    {
                        if (now >= d.drugPurchaseExpireTick) ClearPurchase(d);
                        continue;
                    }
                    if (d.lastDrugPurchaseTick >= 0 && now - d.lastDrugPurchaseTick < s.drugPurchaseCooldownDays * 60000f) continue;
                    if (pawn.needs?.food != null && pawn.needs.food.CurLevelPercentage < 0.2f) continue;
                    if (!Rand.Chance(s.drugPurchaseChance)) continue; // 冷却后再按兴趣概率决定是否购买。
                    if (!pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)) continue;
                    Thing best = null;
                    float bestPrice = float.MaxValue;
                    foreach (var def in EligibleDefs)
                    {
                        if (!IsAllowed(def) || !WantsDrug(pawn, def, out _)) continue;
                        var things = map.listerThings.ThingsOfDef(def);
                        for (int j = 0; j < things.Count; j++)
                        {
                            var drug = things[j];
                            if (drug == null || drug.Destroyed || drug.stackCount <= 0 || drug.IsForbidden(pawn)) continue;
                            if (!pawn.CanReach(drug, PathEndMode.ClosestTouch, Danger.Deadly)) continue;
                            float price = Price(drug);
                            if (mgr.AvailableBalance(pawn) < price || price >= bestPrice) continue;
                            best = drug;
                            bestPrice = price;
                        }
                    }
                    if (best != null) StartPurchase(pawn, best, bestPrice, d, now);
                }
            }
        }

        private static void StartPurchase(Pawn pawn, Thing drug, float price, PrisonerTicketData d, int now)
        {
            d.drugPurchaseThingId = drug.thingIDNumber;
            d.drugPurchasePrice = price;
            d.drugPurchaseExpireTick = now + 12000;
            d.lastDrugPurchaseTick = now;
            var job = JobMaker.MakeJob(JobDefOf.Ingest, drug);
            job.count = 1;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
            if (pawn.Spawned)
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "PPTE2_DrugBuyMote".Translate(price.ToString("0.##"), PPTEName.Ticket));
        }

        public static bool TryGetPurchase(Pawn pawn, Thing drug, out float price)
        {
            price = 0f;
            var d = PrisonersPayToEat2Manager.Current?.DataFor(pawn);
            if (d == null || drug == null || d.drugPurchaseThingId != drug.thingIDNumber) return false;
            if (Find.TickManager.TicksGame >= d.drugPurchaseExpireTick)
            {
                ClearPurchase(d);
                return false;
            }
            price = d.drugPurchasePrice;
            return true;
        }

        public static void CompletePurchase(Pawn pawn)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(pawn);
            if (d == null) return;
            ClearPurchase(d);
            Messages.Message("PPTE2_DrugPurchasedMsg".Translate(pawn.LabelShortCap, PPTEName.Ticket),
                pawn, MessageTypeDefOf.NeutralEvent);
        }

        public static void ClearPurchase(PrisonerTicketData d)
        {
            d.drugPurchaseThingId = -1;
            d.drugPurchasePrice = 0f;
            d.drugPurchaseExpireTick = -1;
        }

        public static void NotifyBlocked(Pawn pawn, float price)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(pawn);
            if (d != null) ClearPurchase(d);
            Messages.Message("PPTE2_DrugPurchaseBlocked".Translate(pawn.LabelShortCap,
                price.ToString("0.##"), PPTEName.Ticket), pawn, MessageTypeDefOf.RejectInput);
        }
    }
}
