using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.5.0 技能工资：按工种相关技能等级放大工资（时薪与计件两处结算共用本助手）。
    /// 倍率 = 1 + 相关技能平均等级 × <see cref="PrisonersPayToEat2Settings.skillWageBonusPerLevel"/>；
    /// 系数为 0 时整体关闭。工种没有相关技能（搬运/清洁等）时不加成。
    /// </summary>
    public static class WageSkillHelper
    {
        /// <summary>该囚犯做该工种的技能工资倍率（≥1）。</summary>
        public static float Multiplier(Pawn pawn, WorkTypeDef workType)
        {
            float perLevel = PrisonersPayToEat2Mod.Settings?.skillWageBonusPerLevel ?? 0f;
            if (perLevel <= 0f) return 1f;
            if (pawn?.skills == null || workType?.relevantSkills == null) return 1f;
            var skills = workType.relevantSkills;
            if (skills.Count == 0) return 1f;

            int total = 0, count = 0;
            for (int i = 0; i < skills.Count; i++)
            {
                var def = skills[i];
                if (def == null) continue;
                var rec = pawn.skills.GetSkill(def);
                if (rec == null) continue;
                total += rec.Level;
                count++;
            }
            if (count == 0) return 1f;
            return 1f + (total / (float)count) * perLevel;
        }
    }
}
