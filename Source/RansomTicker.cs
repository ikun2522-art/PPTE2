using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Ransom (赎身) event detection. Runs from <see cref="PrisonersPayToEat2Manager"/>.
    ///
    /// Tracks when each pawn became a prisoner (for the minimum-imprisonment-time requirement) and
    /// lets prisoners ask to buy their freedom once their ticket balance and time served meet the
    /// requirements. The request is only a proposal — the player must approve it (in the prisoner
    /// menu) before <see cref="PrisonersPayToEat2Manager.TryApproveRansom"/> releases the prisoner.
    /// </summary>
    public static class RansomTicker
    {
        // 1 游戏天 = 60000 tick。v2.4.3 修正注释（旧注释的天数换算全是错的）：
        private const int CheckStride = 250;          // 每 250 tick 扫一次（= 1/240 天）
        private const int AskInterval = 1500;         // 符合条件的囚犯最多每 1500 tick 问一次（= 1/40 天）
        private const float AskChance = 0.5f;         // ...每次扫描按此概率决定要不要开口
        private const int PruneInterval = 60000;      // 每 60000 tick（= 1 天）清理一次

        /// <summary>Cooldown (ticks) after a rejected request before the prisoner may ask again.</summary>
        public const int DenyCooldownTicks = 120000;  // 2 days

        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableRansom) return;
            var game = Current.Game;
            if (game == null) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            int now = game.tickManager.TicksGame;
            if (now % CheckStride != 0) return;
            TickBody(game, mgr, now, now % AskInterval == 0, now % PruneInterval == 0);
        }

        // v2.4.4：扫描主体与节流分离，Dev 调试指令可绕过节流直接执行一轮（见 DevDebugActions）。
        internal static void TickBody(Game game, PrisonersPayToEat2Manager mgr, int now, bool askNow, bool pruneNow)
        {
            var live = pruneNow ? new HashSet<int>() : null;
            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                // PrisonersOfColony 含未生成（休眠舱/容器/被背负）的地图持有囚犯
                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead) continue;
                    int id = pawn.thingIDNumber;
                    if (live != null) live.Add(id);

                    if (!mgr.HasPrisonStartTick(id))
                    {
                        // a fresh imprisonment session (or ransom was toggled on mid-sentence):
                        // start the clock and clear any leftover request/cooldown state
                        mgr.SetPrisonStartTick(id, now);
                        mgr.ResetRansomSession(id);
                    }

                    if (!askNow) continue;
                    var d = mgr.DataFor(pawn);
                    if (d.ransomRequested) continue;               // already waiting for the player
                    if (now <= d.ransomDeniedUntilTick) continue;  // cooling down after a rejection
                    if (!mgr.CanRansom(pawn)) continue;            // tickets or time not enough yet
                    if (!Rand.Chance(AskChance)) continue;         // the prisoner decides to ask
                    mgr.RequestRansom(pawn);
                }
            }

            // v2.4.3：跨图转移中（飞行运输舱/商队）的在押囚犯不在任何地图的 PrisonersOfColony
            // 里——不把世界层的在押囚犯并进 live，他们的服刑起点会被每日清理误删，回到地面后
            // 时钟从零重计（也会被用来反复绕开最低服刑期）。
            if (pruneNow)
            {
                var world = Find.WorldPawns;
                if (world != null)
                {
                    foreach (var p in world.AllPawnsAlive)
                        if (p != null && p.IsPrisonerOfColony) live.Add(p.thingIDNumber);
                }
                mgr.PrunePrisonStartTicks(live);
            }
        }
    }
}
