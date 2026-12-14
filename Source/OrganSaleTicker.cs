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
                    if (d == null) continue;
                    // 已有任何待批的自愿交易：复查是否仍然成立，旧请求失效后自动作废。
                    if (d.organSaleRequested)
                    {
                        // 等待批准期间已经脱贫或吃上饭：旧请求自动失效，避免有钱仍被安排卖器官。
                        if (!WantsToSellOrgan(pawn, mgr))
                        {
                            d.organSaleRequested = false;
                            d.organSaleRequestedKey = null;
                        }
                        continue;
                    }
                    if (d.fleshSaleRequested)
                    {
                        var part = BodySaleHelper.PartByIndex(pawn, d.fleshSaleRequestedPartIndex);
                        if (!WantsToSellBodyPart(pawn, mgr) || part == null
                            || !BodySaleHelper.IsSellableFleshPart(pawn, part))
                        {
                            d.fleshSaleRequested = false;
                            d.fleshSaleRequestedPartIndex = -1;
                        }
                        continue;
                    }
                    if (d.implantSaleRequested)
                    {
                        if (!WantsToSellBodyPart(pawn, mgr) || mgr.ImplantSaleRequestHediff(pawn) == null)
                        {
                            d.implantSaleRequested = false;
                            d.implantSaleRequestedDefName = null;
                            d.implantSaleRequestedPartIndex = -1;
                        }
                        continue;
                    }
                    if (now <= d.organSaleDeniedUntilTick) continue;    // 被拒绝后的冷却
                    if (now <= d.bodySaleDeniedUntilTick) continue;
                    if (!askNow) continue;
                    if (!WantsToSellBodyPart(pawn, mgr)) continue;
                    if (!Rand.Chance(AskChance)) continue;

                    // 卖什么由囚犯自己决定：能卖的前提下随机挑一种（没有次数上限的卖肉也参与）。
                    bool canOrgan = mgr.CanSellOrgan(pawn, out string organKey);
                    bool canFlesh = mgr.CanSellFlesh(pawn, out BodyPartRecord fleshPart);
                    bool canImplant = mgr.CanSellImplant(pawn, out Hediff implantHediff);
                    int count = (canOrgan ? 1 : 0) + (canFlesh ? 1 : 0) + (canImplant ? 1 : 0);
                    if (count == 0) continue;
                    int pick = Rand.Range(0, count);
                    if (canOrgan && pick-- == 0) { mgr.RequestOrganSale(pawn, organKey); continue; }
                    if (canFlesh && pick-- == 0) { mgr.RequestFleshSale(pawn, fleshPart); continue; }
                    if (canImplant) mgr.RequestImplantSale(pawn, implantHediff);
                }
            }
        }

        /// <summary>快饿死或已经欠账，才会想到卖身上的东西；具体卖什么由 TickBody 决定。</summary>
        internal static bool WantsToSellBodyPart(Pawn pawn, PrisonersPayToEat2Manager mgr)
        {
            if (pawn?.needs?.food == null) return false;
            if (pawn.needs.food.CurLevelPercentage > HungryThreshold) return false;
            // 自愿卖身上的东西是贫困囚犯的救命手段，不是有钱囚犯的副业；儿童包含父母可代付余额。
            if (mgr.AvailableBalance(pawn) >= PrisonersPayToEat2Mod.Settings.organSaleTriggerBalance) return false;
            return true;
        }

        /// <summary>快饿死或已经欠账，才会想到卖器官。</summary>
        internal static bool WantsToSellOrgan(Pawn pawn, PrisonersPayToEat2Manager mgr)
        {
            if (!WantsToSellBodyPart(pawn, mgr)) return false;
            if (!mgr.CanHarvestOrgans(pawn)) return false;
            return true;
        }
    }
}
