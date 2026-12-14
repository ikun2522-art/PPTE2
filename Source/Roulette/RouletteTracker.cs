using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.5.1 轮盘赌：两名囚犯共用一把左轮，六个弹仓按顺序轮转。
    /// 附近有兴趣的囚犯会自主支持一方并下注；注单、弹仓和当前回合全部随存档保存。
    /// </summary>
    public static class RouletteTracker
    {
        private const int CheckStride = 60;
        private const int AssembleTimeoutTicks = 2500;
        private const int TurnTimeoutTicks = 2500;
        private const int WaitAfterArrivalTicks = 300;
        private const float ArriveRadius = 3f;
        private const int MaxSpectators = 12;

        // 反戈：每场最多一次，每个正常回合前约 5% 触发；瞄准过场约 5 秒。
        public const float BetrayalChancePerTurn = 0.05f;
        public const int BetrayalAimTicks = 300;
        private const int BetrayalActionTicks = 60;
        // 迟疑：每场最多一次；空枪后偶尔再对自己补一枪（每场最多一次）。
        private const float HesitationChance = 0.10f;
        private const float ExtraShotChance = 0.10f;
        // 玩家没在过场里做选择时，过场结束后再等这么久就按"放任"处理（防读档后卡死）。
        private const int BetrayalResolveGraceTicks = 120;
        // 反戈社交斗殴的最长持续时间；超过仍未分胜负就作废退款。
        private const int BrawlTimeoutTicks = 3000;

        private static ThingDef revolverDef;
        private static ThingDef rouletteTableDef;
        private static JobDef turnJobDef;
        private static JobDef seatJobDef;
        private static JobDef watchJobDef;
        private static JobDef betrayalAimJobDef;
        private static LetterDef betrayalLetterDef;
        private static LetterDef betrayalDispositionLetterDef;

        public static bool MatchInProgress => PrisonersPayToEat2Manager.Current?.rouletteMatch != null;
        public static RouletteMatch Match => PrisonersPayToEat2Manager.Current?.rouletteMatch;

        public static JobDef TurnJobDef =>
            turnJobDef ?? (turnJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_RouletteTurn"));
        public static JobDef SeatJobDef =>
            seatJobDef ?? (seatJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_RouletteSeat"));
        public static JobDef WatchJobDef =>
            watchJobDef ?? (watchJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_WatchRoulette"));
        public static JobDef BetrayalAimJobDef =>
            betrayalAimJobDef ?? (betrayalAimJobDef = DefDatabase<JobDef>.GetNamedSilentFail("PPTE2_RouletteAimBetrayal"));
        public static LetterDef BetrayalLetterDef =>
            betrayalLetterDef ?? (betrayalLetterDef = DefDatabase<LetterDef>.GetNamedSilentFail("PPTE2_RouletteBetrayalLetter"));
        public static LetterDef BetrayalDispositionLetterDef =>
            betrayalDispositionLetterDef ?? (betrayalDispositionLetterDef = DefDatabase<LetterDef>.GetNamedSilentFail("PPTE2_RouletteBetrayalDisposition"));

        public static ThingDef RevolverDef =>
            revolverDef ?? (revolverDef = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_Revolver"));
        public static ThingDef RouletteTableDef =>
            rouletteTableDef ?? (rouletteTableDef = DefDatabase<ThingDef>.GetNamedSilentFail("PPTE2_RouletteTable"));

        public static Thing FindRouletteTable(Map map, IntVec3 near, float radius)
        {
            if (map == null) return null;
            var def = RouletteTableDef;
            if (def == null) return null;
            var things = map.listerThings.ThingsOfDef(def);
            Thing best = null;
            float bestDist = radius * radius;
            for (int i = 0; i < things.Count; i++)
            {
                var t = things[i];
                if (t == null || t.Destroyed || !t.Spawned) continue;
                float d = t.Position.DistanceToSquared(near);
                if (d > bestDist) continue;
                bestDist = d;
                best = t;
            }
            return best;
        }

        public static string IneligibilityKey(Pawn p, int now)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableRoulette) return "PPTE2_RouletteNA_Disabled";
            if (p == null || p.Dead || !p.Spawned || !p.IsPrisonerOfColony) return "PPTE2_RouletteNA_Generic";
            if (p.Downed || !p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                || !p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)) return "PPTE2_RouletteNA_Incapable";
            if (p.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(p)) return "PPTE2_RouletteNA_Mental";
            if (p.equipment?.Primary != null) return "PPTE2_RouletteNA_Armed";
            if (MatchInProgress || ArenaFightTracker.FightInProgress) return "PPTE2_RouletteNA_InProgress";
            int cooldown = Mathf.RoundToInt(Mathf.Max(0f, s.rouletteCooldownHours) * 2500f);
            int last = PrisonersPayToEat2Manager.Current?.DataFor(p)?.lastRouletteTick ?? -1;
            if (last >= 0 && now - last < cooldown) return "PPTE2_RouletteNA_Cooldown";
            return null;
        }

        /// <summary>
        /// 从轮盘赌桌开局：两名囚犯走到桌子两侧的凳子入座，枪留在桌面容器里，
        /// 由当前回合的囚犯自己取枪。
        /// </summary>
        public static bool TryStartAtTable(Pawn organizer, Pawn a, Pawn b, int bullets, Thing table)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            if (mgr == null || s == null || MatchInProgress || ArenaFightTracker.FightInProgress) return false;
            int now = Find.TickManager.TicksGame;
            if (a == null || b == null || a == b || a.Map != b.Map || table == null || table.Destroyed) return false;
            if (IneligibilityKey(a, now) != null || IneligibilityKey(b, now) != null) return false;

            var gun = (table as Building_RouletteTable)?.Gun;
            if (gun == null || gun.Destroyed)
            {
                Messages.Message("PPTE2_RouletteNeedGun".Translate(), table, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (!FindTableSeats(table, out var seatA, out var seatB))
            {
                Messages.Message("PPTE2_RouletteNeedSeats".Translate(), table, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (!a.CanReach(seatA, PathEndMode.OnCell, Danger.None)
                || !b.CanReach(seatB, PathEndMode.OnCell, Danger.None)
                || !a.CanReserveSittableOrSpot(seatA)
                || !b.CanReserveSittableOrSpot(seatB))
            {
                Messages.Message("PPTE2_RouletteCannotStart".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            bullets = Mathf.Clamp(bullets, 1, 5);
            var match = new RouletteMatch
            {
                a = a,
                b = b,
                organizer = organizer,
                gun = gun,
                table = table,
                seatA = seatA,
                seatB = seatB,
                mapId = a.Map.uniqueID,
                spotPos = table.Position,
                phase = 0,
                startTick = now,
                bulletCount = bullets,
                purse = Mathf.Max(0f, s.roulettePursePerBullet) * bullets,
                current = Rand.Bool ? a : b
            };
            for (int i = 0; i < 6; i++) match.chambers.Add(i < bullets);
            for (int i = match.chambers.Count - 1; i > 0; i--)
            {
                int j = Rand.Range(0, i + 1);
                bool tmp = match.chambers[i];
                match.chambers[i] = match.chambers[j];
                match.chambers[j] = tmp;
            }

            mgr.rouletteMatch = match;
            mgr.DataFor(a).lastRouletteTick = now;
            mgr.DataFor(b).lastRouletteTick = now;

            StartSeatGoto(a, seatA);
            StartSeatGoto(b, seatB);
            InviteSpectators(match, now);
            Messages.Message("PPTE2_RouletteAssemblingMsg".Translate(a.LabelShortCap, b.LabelShortCap,
                match.bulletCount, match.purse.ToString("0.##"), PPTEName.Ticket),
                new LookTargets(a, b), MessageTypeDefOf.NeutralEvent);
            return true;
        }

        private static void StartSeatGoto(Pawn pawn, IntVec3 seat)
        {
            if (pawn?.jobs == null) return;
            var def = SeatJobDef;
            if (def != null)
            {
                pawn.jobs.StartJob(JobMaker.MakeJob(def, Match?.table, seat), JobCondition.InterruptForced);
                return;
            }
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, seat), JobCondition.InterruptForced);
        }

        public static bool IsSeatJobValid(Pawn p)
        {
            var m = Match;
            return m != null && m.phase != 2 && p != null && !p.Dead && (p == m.a || p == m.b);
        }

        /// <summary>找出桌子两侧成对的可坐建筑（凳子/椅子），要求分居桌子两边。</summary>
        private static bool FindTableSeats(Thing table, out IntVec3 seatA, out IntVec3 seatB)
        {
            seatA = seatB = IntVec3.Invalid;
            var map = table?.Map;
            if (map == null) return false;
            var rect = table.OccupiedRect();
            var seats = new List<IntVec3>();
            foreach (var cell in rect.ExpandedBy(1))
            {
                if (rect.Contains(cell)) continue;
                var edifice = cell.GetEdifice(map) as Building;
                if (edifice?.def?.building == null || !edifice.def.building.isSittable) continue;
                if (cell.GetFirstPawn(map) != null) continue;
                if (map.reservationManager.IsReserved(new LocalTargetInfo(cell))) continue;
                if (map.reservationManager.IsReserved(new LocalTargetInfo(edifice))) continue;
                seats.Add(cell);
            }
            float best = -1f;
            for (int i = 0; i < seats.Count; i++)
                for (int j = i + 1; j < seats.Count; j++)
                {
                    float d = seats[i].DistanceToSquared(seats[j]);
                    if (d <= best) continue;
                    best = d;
                    seatA = seats[i];
                    seatB = seats[j];
                }
            return best >= 4f;
        }

        /// <summary>回合开始时从桌面容器取枪；枪不在桌面（例如补枪连任）时也接受已经拿在手里的枪。</summary>
        public static bool TakeGunForTurn(Pawn pawn, RouletteMatch match)
        {
            if (pawn?.equipment == null || match?.gun == null || match.gun.Destroyed) return false;
            var gun = match.gun;
            if (pawn.equipment.Primary == gun) return true;
            if (pawn.equipment.Primary != null) return false;
            if (match.table != null && !match.table.Spawned) return false;
            if (match.table != null && !match.table.Destroyed
                && !pawn.CanReach(match.table, PathEndMode.ClosestTouch, Danger.None)) return false;
            if (gun.ParentHolder is CompThingContainer comp)
            {
                if (comp.ContainedThing != gun) return false;
                comp.innerContainer.Remove(gun);
            }
            else if (gun.Spawned)
            {
                gun.DeSpawn();
            }
            else if (gun.ParentHolder != null)
            {
                return false;
            }
            pawn.equipment.AddEquipment((ThingWithComps)gun);
            return pawn.equipment.Primary == gun;
        }

        /// <summary>空枪后把枪放回桌面；桌子没了才掉在地上。</summary>
        public static void ReturnGunToTable(Pawn pawn, RouletteMatch match)
        {
            var gun = match?.gun;
            if (gun == null || gun.Destroyed) return;
            if (pawn?.equipment?.Primary == gun) pawn.equipment.Remove((ThingWithComps)gun);
            if (gun.Spawned || gun.ParentHolder != null) return;
            var comp = match.table?.TryGetComp<CompThingContainer>();
            if (comp != null && comp.Empty)
            {
                comp.innerContainer.TryAdd(gun);
                if (comp.ContainedThing == gun) return;
            }
            var map = match.table?.Map ?? pawn?.Map;
            if (map != null && gun.ParentHolder == null)
                GenPlace.TryPlaceThing(gun, match.table?.Position ?? pawn.Position, map, ThingPlaceMode.Near, out _);
        }

        private static bool EquipGun(Pawn pawn, RouletteMatch match)
        {
            if (pawn?.equipment == null || match?.gun == null || match.gun.Destroyed) return false;
            var gun = match.gun;
            if (pawn.equipment.Primary == gun) return true;
            if (pawn.equipment.Primary != null) return false;
            if (gun.ParentHolder is CompThingContainer comp)
            {
                if (comp.ContainedThing != gun) return false;
                comp.innerContainer.Remove(gun);
            }
            else if (gun.Spawned)
            {
                gun.DeSpawn();
            }
            else if (gun.ParentHolder != null)
            {
                return false;
            }
            pawn.equipment.AddEquipment((ThingWithComps)gun);
            return pawn.equipment.Primary == gun;
        }

        private static void MoveGunTo(Pawn pawn, RouletteMatch match)
        {
            var gun = match?.gun;
            if (gun == null || gun.Destroyed || pawn == null) return;
            if (match.a?.equipment?.Primary == gun) match.a.equipment.Remove((ThingWithComps)gun);
            else if (match.b?.equipment?.Primary == gun) match.b.equipment.Remove((ThingWithComps)gun);
            else if (match.organizer?.equipment?.Primary == gun) match.organizer.equipment.Remove((ThingWithComps)gun);
            EquipGun(pawn, match);
        }

        /// <summary>比赛结束/取消：把枪收回桌面容器；桌子没了才留在/落到地上。</summary>
        private static void DropGun(RouletteMatch match, Map map)
        {
            var gun = match?.gun;
            if (gun == null || gun.Destroyed) return;
            if (match.a?.equipment?.Primary == gun) match.a.equipment.Remove((ThingWithComps)gun);
            if (match.b?.equipment?.Primary == gun) match.b.equipment.Remove((ThingWithComps)gun);
            if (match.organizer?.equipment?.Primary == gun) match.organizer.equipment.Remove((ThingWithComps)gun);

            var comp = match.table?.TryGetComp<CompThingContainer>();
            if (comp != null)
            {
                if (gun.ParentHolder is CompThingContainer) return;
                if (!comp.Empty && comp.ContainedThing != gun) return;
                if (gun.Spawned) gun.DeSpawn();
                else if (gun.ParentHolder != null) return;
                comp.innerContainer.TryAdd(gun);
                if (comp.ContainedThing == gun) return;
            }
            if (gun.Spawned) return;
            if (map != null && gun.ParentHolder == null)
                GenPlace.TryPlaceThing(gun, match.table?.Position ?? match.spotPos, map, ThingPlaceMode.Near, out _);
        }

        /// <summary>反戈"打落枪"专用：枪掉到桌边地上，而不是回到桌面。</summary>
        private static void KnockGunToGround(RouletteMatch match, Map map)
        {
            var gun = match?.gun;
            if (gun == null || gun.Destroyed) return;
            if (match.a?.equipment?.Primary == gun) match.a.equipment.Remove((ThingWithComps)gun);
            if (match.b?.equipment?.Primary == gun) match.b.equipment.Remove((ThingWithComps)gun);
            if (match.organizer?.equipment?.Primary == gun) match.organizer.equipment.Remove((ThingWithComps)gun);
            if (gun.ParentHolder is CompThingContainer comp)
            {
                if (comp.ContainedThing == gun) comp.innerContainer.Remove(gun);
            }
            if (!gun.Spawned && map != null && gun.ParentHolder == null)
                GenPlace.TryPlaceThing(gun, match.spotPos, map, ThingPlaceMode.Near, out _);
        }

        // ================= 自愿观众与下注 =================

        private static void InviteSpectators(RouletteMatch match, int now)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            var mgr = PrisonersPayToEat2Manager.Current;
            var map = match.a?.Map;
            if (map == null) return;
            var prisoners = map.mapPawns.PrisonersOfColonySpawned;
            for (int i = 0; i < prisoners.Count && match.watchers.Count < MaxSpectators; i++)
            {
                var p = prisoners[i];
                if (p == null || p == match.a || p == match.b || p.Dead || p.Downed || p.InMentalState || p.InBed()) continue;
                if (Harmony_Ingest.InPrisonBreak(p) || p.Position.DistanceToSquared(match.spotPos) > 30f * 30f) continue;
                if (!p.CanReach(match.table, PathEndMode.Touch, Danger.None)) continue;

                float interest = 0.06f;
                if (HasGamblingTrait(p)) interest += 0.65f;
                if (HasTrait(p, "Greedy")) interest += 0.25f;
                if (HasTrait(p, "Bloodlust")) interest += 0.20f;
                if (HasTrait(p, "Psychopath")) interest += 0.10f;
                if (p.needs?.joy != null && p.needs.joy.CurLevel < 0.35f) interest += 0.12f;
                float opinionA = p.relations?.OpinionOf(match.a) ?? 0f;
                float opinionB = p.relations?.OpinionOf(match.b) ?? 0f;
                interest += Mathf.Max(0f, Mathf.Max(opinionA, opinionB)) * 0.002f;
                interest = Mathf.Clamp(interest, 0.05f, 0.9f);
                if (!Rand.Chance(interest)) continue;

                var supported = opinionA > opinionB ? match.a : opinionB > opinionA ? match.b : (Rand.Bool ? match.a : match.b);
                float riskable = mgr.Balance(p) - Mathf.Max(0f, s.rouletteBetReserve);
                if (riskable >= 0.01f)
                {
                    float fraction = Mathf.Lerp(0.03f, Mathf.Clamp01(s.rouletteMaxBetFraction), interest) * Rand.Range(0.5f, 1.15f);
                    float amount = Mathf.Round(Mathf.Min(riskable, riskable * fraction) * 100f) / 100f;
                    if (amount >= 0.01f)
                    {
                        mgr.AddTickets(p, -amount);
                        match.bets.Add(new RouletteBet { bettor = p, supported = supported, amount = amount });
                        if (p.Spawned)
                            MoteMaker.ThrowText(p.DrawPos, p.Map,
                                "PPTE2_RouletteBetMote".Translate(amount.ToString("0.##"), supported.LabelShortCap), Color.yellow);
                    }
                }
                match.watchers.Add(p);
                StartWatchJob(p, match);
            }
        }

        private static bool HasTrait(Pawn p, string defName)
        {
            var def = DefDatabase<TraitDef>.GetNamedSilentFail(defName);
            return def != null && p.story?.traits?.HasTrait(def) == true;
        }

        private static bool HasGamblingTrait(Pawn p)
        {
            foreach (var tr in p.story?.traits?.allTraits ?? new List<Trait>())
                if (tr.def?.defName != null && tr.def.defName.ToLowerInvariant().Contains("gambl")) return true;
            return false;
        }

        private static void StartWatchJob(Pawn p, RouletteMatch match)
        {
            var def = WatchJobDef;
            if (def == null || p?.jobs == null || p.Dead || p.Map == null) return;
            if (p.jobs.curJob?.def == def) return;
            var cell = CellFinder.RandomClosewalkCellNear(match.spotPos, p.Map, 4);
            if (!cell.IsValid) return;
            p.jobs.StartJob(JobMaker.MakeJob(def, cell), JobCondition.InterruptForced);
        }

        // ================= 巡检 =================

        public static void Tick()
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var m = mgr?.rouletteMatch;
            if (m == null) return;
            int now = Find.TickManager.TicksGame;
            // 实弹死亡必须每 tick 在顶层处理，不能等到 60 tick 巡检：
            // 死亡若发生在 job 的 finish action 内会回收当前 job，引发 Toil.Cleanup 空引用。
            if (m.pendingDeathPawnId >= 0) TickPendingDeath(m, m.pendingDeathPawnId);
            if (now % CheckStride != 0) return;
            var map = Find.Maps.Find(x => x != null && x.uniqueID == m.mapId);
            // 反戈后的社交斗殴有自己的收场条件（倒地/死亡），不能被常规"倒地即取消"截胡。
            if (m.phase == 4)
            {
                TickBrawl(mgr, m, map, now);
                return;
            }
            if (map == null || m.a == null || m.b == null || m.current == null || m.gun == null
                || m.gun.Destroyed || m.table == null || m.table.Destroyed || !m.table.Spawned)
            {
                Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?"));
                return;
            }
            if (m.a.Dead && m.b.Dead)
            {
                Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?"));
                return;
            }
            if (m.a.Dead && !m.b.Dead) { Settle(mgr, m, map, m.b, m.a, 0f); return; }
            if (m.b.Dead && !m.a.Dead) { Settle(mgr, m, map, m.a, m.b, 0f); return; }
            if ((!m.a.IsPrisonerOfColony || !m.b.IsPrisonerOfColony)) { Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?")); return; }
            if ((!m.a.Dead && (m.a.Downed || m.a.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(m.a)))
                || (!m.b.Dead && (m.b.Downed || m.b.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(m.b))))
            {
                Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?"));
                return;
            }

            if (m.phase == 0)
            {
                bool atA = m.a.Position == m.seatA;
                bool atB = m.b.Position == m.seatB;
                if (atA && atB)
                {
                    if (m.assembleArrivedTick < 0) m.assembleArrivedTick = now;
                    if (now - m.assembleArrivedTick >= WaitAfterArrivalTicks)
                    {
                        m.phase = 1;
                        Messages.Message("PPTE2_RouletteStartMsg".Translate(m.a.LabelShortCap, m.b.LabelShortCap,
                            m.current.LabelShortCap), new LookTargets(m.a, m.b), MessageTypeDefOf.NeutralEvent);
                        StartTurn(m, now);
                    }
                }
                else if (now - m.startTick > AssembleTimeoutTicks)
                {
                    Cancel(mgr, m, map, "PPTE2_RouletteCancelUnreachable".Translate(m.a.LabelShortCap, m.b.LabelShortCap));
                }
                else
                {
                    m.assembleArrivedTick = -1;
                    EnsureSeatJob(m.a, m.seatA, m);
                    EnsureSeatJob(m.b, m.seatB, m);
                }
                return;
            }

            if (m.phase == 1)
            {
                if (m.current == null || m.current.Dead) return;
                if (m.lastShotTick >= 0 && now - m.lastShotTick > TurnTimeoutTicks)
                {
                    Cancel(mgr, m, map, "PPTE2_RouletteCancelUnreachable".Translate(m.a.LabelShortCap, m.b.LabelShortCap));
                    return;
                }
                var other = m.current == m.a ? m.b : m.a;
                EnsureSeatJob(other, other == m.a ? m.seatA : m.seatB, m);
                if (TurnJobDef != null && m.current.jobs?.curJob?.def != TurnJobDef) StartTurn(m, now);
                return;
            }

            if (m.phase == 3)
            {
                if (m.betrayalPawn == null || m.betrayalTarget == null
                    || m.betrayalPawn.Dead || m.betrayalTarget.Dead
                    || !m.betrayalPawn.IsPrisonerOfColony || !m.betrayalTarget.IsPrisonerOfColony)
                {
                    Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?"));
                    return;
                }
                // 读档后工作丢了就重新挂上；已选择"阻止"则不再补挂。
                if (m.betrayalChoice != 1 && !m.betrayalAimDone
                    && m.betrayalPawn.jobs?.curJob?.def != BetrayalAimJobDef)
                    StartBetrayalAimJob(m);
                // 瞄准 work 因意外没有走到最后一步时的兜底：过场时间已到就按放任结算。
                if (!m.betrayalAimDone && now - m.betrayalStartTick >= BetrayalAimTicks + BetrayalResolveGraceTicks)
                    m.betrayalAimDone = true;
                if (m.betrayalAimDone && m.betrayalChoice != 1)
                {
                    // 反击动作先演一小段，再真正结算（见 ResolveBetrayal）。
                    if (m.betrayalResolveTick >= 0 && now < m.betrayalResolveTick) return;
                    ResolveBetrayal(mgr, m);
                }
            }
        }

        /// <summary>
        /// 在 GameComponentTick 顶层执行实弹致死。不能放在回合 job 的 finish action 里：
        /// 当前 pawn 死亡会把正在清理的 job 回收成 Job_-1，Toil.Cleanup 随后空引用。
        /// </summary>
        private static void TickPendingDeath(RouletteMatch m, int pawnId)
        {
            m.pendingDeathPawnId = -1;
            var victim = PrisonersPayToEat2Manager.FindPawnByIdAllowDead(pawnId);
            if (victim == null || victim.Dead) return;
            var instigator = victim == m.a ? m.b : m.a;
            KillPawn(victim, instigator, m.gun);
        }

        private static void EnsureSeatJob(Pawn pawn, IntVec3 seat, RouletteMatch m)
        {
            if (pawn?.jobs == null || pawn.Dead || m?.table == null) return;
            var def = SeatJobDef;
            if (def == null) return;
            if (pawn.jobs.curJob?.def == def) return;
            pawn.jobs.StartJob(JobMaker.MakeJob(def, m.table, seat), JobCondition.InterruptForced);
        }

        private static void StartTurn(RouletteMatch m, int now)
        {
            var other = m.current == m.a ? m.b : m.a;
            var def = TurnJobDef;
            if (def == null) return;
            m.turnHesitation = !m.hesitationUsed && Rand.Chance(HesitationChance);
            if (m.turnHesitation) m.hesitationUsed = true;
            m.turnOutcome = (int)RouletteTurnOutcome.None;
            var seat = m.current == m.a ? m.seatA : m.seatB;
            // 枪留在桌面上，由回合工作自己取；这样读档/打断后枪的位置始终可恢复。
            m.current.jobs.StartJob(JobMaker.MakeJob(def, m.table, seat, other), JobCondition.InterruptForced);
            m.lastShotTick = now;
        }

        public static bool IsTurnJobValid(Pawn p)
        {
            var m = Match;
            return m != null && m.phase == 1 && m.current == p && p != null && !p.Dead
                   && m.table != null && m.table.Spawned && m.gun != null && !m.gun.Destroyed;
        }

        /// <summary>回合动画走到扣扳机时调用：定下这一枪的结果（可能触发反戈/补枪）。</summary>
        public static RouletteTurnOutcome PrepareTurn(Pawn shooter)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var m = mgr?.rouletteMatch;
            if (m == null || m.phase != 1 || m.current != shooter) return RouletteTurnOutcome.None;
            var other = shooter == m.a ? m.b : m.a;
            // 小概率：枪口还没对准自己，先转向对手。每场最多一次，触发后走独立的可干预阶段。
            if (!m.betrayalTriggered && Rand.Chance(BetrayalChancePerTurn))
            {
                m.turnOutcome = (int)RouletteTurnOutcome.Betrayal;
                StartBetrayal(m, shooter, other);
                return RouletteTurnOutcome.Betrayal;
            }

            bool live = m.chamberIndex >= 0 && m.chamberIndex < m.chambers.Count && m.chambers[m.chamberIndex];
            if (live)
            {
                m.turnOutcome = (int)RouletteTurnOutcome.Live;
                return RouletteTurnOutcome.Live;
            }

            // 空枪后小概率再对自己补一枪：先把弹仓推进一格，第二枪可能仍是空枪，也可能正好实弹。
            if (!m.extraShotUsed && Rand.Chance(ExtraShotChance))
            {
                m.extraShotUsed = true;
                AdvanceChamber(m);
                bool secondLive = m.chamberIndex >= 0 && m.chamberIndex < m.chambers.Count
                                  && m.chambers[m.chamberIndex];
                m.turnOutcome = (int)(secondLive ? RouletteTurnOutcome.ExtraLive : RouletteTurnOutcome.ExtraClick);
                return secondLive ? RouletteTurnOutcome.ExtraLive : RouletteTurnOutcome.ExtraClick;
            }

            m.turnOutcome = (int)RouletteTurnOutcome.Click;
            return RouletteTurnOutcome.Click;
        }

        /// <summary>动画结束后真正结算：实弹死亡、空枪换人；补枪则连开两仓。</summary>
        public static void ApplyTurnOutcome(Pawn shooter)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var m = mgr?.rouletteMatch;
            if (m == null || m.phase != 1 || m.current != shooter) return;
            var outcome = (RouletteTurnOutcome)m.turnOutcome;
            m.turnOutcome = (int)RouletteTurnOutcome.None;
            if (outcome == RouletteTurnOutcome.None || outcome == RouletteTurnOutcome.Betrayal) return;

            var map = Find.Maps.Find(x => x != null && x.uniqueID == m.mapId);
            var other = shooter == m.a ? m.b : m.a;
            int chamberNo = Mathf.Clamp(m.chamberIndex, 0, Mathf.Max(0, m.chambers.Count - 1)) + 1;

            if (outcome == RouletteTurnOutcome.Live || outcome == RouletteTurnOutcome.ExtraLive)
            {
                m.phase = 2;
                string key = outcome == RouletteTurnOutcome.ExtraLive
                    ? "PPTE2_RouletteExtraShotMsg" : "PPTE2_RouletteShotMsg";
                Messages.Message(key.Translate(shooter.LabelShortCap, chamberNo),
                    shooter, MessageTypeDefOf.NegativeEvent);
                DropGun(m, map);
                // 不在回合 job 的 finish action 里直接杀人：Pawn.Kill 会回收当前 job，
                // 随后 JobDriver.TryActuallyStartNextToil 继续清理已回收 job，抛 Toil.Cleanup 空引用。
                m.pendingDeathPawnId = shooter.thingIDNumber;
                m.phase = 2;
                return;
            }

            string clickKey = outcome == RouletteTurnOutcome.ExtraClick
                ? "PPTE2_RouletteExtraClickMsg" : "PPTE2_RouletteClickMsg";
            Messages.Message(clickKey.Translate(shooter.LabelShortCap, chamberNo),
                shooter, MessageTypeDefOf.NeutralEvent);
            AdvanceChamber(m);
            m.current = other;
            m.lastShotTick = Find.TickManager.TicksGame;
        }

        /// <summary>弹仓推进一格；六仓打空就重新装填并洗仓。</summary>
        private static void AdvanceChamber(RouletteMatch m)
        {
            if (m == null) return;
            m.chamberIndex++;
            if (m.chamberIndex >= 0 && m.chamberIndex < m.chambers.Count) return;

            m.chamberIndex = 0;
            for (int i = 0; i < m.chambers.Count; i++) m.chambers[i] = i < m.bulletCount;
            for (int i = m.chambers.Count - 1; i > 0; i--)
            {
                int j = Rand.Range(0, i + 1);
                bool tmp = m.chambers[i];
                m.chambers[i] = m.chambers[j];
                m.chambers[j] = tmp;
            }
            Messages.Message("PPTE2_RouletteReloadMsg".Translate(m.bulletCount),
                new LookTargets(m.a, m.b), MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>实弹枪口火光与枪声；动画层只负责姿势，这里负责声音和闪光。</summary>
        public static void PlayShotFx(Pawn pawn, Thing gun)
        {
            if (pawn?.Map == null) return;
            DefDatabase<SoundDef>.GetNamedSilentFail("GunShotA")?.PlayOneShot(pawn);
            FleckMaker.Static(pawn.DrawPos + new Vector3(0f, 0.72f, 0f), pawn.Map, FleckDefOf.ShotFlash);
        }

        public static bool ShouldWatch(Pawn p)
        {
            var m = Match;
            return m != null && (m.phase < 2 || m.phase == 3 || m.phase == 4) && p != null && !p.Dead && p.Map?.uniqueID == m.mapId
                   && (m.watchers.Contains(p) || (p != m.current && (p == m.a || p == m.b)));
        }

        // ================= 反戈（玩家可阻止的失控过场） =================

        public static bool IsBetrayalAimJobValid(Pawn p)
        {
            var m = Match;
            return m != null && m.phase == 3 && m.betrayalPawn == p && p != null && !p.Dead;
        }

        /// <summary>瞄准工作开始时调用：设置只举枪、不携带 Verb 的瞄准姿势。</summary>
        public static void SetBetrayalAimStance(Pawn pawn, TargetIndex targetIndex)
        {
            var m = Match;
            if (m == null || m.phase != 3 || m.betrayalPawn != pawn || pawn.stances == null) return;
            var target = pawn.CurJob?.GetTarget(targetIndex) ?? LocalTargetInfo.Invalid;
            if (!target.IsValid) return;
            pawn.stances.SetStance(new Stance_RouletteAim(BetrayalAimTicks, target));
        }

        private static void StartBetrayal(RouletteMatch m, Pawn shooter, Pawn other)
        {
            m.betrayalTriggered = true;
            m.phase = 3;
            m.betrayalPawn = shooter;
            m.betrayalTarget = other;
            m.betrayalStartTick = Find.TickManager.TicksGame;
            m.betrayalChoice = 0;
            m.betrayalAimDone = false;
            m.betrayalLiveRound = m.chamberIndex >= 0 && m.chamberIndex < m.chambers.Count
                                  && m.chambers[m.chamberIndex];

            // 对手能不能在枪口下抢先反应：近战等级和双手可用性决定概率。
            float reaction = 0.15f;
            var melee = other.skills?.GetSkill(SkillDefOf.Melee);
            if (melee != null) reaction += melee.Level * 0.02f;
            if (other.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) == true) reaction += 0.15f;
            reaction = Mathf.Clamp(reaction, 0.1f, 0.6f);
            // 1 抢枪回射 / 2 打落枪后动手 / 3 违规者先开枪。触发时定死，读档不重抽。
            m.betrayalBranch = Rand.Chance(reaction) ? (Rand.Bool ? 1 : 2) : 3;

            // 不在当前回合 job 的 initAction 里强制换工作（避免重入），由 Tick 的 phase 3
            // 分支在下一个 60 tick 检查点挂上瞄准工作；信封已经先发出。
            Messages.Message("PPTE2_RouletteBetrayalWarnMsg".Translate(shooter.LabelShortCap, other.LabelShortCap),
                new LookTargets(shooter, other), MessageTypeDefOf.NegativeEvent);
            SendBetrayalLetter(m);
        }

        private static void StartBetrayalAimJob(RouletteMatch m)
        {
            var pawn = m.betrayalPawn;
            var target = m.betrayalTarget;
            var def = BetrayalAimJobDef;
            if (pawn?.jobs == null || target == null || def == null) return;
            pawn.jobs.StartJob(JobMaker.MakeJob(def, target), JobCondition.InterruptForced);
        }

        private static void SendBetrayalLetter(RouletteMatch m)
        {
            var def = BetrayalLetterDef;
            if (def == null) return;
            var letter = LetterMaker.MakeLetter(
                "PPTE2_RouletteBetrayalLetterLabel".Translate(),
                "PPTE2_RouletteBetrayalLetterText".Translate(
                    m.betrayalPawn.LabelShortCap, m.betrayalTarget.LabelShortCap),
                def, new LookTargets(m.betrayalPawn, m.betrayalTarget)) as Letter_RouletteBetrayal;
            if (letter == null) return;
            letter.betrayer = m.betrayalPawn;
            letter.startTick = m.betrayalStartTick;
            Find.LetterStack.ReceiveLetter(letter);
        }

        /// <summary>信封按钮：阻止（结束比赛、退款、交玩家处置）或放任（继续过场并结算分支）。</summary>
        public static void ChooseBetrayal(Pawn betrayer, int startTick, bool stop)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var m = mgr?.rouletteMatch;
            if (m == null || m.phase != 3 || m.betrayalPawn != betrayer || m.betrayalStartTick != startTick) return;
            if (m.betrayalChoice != 0) return;
            m.betrayalChoice = stop ? 1 : 2;
            if (stop)
            {
                var map = Find.Maps.Find(x => x != null && x.uniqueID == m.mapId);
                var pawn = m.betrayalPawn;
                EndBetrayedMatch(mgr, m, map);
                Messages.Message("PPTE2_RouletteBetrayalStoppedMsg".Translate(pawn.LabelShortCap),
                    pawn, MessageTypeDefOf.NeutralEvent);
                if (pawn != null && !pawn.Dead) SendDispositionLetter(pawn, m.organizer);
                return;
            }
            if (m.betrayalAimDone) ResolveBetrayal(mgr, m);
        }

        /// <summary>瞄准工作结束：玩家没点信封就按放任继续。</summary>
        public static void OnBetrayalAimDone(Pawn pawn)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            var m = mgr?.rouletteMatch;
            if (m == null || m.phase != 3 || m.betrayalPawn != pawn) return;
            m.betrayalAimDone = true;
            if (m.betrayalChoice == 0) m.betrayalChoice = 2;
            if (m.betrayalChoice == 2) ResolveBetrayal(mgr, m);
        }

        /// <summary>
        /// 先让反戈动作演一小段（抢枪/打落/殴打/补枪），再真正结算；
        /// 延迟期间由 Tick 的 phase 3 分支等待，存档后也能继续。
        /// </summary>
        private static void ResolveBetrayal(PrisonersPayToEat2Manager mgr, RouletteMatch m)
        {
            if (mgr == null || m == null || mgr.rouletteMatch != m || m.phase != 3) return;
            var map = Find.Maps.Find(x => x != null && x.uniqueID == m.mapId);
            var betrayer = m.betrayalPawn;
            var target = m.betrayalTarget;
            if (map == null || betrayer == null || target == null)
            {
                Cancel(mgr, m, map, "PPTE2_RouletteCancelledMsg".Translate("?"));
                return;
            }

            if (m.betrayalResolveTick < 0)
            {
                m.betrayalResolveTick = Find.TickManager.TicksGame + BetrayalActionTicks;
                PlayBetrayalAction(m);
                return;
            }
            if (Find.TickManager.TicksGame < m.betrayalResolveTick) return;
            ApplyBetrayalResolution(mgr, m, map, betrayer, target);
        }

        private static void PlayBetrayalAction(RouletteMatch m)
        {
            switch (m.betrayalBranch)
            {
                case 1:
                    // 先让枪到对手手里，再演夺枪动作；真正是否实弹在结算时决定。
                    MoveGunTo(m.betrayalTarget, m);
                    PptAnim.Play(m.betrayalTarget, PptAnimKind.BetraySeize, BetrayalActionTicks, m.betrayalPawn, false);
                    break;
                case 2:
                    // 枪先被打落到地上，对手再赤手殴打。
                    KnockGunToGround(m, m.a?.Map ?? m.b?.Map);
                    PptAnim.Play(m.betrayalTarget, PptAnimKind.BetrayDisarm, BetrayalActionTicks, m.betrayalPawn, false);
                    break;
                default:
                    PptAnim.Play(m.betrayalPawn, PptAnimKind.BetrayAim, BetrayalActionTicks, m.betrayalTarget, false);
                    break;
            }
        }

        private static void ApplyBetrayalResolution(PrisonersPayToEat2Manager mgr, RouletteMatch m,
            Map map, Pawn betrayer, Pawn target)
        {
            string messageKey = "PPTE2_RouletteBetrayalOverMsg";
            switch (m.betrayalBranch)
            {
                case 1: // 对手抢过枪，用还没打的这一仓回射
                    MoveGunTo(target, m);
                    if (m.betrayalLiveRound)
                    {
                        KillPawn(betrayer, target, m.gun);
                        messageKey = "PPTE2_RouletteBetrayalSeizedKillMsg";
                    }
                    else
                    {
                        SoundDefOf.Click.PlayOneShotOnCamera();
                        StartBrawl(m, map, betrayer, target, "PPTE2_RouletteBrawlSeizedClickMsg");
                        return;
                    }
                    break;

                case 2: // 打落枪，两人扭打
                    KnockGunToGround(m, map);
                    StartBrawl(m, map, betrayer, target, "PPTE2_RouletteBrawlDisarmedMsg");
                    return;

                default: // 违规者先开枪
                    if (m.betrayalLiveRound)
                    {
                        KillPawn(target, betrayer, m.gun);
                        messageKey = "PPTE2_RouletteBetrayalShotTargetMsg";
                    }
                    else
                    {
                        SoundDefOf.Click.PlayOneShotOnCamera();
                        AdvanceChamber(m);
                        MoveGunTo(target, m);
                        bool nextLive = m.chamberIndex >= 0 && m.chamberIndex < m.chambers.Count
                                        && m.chambers[m.chamberIndex];
                        if (nextLive)
                        {
                            KillPawn(betrayer, target, m.gun);
                            messageKey = "PPTE2_RouletteBetrayalSeizedKillMsg";
                        }
                        else
                        {
                            SoundDefOf.Click.PlayOneShotOnCamera();
                            StartBrawl(m, map, betrayer, target, "PPTE2_RouletteBrawlSeizedClickMsg");
                            return;
                        }
                    }
                    break;
            }

            bool targetDead = target.Dead;
            EndBetrayedMatch(mgr, m, map);
            Messages.Message(messageKey.Translate(betrayer.LabelShortCap, target.LabelShortCap),
                new LookTargets(betrayer, target), MessageTypeDefOf.NegativeEvent);
            if (targetDead && betrayer != null && !betrayer.Dead) SendDispositionLetter(betrayer, m.organizer);
        }

        /// <summary>
        /// 反戈空枪/打落枪：不直接结算，而是让两人用原版社交斗殴互相打到一方倒地。
        /// 斗殴阶段存档可继续；结算时比赛作废、赌注原样退回。
        /// </summary>
        private static void StartBrawl(RouletteMatch m, Map map, Pawn betrayer, Pawn target, string messageKey)
        {
            if (m == null || betrayer == null || target == null) return;
            int now = Find.TickManager.TicksGame;
            m.phase = 4;
            m.brawlStartTick = now;
            m.brawlLastJobTick = now;
            // 枪收回桌面，斗殴用原版拳脚/随身近战武器；瞄准姿势也清掉。
            DropGun(m, map);
            PptAnim.Stop(betrayer);
            PptAnim.Stop(target);
            StartSocialFight(betrayer, target);
            StartSocialFight(target, betrayer);
            Messages.Message(messageKey.Translate(betrayer.LabelShortCap, target.LabelShortCap),
                new LookTargets(betrayer, target), MessageTypeDefOf.NegativeEvent);
        }

        /// <summary>挂一次原版 SocialFight（每次工作只打一下，之后由 Tick 续挂）。</summary>
        private static void StartSocialFight(Pawn pawn, Pawn opponent)
        {
            if (pawn?.jobs == null || pawn.Dead || pawn.Downed || opponent == null || opponent.Dead) return;
            if (!pawn.Spawned || !opponent.Spawned || pawn.Map != opponent.Map) return;
            if (pawn.WorkTagIsDisabled(WorkTags.Violent)) return;
            if (!SocialInteractionUtility.TryGetRandomVerbForSocialFight(pawn, out var verb)) return;
            var job = JobMaker.MakeJob(JobDefOf.SocialFight, opponent);
            job.maxNumMeleeAttacks = 1;
            job.verbToUse = verb;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        private static void TickBrawl(PrisonersPayToEat2Manager mgr, RouletteMatch m, Map map, int now)
        {
            if (mgr == null || m == null || mgr.rouletteMatch != m) return;
            var a = m.betrayalPawn ?? m.a;
            var b = m.betrayalTarget ?? m.b;
            if (a == null || b == null)
            {
                EndBetrayedMatch(mgr, m, map);
                return;
            }

            // 斗殴中出狱/被招募/精神崩溃：比赛作废退款，不再按常规轮盘 "倒地即取消" 处理。
            if ((!a.IsPrisonerOfColony && !a.Dead) || (!b.IsPrisonerOfColony && !b.Dead)
                || (!a.Dead && (a.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(a)))
                || (!b.Dead && (b.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(b))))
            {
                Messages.Message("PPTE2_RouletteBrawlTimeoutMsg".Translate(), new LookTargets(a, b),
                    MessageTypeDefOf.NeutralEvent);
                EndBetrayedMatch(mgr, m, map);
                return;
            }

            bool aDown = a.Dead || a.Downed;
            bool bDown = b.Dead || b.Downed;
            if (aDown || bDown)
            {
                if (aDown && bDown)
                {
                    Messages.Message("PPTE2_RouletteBrawlDrawMsg".Translate(a.LabelShortCap, b.LabelShortCap),
                        new LookTargets(a, b), MessageTypeDefOf.NeutralEvent);
                }
                else
                {
                    var winner = aDown ? b : a;
                    var loser = aDown ? a : b;
                    Messages.Message((loser.Dead ? "PPTE2_RouletteBrawlKillMsg" : "PPTE2_RouletteBrawlResultMsg")
                            .Translate(winner.LabelShortCap, loser.LabelShortCap),
                        new LookTargets(winner, loser), MessageTypeDefOf.NegativeEvent);
                }
                bool targetDied = m.betrayalTarget != null && m.betrayalTarget.Dead;
                var betrayer = m.betrayalPawn;
                EndBetrayedMatch(mgr, m, map);
                // 违规者如果把对手打死了，仍交给玩家处置；自卫打死违规者则不追责。
                if (targetDied && betrayer != null && !betrayer.Dead) SendDispositionLetter(betrayer, m.organizer);
                return;
            }

            if (now - m.brawlStartTick >= BrawlTimeoutTicks)
            {
                Messages.Message("PPTE2_RouletteBrawlTimeoutMsg".Translate(), new LookTargets(a, b),
                    MessageTypeDefOf.NeutralEvent);
                EndBetrayedMatch(mgr, m, map);
                return;
            }

            if (now - m.brawlLastJobTick >= CheckStride)
            {
                m.brawlLastJobTick = now;
                if (a.jobs?.curJob?.def != JobDefOf.SocialFight) StartSocialFight(a, b);
                if (b.jobs?.curJob?.def != JobDefOf.SocialFight) StartSocialFight(b, a);
            }
        }

        /// <summary>反戈收场：比赛作废，赌注原样退回，不发奖金也不转移饭票。</summary>
        private static void EndBetrayedMatch(PrisonersPayToEat2Manager mgr, RouletteMatch m, Map map)
        {
            if (mgr == null || m == null || mgr.rouletteMatch != m) return;
            mgr.rouletteMatch = null;
            float refund = 0f;
            foreach (var bet in m.bets)
            {
                if (bet?.bettor == null || bet.bettor.Dead) continue;
                mgr.AddTickets(bet.bettor, bet.amount);
                refund += bet.amount;
            }
            DropGun(m, map ?? m.a?.Map ?? m.b?.Map);
            EndRouletteJobs(m);
            Messages.Message("PPTE2_RouletteBetrayalRefundMsg".Translate(refund.ToString("0.##"), PPTEName.Ticket),
                null, MessageTypeDefOf.NeutralEvent);
        }

        private static void KillPawn(Pawn victim, Pawn instigator, Thing gun)
        {
            if (victim == null || victim.Dead) return;
            // 轮盘实弹按“头部中弹”结算：优先命中大脑，其次头部，而不是随机打到躯干/腿。
            BodyPartRecord head = victim.health?.hediffSet?.GetBrain();
            if (head == null && victim.health?.hediffSet != null)
            {
                head = victim.health.hediffSet.GetNotMissingParts()
                    .FirstOrDefault(p => p.def == BodyPartDefOf.Head);
            }
            var dinfo = new DamageInfo(DamageDefOf.Bullet, 9999f, 999f, -1f, instigator, head, gun?.def);
            victim.TakeDamage(dinfo);
            if (!victim.Dead) victim.Kill(dinfo);
            if (victim.Spawned)
            {
                for (int i = 0; i < 5; i++) victim.health?.DropBloodFilth();
                FleckMaker.Static(victim.DrawPos + new Vector3(0f, 0.72f, 0f), victim.Map, FleckDefOf.ShotFlash);
            }
        }

        /// <summary>殴打：钝击到部位只剩 1 点，不直接打死（死亡只留给实弹分支）。</summary>
        private static void BeatDown(Pawn attacker, Pawn victim)
        {
            if (attacker == null || victim == null || victim.Dead) return;
            var parts = victim.health?.hediffSet?.GetNotMissingParts();
            if (parts == null) return;
            for (int hit = 0; hit < 2 && !victim.Dead; hit++)
            {
                var part = parts.RandomElementByWeight(x => x.coverageAbs);
                if (part == null) return;
                float partHealth = victim.health.hediffSet.GetPartHealth(part);
                if (partHealth <= 1f) continue;
                float amount = Mathf.Max(1f, Mathf.Min(partHealth - 1f, 18f));
                victim.TakeDamage(new DamageInfo(DamageDefOf.Blunt, amount, 999f, -1f, attacker, part));
            }
        }

        public static void ExecuteBetrayer(Pawn betrayer, Pawn executioner)
        {
            if (betrayer == null || betrayer.Dead) return;
            // 信封滞留期间囚犯可能已被释放/越狱/转移，处置只在仍是殖民地囚犯时生效。
            if (!betrayer.IsPrisonerOfColony) return;
            // 不直接杀人：切到原版“处决”囚犯互动，由典狱长按原版 JobDriver_Execute 执行。
            betrayer.guest?.SetExclusiveInteraction(PrisonerInteractionModeDefOf.Execution);
            Messages.Message("PPTE2_RouletteBetrayalExecutedMsg".Translate(betrayer.LabelShortCap),
                betrayer, MessageTypeDefOf.NegativeEvent);
        }

        private static void SendDispositionLetter(Pawn betrayer, Pawn executioner)
        {
            var def = BetrayalDispositionLetterDef;
            if (def == null || betrayer == null || betrayer.Dead) return;
            var letter = LetterMaker.MakeLetter(
                "PPTE2_RouletteBetrayalDispositionLabel".Translate(),
                "PPTE2_RouletteBetrayalDispositionText".Translate(betrayer.LabelShortCap),
                def, new LookTargets(betrayer)) as Letter_RouletteBetrayalDisposition;
            if (letter == null) return;
            letter.betrayer = betrayer;
            letter.executioner = executioner;
            Find.LetterStack.ReceiveLetter(letter);
        }

        private static void ClearAimStance(Pawn p)
        {
            if (p?.stances?.curStance is Stance_RouletteAim) p.stances.SetStance(new Stance_Mobile());
        }

        private static void EndJobIf(Pawn p, JobDef def)
        {
            if (p?.jobs?.curJob != null && def != null && p.jobs.curJob.def == def)
                p.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private static void EndRouletteJobs(RouletteMatch m)
        {
            foreach (var w in m.watchers) EndJobIf(w, WatchJobDef);
            EndJobIf(m.a, WatchJobDef); EndJobIf(m.b, WatchJobDef);
            EndJobIf(m.a, TurnJobDef); EndJobIf(m.b, TurnJobDef);
            EndJobIf(m.a, JobDefOf.SocialFight); EndJobIf(m.b, JobDefOf.SocialFight);
            EndJobIf(m.betrayalPawn, JobDefOf.SocialFight);
            EndJobIf(m.betrayalTarget, JobDefOf.SocialFight);
            foreach (var w in m.watchers) PptAnim.Stop(w, false);
            PptAnim.Stop(m.a, false); PptAnim.Stop(m.b, false);
            PptAnim.Stop(m.betrayalPawn, false); PptAnim.Stop(m.betrayalTarget, false);
            // 瞄准工作不在这里强停：它可能正从自己的最后一步调用本方法（重入风险）。
            // Match 清空后 IsBetrayalAimJobValid 返回 false，工作会在下一次 tick 自然结束。
            ClearAimStance(m.a); ClearAimStance(m.b);
            ClearAimStance(m.betrayalPawn); ClearAimStance(m.betrayalTarget);
        }

        private static void Cancel(PrisonersPayToEat2Manager mgr, RouletteMatch m, Map map, string message)
        {
            if (mgr == null || m == null || mgr.rouletteMatch != m) return;
            mgr.rouletteMatch = null;
            float refund = 0f;
            foreach (var bet in m.bets)
            {
                if (bet?.bettor == null || bet.bettor.Dead) continue;
                mgr.AddTickets(bet.bettor, bet.amount);
                refund += bet.amount;
            }
            DropGun(m, map ?? m.a?.Map ?? m.b?.Map);
            EndRouletteJobs(m);
            Messages.Message(message + " " + "PPTE2_RouletteRefundMsg".Translate(refund.ToString("0.##"), PPTEName.Ticket),
                null, MessageTypeDefOf.NeutralEvent);
        }

        private static void Settle(PrisonersPayToEat2Manager mgr, RouletteMatch m, Map map, Pawn winner, Pawn loser, float ignored)
        {
            if (mgr == null || m == null || mgr.rouletteMatch != m) return;
            mgr.rouletteMatch = null;
            DropGun(m, map);

            float plunder = Mathf.Max(0f, mgr.Balance(loser));
            if (plunder > 0.01f)
            {
                mgr.AddTickets(loser, -plunder);
                mgr.AddTickets(winner, plunder);
            }
            if (m.purse > 0.01f) mgr.AddTickets(winner, m.purse);

            float totalWin = 0f, totalLose = 0f;
            foreach (var bet in m.bets)
            {
                if (bet == null) continue;
                if (bet.supported == winner) totalWin += bet.amount;
                else totalLose += bet.amount;
            }
            float remainPool = totalLose;
            RouletteBet lastWinner = null;
            for (int i = m.bets.Count - 1; i >= 0; i--) if (m.bets[i]?.supported == winner) { lastWinner = m.bets[i]; break; }
            if (totalWin <= 0.001f)
            {
                if (totalLose > 0.01f) mgr.AddTickets(winner, totalLose);
            }
            else
            {
                foreach (var bet in m.bets)
                {
                    if (bet?.bettor == null || bet.bettor.Dead) continue;
                    if (bet.supported != winner) continue;
                    float share = bet == lastWinner ? remainPool
                        : Mathf.Floor((totalLose * bet.amount / totalWin) * 100f) / 100f;
                    share = Mathf.Min(share, remainPool);
                    remainPool -= share;
                    mgr.AddTickets(bet.bettor, bet.amount + share);
                    var thought = PrisonersPayToEat2Manager.GetThought("PPTE2_RouletteBetWin");
                    if (thought != null) bet.bettor.needs?.mood?.thoughts?.memories?.TryGainMemory(thought, winner);
                }
                foreach (var bet in m.bets)
                {
                    if (bet?.bettor == null || bet.bettor.Dead || bet.supported == winner) continue;
                    var thought = PrisonersPayToEat2Manager.GetThought("PPTE2_RouletteBetLose");
                    if (thought != null) bet.bettor.needs?.mood?.thoughts?.memories?.TryGainMemory(thought, loser);
                }
            }

            var winThought = PrisonersPayToEat2Manager.GetThought("PPTE2_RouletteWinner");
            if (winThought != null) winner.needs?.mood?.thoughts?.memories?.TryGainMemory(winThought, loser);
            var spectatorThought = PrisonersPayToEat2Manager.GetThought("PPTE2_RouletteSpectator");
            if (map != null)
            {
                foreach (var p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == null || p.Dead || p.Position.DistanceToSquared(m.spotPos) > 20f * 20f) continue;
                    if (!(p.IsPrisonerOfColony || p.IsColonist || p.IsSlaveOfColony)) continue;
                    if (spectatorThought != null) p.needs?.mood?.thoughts?.memories?.TryGainMemory(spectatorThought);
                    if (p.needs?.joy != null) p.needs.joy.CurLevel = Mathf.Min(1f, p.needs.joy.CurLevel + 0.3f);
                }
            }

            Messages.Message("PPTE2_RouletteWinMsg".Translate(winner.LabelShortCap, loser.LabelShortCap,
                plunder.ToString("0.##"), m.purse.ToString("0.##"), PPTEName.Ticket, m.bets.Count),
                new LookTargets(winner), MessageTypeDefOf.PositiveEvent);
        }
    }
}
