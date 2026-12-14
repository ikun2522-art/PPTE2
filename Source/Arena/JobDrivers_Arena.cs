using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>斗兽拉开阶段：走到指定位置，面向对手等待本轮结束（仿文化 DLC 决斗的 Move 阶段）。</summary>
    public class JobDriver_ArenaCircle : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !ArenaFightTracker.IsCircleJobValid(pawn));
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            int duration = Mathf.Max(1, job.count);
            var wait = Toils_General.Wait(duration, TargetIndex.B);
            wait.initAction = () =>
            {
                pawn.pather.StopDead();
                PptAnim.Play(pawn, PptAnimKind.ArenaCircle, duration, null, false);
            };
            yield return wait;
        }
    }

    /// <summary>
    /// 死斗/下死手处决：预约倒地者，先走位（下死手有 600 tick 警告窗口），
    /// 然后播放处决动画，在命中帧才真正杀人。工作期间医生不能把败者拖走。
    /// </summary>
    public class JobDriver_ArenaExecution : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !ArenaFightTracker.IsExecutionJobValid(pawn));
            int windup = Mathf.Max(0, job.count);
            if (windup > 0)
                yield return Toils_General.Wait(windup, TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            var strike = Toils_General.Wait(PptAnim.ExecutionImpactTick, TargetIndex.A);
            strike.initAction = () =>
            {
                pawn.pather.StopDead();
                ArenaFightTracker.BeginExecutionAnimation(pawn, job.targetA.Pawn);
            };
            yield return strike;

            yield return new Toil
            {
                initAction = () => ArenaFightTracker.ApplyExecution(pawn, job.targetA.Pawn),
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            yield return Toils_General.Wait(PptAnim.ExecutionDuration - PptAnim.ExecutionImpactTick, TargetIndex.A);
            yield return new Toil
            {
                initAction = () => PptAnim.Stop(pawn),
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }
    }
}
