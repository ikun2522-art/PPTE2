using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 卖植入物手术：每个部位只出现一次。执行时优先拆掉自愿请求里记录的那一件，
    /// 没有记录（玩家手动下单）就拆该部位第一件可回收的植入物。
    /// </summary>
    public class RecipeWorker_ImplantSale : Recipe_Surgery
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (!CanUseOn(pawn)) yield break;
            var seen = new HashSet<BodyPartRecord>();
            foreach (var h in pawn.health.hediffSet.hediffs)
            {
                if (h == null || h.Part == null || seen.Contains(h.Part)) continue;
                if (!BodySaleHelper.IsSellableImplant(pawn, h)) continue;
                seen.Add(h.Part);
                yield return h.Part;
            }
        }

        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            if (!base.AvailableOnNow(thing, part)) return false;
            return CanUseOn(thing as Pawn);
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (billDoer == null) return;
            if (CheckSurgeryFail(billDoer, pawn, ingredients, part, bill)) return;
            TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
            if (pawn == null || pawn.Dead) return;

            var mgr = PrisonersPayToEat2Manager.Current;
            Hediff target = null;
            if (mgr != null)
            {
                var d = mgr.DataFor(pawn);
                int index = BodySaleHelper.IndexOfPart(pawn, part);
                // 优先拆批准时锁定的那一件；没有锁定记录（玩家手动下单）再取该部位第一件。
                if (d != null && d.implantSaleApprovedPartIndex == index)
                    target = BodySaleHelper.FindRequestedImplant(pawn, d.implantSaleApprovedDefName, index);
                if (target == null && d != null && d.implantSaleRequestedPartIndex == index)
                    target = BodySaleHelper.FindRequestedImplant(pawn, d.implantSaleRequestedDefName, index);
            }
            if (target == null) target = BodySaleHelper.FirstSellableImplantOn(pawn, part);
            if (target == null) return;
            BodySaleHelper.SellImplant(pawn, target, billDoer);
        }

        private static bool CanUseOn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.IsPrisonerOfColony) return false;
            var mgr = PrisonersPayToEat2Manager.Current;
            return mgr != null && mgr.CanHarvestOrgans(pawn);
        }
    }
}
