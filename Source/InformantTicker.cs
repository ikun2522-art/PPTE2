using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// F0 二五仔（线人）系统的风险面（v2.5.0「二百五纪念版」）。
    ///
    /// 策反入口在「囚犯饭票」菜单（<see cref="Window_PrisonerMenu"/>）：玩家把
    /// informantRecruitCost 饭票发给一名在押囚犯，他从此成为线人——
    /// 情报列（<see cref="PawnColumnWorker_InformantMark"/> 等）与越狱密报
    /// （Harmony_PrisonBreakWarn）只对"有线人"的殖民地可见。
    ///
    /// 线人不是白拿的：每 30000 tick（半天）对每名在职线人掷一次暴露判定
    /// （概率 = informantExposeChancePerDay × 0.5）。暴露后线人身份永久失效
    /// （d.informantExposed = true，IsInformantActive 自动挡住），同图囚犯
    /// 围殴他（优先狱霸动手）并对他产生"二五仔"恶感。
    /// </summary>
    public static class InformantTicker
    {
        private const int CheckStride = 30000; // 每 30000 tick（半天）掷一次暴露

        /// <summary>清空进程级瞬态。本 ticker 无瞬态表（暴露状态全部持久化在
        /// PrisonerTicketData），方法保留供 Manager 统一接线。</summary>
        public static void ResetTransientState()
        {
        }

        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableInformants) return;
            var game = Current.Game;
            if (game == null) return;
            int now = game.tickManager.TicksGame;
            if (now % CheckStride != 0) return;

            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            // 半天掷一次，概率减半（设置项是"每天"概率）
            float chance = Mathf.Clamp01(settings.informantExposeChancePerDay * 0.5f);
            if (chance <= 0f) return;

            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                // 已生成囚犯缓存列表（未生成的囚犯没有地图上下文，不参与围殴）
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var p = prisoners[i];
                    if (p == null || p.Dead) continue;
                    if (!mgr.IsInformantActive(p)) continue; // 在职线人才会暴露（已暴露/出狱/死亡自动跳过）
                    if (!Rand.Chance(chance)) continue;
                    ExposeInformant(mgr, map, p, prisoners);
                }
            }
        }

        /// <summary>
        /// 线人暴露：失效 + 威胁信件 + 同图囚犯围殴（优先狱霸）+ 全员对 TA 的恶感记忆。
        /// </summary>
        private static void ExposeInformant(PrisonersPayToEat2Manager mgr, Map map, Pawn informant, List<Pawn> prisoners)
        {
            var d = mgr.DataFor(informant);
            d.informantExposed = true;

            Find.LetterStack.ReceiveLetter(
                "PPTE2_InformantExposedLabel".Translate(),
                "PPTE2_InformantExposedText".Translate(informant.LabelShortCap),
                LetterDefOf.ThreatSmall,
                informant.Spawned ? new LookTargets(informant) : null);
            if (PrisonersPayToEat2Mod.Settings.logVerbose)
                Log.Message($"[PPTE2] Informant exposed on map {map.uniqueID}: {informant.LabelShortCap}.");

            // 围殴：挑一名同图其他成年囚犯动手，狱霸优先（二五仔动了地下秩序的蛋糕）
            if (informant.Spawned && !informant.Downed && !informant.InMentalState)
            {
                var attacker = PickBeater(mgr, map, informant, prisoners);
                if (attacker != null)
                {
                    // 1.7 已移除 InteractionDefOf.SocialFight：改用本 MOD 抢劫同款的
                    // AttackMelee ordered job 发起围殴（见 PrisonerSocialTicker.TryRob）。
                    var job = JobMaker.MakeJob(JobDefOf.AttackMelee, informant);
                    attacker.jobs?.TryTakeOrderedJob(job, null, false);
                }
            }

            // 同图其他囚犯对这名二五仔的恶感记忆（好感度大幅下降，持续数天）
            var thought = PrisonersPayToEat2Manager.GetThought("PPTE2_SnitchExposed");
            if (thought != null)
            {
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var other = prisoners[i];
                    if (other == null || other == informant || other.Dead) continue;
                    other.needs?.mood?.thoughts?.memories?.TryGainMemory(thought, informant);
                }
            }
        }

        /// <summary>挑围殴者：优先现任狱霸，其次任一能打的同图其他成年囚犯。</summary>
        private static Pawn PickBeater(PrisonersPayToEat2Manager mgr, Map map, Pawn informant, List<Pawn> prisoners)
        {
            var boss = mgr.GetBoss(map);
            if (boss != null && boss != informant && CanBeat(boss, map)) return boss;
            for (int i = 0; i < prisoners.Count; i++)
            {
                var p = prisoners[i];
                if (p == null || p == informant) continue;
                if (CanBeat(p, map)) return p;
            }
            return null;
        }

        /// <summary>能动手围殴的条件：同图、存活、非倒地、非崩溃、有暴力能力、不在越狱。</summary>
        private static bool CanBeat(Pawn p, Map map)
        {
            if (p == null || p.Dead || !p.Spawned || p.Map != map) return false;
            if (p.Downed || p.InMentalState) return false;
            if (p.WorkTagIsDisabled(WorkTags.Violent)) return false;
            if (Harmony_Ingest.InPrisonBreak(p)) return false; // 越狱中的囚犯不拽出来互动
            return true;
        }
    }
}
