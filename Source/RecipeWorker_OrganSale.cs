using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Surgery worker that removes one non-vital organ (kidney or one lung) and pays the prisoner
    /// meal tickets. Inherits <see cref="Recipe_RemoveBodyPart"/> which already handles surgery
    /// failure, spawning the removed organ item, and thoughts — we only restrict the target part,
    /// enforce one-sale-per-organ and pay out on success.
    /// </summary>
    public class RecipeWorker_OrganSale : Recipe_RemoveBodyPart
    {
        public string OrganKey
        {
            get
            {
                if (recipe == null) return null;
                if (recipe.defName == OrganHarvestHelper.RecipeDefKidney)   return "Kidney";
                if (recipe.defName == OrganHarvestHelper.RecipeDefLungLobe) return "LungLobe";
                return null;
            }
        }

        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            var organKey = OrganKey;
            if (organKey == null) yield break;
            // 本配方只对殖民地囚犯开放：否则殖民者/访客也会出现在手术列表里，
            // 且 ApplyOnPawn 会给非囚犯发票（顺带为其创建饭票数据）。
            if (pawn == null || !pawn.IsPrisonerOfColony) yield break;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) yield break;

            if (!mgr.CanHarvestOrgans(pawn)) yield break;     // global/per-prisoner toggle
            if (mgr.IsOrganTaken(pawn, organKey)) yield break; // already sold this organ

            foreach (BodyPartRecord part in pawn.health.hediffSet.GetNotMissingParts())
            {
                if (!IsOurTarget(part, organKey)) continue;
                if (!MedicalRecipesUtility.IsCleanAndDroppable(pawn, part)) continue;
                if (!IsSafeToRemove(pawn, organKey)) continue; // keep at least one intact organ
                yield return part;
            }
        }

        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            if (!base.AvailableOnNow(thing, part)) return false;
            if (!(thing is Pawn p)) return true;
            if (!p.IsPrisonerOfColony) return false; // 只对殖民地囚犯开放
            if (!PrisonersPayToEat2Manager.Current?.CanHarvestOrgans(p) ?? true) return false;
            // v2.4.3：该器官已卖过的囚犯不再在健康页显示"可用"（旧实现只在 GetPartsToApplyOn
            // 里挡下单，UI 上配方仍亮着，误导玩家）。
            string organKey = OrganKey;
            if (organKey != null && PrisonersPayToEat2Manager.Current.IsOrganTaken(p, organKey)) return false;
            return true;
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            base.ApplyOnPawn(pawn, part, billDoer, ingredients, bill);
            if (pawn == null || pawn.Dead) return; // surgery failed or patient died: no payout
            if (!pawn.IsPrisonerOfColony) return; // 兜底：非囚犯不发饭票（正常入口已被 GetPartsToApplyOn 挡住）
            // v2.4.3：只在手术真正成功时付款。CheckSurgeryFail 命中（失败）时基类提前返回、
            // DamagePart 不会执行——但灾难性失败（SurgeryOutcomeBase 里 0.45 权重、65 点
            // Cut/Scratch/Stab/Crush 伤害）照样能把 15 HP 的肾打掉。旧代码把"部位缺失"当成功，
            // 失败摧毁器官也照发饭票并永久标记"已卖"（凭空铸币 + 断送囚犯后续售卖）。
            // 成功摘除走 DamagePart（DamageDefOf.SurgicalCut，99999 伤害），缺失部位 hediff 的
            // lastInjury 必是 SurgicalCut；失败伤害永远不用这个 def，可可靠区分。
            if (WasSurgicallyRemoved(pawn, part))
                OrganHarvestHelper.OnOrganRemoved(pawn, OrganKey);
        }

        /// <summary>该部位是否刚被本台手术摘除（区别于被手术失败的随机伤害打掉）。</summary>
        private static bool WasSurgicallyRemoved(Pawn pawn, BodyPartRecord part)
        {
            if (part == null || pawn?.health?.hediffSet == null) return false;
            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                // 缺失部位 hediff 的 lastInjury 是"造成移除的伤害对应的 injury HediffDef"：
                // 成功摘除（DamagePart → DamageDefOf.SurgicalCut）→ HediffDefOf.SurgicalCut；
                // 失败伤害用的是 Cut/Scratch/Stab/Crush（GiveRandomSurgeryInjuries），永不命中。
                if (hediffs[i] is Hediff_MissingPart mp && mp.Part == part
                    && mp.lastInjury == HediffDefOf.SurgicalCut)
                    return true;
            }
            return false;
        }

        private static bool IsOurTarget(BodyPartRecord part, string organKey)
        {
            if (part?.def == null) return false;
            if (organKey == "Kidney")   return part.def.defName == "Kidney";
            if (organKey == "LungLobe") return part.def.defName == "Lung";
            return false;
        }

        private static bool IsSafeToRemove(Pawn pawn, string organKey)
        {
            string targetDef = organKey == "LungLobe" ? "Lung" : "Kidney";
            int present = pawn.health.hediffSet.GetNotMissingParts()
                .Count(p => p.def != null && p.def.defName == targetDef);
            return present >= 2; // need at least 2 so one remains
        }
    }
}