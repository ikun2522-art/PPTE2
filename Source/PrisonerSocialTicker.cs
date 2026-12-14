using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using System.Collections.Generic;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 囚犯社会行为 ticker：借款 / 抢劫 / 乞讨。
    /// 三个行为都由囚犯 AI 按自身状态（余额、饥饿、心情、好感度）自动发起，
    /// 全局开关 + 每囚犯三态覆盖（跟随全局/允许/禁止）共同控制（见
    /// <see cref="PrisonersPayToEat2Manager.FeatureAllowed"/>）。
    /// 抢劫为"原版真打"：双方互指近战 job，谁先倒地谁输（可能致死）；
    /// 战斗进行中由本 ticker 监控结算，超时未分出胜负则取消。
    /// </summary>
    public static class PrisonerSocialTicker
    {
        private const int CheckStride = 250;           // 每 250 tick 扫一次
        private const int FightTimeoutTicks = 30000;   // 打架最长 0.5 天，超时取消
        private const int BadLoanSweepInterval = 60000; // 每天清扫一次坏账

        // 各行为的发起冷却已存档到 PrisonerTicketData（lastLoanAttemptTick 等，
        // v2.4.2 起读档不再重置冷却），这里不再保留进程级冷却表。

        // 进行中的抢劫打架
        private class ActiveFight
        {
            public int robberId;
            public int victimId;
            public float victimBalanceAtStart;
            public int startTick;
        }
        private static readonly List<ActiveFight> fights = new List<ActiveFight>();

        /// <summary>
        /// 清空进程级缓存状态。「进行中的打架」以 thingIDNumber 为键且不随存档保存，而读档不会
        /// 重载程序集，所以换存档时必须清掉：否则上一局的打架会在新存档里被补结算。
        /// （行为冷却已改存 PrisonerTicketData 随档保存，无需清理。）
        /// </summary>
        public static void ResetTransientState()
        {
            fights.Clear();
        }

        public static void Tick()
        {
            var game = Current.Game;
            if (game == null) return;
            int now = game.tickManager.TicksGame;
            if (now % CheckStride != 0) return;

            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            TickBody(mgr, now);
        }

        // v2.4.4：扫描主体与节流分离，Dev 调试指令可绕过节流直接执行一轮（见 DevDebugActions）。
        internal static void TickBody(PrisonersPayToEat2Manager mgr, int now)
        {
            foreach (var map in Current.Game.Maps)
            {
                if (map == null) continue;
                // v2.4.6：换用 PrisonersOfColonySpawned——原版在 pawn 注册/注销/身份变更时持续维护
                // 的缓存列表，取用 O(1)。旧实现用的 PrisonersOfColony 每次调用都 Clear+全量过滤重建
                // （其内部的 AllPawns 还会递归扫描全图容器找未生成 pawn），而本 ticker 与 PickTarget
                // 本来就跳过 !Spawned 的目标，语义不变；且整轮只取一次并传下去，不再让每个
                // PickTarget 各自重建一遍。未生成的囚犯没有地图上下文，本就不参与社会行为。
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead || pawn.Downed || pawn.InMentalState) continue;
                    // v2.4.3：越狱中的囚犯不参与任何社会行为——越狱不是 mental state，
                    // 旧实现会把越狱者从 lord job 里拽出来互殴（吃饭收费路径早就排了，这里漏了）
                    if (Harmony_Ingest.InPrisonBreak(pawn)) continue;

                    // v2.4.6：每囚犯只取一次数据，三个行为共用（旧实现各入口再各自 DataFor 一次）
                    var data = mgr.DataFor(pawn);
                    TryBeg(pawn, data, mgr, now, prisoners);
                    TryLoan(pawn, data, mgr, now, prisoners);
                    TryRob(pawn, data, mgr, now, prisoners);
                }
            }

            SettleFights(mgr, now);
            if (now % BadLoanSweepInterval == 0) SweepBadLoans(mgr);
        }

        /// <summary>Dev 调试：清掉该囚犯指定行为的发起冷却并立即尝试一次（仍走正常判定/概率）。</summary>
        internal static void DebugForceTry(Pawn pawn, SocialFeatureKind kind)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || pawn == null) return;
            int now = Find.TickManager.TicksGame;
            var d = mgr.DataFor(pawn);
            var prisoners = pawn.MapHeld?.mapPawns?.PrisonersOfColonySpawned;
            switch (kind)
            {
                case SocialFeatureKind.Begging:
                    d.lastBegAttemptTick = -1;
                    TryBeg(pawn, d, mgr, now, prisoners);
                    break;
                case SocialFeatureKind.Loan:
                    d.lastLoanAttemptTick = -1;
                    TryLoan(pawn, d, mgr, now, prisoners);
                    break;
                default:
                    d.lastRobAttemptTick = -1;
                    TryRob(pawn, d, mgr, now, prisoners);
                    break;
            }
        }

        /// <summary>Dev 调试：立即执行每日坏账清扫。</summary>
        internal static void SweepBadLoansNow(PrisonersPayToEat2Manager mgr) => SweepBadLoans(mgr);

        // ================= 通用 =================

        /// <summary>冷却是否到期（冷却存于 PrisonerTicketData 随档保存；lastTick &lt; 0 = 从未发起）。</summary>
        private static bool CooldownReady(int lastTick, int now, float cooldownDays)
        {
            return lastTick < 0 || (now - lastTick) >= (int)(cooldownDays * 60000f);
        }

        /// <summary>选一个同地图的囚犯目标：按分数选最高的（分数越高越可能被选中）。
        /// v2.4.6：候选列表由调用方传入（整轮扫描共享同一份，不再每次发起尝试都重建）。</summary>
        private static Pawn PickTarget(Pawn self, Map map, List<Pawn> prisoners, System.Func<Pawn, float> score)
        {
            if (self == null || map == null || prisoners == null) return null; // 未生成的囚犯没有地图
            Pawn best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < prisoners.Count; i++)
            {
                var other = prisoners[i];
                if (other == null || other == self || other.Dead || other.Downed || other.InMentalState) continue;
                // v2.4.3：越狱中的囚犯不该被拽出来互动（传入的是 spawned 缓存列表，无需再查 Spawned）
                if (Harmony_Ingest.InPrisonBreak(other)) continue;
                float s = score(other);
                if (s > bestScore)
                {
                    bestScore = s;
                    best = other;
                }
            }
            return best;
        }

        // ================= 乞讨 =================

        private static void TryBeg(Pawn beggar, PrisonerTicketData data, PrisonersPayToEat2Manager mgr, int now, List<Pawn> prisoners)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            // v2.4.6：FeatureAllowed 展开为「全局开关 × 每囚犯设置」两级直查，共用 TickBody 已取出的 data
            if (!s.enableBegging || mgr.FeatureSetting(data, SocialFeatureKind.Begging) == PPTE2SocialSetting.Deny) return;
            if (!CooldownReady(data.lastBegAttemptTick, now, s.beggingCooldownDays)) return;
            if (mgr.AvailableBalance(beggar) >= s.loanTriggerBalance) return; // 不穷不讨（儿童可算上父母代付）
            // 需要有点"惨"：饿或心情差
            if (beggar.needs?.food != null && beggar.needs.food.CurLevel > 0.5f
                && (beggar.needs.mood == null || beggar.needs.mood.CurLevel > 0.4f)) return;
            data.lastBegAttemptTick = now;

            // 目标：偏向对我好感度高 + 有余额的囚犯
            var target = PickTarget(beggar, beggar.Map, prisoners,
                other => (mgr.Balance(other) <= 0.01f ? -999f : other.relations.OpinionOf(beggar) + Rand.Range(0f, 30f)));
            if (target == null) return;
            // v2.4.5：RimTalk 联动——乞讨开场白（无论成败，乞丐先开口）
            RimTalkBridge.TalkBegging(beggar, target);

            float opinion = target.relations.OpinionOf(beggar);
            float chance = Mathf.Clamp(s.beggingChanceBase + opinion * s.beggingChancePerOpinion, 0.05f, 0.95f);
            if (!Rand.Chance(chance))
            {
                GainThought(beggar, "PPTE2_BeggingFailed", target);
                if (s.logVerbose)
                    Log.Message($"[PPTE2] {beggar.LabelShortCap} begged {target.LabelShortCap} and was refused (opinion={opinion:0}).");
                return;
            }

            float minAmt = Mathf.Min(s.beggingAmountMin, s.beggingAmountMax);
            float maxAmt = Mathf.Max(s.beggingAmountMin, s.beggingAmountMax);
            float amount = Mathf.Min(Rand.Range(minAmt, maxAmt + 0.999f), mgr.Balance(target));
            if (amount <= 0.01f) return;
            mgr.AddTickets(target, -amount);
            mgr.AddTickets(beggar, amount); // 经 AddTickets：乞讨所得优先还自己的借款
            GainThought(target, "PPTE2_Begged", beggar);
            GainThought(beggar, "PPTE2_BeggingSucceeded", target); // 讨到饭的宽慰
            Messages.Message("PPTE2_BegSuccess".Translate(
                    beggar.LabelShortCap, target.LabelShortCap, amount.ToString("0.##"), PPTEName.Ticket),
                beggar, MessageTypeDefOf.NeutralEvent);
            if (s.logVerbose)
                Log.Message($"[PPTE2] {beggar.LabelShortCap} begged {amount:0.##} tickets from {target.LabelShortCap} (opinion={opinion:0}).");
        }

        // ================= 借款 =================

        private static void TryLoan(Pawn borrower, PrisonerTicketData data, PrisonersPayToEat2Manager mgr, int now, List<Pawn> prisoners)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (!s.enableLoans || mgr.FeatureSetting(data, SocialFeatureKind.Loan) == PPTE2SocialSetting.Deny) return;
            if (!CooldownReady(data.lastLoanAttemptTick, now, s.loanCooldownDays)) return;
            if (mgr.AvailableBalance(borrower) >= s.loanTriggerBalance) return;
            // 父母代付生效的儿童由父母承担饭费，不再以个人名义借款（囚犯借款或玩家借款都不发）。
            if (mgr.ChildParentPayActive(borrower)) return;
            if (mgr.HasOutstandingLoans(borrower)) return; // 已有借款不能再借，防止债务链
            data.lastLoanAttemptTick = now;

            // 找贷方：余额充裕（>=3 倍触发线）、对我好感度高者优先
            float lenderMin = s.loanTriggerBalance * 3f;
            var lender = PickTarget(borrower, borrower.Map, prisoners, other =>
            {
                if (!mgr.FeatureAllowed(other, SocialFeatureKind.Loan)) return float.NegativeInfinity;
                if (mgr.Balance(other) < lenderMin) return float.NegativeInfinity;
                return other.relations.OpinionOf(borrower) + Rand.Range(0f, 40f);
            });

            // 贷方对借方好感为负时有概率拒绝出借（越讨厌越不肯借，利息再高也怕收不回），
            // 拒绝后回退到"向玩家借款"路径（若开启）。
            if (lender != null)
            {
                float opinionOfBorrower = lender.relations.OpinionOf(borrower);
                if (opinionOfBorrower < 0f
                    && Rand.Chance(Mathf.Clamp01(0.25f - opinionOfBorrower * 0.01f)))
                {
                    GainThought(borrower, "PPTE2_LoanRefused", lender);
                    Messages.Message("PPTE2_LoanRefusedMsg".Translate(
                            borrower.LabelShortCap, lender.LabelShortCap),
                        borrower, MessageTypeDefOf.NeutralEvent);
                    if (s.logVerbose)
                        Log.Message($"[PPTE2] {lender.LabelShortCap} refused to lend to {borrower.LabelShortCap} (opinion={opinionOfBorrower:0}).");
                    lender = null;
                }
            }

            if (lender == null)
            {
                // 没有囚犯愿意借 → 向玩家借（开关开启时在「囚犯饭票」菜单里逐笔批准，不弹窗打断游戏）
                if (s.allowPlayerLoans && !borrower.InMentalState)
                    mgr.RequestPlayerLoan(borrower);
                return;
            }

            // 有父母代付的儿童已在上面直接跳过，这里保留普通囚犯按自身余额（含欠款）计算的老行为。
            float amount = Mathf.Min(s.maxLoanAmount,
                Mathf.Max(1f, s.loanTriggerBalance - mgr.Balance(borrower)));
            float interest = mgr.LoanInterestFor(lender, borrower);
            // MakeLoan 会在赊账关闭时按贷方可动用余额封顶，返回实际放款额（0 = 贷方出不起）
            float lent = mgr.MakeLoan(borrower, lender, amount, interest);
            if (lent <= 0.01f) return;
            Messages.Message("PPTE2_LoanMade".Translate(
                    borrower.LabelShortCap, lender.LabelShortCap, lent.ToString("0.##"), PPTEName.Ticket,
                    (interest * 100f).ToString("0")),
                borrower, MessageTypeDefOf.NeutralEvent);
            if (s.logVerbose)
                Log.Message($"[PPTE2] {borrower.LabelShortCap} borrowed {lent:0.##} tickets from {lender.LabelShortCap} at {interest * 100f:0}% interest.");
            // v2.4.5：RimTalk 联动——借款成交时的感叹
            RimTalkBridge.TalkLoan(borrower, lender, lent, interest);
        }

        // ================= 抢劫 =================

        private static void TryRob(Pawn robber, PrisonerTicketData data, PrisonersPayToEat2Manager mgr, int now, List<Pawn> prisoners)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (!s.enableRobbery || mgr.FeatureSetting(data, SocialFeatureKind.Robbery) == PPTE2SocialSetting.Deny) return;
            // v2.5.0 狱霸整合：狱霸靠保护费吃饭，不下场抢劫
            if (s.enablePrisonBoss && mgr.IsBoss(robber)) return;
            if (!CooldownReady(data.lastRobAttemptTick, now, s.robberyCooldownDays)) return;
            if (mgr.AvailableBalance(robber) >= s.loanTriggerBalance) return; // 有钱不抢（儿童可算上父母代付）
            if (robber.needs?.food == null || robber.needs.food.CurLevel >= s.robberyHungerThreshold) return; // 不够饿不抢
            if (robber.needs?.mood != null && robber.needs.mood.CurLevel > 0.35f) return; // 心情好不抢（低频）
            // v2.4.3：卧榻（养伤/休息）中的囚犯不该主动发起抢劫——InterruptForced 会把人从床上拽起来
            if (robber.InBed()) return;
            data.lastRobAttemptTick = now;

            // 目标：有票 + 格斗弱 + 无暴力（更好欺负）优先
            // 分数 = 余额加成 - 格斗等级 + 无暴力加成 + 随机
            // v2.4.3：躺在医疗床上等待治疗的受害者排除在外（抢劫会把伤员强行拽下床）
            // v2.5.0 狱霸整合：该图有狱霸时，抢劫目标排除狱霸本人与保护费在保的囚犯
            // （protectionPaidUntilTick > now）。保护期内的囚犯受地下秩序庇护，抢他们等于打狱霸的脸。
            Pawn boss = s.enablePrisonBoss ? mgr.GetBoss(robber.Map) : null;
            var victim = PickTarget(robber, robber.Map, prisoners, other =>
                mgr.Balance(other) <= 0.01f ? float.NegativeInfinity
                : boss != null && (other == boss || mgr.DataFor(other).protectionPaidUntilTick > now) ? float.NegativeInfinity
                : other.InBed() && HealthAIUtility.ShouldBeTendedNowByPlayer(other) ? float.NegativeInfinity
                : mgr.Balance(other) * 0.2f
                  - (other.skills?.GetSkill(SkillDefOf.Melee)?.Level ?? 5f)
                  + (other.WorkTagIsDisabled(WorkTags.Violent) ? 15f : 0f)
                  + Rand.Range(0f, 40f));
            if (victim == null) return;
            // 抢劫者无暴力能力会让近战 job 空转，跳过（受害者无暴力则照常被抢，原版机制下他不会还手）
            if (robber.WorkTagIsDisabled(WorkTags.Violent)) return;

            // 原版真打：双方互指近战，谁先倒地谁输（可能致死）
            var job1 = JobMaker.MakeJob(JobDefOf.AttackMelee, victim);
            robber.jobs.StartJob(job1, JobCondition.InterruptForced);
            var job2 = JobMaker.MakeJob(JobDefOf.AttackMelee, robber);
            victim.jobs.StartJob(job2, JobCondition.InterruptForced);

            fights.Add(new ActiveFight
            {
                robberId = robber.thingIDNumber,
                victimId = victim.thingIDNumber,
                victimBalanceAtStart = mgr.Balance(victim),
                startTick = now
            });
            if (s.logVerbose)
                Log.Message($"[PPTE2] {robber.LabelShortCap} is robbing {victim.LabelShortCap} (melee fight started).");
            // v2.4.5：RimTalk 联动——抢劫开场威胁
            RimTalkBridge.TalkRobbery(robber, victim);
        }

        /// <summary>监控进行中的抢劫打架，分出胜负或超时后结算。</summary>
        private static void SettleFights(PrisonersPayToEat2Manager mgr, int now)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            for (int i = fights.Count - 1; i >= 0; i--)
            {
                var f = fights[i];
                // v2.4.3：允许命中死者——打架中一方被打死时 FindPawnById（只找活人）返回 null，
                // 旧实现直接移除不结算，"打死白打"。尸体/世界死者能找到，正常分胜负结算。
                var robber = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(f.robberId);
                var victim = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(f.victimId);
                if (robber == null || victim == null)
                {
                    fights.RemoveAt(i);
                    continue;
                }
                // v2.4.3：打架进行中一方可能已赎身/招募/释放（不再是囚犯）——按旧身份结算会
                // 给前囚犯转账/刷囚犯间心情，逻辑错乱。任一方失效即取消，不结算。
                // （死者仍保留囚犯身份，不受此影响——打死照常结算。）
                if ((!robber.IsPrisonerOfColony && !robber.Dead)
                    || (!victim.IsPrisonerOfColony && !victim.Dead))
                {
                    fights.RemoveAt(i);
                    continue;
                }

                bool robberDown = robber.Dead || robber.Downed;
                bool victimDown = victim.Dead || victim.Downed;
                if (!robberDown && !victimDown && now - f.startTick < FightTimeoutTicks) continue;
                fights.RemoveAt(i);

                if (robberDown && !victimDown)
                {
                    // 抢劫者倒地：受害者反击成功，抢劫者 0 收益
                    GainThought(robber, "PPTE2_RobberyFailed", victim);
                    GainThought(victim, "PPTE2_RobberyDefended", robber); // 打退抢劫者，解气
                    Messages.Message("PPTE2_RobberyFailedMsg".Translate(robber.LabelShortCap, victim.LabelShortCap),
                        robber, MessageTypeDefOf.NegativeEvent);
                    if (s.logVerbose)
                        Log.Message($"[PPTE2] {robber.LabelShortCap}'s robbery of {victim.LabelShortCap} failed.");
                }
                else if (victimDown && !robberDown)
                {
                    // 受害者倒地/死亡：抢劫成功，拿走开局余额的一部分。
                    // 负余额（欠款）不能当成"可抢的钱"：否则负数会通过 -take 反向转移给抢劫者。
                    float start = Mathf.Max(0f, f.victimBalanceAtStart);
                    float current = Mathf.Max(0f, mgr.Balance(victim));
                    float take = Mathf.Clamp(Mathf.Min(start * s.robberyTakePercent, current), 0f, current);
                    if (take > 0.01f)
                    {
                        mgr.AddTickets(victim, -take);
                        mgr.AddTickets(robber, take); // 经 AddTickets：赃款优先还自己的借款
                    }
                    GainThought(victim, "PPTE2_Robbed", robber);
                    GainThought(robber, "PPTE2_RobberySucceeded", victim); // 得手快感
                    Messages.Message("PPTE2_RobberySuccessMsg".Translate(
                            robber.LabelShortCap, victim.LabelShortCap, take.ToString("0.##"), PPTEName.Ticket),
                        robber, MessageTypeDefOf.NegativeEvent);
                    if (s.logVerbose)
                        Log.Message($"[PPTE2] {robber.LabelShortCap} robbed {take:0.##} tickets from {victim.LabelShortCap}.");
                    // v2.4.5：Geneva Checklist 联动——囚犯为饭票互抢得手，登记"纵容监狱暴力"战争罪
                    GenevaBridge.RegisterCrime(GenevaBridge.CrimePrisonerViolence, victim);
                }
                // 双方都倒地（同归于尽）或超时未分胜负：不结算
            }
        }

        // ================= 坏账 =================

        /// <summary>每天清扫：借方已不在押（释放/招募/越狱/死亡）或贷方已找不到 → 记为坏账。</summary>
        private static void SweepBadLoans(PrisonersPayToEat2Manager mgr)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            for (int i = mgr.loans.Count - 1; i >= 0; i--)
            {
                var loan = mgr.loans[i];
                var borrower = PrisonersPayToEat2Manager.FindPawnById(loan.borrowerId);
                if (borrower != null && borrower.IsPrisonerOfColony) continue; // 还在押，等还

                var lender = PrisonersPayToEat2Manager.FindPawnById(loan.lenderId);
                if (lender != null && s.badDebtMoodPenalty)
                    GainThought(lender, "PPTE2_LoanDefaulted", borrower);
                // 债务作废，借方不该再背着"借款负担"（否则这笔心情减益会一直留着）
                var loanTakenDef = PrisonersPayToEat2Manager.GetThought("PPTE2_LoanTaken");
                if (loanTakenDef != null)
                    borrower?.needs?.mood?.thoughts?.memories?.RemoveMemoriesOfDef(loanTakenDef);
                mgr.loans.RemoveAt(i);
                if (lender != null)
                    Messages.Message("PPTE2_LoanDefaultedMsg".Translate(
                            borrower?.LabelShortCap ?? "?", lender.LabelShortCap, loan.owed.ToString("0.##"), PPTEName.Ticket),
                        lender, MessageTypeDefOf.NegativeEvent);
                if (s.logVerbose)
                    Log.Message($"[PPTE2] Loan of {loan.owed:0.##} tickets from {loan.lenderId} to {loan.borrowerId} written off as bad debt.");
            }
        }

        // ================= 思想 =================

        private static void GainThought(Pawn pawn, string thoughtDefName, Pawn otherPawn = null)
        {
            if (pawn == null || pawn.Dead) return;
            var thought = PrisonersPayToEat2Manager.GetThought(thoughtDefName);
            if (thought == null) return;
            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(thought, otherPawn);
        }
    }
}
