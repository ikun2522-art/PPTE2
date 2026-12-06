using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// F1 狱霸系统（v2.5.0「二百五纪念版」）。
    ///
    /// 狱霸统治监狱地下秩序：每张地图在囚犯足够多时会自然"推选"出一名狱霸
    /// （近战 + 社交×0.5 最高者），狱霸每天向同图其他囚犯收取保护费
    /// （余额缴得起才收，缴不起不倒扣），受保护者在保护期内不会被抢劫
    /// （抢劫目标过滤见 <see cref="PrisonerSocialTicker"/>），狱霸本人不下场抢劫。
    ///
    /// 狱霸身份持久化在 <see cref="PrisonersPayToEat2Manager.bossByMap"/>（map.uniqueID →
    /// pawn.thingIDNumber），本 ticker 只负责周期校验与推选；头上的「狱霸」hediff
    /// （PPTE2_PrisonBoss）是纯标记，让线人情报列与囚犯健康页能认出他。
    /// </summary>
    public static class PrisonBossTicker
    {
        private const int CheckStride = 5000;      // 主扫描：每 5000 tick（= 1/12 天）一次
        private const int DayTicks = 60000;        // 1 游戏天
        private const int FeeTickOfDay = 4000;     // 保护费在每天 TicksGame % 60000 == 4000 时收取

        // 各图"狱霸空缺"的起始 tick（map.uniqueID → TicksGame）。瞬态不存档：读档后从 0
        // 重新计时（旧狱霸若仍有效则立即清掉记录；若已失效，晚 bossEmergeDelayDays 天上位，
        // 可接受）。换存档必须清理（map.uniqueID 跨档复用）。
        private static readonly Dictionary<int, int> vacancySinceTick = new Dictionary<int, int>();

        // 狱霸标记 hediff 的延迟缓存（defs 加载完成后才可取；查不到缓存 null，不重复扫库）
        private static HediffDef bossHediffDef;
        private static bool bossHediffSearched;

        /// <summary>清空进程级瞬态（读档/开新档时由 Manager 接线调用）。</summary>
        public static void ResetTransientState()
        {
            vacancySinceTick.Clear();
        }

        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null) return;
            var game = Current.Game;
            if (game == null) return;
            int now = game.tickManager.TicksGame;

            bool mainScan = now % CheckStride == 0;
            bool feeTime = now % DayTicks == FeeTickOfDay;
            if (!mainScan && !feeTime) return;

            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            if (mainScan) MainScan(game, mgr, settings, now);
            // 开关关闭时 MainScan 已清掉所有狱霸；保护费只在开关开启时收
            if (feeTime && settings.enablePrisonBoss) CollectProtectionFees(game, mgr, settings, now);
        }

        // ================= 主扫描：维护/推选狱霸 =================

        private static void MainScan(Game game, PrisonersPayToEat2Manager mgr, PrisonersPayToEat2Settings settings, int now)
        {
            foreach (var map in game.Maps)
            {
                if (map == null) continue;

                // 功能被关掉：该图有狱霸则清除（摘 hediff + 清记录）
                if (!settings.enablePrisonBoss)
                {
                    if (mgr.GetBossId(map) >= 0) RemoveBoss(mgr, map);
                    vacancySinceTick.Remove(map.uniqueID);
                    continue;
                }

                // 已生成、非精神崩溃的在押囚犯才算"监狱人口"。
                // 用 PrisonersOfColonySpawned 缓存列表（v2.4.6 范式：已生成过滤是 O(1) 维护的）。
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                int eligible = 0;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var p = prisoners[i];
                    if (p == null || p.Dead || p.InMentalState) continue;
                    eligible++;
                }

                if (eligible < settings.bossMinPrisoners)
                {
                    // 人口不足：地下秩序养不起狱霸，有则清除
                    if (mgr.GetBossId(map) >= 0) RemoveBoss(mgr, map);
                    vacancySinceTick.Remove(map.uniqueID);
                    continue;
                }

                var boss = mgr.GetBoss(map); // 失效（死亡/出狱/被招募/不在本图）返回 null
                if (boss != null)
                {
                    vacancySinceTick.Remove(map.uniqueID);
                    EnsureBossHediff(boss); // 幂等：hediff 被意外摘掉时补回
                    continue;
                }

                // 狱霸空缺：记录空缺起始时刻，满 bossEmergeDelayDays 天后才推选新狱霸
                if (!vacancySinceTick.TryGetValue(map.uniqueID, out int since))
                {
                    vacancySinceTick[map.uniqueID] = now;
                    continue;
                }
                if (now - since < (int)(settings.bossEmergeDelayDays * DayTicks)) continue;

                var newBoss = PickBoss(prisoners);
                if (newBoss == null)
                {
                    // 无人可推（全都倒地/无行动能力）：重新计时，过段时间再看
                    vacancySinceTick[map.uniqueID] = now;
                    continue;
                }

                // 旧狱霸记录可能还挂着（失效未清）：先摘掉旧狱霸的标记 hediff，再立新王
                int oldId = mgr.GetBossId(map);
                if (oldId >= 0 && oldId != newBoss.thingIDNumber)
                    StripBossHediff(PrisonersPayToEat2Manager.FindPawnById(oldId));

                mgr.SetBoss(map, newBoss);
                vacancySinceTick.Remove(map.uniqueID);
                EnsureBossHediff(newBoss);

                Find.LetterStack.ReceiveLetter(
                    "PPTE2_BossEmergedLabel".Translate(),
                    "PPTE2_BossEmergedText".Translate(newBoss.LabelShortCap),
                    LetterDefOf.NeutralEvent,
                    new LookTargets(newBoss));
                if (settings.logVerbose)
                    Log.Message($"[PPTE2] New prison boss on map {map.uniqueID}: {newBoss.LabelShortCap}.");
            }
        }

        /// <summary>推选狱霸：囚犯中 近战技能 + 社交技能×0.5 最高者（排除倒地/无行动能力）。</summary>
        private static Pawn PickBoss(List<Pawn> prisoners)
        {
            Pawn best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < prisoners.Count; i++)
            {
                var p = prisoners[i];
                if (p == null || p.Dead || p.InMentalState || p.Downed) continue;
                // 无行动能力（瘫痪/移动能力归零）当不了狱霸
                if (p.health?.capacities == null
                    || p.health.capacities.GetLevel(PawnCapacityDefOf.Moving) <= 0f) continue;

                float melee = p.skills?.GetSkill(SkillDefOf.Melee)?.Level ?? 0f;
                float social = p.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0f;
                float score = melee + social * 0.5f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        // ================= 保护费（每日） =================

        /// <summary>
        /// 每天收一次保护费：狱霸有效则向同图其他囚犯每人收 protectionFeePerDay。
        /// 余额 &gt; 费用才收（缴得起才缴），缴不起的不受保护也不倒扣。
        /// 不在每个囚犯头上飘字（刷屏）——只在狱霸头上飘一次合计 "+X"。
        /// </summary>
        private static void CollectProtectionFees(Game game, PrisonersPayToEat2Manager mgr, PrisonersPayToEat2Settings settings, int now)
        {
            float fee = settings.protectionFeePerDay;
            if (fee <= 0f) return;

            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                var boss = mgr.GetBoss(map);
                if (boss == null) continue;

                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                float total = 0f;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var p = prisoners[i];
                    if (p == null || p == boss || p.Dead) continue;
                    // 缴得起才收：余额严格大于费用（月光族不逼到 0，留一口饭钱）
                    if (mgr.Balance(p) <= fee) continue;

                    var d = mgr.DataFor(p);
                    mgr.AddTickets(p, -fee);
                    mgr.AddTickets(boss, fee); // 经 AddTickets：保护费也计入双方经济流水
                    d.protectionPaidUntilTick = now + DayTicks;
                    total += fee;
                }

                // 只在狱霸头上飘一次合计（金色，与线人标记同色系的"地下经济"色）
                if (total > 0.001f && boss.Spawned)
                    MoteMaker.ThrowText(boss.DrawPos, map, "+" + total.ToString("0.##"), new Color(1f, 0.85f, 0.4f));
            }
        }

        // ================= 狱霸标记 hediff =================

        /// <summary>取狱霸标记 hediff 定义（惰性缓存；defs 未加载/缺失时返回 null，不炸）。</summary>
        private static HediffDef BossHediffDef()
        {
            if (!bossHediffSearched)
            {
                bossHediffSearched = true;
                bossHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail("PPTE2_PrisonBoss");
            }
            return bossHediffDef;
        }

        private static void EnsureBossHediff(Pawn boss)
        {
            var def = BossHediffDef();
            if (def == null || boss == null || boss.Dead || boss.health == null) return;
            if (boss.health.hediffSet.HasHediff(def)) return;
            boss.health.AddHediff(def);
        }

        private static void StripBossHediff(Pawn pawn)
        {
            var def = BossHediffDef();
            if (def == null || pawn == null || pawn.Dead || pawn.health == null) return;
            var h = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (h != null) pawn.health.RemoveHediff(h);
        }

        /// <summary>清除某图的狱霸：清记录 + 摘掉旧狱霸的标记 hediff。</summary>
        private static void RemoveBoss(PrisonersPayToEat2Manager mgr, Map map)
        {
            int oldId = mgr.GetBossId(map);
            if (oldId >= 0) StripBossHediff(PrisonersPayToEat2Manager.FindPawnById(oldId));
            mgr.ClearBoss(map);
        }
    }
}
