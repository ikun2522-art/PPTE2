using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>殖民者/奴隶在通讯台为囚犯谈派系赎回；成功后派系空投白银并释放囚犯。</summary>
    public class JobDriver_RedeemPrisoner : JobDriver
    {
        private const int TalkDurationTicks = 1600;
        private bool resolved;
        private Building_CommsConsole Console => job.targetA.Thing as Building_CommsConsole;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Console == null || !Console.CanUseCommsNow);
            this.FailOn(() => !(job.targetB.Thing is Pawn p) || p.Dead || !p.IsPrisonerOfColony);
            AddFinishAction(_ =>
            {
                if (resolved) return;
                var p = job.targetB.Thing as Pawn;
                if (p != null) FactionRedemptionSystem.SetFailBackoff(p);
            });
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            var talk = new Toil
            {
                defaultDuration = TalkDurationTicks,
                defaultCompleteMode = ToilCompleteMode.Delay,
                handlingFacing = true
            };
            talk.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(60)) pawn.rotationTracker.FaceTarget(job.targetA);
            };
            talk.WithProgressBar(TargetIndex.A, () => 1f - (float)ticksLeftThisToil / TalkDurationTicks);
            yield return talk;
            var resolve = new Toil { defaultCompleteMode = ToilCompleteMode.Instant };
            resolve.initAction = () =>
            {
                var console = Console;
                var prisoner = job.targetB.Thing as Pawn;
                if (console == null || prisoner == null || prisoner.Dead || !prisoner.IsPrisonerOfColony) return;
                resolved = true;
                FactionRedemptionSystem.Resolve(pawn.Map, console.Position, pawn, prisoner, job.count);
            };
            yield return resolve;
        }
    }
}
