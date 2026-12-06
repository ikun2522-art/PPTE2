using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.5.0 满勤奖：每天一次（TicksGame % 60000 == 2500，与 Manager 每日清理的 0 错位以分散负载），
    /// 对每图在押囚犯判定「今天有收入」且「今天没罚单」→ 发放 goodBehaviorBonusPerDay，
    /// 头顶绿色飘字 "+X"。不发消息（每天每囚犯一条会刷屏，飘字足够）。
    ///
    /// 「今天有收入」= lifetimeEarned 差值判定：本类自建基线表（pawnId → 上次检查时的
    /// lifetimeEarned），delta &gt; 0.001 视为有收入；首次见到的囚犯只记录基线不发放
    /// （避免读档/初始化时基线与存档值不同而误发）。
    /// 「今天没罚单」= lastFineTick == -1 或距今 ≥ 60000 tick。
    ///
    /// 接线（由 Manager 侧完成）：
    ///   - PrisonersPayToEat2Manager.GameComponentTick 每 tick 调 <see cref="Tick"/>（内部自节流）；
    ///   - Manager.ResetTransientState 调 <see cref="ResetTransientState"/>（读档/开新档清缓存）。
    /// </summary>
    public static class FinesBonusTracker
    {
        // 上次检查时各囚犯的 lifetimeEarned 基线（pawn.thingIDNumber → 值）。
        // thingIDNumber 跨存档会复用，故读档/开新档时必须清空（ResetTransientState）。
        private static readonly Dictionary<int, float> lastDayEarned = new Dictionary<int, float>();

        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableGoodBehaviorBonus) return;
            float bonus = settings.goodBehaviorBonusPerDay;
            if (bonus <= 0f) return;
            var game = Current.Game;
            if (game == null) return;
            int now = game.tickManager.TicksGame;
            if (now % 60000 != 2500) return; // 每天一次，与 Manager 每日清理（% 60000 == 0）错位
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            var maps = game.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                var map = maps[m];
                if (map == null) continue;
                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    // PrisonersOfColony 可能含未生成的囚犯（容器/休眠舱/跨图转移中，pawn.Map 为 null），
                    // 必须过滤（AI_DEV_NOTES 6.1.1：原 PrisonerSocialTicker 漏了这条会空引用崩溃）
                    if (pawn == null || pawn.Dead || !pawn.Spawned) continue;
                    var d = mgr.DataFor(pawn);
                    if (d == null) continue;

                    int id = pawn.thingIDNumber;
                    float earned = d.lifetimeEarned;
                    if (!lastDayEarned.TryGetValue(id, out float prev))
                    {
                        // 首次见到：只记录基线，不发放
                        lastDayEarned[id] = earned;
                        continue;
                    }
                    lastDayEarned[id] = earned;

                    bool earnedToday = earned - prev > 0.001f;
                    bool noFineToday = d.lastFineTick == -1 || now - d.lastFineTick >= 60000;
                    if (!earnedToday || !noFineToday) continue;

                    mgr.AddTickets(pawn, bonus);
                    // 绿色飘字 "+X"（Spawned 已保证 pawn.Map 非 null）
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "+" + bonus.ToString("0.##"), Color.green);
                    if (settings.logVerbose)
                        Log.Message($"[PPTE2] {pawn.LabelShortCap} received good-behavior bonus {bonus:0.##} tickets. Balance={mgr.Balance(pawn):0.##}");
                }
            }
        }

        /// <summary>读档/开新档时清空进程级缓存（thingIDNumber 跨存档复用）。内联清理罚款消息节流表。</summary>
        public static void ResetTransientState()
        {
            lastDayEarned.Clear();
            Harmony_Fines.ResetTransientState();
        }
    }
}
