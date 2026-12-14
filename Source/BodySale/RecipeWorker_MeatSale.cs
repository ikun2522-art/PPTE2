using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 卖肉手术：不摘除部位，只在成功时添加 1 点永久切伤疤痕并产出该种族的肉。
    /// 不设次数上限；部位当前血量（含疤痕）大于 1 才能继续卖。
    /// </summary>
    public class RecipeWorker_MeatSale : Recipe_Surgery
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (!CanUseOn(pawn)) yield break;
            foreach (var part in pawn.health.hediffSet.GetNotMissingParts())
                if (BodySaleHelper.IsSellableFleshPart(pawn, part))
                    yield return part;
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
            BodySaleHelper.SellFlesh(pawn, part, billDoer);
        }

        private static bool CanUseOn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.IsPrisonerOfColony) return false;
            if (!pawn.RaceProps.IsFlesh) return false;
            var mgr = PrisonersPayToEat2Manager.Current;
            return mgr != null && mgr.CanHarvestOrgans(pawn);
        }
    }
}
