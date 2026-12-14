using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 斗兽场（v2.5.0 F2）：玩家在地图上建造「斗兽点」（PPTE2_ArenaSpot，建筑规划→杂项）后，
    /// 右键囚犯组织两名囚犯决斗。赢家掠夺输家的全部饭票余额（纯掠夺制，不增发；
    /// arenaPurseTickets &gt; 0 时再额外加发主办方奖励）。
    ///
    /// 流程（仿文化 DLC 角斗仪式）：两名参赛者先各自走到斗兽点（集结阶段），到齐才开打；
    /// 开赛时附近够得着的囚犯会被招呼过来围观（牢里走不出来的不强拽）。
    /// 赛制：点到为止（一方倒地即停）/ 死斗（打到一方死亡）。
    ///
    /// 囚犯不是提线木偶（双向抗命）：
    ///  - 关系差（互评 &lt; 0）：点到为止中每方有小概率「下死手」——对手倒地后先踱步过场
    ///    600 tick（此刻发信提醒玩家，留有制止时间），随后继续攻击倒地者直至死亡；
    ///  - 关系好（互评都 &gt; 20）：可能拒绝开打（赛前）、抗拒死斗（选了死斗也按点到为止打，
    ///    倒地时弹窗让玩家处死立威或放过）、拒绝掠夺（赢了也不抢朋友的饭票，玩家可强制转移）。
    ///
    /// 全图同时最多一场（FightInProgress）；参赛者开场即计冷却（lastArenaFightTick），
    /// 中止/平局也计，防止刷屏重赛。打架机制复刻抢劫（PrisonerSocialTicker.TryRob）：
    /// 双方互指 AttackMelee 的 ordered job，本 tracker 每 60 tick 巡检结束条件并结算。
    /// </summary>
    public static class ArenaFightTracker
    {
        private const int CheckStride = 60;          // 比赛巡检间隔（打架是秒级事件，比社会 ticker 细）
        private const int AssembleTimeoutTicks = 2500; // 集结超时（1 游戏小时走不到就取消）
        private const int FightTimeoutTicks = 5000;  // 2 小时未分胜负 → 平局中止
        private const int LethalWindupTicks = 600;   // 下死手过场（玩家制止窗口，现实约 10 秒）
        private const float SpectatorRadius = 15f;   // 围观半径
        private const float SpectatorGatherRadius = 25f; // 招呼观众的范围
        private const int SpectatorMax = 8;          // 最多招呼的观众数
        private const float SpectatorJoyGain = 0.3f; // 观众娱乐回复
        private const float RefuseFightChance = 0.05f;    // 关系好时拒绝开打概率
        private const float RefuseKillChance = 0.15f;     // 关系好时抗拒死斗概率
        private const float RefusePlunderChance = 0.15f;  // 关系好时拒绝掠夺概率
        private const float LethalIntentBase = 0.01f;     // 关系差时下死手基础概率（互评 0- 时）
        private const float LethalIntentPerOpinion = 0.0004f; // 每点负好感追加（-100 时约 5% 封顶）
        private const float LethalIntentMax = 0.05f;

        private const int PhaseAssembling = 0;
        private const int PhaseFighting = 1;

        private const int StageAttack = 0;
        private const int StageMove = 1;

        private class ActiveMatch
        {
            public int aId, bId;
            public int mapId;
            public IntVec3 spotPos;              // 斗兽点位置（集结点/观众圆心；点被拆也不中断比赛）
            public IntVec3 startA, startB;       // 固定对侧起点（仿原版决斗 RitualPosition_DuelistStart）
            public int startTick;
            public int phase;
            public int stage = StageAttack;      // 攻击/拉开轮换（仿文化 DLC 决斗）
            public int stageEndTick;
            public bool deathmatch;
            public bool mercyKillRefusal;      // 关系好抗拒死斗：选了死斗但按点到为止打
            public bool mercyDialogShown;      // 「拒绝死斗」弹窗已弹过（倒地暂停结算）
            public bool aLethal, bLethal;      // 点到为止中各自的下死手意图（赛前掷好，玩家不可见）

            // 处决阶段（死斗/下死手）：由独立工作播放动画并在命中帧杀人
            public bool executing;
            public int executionAttackerId = -1;
            public int executionStartTick = -1;
            public int executionAttempts;
            public int lastExecutionAttemptTick = -1;
        }

        private static ActiveMatch current;
        private static ThingDef arenaSpotDef;  // 惰性缓存（defs 加载完才可取）

        /// <summary>全图唯一场次标记（右键菜单据此灰显）。</summary>
        public static bool FightInProgress => current != null;

        /// <summary>读档/开新档：不继承进行中的比赛（进程级状态）。</summary>
        public static void ResetTransientState() => current = null;

        // ================= 斗兽点 =================

        /// <summary>找距 near 最近的斗兽点；没建返回 null（菜单据此灰显「需要斗兽点」）。</summary>
        public static Thing FindArenaSpot(Map map, IntVec3 near)
        {
            if (map == null) return null;
            if (arenaSpotDef == null)
            {
                arenaSpotDef = DefDatabase<ThingDef>.GetNamedSilentFail("PPTE2_ArenaSpot");
                if (arenaSpotDef == null) return null;
            }
            var list = map.listerThings.ThingsOfDef(arenaSpotDef);
            if (list == null || list.Count == 0) return null;
            Thing best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (t == null || t.Destroyed) continue;
                float d = t.Position.DistanceToSquared(near);
                if (d < bestDist) { bestDist = d; best = t; }
            }
            return best;
        }

        // ================= 参赛资格 =================

        /// <summary>参赛资格判定。null = 可参赛；否则返回原因翻译键（菜单灰显/目标校验共用）。</summary>
        public static string IneligibilityKey(Pawn p, int now)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableArena) return "PPTE2_ArenaNA_Disabled";
            if (p == null || p.Dead || !p.Spawned) return "PPTE2_ArenaNA_Generic";
            if (!p.IsPrisonerOfColony) return "PPTE2_ArenaNA_NotPrisoner";
            if (p.Downed || !p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)) return "PPTE2_ArenaNA_Incapable";
            if (p.MentalStateDef != null) return "PPTE2_ArenaNA_Mental";
            if (Harmony_Ingest.InPrisonBreak(p)) return "PPTE2_ArenaNA_Break";
            if (RouletteTracker.MatchInProgress) return "PPTE2_ArenaNA_RouletteInProgress";
            // 无暴力能力的囚犯打不了架（抢劫同款校验）
            if (p.WorkTagIsDisabled(WorkTags.Violent)) return "PPTE2_ArenaNA_Nonviolent";
            int cooldown = Mathf.Max(0, Mathf.RoundToInt(s.arenaCooldownHours * 2500f));
            int last = PrisonersPayToEat2Manager.Current?.DataFor(p)?.lastArenaFightTick ?? -1;
            if (last >= 0 && now - last < cooldown) return "PPTE2_ArenaNA_Cooldown";
            return null;
        }

        // ================= 开赛 =================

        /// <summary>
        /// 开赛入口（菜单选完对手与赛制后调用）。organizer = 发起组织的殖民者（处死选项的执行人），
        /// spot = 斗兽点（菜单已选定距先手最近的一个）。
        /// 两名囚犯先各自走向斗兽点（集结阶段），到齐后开打。关系好的抗命判定（拒绝开打/抗拒死斗）
        /// 在这里掷；关系差的下死手意图也在赛前掷好但保密。
        /// 返回 false = 比赛没有开始（拒绝开打、无法到达或被弹窗拦截）。
        /// </summary>
        public static bool TryStartFight(Pawn organizer, Pawn a, Pawn b, bool deathmatch, Thing spot)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            if (mgr == null || s == null || current != null || spot == null || spot.Destroyed || RouletteTracker.MatchInProgress) return false;
            int now = Find.TickManager.TicksGame;
            // 双重复核（目标选择后到点击赛制之间状态可能已变）
            if (IneligibilityKey(a, now) != null || IneligibilityKey(b, now) != null || a == b || a.Map != b.Map)
                return false;

            // 集结点：仿原版决斗，两人分站斗兽点相对的两侧；走不到就直接办不了（不计冷却，不收钱）
            FindDuelistStartCells(spot.Position, a.Map, out var cellA, out var cellB);
            if (!cellA.IsValid || !cellB.IsValid
                || !a.CanReach(cellA, PathEndMode.OnCell, Danger.None)
                || !b.CanReach(cellB, PathEndMode.OnCell, Danger.None))
            {
                // 斗兽点贴墙/房间太小时，对侧 3 格可能够不着；退回旧版斗兽点旁随机空位。
                var fallbackA = FindFighterCell(spot.Position, a.Map, IntVec3.Invalid);
                var fallbackB = FindFighterCell(spot.Position, a.Map, fallbackA);
                if (fallbackA.IsValid && fallbackB.IsValid
                    && a.CanReach(fallbackA, PathEndMode.OnCell, Danger.None)
                    && b.CanReach(fallbackB, PathEndMode.OnCell, Danger.None))
                {
                    cellA = fallbackA;
                    cellB = fallbackB;
                }
                else
                {
                    Messages.Message("PPTE2_ArenaUnreachableMsg".Translate(), new LookTargets(spot),
                        MessageTypeDefOf.RejectInput);
                    return false;
                }
            }

            float opinionAB = a.relations?.OpinionOf(b) ?? 0f;
            float opinionBA = b.relations?.OpinionOf(a) ?? 0f;
            bool goodTerms = opinionAB > 20f && opinionBA > 20f;

            // 关系好 · 抗命 1：两人都拒绝开打
            if (goodTerms && Rand.Chance(RefuseFightChance))
            {
                // 拒绝也算参赛（计冷却），防止玩家反复强拉同一对
                mgr.DataFor(a).lastArenaFightTick = now;
                mgr.DataFor(b).lastArenaFightTick = now;
                ShowRefuseFightDialog(organizer, a, b);
                return false;
            }

            var match = new ActiveMatch
            {
                aId = a.thingIDNumber,
                bId = b.thingIDNumber,
                mapId = a.Map.uniqueID,
                spotPos = spot.Position,
                startA = cellA,
                startB = cellB,
                startTick = now,
                phase = PhaseAssembling,
                deathmatch = deathmatch,
            };
            // 关系好 · 抗命 2：选了死斗但两人阳奉阴违（倒地即停，结算前给玩家选择）
            if (goodTerms && deathmatch && Rand.Chance(RefuseKillChance))
                match.mercyKillRefusal = true;
            // 关系差 · 下死手意图（仅点到为止有意义；死斗本来就要打死）
            if (!deathmatch)
            {
                match.aLethal = RollLethalIntent(opinionAB);
                match.bLethal = RollLethalIntent(opinionBA);
            }

            current = match;
            mgr.DataFor(a).lastArenaFightTick = now;
            mgr.DataFor(b).lastArenaFightTick = now;

            // 集结：两人各自走向斗兽点旁的站位，到齐后巡检里开打
            var gotoA = JobMaker.MakeJob(JobDefOf.Goto, cellA);
            a.jobs.StartJob(gotoA, JobCondition.InterruptForced);
            var gotoB = JobMaker.MakeJob(JobDefOf.Goto, cellB);
            b.jobs.StartJob(gotoB, JobCondition.InterruptForced);

            Messages.Message("PPTE2_ArenaAssemblingMsg".Translate(a.LabelShortCap, b.LabelShortCap),
                new LookTargets(a, b), MessageTypeDefOf.NeutralEvent);
            if (s.logVerbose)
                Log.Message($"[PPTE2] arena assembling: {a.LabelShortCap} vs {b.LabelShortCap} at {match.spotPos}, deathmatch={deathmatch}, mercyRefusal={match.mercyKillRefusal}, lethal a/b={match.aLethal}/{match.bLethal}");
            return true;
        }

        /// <summary>
        /// 仿原版决斗 RitualPosition_DuelistStart：两人分站斗兽点相对的两侧（相距 6 格），
        /// 优先东西轴，其次南北轴；被墙/家具挡住时退回斗兽点附近随机空位。
        /// </summary>
        private static void FindDuelistStartCells(IntVec3 spotPos, Map map, out IntVec3 cellA, out IntVec3 cellB)
        {
            cellA = cellB = IntVec3.Invalid;
            for (int i = 0; i < 2; i++)
            {
                var dirA = i == 0 ? Rot4.West : Rot4.North;
                var dirB = dirA.Opposite;
                var ca = spotPos + dirA.FacingCell * 3;
                var cb = spotPos + dirB.FacingCell * 3;
                if (IsDuelistCell(ca, map, IntVec3.Invalid) && IsDuelistCell(cb, map, ca))
                {
                    cellA = ca;
                    cellB = cb;
                    return;
                }
            }
            cellA = FindFighterCell(spotPos, map, IntVec3.Invalid);
            cellB = FindFighterCell(spotPos, map, cellA);
        }

        private static bool IsDuelistCell(IntVec3 cell, Map map, IntVec3 avoid)
        {
            return cell.IsValid && cell.InBounds(map) && cell != avoid
                   && cell.Standable(map) && cell.GetFirstPawn(map) == null;
        }

        /// <summary>给参赛者抽斗兽点旁的站位（avoid 已分配给另一人的格子）。</summary>
        private static IntVec3 FindFighterCell(IntVec3 spotPos, Map map, IntVec3 avoid)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                var cell = CellFinder.RandomClosewalkCellNear(spotPos, map, 3);
                if (cell.IsValid && cell != avoid) return cell;
            }
            return IntVec3.Invalid;
        }

        /// <summary>下死手概率：仅互评 &lt; 0 时有，1% 起、-100 好感约 5% 封顶（极低频调味）。</summary>
        private static bool RollLethalIntent(float opinionOfOpponent)
        {
            if (opinionOfOpponent >= 0f) return false;
            float chance = Mathf.Min(LethalIntentMax, LethalIntentBase + (-opinionOfOpponent) * LethalIntentPerOpinion);
            return Rand.Chance(chance);
        }

        /// <summary>让 attacker 对 target 发起近战。attacks = 本阶段允许的挥砍次数（仿原版决斗）。</summary>
        private static void StartMelee(Pawn attacker, Pawn target, int attacks, bool killIncapped)
        {
            if (attacker?.jobs == null || target == null) return;
            var job = JobMaker.MakeJob(JobDefOf.AttackMelee, target);
            job.maxNumMeleeAttacks = Mathf.Max(1, attacks);
            job.killIncappedTarget = killIncapped;
            attacker.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        private static JobDef executionJobDef;
        private static JobDef circleJobDef;
        public static JobDef ExecutionJobDef =>
            executionJobDef ?? (executionJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_ArenaExecution"));
        public static JobDef CircleJobDef =>
            circleJobDef ?? (circleJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_ArenaCircle"));

        /// <summary>攻击阶段：互砍 4～8 下（原版文化决斗 AttacksPerStage），工作自然结束后进入拉开阶段。</summary>
        private static void StartAttackStage(ActiveMatch m, Pawn a, Pawn b, int now)
        {
            m.stage = StageAttack;
            m.stageEndTick = now + 2400; // 兜底：双方够不着时也不能永远卡在攻击阶段
            PptAnim.Play(a, PptAnimKind.ArenaFight, 7200000, null, false);
            PptAnim.Play(b, PptAnimKind.ArenaFight, 7200000, null, false);
            StartMelee(a, b, Rand.RangeInclusive(4, 8), false);
            StartMelee(b, a, Rand.RangeInclusive(4, 8), false);
        }

        /// <summary>拉开阶段：双方绕斗兽点冲刺走位 6～10 秒，再进入下一轮互砍（原版决斗节奏）。</summary>
        private static void StartMoveStage(ActiveMatch m, Pawn a, Pawn b, Map map, int now)
        {
            m.stage = StageMove;
            int duration = Rand.RangeInclusive(360, 600);
            m.stageEndTick = now + duration;
            StopAttack(a); StopAttack(b);
            StartCircleJob(m, a, b, map, now);
            StartCircleJob(m, b, a, map, now);
            PptAnim.Play(a, PptAnimKind.ArenaCircle, duration, null, false);
            PptAnim.Play(b, PptAnimKind.ArenaCircle, duration, null, false);
        }

        /// <summary>
        /// 原版决斗的 Move 阶段：发一个 Sprint 的 Goto，40 tick 后重新决策；
        /// 目标在斗兽点 3.1 格内、离对手至少 1.9 格，路径也不从对手身边挤过去。
        /// </summary>
        private static void StartCircleJob(ActiveMatch m, Pawn pawn, Pawn opponent, Map map, int now)
        {
            if (pawn?.jobs == null || opponent == null || pawn.Dead || pawn.Downed) return;
            var cell = FindCircleCell(map, m.spotPos, opponent, pawn);
            if (!cell.IsValid) return;
            var job = JobMaker.MakeJob(JobDefOf.Goto, cell, opponent);
            job.checkOverrideOnExpire = true;
            job.expiryInterval = 40;
            job.collideWithPawns = true;
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        /// <summary>完全照抄 JobGiver_Duel.GetMoveTarget 的选点条件（含路径检查）。</summary>
        private static IntVec3 FindCircleCell(Map map, IntVec3 spot, Pawn opponent, Pawn pawn)
        {
            if (map == null || opponent == null || pawn == null) return IntVec3.Invalid;
            return RCellFinder.RandomWanderDestFor(pawn, spot, 3.1f, (Pawn p, IntVec3 c, IntVec3 r) =>
            {
                if (c == p.Position || !c.Standable(map) || c.DistanceTo(spot) > 3.1f) return false;
                if (c.DistanceTo(opponent.Position) < 1.9f) return false;
                if (!p.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Deadly)) return false;
                IntVec3 opponentTarget = opponent.CurJob?.def == JobDefOf.Goto
                    ? opponent.CurJob.targetA.Cell
                    : IntVec3.Invalid;
                if (opponentTarget.IsValid && opponentTarget.DistanceTo(c) < 1.9f) return false;
                var path = map.pathFinder.FindPathNow(p.Position, c, p);
                if (path == null) return false;
                try
                {
                    foreach (var node in path.NodesReversed)
                        if (node.DistanceTo(opponent.Position) < 1.9f || node.DistanceTo(spot) > 3.1f)
                            return false;
                    if (opponentTarget.IsValid && opponent.pather.curPath != null)
                    {
                        foreach (var otherNode in opponent.pather.curPath.NodesReversed)
                        {
                            if (otherNode.DistanceTo(p.Position) < 1.9f || otherNode.DistanceTo(spot) > 3.1f)
                                return false;
                            foreach (var node in path.NodesReversed)
                                if (otherNode.DistanceTo(node) < 1.9f)
                                    return false;
                        }
                    }
                }
                finally
                {
                    path.ReleaseToPool();
                }
                return true;
            }, Danger.Deadly);
        }

        public static bool IsCircleJobValid(Pawn p)
        {
            var m = current;
            if (m == null || m.phase != PhaseFighting || m.executing || m.stage != StageMove || p == null) return false;
            var a = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(m.aId);
            var b = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(m.bId);
            return (p == a || p == b) && !p.Dead && !p.Downed;
        }

        /// <summary>进入处决阶段：独立工作会预约败者、播放处决动画，命中帧才杀人。</summary>
        private static void StartExecution(PrisonersPayToEat2Manager mgr, ActiveMatch m, Pawn attacker, Pawn victim,
            int windupTicks, bool warn)
        {
            if (m == null || attacker == null || victim == null || attacker.Dead || attacker.Downed || victim.Dead) return;
            int now = Find.TickManager.TicksGame;
            m.executing = true;
            m.executionAttackerId = attacker.thingIDNumber;
            m.executionStartTick = now;
            m.executionAttempts++;
            m.lastExecutionAttemptTick = now;

            StopAttack(attacker); StopAttack(victim);
            PptAnim.Stop(attacker); PptAnim.Stop(victim);
            if (warn && m.executionAttempts == 1)
            {
                Find.LetterStack.ReceiveLetter(
                    "PPTE2_ArenaLethalWarnLabel".Translate(),
                    "PPTE2_ArenaLethalWarnText".Translate(attacker.LabelShortCap, victim.LabelShortCap),
                    LetterDefOf.ThreatSmall, new LookTargets(attacker, victim));
            }
            StartExecutionJob(attacker, victim, windupTicks);
        }

        private static void StartExecutionJob(Pawn attacker, Pawn victim, int windupTicks)
        {
            var def = ExecutionJobDef;
            if (def == null || attacker?.jobs == null || victim == null) return;
            var job = JobMaker.MakeJob(def, victim);
            job.count = Mathf.Max(0, windupTicks);
            attacker.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        public static bool IsExecutionJobValid(Pawn attacker)
        {
            var m = current;
            if (m == null || !m.executing || attacker == null) return false;
            if (m.executionAttackerId != attacker.thingIDNumber) return false;
            var victim = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(
                m.executionAttackerId == m.aId ? m.bId : m.aId);
            return victim != null && !victim.Dead;
        }

        /// <summary>处决工作走到命中帧：根据武器选择挥砍/枪决/空手动画与伤害。</summary>
        public static void BeginExecutionAnimation(Pawn attacker, Pawn victim)
        {
            if (attacker == null || victim == null || victim.Dead) return;
            var weapon = attacker.equipment?.Primary;
            var kind = weapon == null
                ? PptAnimKind.ExecutionUnarmed
                : weapon.def.IsMeleeWeapon
                    ? PptAnimKind.ExecutionMelee
                    : weapon.def.IsRangedWeapon
                        ? PptAnimKind.ExecutionRanged
                        : PptAnimKind.ExecutionUnarmed;
            PptAnim.Play(attacker, kind, PptAnim.ExecutionDuration, new LocalTargetInfo(victim), false);
            PptAnim.Play(victim, PptAnimKind.ExecutionVictim, PptAnim.ExecutionDuration, null, false);
        }

        public static void ApplyExecution(Pawn attacker, Pawn victim)
        {
            if (attacker == null || victim == null || victim.Dead) return;
            // 统一走原版处决：原版会选颈/头部位、造成 ExecutionCut 伤害并播放处决音效，
            // 不再按武器分成 9999 子弹/钝击直接秒杀。
            ExecutionHelper.Execute(attacker, victim);
        }

        private static void StopExecution(Pawn p)
        {
            if (p?.jobs?.curJob != null && ExecutionJobDef != null && p.jobs.curJob.def == ExecutionJobDef)
                p.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        // ================= 巡检与结算 =================

        /// <summary>主循环入口：由 Manager.GameComponentTick 调用（每 tick）。内部自带降频。</summary>
        public static void Tick()
        {
            if (current == null) return;
            int now = Find.TickManager.TicksGame;
            if (now % CheckStride != 0) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            var m = current;
            var map = Find.Maps.Find(x => x != null && x.uniqueID == m.mapId);
            // 允许命中死者（打死要正常结算）：尸体的 InnerPawn 也能找到
            var a = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(m.aId);
            var b = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(m.bId);
            if (a == null || b == null || map == null) { current = null; return; }

            // 任一方出狱/被招募（非死亡地失去囚犯身份）→ 比赛作废，不结算
            if ((!a.IsPrisonerOfColony && !a.Dead) || (!b.IsPrisonerOfColony && !b.Dead))
            {
                StopAttack(a); StopAttack(b); StopMove(a); StopMove(b);
                PptAnim.Stop(a); PptAnim.Stop(b); StopExecution(a); StopExecution(b);
                current = null;
                return;
            }
            // 一方开始越狱/精神崩溃 → 立即中止，不发奖（打架已经不是重点了）
            if ((!a.Dead && (a.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(a)))
                || (!b.Dead && (b.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(b))))
            {
                StopAttack(a); StopAttack(b);
                StopMove(a); StopMove(b);
                PptAnim.Stop(a); PptAnim.Stop(b); StopExecution(a); StopExecution(b);
                current = null;
                return;
            }

            // ---- 集结阶段：两人走到斗兽点到齐才开打 ----
            if (m.phase == PhaseAssembling)
            {
                if (a.Dead || a.Downed || b.Dead || b.Downed)
                {
                    StopMove(a); StopMove(b);
                    PptAnim.Stop(a); PptAnim.Stop(b);
                    current = null;
                    return;
                }
                var startA = m.startA.IsValid ? m.startA : m.spotPos;
                var startB = m.startB.IsValid ? m.startB : m.spotPos;
                bool aThere = a.Map == map && a.Position.DistanceToSquared(startA) <= 4f;
                bool bThere = b.Map == map && b.Position.DistanceToSquared(startB) <= 4f;
                if (aThere && bThere)
                {
                    m.phase = PhaseFighting;
                    m.startTick = now; // 战斗超时从开打算起
                    StartAttackStage(m, a, b, now);
                    GatherSpectators(map, m.spotPos, a, b);
                    var modeLabel = m.deathmatch ? "PPTE2_ArenaModeDeath".Translate() : "PPTE2_ArenaModeSpar".Translate();
                    Messages.Message("PPTE2_ArenaStartMsg".Translate(a.LabelShortCap, b.LabelShortCap, modeLabel),
                        new LookTargets(a, b), MessageTypeDefOf.NeutralEvent);
                }
                else if (now - m.startTick >= AssembleTimeoutTicks)
                {
                    // 走不到（门被锁/区域够不着等）：取消比赛
                    Messages.Message("PPTE2_ArenaAssembleFailMsg".Translate(a.LabelShortCap, b.LabelShortCap),
                        new LookTargets(a, b), MessageTypeDefOf.RejectInput);
                    StopMove(a); StopMove(b);
                    PptAnim.Stop(a); PptAnim.Stop(b);
                    current = null;
                }
                return;
            }

            bool aDown = a.Dead || a.Downed;
            bool bDown = b.Dead || b.Downed;

            // ---- 处决阶段：独立工作播放动画，命中帧才杀人 ----
            if (m.executing)
            {
                var attacker = m.executionAttackerId == m.aId ? a : b;
                var victim = attacker == a ? b : a;
                if (attacker == null || victim == null) { current = null; return; }
                if (victim.Dead)
                {
                    if (attacker.Dead) SettleDraw(a, b);
                    else Settle(mgr, attacker, victim);
                    return;
                }
                if (attacker.Dead || attacker.Downed)
                {
                    // 玩家/其他人制止了处决者：受害者翻盘；双方都倒则平局
                    if (victim.Dead || victim.Downed) SettleDraw(a, b);
                    else Settle(mgr, victim, attacker);
                    return;
                }
                if (now - m.executionStartTick > 3000) { SettleDraw(a, b); return; }
                if (attacker.jobs?.curJob?.def != ExecutionJobDef)
                {
                    if (now - m.lastExecutionAttemptTick < 120) return;
                    if (m.executionAttempts >= 4) { SettleDraw(a, b); return; }
                    m.executionAttempts++;
                    m.lastExecutionAttemptTick = now;
                    StartExecutionJob(attacker, victim, 0);
                }
                return;
            }

            if (now - m.startTick >= FightTimeoutTicks) { SettleDraw(a, b); return; } // 超时平局
            if (aDown && bDown) { SettleDraw(a, b); return; }                        // 双倒平局

            // 死斗/点到为止中一方真的被打死（不是倒地）时，直接按存活者胜结算；
            // 否则 StartExecution 会因为 victim.Dead 直接返回，比赛一直拖到超时。
            if (a.Dead || b.Dead)
            {
                var alive = a.Dead ? b : a;
                var dead = a.Dead ? a : b;
                if (alive.Dead || alive.Downed) SettleDraw(a, b);
                else Settle(mgr, alive, dead);
                return;
            }

            if (aDown || bDown)
            {
                var downed = aDown ? a : b;
                var standing = aDown ? b : a;

                if (m.deathmatch && !m.mercyKillRefusal)
                {
                    // 死斗：倒地不结束，转入处决动画（不再反复发 AttackMelee）
                    StartExecution(mgr, m, standing, downed, 0, false);
                    return;
                }

                if (m.mercyKillRefusal)
                {
                    // 关系好抗拒死斗：倒地即停，弹窗让玩家选——处死立威 or 放过
                    if (!m.mercyDialogShown)
                    {
                        m.mercyDialogShown = true;
                        StopAttack(standing); StopAttack(downed);
                        StopMove(standing); StopMove(downed);
                        ShowMercyKillDialog(mgr, standing, downed, m);
                    }
                    return;
                }

                bool standingLethal = standing == a ? m.aLethal : m.bLethal;
                if (standingLethal)
                {
                    // 下死手：处决工作先等 600 tick（期间预约败者，医生不能拖走），再播动画
                    StartExecution(mgr, m, standing, downed, LethalWindupTicks, true);
                    return;
                }

                // 正常点到为止：倒地即停，结算
                Settle(mgr, standing, downed);
                return;
            }

            // ---- 双方都站着：攻击/拉开轮换（仿文化 DLC 决斗） ----
            if (m.stage == StageAttack)
            {
                if (now >= m.stageEndTick) { StartMoveStage(m, a, b, map, now); return; }
                bool aAttacking = a.jobs?.curJob?.def == JobDefOf.AttackMelee;
                bool bAttacking = b.jobs?.curJob?.def == JobDefOf.AttackMelee;
                if (!aAttacking && !bAttacking) { StartMoveStage(m, a, b, map, now); return; }
                // 只有一方掉了攻击 job（被打断/够不着）时补一刀，不再每 60 tick 强行重发
                if (!aAttacking) KeepAttacking(a, b);
                if (!bAttacking) KeepAttacking(b, a);
                return;
            }

            if (m.stage == StageMove)
            {
                if (now >= m.stageEndTick) { StartAttackStage(m, a, b, now); return; }
                if (a.jobs?.curJob?.def != JobDefOf.Goto || !a.pather.MovingNow) StartCircleJob(m, a, b, map, now);
                if (b.jobs?.curJob?.def != JobDefOf.Goto || !b.pather.MovingNow) StartCircleJob(m, b, a, map, now);
                return;
            }
        }

        /// <summary>攻击阶段工作掉了：补一次挥砍（真正的补刀由处决工作负责）。</summary>
        private static void KeepAttacking(Pawn attacker, Pawn target)
        {
            if (attacker == null || attacker.Dead || attacker.Downed || target == null || target.Dead) return;
            var cur = attacker.jobs?.curJob;
            if (cur != null && cur.def == JobDefOf.AttackMelee) return;
            StartMelee(attacker, target, 1, false);
        }

        private static void StopAttack(Pawn p)
        {
            if (p == null || p.Dead || p.jobs?.curJob == null) return;
            if (p.jobs.curJob.def == JobDefOf.AttackMelee)
                p.jobs.EndCurrentJob(JobCondition.Succeeded, false);
        }

        /// <summary>结束斗兽的走位工作（原版 Goto 或旧版 ArenaCircle），避免比赛结束后还在绕圈。</summary>
        private static void StopMove(Pawn p)
        {
            if (p == null || p.Dead || p.jobs?.curJob == null) return;
            if (p.jobs.curJob.def == JobDefOf.Goto || p.jobs.curJob.def == CircleJobDef)
                p.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
        }

        /// <summary>开赛时招呼观众：附近够得着的囚犯走过来围观（牢里走不出来的不强拽）。</summary>
        private static void GatherSpectators(Map map, IntVec3 spotPos, Pawn a, Pawn b)
        {
            var prisoners = map.mapPawns.PrisonersOfColonySpawned;
            int gathered = 0;
            for (int i = 0; i < prisoners.Count && gathered < SpectatorMax; i++)
            {
                var p = prisoners[i];
                if (p == null || p == a || p == b || p.Dead || !p.Spawned) continue;
                if (p.Downed || p.InMentalState || p.InBed()) continue;
                if (p.Position.DistanceToSquared(spotPos) > SpectatorGatherRadius * SpectatorGatherRadius) continue;
                var cell = CellFinder.RandomClosewalkCellNear(spotPos, map, 7);
                if (!cell.IsValid) break;
                // 够不着斗兽点的（牢房门锁着/区域不含）不强拽，等比赛结束时在原地看结果拿娱乐
                if (!p.CanReach(cell, PathEndMode.OnCell, Danger.None)) continue;
                p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), null, false);
                gathered++;
            }
        }

        /// <summary>平局/中止：停手、消息、清场，无赔付。</summary>
        private static void SettleDraw(Pawn a, Pawn b)
        {
            StopAttack(a); StopAttack(b);
            StopMove(a); StopMove(b);
            StopExecution(a); StopExecution(b);
            PptAnim.Stop(a); PptAnim.Stop(b);
            Messages.Message("PPTE2_ArenaDrawMsg".Translate(a.LabelShortCap, b.LabelShortCap),
                new LookTargets(a, b), MessageTypeDefOf.NeutralEvent);
            current = null;
        }

        /// <summary>
        /// 正常结算：胜者掠夺输家全部正余额（关系好可能拒绝掠夺 → 弹窗让玩家强制转移或随他去），
        /// 双方思想、观众娱乐与心情、消息与飘字。
        /// </summary>
        private static void Settle(PrisonersPayToEat2Manager mgr, Pawn winner, Pawn loser)
        {
            var m = current;
            current = null;
            StopAttack(winner); StopAttack(loser);
            StopMove(winner); StopMove(loser);
            StopExecution(winner); StopExecution(loser);
            PptAnim.Stop(winner); PptAnim.Stop(loser);
            float plunder = Mathf.Max(0f, mgr.Balance(loser));
            var s = PrisonersPayToEat2Mod.Settings;

            bool goodTerms = !winner.Dead && !loser.Dead
                && (winner.relations?.OpinionOf(loser) ?? 0f) > 20f
                && (loser.relations?.OpinionOf(winner) ?? 0f) > 20f;
            // 关系好 · 抗命 3：赢了也不抢朋友的饭票
            if (goodTerms && plunder > 0.01f && Rand.Chance(RefusePlunderChance))
            {
                ShowRefusePlunderDialog(mgr, winner, loser, plunder);
            }
            else if (plunder > 0.01f)
            {
                TransferPlunder(mgr, winner, loser, plunder);
            }
            // 主办方额外奖励（默认 0 = 纯掠夺制；>0 时不受拒绝掠夺影响）
            if (!winner.Dead && s.arenaPurseTickets > 0f)
                mgr.AddTickets(winner, s.arenaPurseTickets);

            // 思想：胜者得意 / 败者沮丧（死者没有心情）
            GainThought(winner, "PPTE2_ArenaWinner", loser);
            if (!loser.Dead) GainThought(loser, "PPTE2_ArenaLoser", winner);
            // 观众：斗兽点 15 格内的囚犯与殖民者获得娱乐与心情（每场一次）
            if (m != null) GrantSpectatorJoy(m.spotPos, m.mapId);

            Messages.Message("PPTE2_ArenaWinMsg".Translate(winner.LabelShortCap, loser.LabelShortCap,
                    plunder.ToString("0.##"), PPTEName.Ticket),
                new LookTargets(winner), MessageTypeDefOf.PositiveEvent);
            if (s.logVerbose)
                Log.Message($"[PPTE2] arena settled: {winner.LabelShortCap} beat {loser.LabelShortCap}, plundered {plunder:0.##} tickets.");
        }

        /// <summary>掠夺转账（败者全部正余额 → 胜者；经 AddTickets 自动记账，胜者赃款先还借款）。</summary>
        private static void TransferPlunder(PrisonersPayToEat2Manager mgr, Pawn winner, Pawn loser, float amount)
        {
            mgr.AddTickets(loser, -amount);
            mgr.AddTickets(winner, amount);
            if (winner.Spawned)
                MoteMaker.ThrowText(winner.DrawPos, winner.Map, "+" + amount.ToString("0.##"), new Color(0.35f, 0.95f, 0.35f));
        }

        /// <summary>观众娱乐与心情：以斗兽点为圆心的 15 格内所有囚犯/殖民者。</summary>
        private static void GrantSpectatorJoy(IntVec3 center, int mapId)
        {
            var map = Find.Maps.Find(x => x != null && x.uniqueID == mapId);
            if (map == null) return;
            var thought = PrisonersPayToEat2Manager.GetThought("PPTE2_ArenaSpectator");
            var all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Dead || !p.Spawned) continue;
                if (p.Position.DistanceTo(center) > SpectatorRadius) continue;
                bool spectator = p.IsColonist || p.IsPrisonerOfColony || p.IsSlaveOfColony;
                if (!spectator) continue;
                if (thought != null) p.needs?.mood?.thoughts?.memories?.TryGainMemory(thought);
                if (p.needs?.joy != null)
                    p.needs.joy.CurLevel = Mathf.Min(1f, p.needs.joy.CurLevel + SpectatorJoyGain);
            }
        }

        private static void GainThought(Pawn pawn, string defName, Pawn other)
        {
            if (pawn == null || pawn.Dead) return;
            var def = PrisonersPayToEat2Manager.GetThought(defName);
            if (def != null)
                pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(def, other);
        }

        // ================= 抗命弹窗（关系好三种 / 处死共用） =================

        /// <summary>拒绝开打：处死其中一人立威，或放过他们（比赛取消，冷却已计）。</summary>
        private static void ShowRefuseFightDialog(Pawn organizer, Pawn a, Pawn b)
        {
            Find.WindowStack.Add(new Dialog_MessageBox(
                "PPTE2_ArenaRefuseFightText".Translate(a.LabelShortCap, b.LabelShortCap),
                "PPTE2_ArenaExecuteOne".Translate(),
                () => ShowExecuteChoiceDialog(organizer, a, b, null),
                "PPTE2_ArenaSpareThem".Translate(),
                null,
                "PPTE2_ArenaRefuseFightTitle".Translate(), true));
        }

        /// <summary>抗拒死斗：倒地暂停结算，处死其中一人强制结束，或放过按点到为止结算。</summary>
        private static void ShowMercyKillDialog(PrisonersPayToEat2Manager mgr, Pawn standing, Pawn downed, ActiveMatch m)
        {
            Find.WindowStack.Add(new Dialog_MessageBox(
                "PPTE2_ArenaRefuseKillText".Translate(standing.LabelShortCap, downed.LabelShortCap),
                "PPTE2_ArenaExecuteOne".Translate(),
                () => ShowExecuteChoiceDialog(null, standing, downed, m),
                "PPTE2_ArenaSpareThem".Translate(),
                () => { if (current == m) Settle(mgr, standing, downed); },
                "PPTE2_ArenaRefuseKillTitle".Translate(), true));
        }

        /// <summary>二级弹窗：处死谁（按钮 A/B 各是一名囚犯；关闭 = 视为放过）。</summary>
        private static void ShowExecuteChoiceDialog(Pawn organizer, Pawn a, Pawn b, ActiveMatch resumeMatch)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            Find.WindowStack.Add(new Dialog_MessageBox(
                "PPTE2_ArenaExecuteWhoText".Translate(),
                a.LabelShortCap,
                () => ExecuteAndResolve(organizer, a, b, resumeMatch),
                b.LabelShortCap,
                () => ExecuteAndResolve(organizer, b, a, resumeMatch),
                "PPTE2_ArenaExecuteWhoTitle".Translate(), true,
                null,
                // 右上角关闭 = 放过：死斗拒杀场景按点到为止结算；拒斗场景无事发生
                resumeMatch != null && mgr != null
                    ? () => { if (current == resumeMatch) Settle(mgr, a.Downed || a.Dead ? b : a, a.Downed || a.Dead ? a : b); }
                    : (System.Action)null));
        }

        /// <summary>处死一名囚犯（ExecutionUtility 原版处决路径，自带派系后果），另一人按胜负结算。</summary>
        private static void ExecuteAndResolve(Pawn organizer, Pawn condemned, Pawn survivor, ActiveMatch resumeMatch)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (condemned != null && !condemned.Dead)
            {
                // 玩家选“处死立威”后不直接杀人，而是把囚犯的互动模式切到原版“处决”，
                // 由典狱长按原版 JobDriver_Execute 走过去执行。
                condemned.guest?.SetExclusiveInteraction(PrisonerInteractionModeDefOf.Execution);
                Messages.Message("PPTE2_ArenaExecutedMsg".Translate(condemned.LabelShortCap),
                    new LookTargets(condemned), MessageTypeDefOf.NegativeEvent);
            }
            // 处死立威后：存活者视为胜者照常结算（拒斗场景 resumeMatch 为 null，无赛可结）
            if (resumeMatch != null && current == resumeMatch && mgr != null && survivor != null && !survivor.Dead)
                Settle(mgr, survivor, condemned);
            else if (current == resumeMatch)
                current = null;
        }

        /// <summary>拒绝掠夺：强制转移饭票，或随他去（余额不动）。</summary>
        private static void ShowRefusePlunderDialog(PrisonersPayToEat2Manager mgr, Pawn winner, Pawn loser, float plunder)
        {
            Find.WindowStack.Add(new Dialog_MessageBox(
                "PPTE2_ArenaRefusePlunderText".Translate(winner.LabelShortCap, loser.LabelShortCap,
                    plunder.ToString("0.##"), PPTEName.Ticket),
                "PPTE2_ArenaForceTransfer".Translate(),
                () => TransferPlunder(mgr, winner, loser, plunder),
                "PPTE2_ArenaLetItGo".Translate(),
                null,
                "PPTE2_ArenaRefusePlunderTitle".Translate()));
        }
    }
}
