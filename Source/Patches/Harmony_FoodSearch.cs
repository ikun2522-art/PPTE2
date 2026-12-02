using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Blocks colony prisoners (meal-credit disabled) from being assigned a food source they
    /// cannot afford — at the <see cref="FoodUtility.TryFindBestFoodSourceFor"/> stage, before
    /// any food is picked up or dispensed.
    ///
    /// Why this exists in addition to <see cref="Harmony_Ingest"/>: the Ingested prefix can only
    /// refuse a meal once the pawn is already chewing it. For a nutrient-paste dispenser the
    /// hopper feedstock is consumed inside <c>Building_NutrientPasteDispenser.TryDispenseFood</c>,
    /// which runs in the "take meal from dispenser" toil — well before Ingested. So a penniless
    /// prisoner would walk to the dispenser, waste raw ingredients, chew the whole time, then get
    /// blocked at Ingested and loop forever. By nulling the food source here the pawn never gets
    /// the Ingest job at all: no walk, no dispense, no wasted feedstock, no loop.
    /// The Ingested prefix stays as a safety net for paths that bypass this search (food handed
    /// to the prisoner, already-carried food, etc.).
    ///
    /// v2.4.2：否决前先把买不起的候选「临时禁止」并重搜，让更便宜的可负担食物有机会被选中——
    /// 旧实现直接否决整个搜索结果，导致"搜索首选豪华餐但买不起"的囚犯宁可饿死也不去吃旁边的
    /// 便宜米饭（搜索是确定性的，每次重试都命中同一份贵食物）。只有真的没有任何买得起的
    /// 食物时才否决，并以节流消息告知玩家（原先这里静默挨饿，玩家零反馈）。
    /// </summary>
    [HarmonyPatch(typeof(FoodUtility), nameof(FoodUtility.TryFindBestFoodSourceFor))]
    public static class Harmony_FoodSearch
    {
        // 重搜次数上限：每轮排除一个买不起的候选，正常 1-2 轮就收敛，8 只是防异常死循环
        private const int MaxResearchAttempts = 8;
        // 递归重入标记：我们自己在重搜时也会触发本后缀，此时不要再叠加否决/重搜逻辑
        private static bool _researching;

        [HarmonyPostfix]
        public static void Postfix(
            Pawn __0, Pawn __1, bool __2,
            ref Thing foodSource, ref ThingDef foodDef, ref bool __result,
            bool __5, bool __6, bool __7, bool __8, bool __9, bool __10, bool __11,
            bool __12, bool __13, bool __14, bool __15, FoodPreferability __16)
        {
            if (!__result || foodSource == null || _researching) return;
            Pawn eater = __1;
            if (!ShouldBlock(eater, foodDef, foodSource, out _)) return;

            Pawn getter = __0;
            Thing curSource = foodSource;
            ThingDef curDef = foodDef;
            float lastCost = 0f;
            bool accepted = false;
            // 临时禁止记录（搜索结束后原样恢复；整个流程同步执行，其他系统观察不到）
            var toRestore = new List<KeyValuePair<CompForbiddable, bool>>();
            try
            {
                for (int i = 0; i < MaxResearchAttempts; i++)
                {
                    // 买不起当前候选 → 临时禁止它再重搜，让搜索落到次优选（通常更便宜）
                    var comp = curSource.TryGetComp<CompForbiddable>();
                    if (comp == null) break; // 营养膏机等无法禁止的来源：无法排除，只能否决
                    toRestore.Add(new KeyValuePair<CompForbiddable, bool>(comp, comp.Forbidden));
                    comp.Forbidden = true;

                    bool found;
                    Thing nextSource;
                    ThingDef nextDef;
                    _researching = true;
                    try
                    {
                        found = FoodUtility.TryFindBestFoodSourceFor(getter, eater, __2,
                            out nextSource, out nextDef, __5, __6, __7, __8, __9, __10, __11,
                            __12, __13, __14, __15, __16);
                    }
                    finally { _researching = false; }

                    // 没有更多候选，或搜出同一个（库存里的食物不检查禁止标记，会原地踏步）→ 放弃
                    if (!found || nextSource == null || nextSource == curSource) break;
                    curSource = nextSource;
                    curDef = nextDef;
                    if (!ShouldBlock(eater, curDef, curSource, out lastCost)) { accepted = true; break; }
                }
            }
            finally
            {
                for (int i = 0; i < toRestore.Count; i++)
                    toRestore[i].Key.Forbidden = toRestore[i].Value;
            }

            if (accepted)
            {
                foodSource = curSource;
                foodDef = curDef;
                __result = true;
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message($"[PPTE2] {eater.LabelShortCap} can't afford the preferred food; fell back to {curDef?.label ?? "?"} x{curSource?.stackCount ?? 0}.");
                return;
            }

            // 地图上真的没有任何该囚犯买得起的食物：否决本次搜索并节流告知玩家。
            // （v2.4.2 之前这里静默否决，囚犯饿死玩家都收不到任何提示。）
            if (lastCost <= 0f) ShouldBlock(eater, curDef, curSource, out lastCost);
            Harmony_Ingest.NotifyBlocked(eater, lastCost,
                PrisonersPayToEat2Manager.Current?.AvailableBalance(eater) ?? 0f);
            foodSource = null;
            foodDef = null;
            __result = false;
        }

        /// <summary>
        /// True when the eater is a colony prisoner who must pay for this meal but can't, and
        /// meal-credit (debt) is off. Mirrors the exemption logic in
        /// <see cref="Harmony_Ingest.ShouldCharge"/> (riot/prison-break skip, ingestible check)
        /// so the two layers agree on who is chargeable.
        /// cost 输出按实际会吃掉的份数估算的餐费（生食/肉干一次会吃多份）。
        /// </summary>
        private static bool ShouldBlock(Pawn eater, ThingDef foodDef, Thing foodSource, out float cost)
        {
            cost = 0f;
            if (eater == null || !PrisonersPayToEat2Manager.IsTicketSubject(eater)) return false;
            var s = PrisonersPayToEat2Mod.Settings;
            // Debt enabled → the Ingested layer lets them eat on credit; don't starve them here.
            if (s.allowMealDebt) return false;
            // Rioting / escaping prisoners eat for free (same as Harmony_Ingest.ShouldCharge).
            if (s.ignoreDuringRiot && (eater.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(eater)))
                return false;

            // Resolve the def of what will actually be eaten. For a dispenser the Thing is the
            // building; the meal def comes from the out-param (MealNutrientPaste). For spawned
            // food the def is on the thing itself and foodDef matches it.
            ThingDef def = foodDef;
            if (def == null)
            {
                if (foodSource is Building_NutrientPasteDispenser disp)
                    def = disp.DispensableDef;
                else
                    def = foodSource.def;
            }
            if (def == null || def.ingestible == null) return false;
            // 只对能提供营养的食物收费（与 Harmony_Ingest.ShouldCharge 保持一致）
            if (!Harmony_Ingest.IsChargeableFood(def)) return false;
            // 免费食物（全局全免 / 免费清单 / 每囚犯豁免）不该成为挨饿理由，搜索随便选。
            // 注意：营养膏机没有实体 Thing，直接传解析出的餐品 def，免费清单里的营养膏也能命中。
            // （v2.4.2 修复：旧代码漏查豁免，被豁免的囚犯在赊账关闭时反而一口都吃不上。）
            if (PrisonersPayToEat2Manager.Current?.IsExempt(eater, FeeCategory.Food, def) == true)
                return false;

            // 按实际会吃掉的份数估算（生食/肉干会一次吃多份），否则这里放行、
            // Ingested 前缀再拦下，囚犯就会走到食物前空嚼一轮又吃不到（正是本补丁要避免的循环）。
            cost = MarketPriceHelper.TicketCost(def, eater) * CountUnits.Estimate(eater, foodSource);
            float available = PrisonersPayToEat2Manager.Current?.AvailableBalance(eater) ?? 0f;
            return available < cost;
        }
    }
}
