using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PrisonersPayToEat2
{
    /// <summary>集结/等待回合时坐在桌边的凳子上，面向赌桌；比赛结束自动起身。</summary>
    public class JobDriver_RouletteSeat : JobDriver
    {
        private const TargetIndex TableInd = TargetIndex.A;
        private const TargetIndex SeatInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.ReserveSittableOrSpot(job.targetB.Cell, job, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !RouletteTracker.IsSeatJobValid(pawn));
            this.FailOn(() => job.targetA.Thing == null || job.targetA.Thing.Destroyed);
            yield return Toils_Goto.GotoCell(SeatInd, PathEndMode.OnCell);

            var wait = ToilMaker.MakeToil("RouletteSeatWait");
            wait.initAction = () =>
            {
                pawn.pather.StopDead();
                PptAnim.Play(pawn, PptAnimKind.RouletteSit, 60000, job.targetA, false);
            };
            wait.handlingFacing = true;
            wait.tickIntervalAction = delta => pawn.rotationTracker.FaceTarget(job.targetA);
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.AddFinishAction(() => PptAnim.Stop(pawn, false));
            yield return wait;
        }
    }

    /// <summary>
    /// 轮盘赌当前回合：从桌面取枪，举枪对自己，可能迟疑/补枪/反戈，最后扣扳机。
    /// 具体结果由 RouletteTracker.PrepareTurn/ApplyTurnOutcome 结算，工作只负责表演节奏。
    /// </summary>
    public class JobDriver_RouletteTurn : JobDriver
    {
        private const TargetIndex TableInd = TargetIndex.A;
        private const TargetIndex SeatInd = TargetIndex.B;
        private const TargetIndex OtherInd = TargetIndex.C;
        private const int ExtraSecondFxTick = 30;

        private bool extraSecondFxPlayed;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !RouletteTracker.IsTurnJobValid(pawn));
            this.FailOn(() => job.targetA.Thing == null || job.targetA.Thing.Destroyed
                              || RouletteTracker.Match?.gun == null || RouletteTracker.Match.gun.Destroyed);

            yield return Toils_Goto.GotoCell(SeatInd, PathEndMode.OnCell);

            var take = Toils_General.Wait(PptAnim.RouletteTakeGunTicks, OtherInd);
            take.initAction += () =>
            {
                var m = RouletteTracker.Match;
                if (m == null || !RouletteTracker.TakeGunForTurn(pawn, m))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                PptAnim.Play(pawn, PptAnimKind.RouletteTakeGun, PptAnim.RouletteTakeGunTicks, job.targetC, false);
            };
            yield return take;

            var aim = Toils_General.Wait(PptAnim.RouletteAimTicks, OtherInd);
            aim.initAction += () => PptAnim.Play(pawn, PptAnimKind.RouletteAimSelf,
                PptAnim.RouletteAimTicks, job.targetC, false);
            aim.AddFinishAction(() => PptAnim.Stop(pawn, false));

            var hesitate = Toils_General.Wait(PptAnim.RouletteHesitateTicks, OtherInd);
            hesitate.initAction += () =>
            {
                PptAnim.Play(pawn, PptAnimKind.RouletteHesitate, PptAnim.RouletteHesitateTicks, job.targetC, false);
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "PPTE2_RouletteHesitateMote".Translate(), Color.yellow);
            };
            hesitate.AddFinishAction(() => PptAnim.Stop(pawn, false));

            yield return Toils_Jump.JumpIf(aim, () => RouletteTracker.Match?.turnHesitation != true);
            yield return hesitate;
            yield return aim;

            var resolve = ToilMaker.MakeToil("RouletteResolve");
            resolve.defaultCompleteMode = ToilCompleteMode.Delay;
            resolve.defaultDuration = PptAnim.RouletteClickTicks;
            resolve.initAction = () =>
            {
                extraSecondFxPlayed = false;
                var m = RouletteTracker.Match;
                if (m == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                var outcome = RouletteTracker.PrepareTurn(pawn);
                switch (outcome)
                {
                    case RouletteTurnOutcome.Betrayal:
                        ticksLeftThisToil = 1;
                        PptAnim.Play(pawn, PptAnimKind.BetrayAim, RouletteTracker.BetrayalAimTicks, job.targetC, false);
                        break;
                    case RouletteTurnOutcome.Live:
                        ticksLeftThisToil = PptAnim.RouletteShotTicks;
                        PptAnim.Play(pawn, PptAnimKind.RouletteShot, PptAnim.RouletteShotTicks, job.targetC, false);
                        RouletteTracker.PlayShotFx(pawn, m.gun);
                        break;
                    case RouletteTurnOutcome.ExtraLive:
                    case RouletteTurnOutcome.ExtraClick:
                        ticksLeftThisToil = PptAnim.RouletteShotTicks;
                        PptAnim.Play(pawn, PptAnimKind.RouletteExtraShot, PptAnim.RouletteShotTicks, job.targetC, false);
                        SoundDefOf.Click.PlayOneShotOnCamera();
                        break;
                    default:
                        ticksLeftThisToil = PptAnim.RouletteClickTicks;
                        PptAnim.Play(pawn, PptAnimKind.RouletteClick, PptAnim.RouletteClickTicks, job.targetC, false);
                        SoundDefOf.Click.PlayOneShotOnCamera();
                        break;
                }
            };
            resolve.tickAction = () =>
            {
                if (extraSecondFxPlayed || debugTicksSpentThisToil < ExtraSecondFxTick) return;
                var m = RouletteTracker.Match;
                if (m == null) return;
                var outcome = (RouletteTurnOutcome)m.turnOutcome;
                if (outcome != RouletteTurnOutcome.ExtraClick && outcome != RouletteTurnOutcome.ExtraLive) return;
                extraSecondFxPlayed = true;
                if (outcome == RouletteTurnOutcome.ExtraLive)
                    RouletteTracker.PlayShotFx(pawn, m.gun);
                else
                    SoundDefOf.Click.PlayOneShotOnCamera();
            };
            resolve.AddFinishAction(() =>
            {
                var m = RouletteTracker.Match;
                if (m == null) return;
                var outcome = (RouletteTurnOutcome)m.turnOutcome;
                // 反戈：不在这里结算，交给 phase 3 的瞄准过场和玩家信封。
                if (outcome == RouletteTurnOutcome.Betrayal) return;
                if (outcome == RouletteTurnOutcome.Click || outcome == RouletteTurnOutcome.ExtraClick)
                    RouletteTracker.ReturnGunToTable(pawn, m);
                RouletteTracker.ApplyTurnOutcome(pawn);
                PptAnim.Stop(pawn, false);
            });
            yield return resolve;
        }
    }

    /// <summary>反戈过场：举枪瞄准对手约 5 秒，期间玩家可在信封里阻止或放任。</summary>
    public class JobDriver_RouletteBetrayalAim : JobDriver
    {
        private const int AimTicks = 300;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !RouletteTracker.IsBetrayalAimJobValid(pawn));
            var wait = Toils_General.Wait(AimTicks, TargetIndex.A);
            wait.initAction += () =>
            {
                pawn.pather.StopDead();
                PptAnim.Play(pawn, PptAnimKind.BetrayAim, AimTicks, job.targetA, false);
                RouletteTracker.SetBetrayalAimStance(pawn, TargetIndex.A);
            };
            yield return wait;
            yield return new Toil
            {
                initAction = () => RouletteTracker.OnBetrayalAimDone(pawn),
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }
    }

    /// <summary>自愿下注的观众：走到场边并围观到比赛结束。</summary>
    public class JobDriver_WatchRoulette : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !RouletteTracker.ShouldWatch(pawn));
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            var wait = new Toil
            {
                defaultCompleteMode = ToilCompleteMode.Never,
                handlingFacing = true
            };
            wait.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(120))
                {
                    var m = RouletteTracker.Match;
                    if (m?.current != null) pawn.rotationTracker.FaceTarget(m.current);
                }
            };
            yield return wait;
        }
    }
}
