using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 自愿卖肉 / 卖植入物的共用规则。
    ///
    /// 卖肉：每次手术成功只造成 1 点永久切伤疤痕，不摘除部位；部位当前血量（原版
    /// HediffSet.GetPartHealth，普通伤口与永久疤痕都算）必须大于 1，所以同一部位可以
    /// 反复卖，直到只剩 1 点。肉量固定为小份，按该囚犯种族的 meatDef 产出。
    ///
    /// 卖植入物：只接受"原版拆除时会掉落物品"的植入物，拆下后生成原版定义的那件物品，
    /// 并按它的市价折算饭票。读取存档后目标用 HediffDef + 身体部位索引重新确认，避免
    /// 同部位有多种植入物时拆错。
    /// </summary>
    public static class BodySaleHelper
    {
        public const string RecipeDefFleshSale = "PPTE2_SellFlesh";
        public const string RecipeDefImplantSale = "PPTE2_SellImplant";

        /// <summary>每次卖肉的固定小份产量（不从尸体肉量换算）。</summary>
        public const int MeatPerSale = 3;

        /// <summary>每次卖肉的饭票收入。可重复卖，所以单价低于卖器官。</summary>
        public const float FleshSalePayout = 8f;

        public static bool AnySaleRequested(PrisonerTicketData d)
        {
            return d != null && (d.organSaleRequested || d.fleshSaleRequested || d.implantSaleRequested);
        }

        public static BodyPartRecord PartByIndex(Pawn pawn, int index)
        {
            if (pawn?.RaceProps?.body == null || index < 0) return null;
            return pawn.RaceProps.body.GetPartAtIndex(index);
        }

        public static int IndexOfPart(Pawn pawn, BodyPartRecord part)
        {
            if (pawn?.RaceProps?.body == null || part == null) return -1;
            return pawn.RaceProps.body.GetIndexOfPart(part);
        }

        /// <summary>可卖肉的自然部位：不是核心部位、不是义体/植入物、当前血量大于 1。</summary>
        public static bool IsSellableFleshPart(Pawn pawn, BodyPartRecord part)
        {
            if (pawn == null || part?.def == null) return false;
            if (pawn.Dead || !pawn.RaceProps.IsFlesh || !pawn.IsPrisonerOfColony) return false;
            if (pawn.health?.hediffSet == null) return false;
            if (part == pawn.RaceProps.body.corePart) return false;
            if (part.def.conceptual || part.coverageAbs <= 0f) return false;
            // 没有有效肉类定义的种族不参与卖肉（原版生成逻辑里 meatDef 可能是 Steel 之类的占位）。
            var meat = pawn.RaceProps.meatDef;
            if (meat == null || !meat.IsMeat) return false;
            if (pawn.health.hediffSet.HasDirectlyAddedPartFor(part)) return false;
            // 有植入物/义体的部位不按"肉"出售（否则等于把义体当肉拆）。
            if (pawn.health.hediffSet.hediffs.Any(h => h != null && h.Part == part && h is Hediff_Implant)) return false;
            return pawn.health.hediffSet.GetPartHealth(part) > 1f;
        }

        public static bool IsSellableImplant(Pawn pawn, Hediff hediff)
        {
            if (pawn == null || hediff == null || pawn.Dead) return false;
            if (!pawn.IsPrisonerOfColony || pawn.health?.hediffSet == null) return false;
            if (!(hediff is Hediff_Implant)) return false;
            if (hediff.Part == null || hediff.Part == pawn.RaceProps.body.corePart) return false;
            if (hediff.def?.spawnThingOnRemoved == null) return false;
            if (!hediff.Visible) return false;
            if (!pawn.health.hediffSet.GetNotMissingParts().Contains(hediff.Part)) return false;
            // 拆掉心脏/大脑类位置的植入物会直接送命，自愿出售不走这条路。
            var tags = hediff.Part.def.tags;
            if (tags.Contains(BodyPartTagDefOf.ConsciousnessSource)
                || tags.Contains(BodyPartTagDefOf.BloodPumpingSource)) return false;
            return true;
        }

        public static Hediff FindRequestedImplant(Pawn pawn, string defName, int partIndex)
        {
            if (pawn == null || defName == null) return null;
            var part = PartByIndex(pawn, partIndex);
            if (part == null) return null;
            foreach (var h in pawn.health.hediffSet.hediffs)
            {
                if (h == null || h.Part != part || h.def?.defName != defName) continue;
                if (IsSellableImplant(pawn, h)) return h;
            }
            return null;
        }

        public static Hediff FirstSellableImplantOn(Pawn pawn, BodyPartRecord part)
        {
            if (pawn?.health?.hediffSet == null || part == null) return null;
            foreach (var h in pawn.health.hediffSet.hediffs)
                if (h != null && h.Part == part && IsSellableImplant(pawn, h)) return h;
            return null;
        }

        public static float ImplantPayout(Hediff hediff)
        {
            var spawned = hediff?.def?.spawnThingOnRemoved;
            if (spawned == null) return 0f;
            float rate = PrisonersPayToEat2Mod.Settings?.silverToTicketRate ?? 1f;
            return Mathf.Max(1f, Mathf.Round(spawned.BaseMarketValue * 0.5f * rate));
        }

        public static string FleshPartLabel(BodyPartRecord part)
        {
            return part?.def != null ? part.def.LabelCap.ToString() : "?";
        }

        public static string ImplantLabel(Pawn pawn)
        {
            var d = PrisonersPayToEat2Manager.Current?.DataFor(pawn);
            if (d == null || !d.implantSaleRequested) return "?";
            var hediff = FindRequestedImplant(pawn, d.implantSaleRequestedDefName, d.implantSaleRequestedPartIndex);
            return hediff != null ? hediff.LabelCap.ToString()
                                  : (DefDatabase<HediffDef>.GetNamedSilentFail(d.implantSaleRequestedDefName)?.LabelCap.ToString() ?? "?");
        }

        /// <summary>手术成功：产出该种族的肉、留下永久切伤疤痕、发饭票。</summary>
        public static void SellFlesh(Pawn prisoner, BodyPartRecord part, Pawn billDoer)
        {
            if (!IsSellableFleshPart(prisoner, part)) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            var meatDef = prisoner.RaceProps.meatDef;
            if (meatDef == null || !meatDef.IsMeat)
            {
                Messages.Message("PPTE2_FleshSaleNoMeat".Translate(prisoner.LabelShortCap),
                    prisoner, MessageTypeDefOf.RejectInput);
                return;
            }

            // 原版永久切伤疤痕：仍是一条 Hediff_Injury，GetPartHealth 会扣它；
            // destroysBodyParts=false 保证只掉血量、不把部位打没。
            var injury = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, prisoner);
            injury.Part = part;
            injury.Severity = 1f;
            injury.destroysBodyParts = false;
            prisoner.health.AddHediff(injury);
            var perm = injury.TryGetComp<HediffComp_GetsPermanent>();
            if (perm != null && !perm.IsPermanent) perm.IsPermanent = true;

            if (billDoer?.Map != null)
            {
                var meat = ThingMaker.MakeThing(meatDef);
                meat.stackCount = MeatPerSale;
                GenPlace.TryPlaceThing(meat, billDoer.Position, billDoer.Map, ThingPlaceMode.Near);
            }

            mgr.AddTickets(prisoner, FleshSalePayout);
            Messages.Message("PPTE2_FleshSold".Translate(
                    prisoner.LabelShortCap, FleshPartLabel(part), MeatPerSale,
                    meatDef.LabelCap.ToString(), FleshSalePayout.ToString("0.##"), PPTEName.Ticket),
                prisoner, MessageTypeDefOf.NeutralEvent);

            var d = mgr.DataFor(prisoner);
            if (d != null)
            {
                d.fleshSaleRequested = false;
                d.fleshSaleRequestedPartIndex = -1;
            }
        }

        /// <summary>手术成功：拆下指定植入物、生成原版物品、发饭票。</summary>
        public static void SellImplant(Pawn prisoner, Hediff hediff, Pawn billDoer)
        {
            if (!IsSellableImplant(prisoner, hediff)) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;
            var spawnDef = hediff.def.spawnThingOnRemoved;
            float pay = ImplantPayout(hediff);

            prisoner.health.RemoveHediff(hediff);
            if (spawnDef != null && billDoer?.Map != null)
            {
                var item = ThingMaker.MakeThing(spawnDef);
                GenPlace.TryPlaceThing(item, billDoer.Position, billDoer.Map, ThingPlaceMode.Near);
            }

            mgr.AddTickets(prisoner, pay);
            Messages.Message("PPTE2_ImplantSold".Translate(
                    prisoner.LabelShortCap, hediff.LabelCap.ToString(), spawnDef?.LabelCap.ToString() ?? "?",
                    pay.ToString("0.##"), PPTEName.Ticket),
                prisoner, MessageTypeDefOf.NeutralEvent);

            var d = mgr.DataFor(prisoner);
            if (d != null)
            {
                d.implantSaleRequested = false;
                d.implantSaleRequestedDefName = null;
                d.implantSaleRequestedPartIndex = -1;
                d.implantSaleApprovedDefName = null;
                d.implantSaleApprovedPartIndex = -1;
            }
        }
    }
}
