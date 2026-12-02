using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 通讯台索要工作：走到通讯台 → 通话一段时间 → 结算（见 <see cref="FactionRequestSystem"/>）。
    /// 两种发起方式共用：
    ///   玩家手动：caller=殖民者/奴隶（本 pawn），job.targetB=囚犯，job.count=索要白银数；
    ///   囚犯自动：pawn 本人就是囚犯（targetB 无效、count 为 0），金额取范围上限。
    /// 通话中 pawn 的社交技能影响成功率。
    /// </summary>
    public class JobDriver_RequestTickets : JobDriver
    {
        private const int TalkDurationTicks = 1400; // 约 0.56 个游戏小时

        // v2.4.3：结算是否已执行（失败退避用——job 未走到结算就结束时写短冷却）
        private bool resolved;

        private Building_CommsConsole Console => job.targetA.Thing as Building_CommsConsole;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Console == null || !Console.CanUseCommsNow);
            // v2.4.3：通话 1400 tick 期间目标可能死亡/被释放——旧实现只在结算时兜底
            // （尸体 as Pawn 得 null 后静默退化成 caller 本人，整次白做），这里直接让 job 失败。
            // 手动模式看 targetB（仍是存活在押囚犯）；自动模式看 pawn 本人（被释放/招募即失败）。
            this.FailOn(() => job.targetB.IsValid
                ? !(job.targetB.Thing is Pawn tp && !tp.Dead && tp.IsPrisonerOfColony)
                : !pawn.IsPrisonerOfColony);
            // v2.4.3：自动模式失败（寻路不通/被打断）时写短退避冷却，防"派发-失败"死循环。
            // 冷却正常由 FactionRequestSystem.Resolve 设置，失败路径走不到那里。
            if (!job.targetB.IsValid)
                AddFinishAction(_ => { if (!resolved) FactionRequestSystem.SetFailBackoff(pawn); });

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            var talk = new Toil
            {
                defaultDuration = TalkDurationTicks,
                defaultCompleteMode = ToilCompleteMode.Delay,
                handlingFacing = true
            };
            talk.tickAction = () =>
            {
                if (pawn.IsHashIntervalTick(60))
                    pawn.rotationTracker.FaceTarget(job.targetA);
            };
            talk.WithProgressBar(TargetIndex.A, () => 1f - (float)ticksLeftThisToil / TalkDurationTicks);
            yield return talk;

            var resolve = new Toil { defaultCompleteMode = ToilCompleteMode.Instant };
            resolve.initAction = () =>
            {
                var console = Console;
                if (console == null) return;

                // 手动：targetB 为囚犯；自动：pawn 本人就是囚犯
                var prisoner = job.targetB.Thing as Pawn ?? pawn;
                // v2.4.3：结算前再验一次身份——通话期间囚犯被释放/招募后不再该收到派系饭票
                if (prisoner == null || !prisoner.IsPrisonerOfColony) return;
                if (!FactionRequestSystem.FactionEligible(prisoner)) return;
                // 已处于冷却（例如窗口打开后另一人先索要走）则不再结算
                if (FactionRequestSystem.OnCooldown(prisoner)) return;

                resolved = true;
                int amount = job.count;
                if (amount <= 0)
                {
                    FactionRequestSystem.SilverRange(prisoner, out _, out float max);
                    amount = Mathf.RoundToInt(max);
                }
                FactionRequestSystem.Resolve(pawn.Map, console.Position, pawn, prisoner, amount);
            };
            yield return resolve;
        }
    }
}
