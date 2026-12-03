using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Converts a food item into the ticket cost a prisoner must pay to eat it.
    /// Cost = market value (silver) * silverToTicketRate * global foodPriceMultiplier * prisoner.foodMultiplier
    /// Supports fractional tickets (e.g. 0.01) — minimum 0.01 per meal.
    /// </summary>
    public static class MarketPriceHelper
    {
        public const float MinTicketCost = 0.01f;

        /// <summary>Approximate market value of a single unit of food, in silver.</summary>
        public static float FoodMarketValue(Thing food)
        {
            if (food == null || food.def == null) return 0f;
            return FoodMarketValue(food.def);
        }

        /// <summary>
        /// Approximate market value by def alone. Needed for food sources that have no
        /// materialised Thing yet (e.g. a nutrient-paste dispenser whose meal is only
        /// spawned at dispense time — the cost must be estimated from the dispensable def).
        /// </summary>
        public static float FoodMarketValue(ThingDef def)
        {
            if (def == null) return 0f;
            float per = def.BaseMarketValue;
            // Nutrient paste dispenser meals have no intrinsic def market value; price by nutrition
            if (per <= 0.01f && def.ingestible != null)
            {
                per = def.ingestible.CachedNutrition * 10f;
            }
            return per;
        }

        public static float TicketCost(Thing food, Pawn prisoner)
        {
            if (food == null) return 0f;
            return TicketCost(food.def, prisoner);
        }

        /// <summary>
        /// Ticket cost by def. Works for both spawned meals and dispenser meals (where the
        /// actual Thing is only created at dispense time). Uses the same custom-price →
        /// market-value formula as the Thing overload.
        /// </summary>
        public static float TicketCost(ThingDef foodDef, Pawn prisoner)
        {
            if (foodDef == null) return 0f;
            var s = PrisonersPayToEat2Mod.Settings;
            var mgr = PrisonersPayToEat2Manager.Current;
            float personalMultiplier = mgr?.EffectiveFoodMultiplier(prisoner) ?? 1f;

            // 1) per-food override (absolute ticket price) takes top priority
            if (s.customFoodPrices != null && s.customFoodPrices.TryGetValue(foodDef.defName, out float custom))
            {
                float overrideCost = custom * personalMultiplier;
                return UnityEngine.Mathf.Max(overrideCost, MinTicketCost);
            }

            // 2) fallback: market-value formula
            float perItem = FoodMarketValue(foodDef);
            float ticketPerSilver = s.silverToTicketRate;
            float formulaCost = perItem * ticketPerSilver * s.foodPriceMultiplier * personalMultiplier;
            return UnityEngine.Mathf.Max(formulaCost, MinTicketCost);
        }
        /// <summary>
        /// 全图最便宜收费食物的理论单价（个人倍率 = 1；免费清单中的食物不参与）。
        /// 返回 0 表示没有任何收费食物（全免费）。挨饿警报用它判断"是否连最便宜的都买不起"。
        /// </summary>
        public static float CheapestChargeableBaseCost()
        {
            var s = PrisonersPayToEat2Mod.Settings;
            float best = float.MaxValue;
            foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def == null || def.ingestible == null) continue;
                if (!def.IsNutritionGivingIngestible) continue;
                if (s.FreeFoodSet != null && s.FreeFoodSet.Contains(def.defName)) continue; // 对所有人免费（v2.4.4：HashSet 缓存）
                float cost = (s.customFoodPrices != null && s.customFoodPrices.TryGetValue(def.defName, out float custom))
                    ? custom
                    : FoodMarketValue(def) * s.silverToTicketRate * s.foodPriceMultiplier;
                cost = UnityEngine.Mathf.Max(cost, MinTicketCost);
                if (cost < best) best = cost;
            }
            return best == float.MaxValue ? 0f : best;
        }

        // v2.4.4：全 DefDatabase 扫描不便宜，结果每天才可能有意义地变化。
        // 挨饿警报（每 24 tick 重算）与「囚犯」标签页概览条（每 30 tick）共用这个每日缓存。
        private static float cheapestDailyCache = -1f;
        private static int cheapestDailyTick = -1;

        /// <summary>CheapestChargeableBaseCost 的每日缓存版（高频调用方用）。</summary>
        public static float CheapestChargeableBaseCostCached()
        {
            int now = Find.TickManager.TicksGame;
            if (cheapestDailyTick >= 0 && now - cheapestDailyTick < 60000) return cheapestDailyCache;
            cheapestDailyTick = now;
            return cheapestDailyCache = CheapestChargeableBaseCost();
        }
    }
}