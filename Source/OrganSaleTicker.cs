using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 器官换饭的"囚犯主动提出"部分。
    ///
    /// 以前器官贩卖只有一条路：玩家自己去囚犯健康页下单手术。囚犯本人永远不会提，
    /// 所以穷到饿死也不会想到卖肾。这里补上囚犯侧的行为：当在押囚犯快饿死 / 已经欠账，
    /// 且身上还有可安全摘取的非致命器官时，他会主动请求卖一颗肾或一叶肺换饭票；
    /// 玩家在「囚犯饭票」菜单里批准后，自动给该囚犯挂上对应的医疗账单（由医生执行），
    /// 手术成功才真正发饭票（见 <see cref="RecipeWorker_OrganSale"/>）。
    /// 拒绝后有冷却，避免刷屏。
    /// </summary>
    public static class OrganSaleTicker
    {
        // 1 游戏天 = 60000 tick。v2.4.3 修正注释（旧注释换算错误）：
        private const int CheckStride = 500;          // 每 500 tick 扫一次（= 1/120 天）
        private const int AskInterval = 2500;         // 满足条件后最多每 2500 tick 提一次（= 1/24 天）
        private const float AskChance = 0.5f;
        public const int DenyCooldownTicks = 120000;  // 2 天

        /// <summary>饥饿到需要变卖器官的阈值（食物需求百分比）。</summary>
        private const float HungryThreshold = 0.3f;

        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableOrganHarvest) return;
            var game = Current.Game;
            if (game == null) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            int now = game.tickManager.TicksGame;
            if (now % CheckStride != 0) return;
            TickBody(game, mgr, now, now % AskInterval == 0);
        }

        // v2.4.4：扫描主体与节流分离，Dev 调试指令可绕过节流直接执行一轮（见 DevDebugActions）。
        internal static void TickBody(Game game, PrisonersPayToEat2Manager mgr, int now, bool askNow)
        {
            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                // v2.4.6：换用 PrisonersOfColonySpawned 缓存列表（本循环本就只处理已生成囚犯），
                // 不再每次调用都全量重建 PrisonersOfColony
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead) continue;
                    if (pawn.needs?.food == null) continue;

                    var d = mgr.DataFor(pawn);
                    if (d.organSaleRequested) continue;                 // 已在等玩家决定
                    if (now <= d.organSaleDeniedUntilTick) continue;    // 被拒绝后的冷却
                    if (!askNow) continue;
                    if (!WantsToSellOrgan(pawn, mgr)) continue;
                    if (!Rand.Chance(AskChance)) continue;

                    string organKey;
                    if (!mgr.CanSellOrgan(pawn, out organKey)) continue;
                    mgr.RequestOrganSale(pawn, organKey);
                }
            }
        }

        /// <summary>快饿死或已经欠账，才会想到卖器官。</summary>
        private static bool WantsToSellOrgan(Pawn pawn, PrisonersPayToEat2Manager mgr)
        {
            if (pawn.needs.food.CurLevelPercentage > HungryThreshold) return false;
            if (!mgr.CanHarvestOrgans(pawn)) return false;
            return true;
        }
    }
}
