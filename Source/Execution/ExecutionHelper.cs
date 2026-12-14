using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 统一走原版处决：ExecutionUtility.DoExecutionByCut 会选原版处决部位（颈/头优先）、
    /// 造成 ExecutionCut 伤害、播放原版处决音效，并在需要时补 Kill。
    /// 不再用 9999 子弹/钝击直接打死，避免"处决动画播完人却只是被普通伤害秒杀"。
    /// </summary>
    public static class ExecutionHelper
    {
        public static void Execute(Pawn executioner, Pawn victim)
        {
            if (victim == null || victim.Dead) return;
            if (executioner == null || executioner.Dead || executioner.Map != victim.Map)
                executioner = FindExecutioner(victim);

            ExecutionUtility.DoExecutionByCut(executioner, victim);

            // 殖民者下令处决囚犯时，补上原版 JobDriver_Execute 的心情与传说记录。
            // 斗兽场里胜者是囚犯，不走殖民者处决的社会后果。
            if (executioner != null && executioner.IsColonist && victim.IsPrisonerOfColony)
            {
                ThoughtUtility.GiveThoughtsForPawnExecuted(victim, executioner, PawnExecutionKind.GenericBrutal);
                TaleRecorder.RecordTale(TaleDefOf.ExecutedPrisoner, executioner, victim);
            }
        }

        private static Pawn FindExecutioner(Pawn victim)
        {
            var map = victim?.Map;
            if (map == null) return null;
            var colonists = map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                var p = colonists[i];
                if (p != null && !p.Dead && !p.Downed) return p;
            }
            return null;
        }
    }
}
