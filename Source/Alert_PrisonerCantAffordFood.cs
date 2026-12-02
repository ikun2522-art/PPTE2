using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 「有囚犯吃不起饭」警报（v2.4.2 新增）。赊账关闭时，饿着且余额买不起地图上现存
    /// 最便宜收费食物的囚犯会被列出，点击跳转到该囚犯。
    /// 赊账开启时不报（饿了会赊账吃饭，不会挨饿）；地图上没有食物源时不报
    /// （那是"食物不足"，原版已有警报）；食物免费豁免的囚犯不报。
    /// Alert 子类由原版 AlertsReadout 通过反射自动实例化，无需注册、不写入存档，
    /// 卸载 MOD 无残留风险。
    /// </summary>
    public class Alert_PrisonerCantAffordFood : Alert
    {
        private readonly List<Pawn> culprits = new List<Pawn>();

        // 最便宜收费食物基准价（不含个人倍率）的缓存，每天重算一次，避免每次刷新都扫 DefDatabase
        private static float cheapestBaseCost = -1f;
        private static int cheapestBaseCostTick = -1;

        public Alert_PrisonerCantAffordFood()
        {
            defaultLabel = "PPTE2_AlertPrisonerNoFood".Translate();
            defaultExplanation = "PPTE2_AlertPrisonerNoFoodDesc".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        public override AlertReport GetReport()
        {
            culprits.Clear();
            var s = PrisonersPayToEat2Mod.Settings;
            // 赊账开启：饿了会赊账吃，不存在"吃不起而挨饿"
            if (s == null || s.allowMealDebt || s.freeAllFood) return false;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return false;
            RefreshCheapestCost();
            if (cheapestBaseCost <= 0f) return false; // 没有收费食物（全部免费）

            var maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                if (map == null) continue;
                // 地图上没有任何食物源时不报——那是"没有食物"而不是"买不起"，原版有低食物警报
                if (!HasAnyFoodSource(map)) continue;

                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int j = 0; j < prisoners.Count; j++)
                {
                    var p = prisoners[j];
                    if (p == null || p.Dead || !p.Spawned) continue;
                    if (p.needs?.food == null || p.needs.food.CurCategory < HungerCategory.Hungry) continue;
                    if (s.ignoreDuringRiot && (p.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(p))) continue;
                    if (mgr.IsExempt(p, FeeCategory.Food)) continue; // 该囚犯吃饭免费，饿不着
                    // v2.4.3：阈值加 MinTicketCost 下限——实际每餐收费被钳到最低 0.01，
                    // 个人倍率为 0 的囚犯余额 0 时照样买不起，旧实现阈值变 0 就永远不报警。
                    float cheapest = Mathf.Max(cheapestBaseCost * mgr.EffectiveFoodMultiplier(p),
                        MarketPriceHelper.MinTicketCost);
                    if (mgr.AvailableBalance(p) < cheapest)
                        culprits.Add(p);
                }
            }
            return AlertReport.CulpritsAre(culprits);
        }

        private static bool HasAnyFoodSource(Map map)
        {
            // 可食用物品（含尸体）或可采收的植物，任一存在即认为"有食物可买"
            return map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree).Count > 0
                || map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).Count > 0;
        }

        private static void RefreshCheapestCost()
        {
            int now = Find.TickManager.TicksGame;
            if (cheapestBaseCostTick >= 0 && now - cheapestBaseCostTick < 60000) return; // 每天重算一次
            cheapestBaseCostTick = now;
            cheapestBaseCost = MarketPriceHelper.CheapestChargeableBaseCost();
        }
    }
}
