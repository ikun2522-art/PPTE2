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
    ///
    /// v2.5.0 U3 伙食标准（单餐饭票上限，<see cref="PrisonersPayToEat2Manager.EffectiveMealMaxPrice"/>）：
    /// 重搜链路里的"可接受"判定从"买得起"收紧为"买得起且不超标准"——超标准的食物同样被
    /// 临时禁止并重搜，囚犯自动改吃标准内的便宜货。但标准是节约偏好、不是绝食令：
    /// 标准内一无所获时，只要余额还买得起某个超标准食物就放行它（优先级：余额可负担 &gt; 伙食标准），
    /// 且全程不发"吃不起饭"消息/警报——那不是穷，是标准低。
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
            if (eater == null || !eater.Spawned) return;
            // v2.4.3：躺着的自我搜索（getter == eater 且卧姿）只可能是原版
            // ThinkNode_ConditionalMustKeepLyingDown 的"有食物就醒来吃饭"探测——否决它会让
            // 饿极的破产囚犯永远不醒，直接睡过整个饥饿过程直到饿死。躺着的探测一律放行；
            // 醒来后站着的那次搜索才会真正执行否决（那时玩家能收到节流消息）。
            // 注意不影响狱警喂饭路径：那边 getter 是狱警，eater 才是囚犯（躺不躺都照否决）。
            if (eater == __0 && eater.GetPosture().Laying()) return;
            // v2.5.0 U3：拦下理由分两档——"买不起"（余额不足，原有逻辑）与"超伙食标准"
            // （买得起，但单餐饭票花费超过上限）。两者都进入下方的排除重搜，但语义不同：
            // 超标准只是典狱长的节约偏好，标准内找不到食物时必须放行买得起的（见 fallback 兜底），
            // 且全程不触发"吃不起饭"消息——那不是穷，是标准低。
            float lastCost;
            bool curOverBudgetOnly;
            if (!ShouldBlock(eater, foodDef, foodSource, out lastCost))
            {
                if (!IsOverMealBudget(eater, foodDef, foodSource, out lastCost)) return;
                curOverBudgetOnly = true;
            }
            else curOverBudgetOnly = false;

            Pawn getter = __0;
            Thing curSource = foodSource;
            ThingDef curDef = foodDef;
            bool accepted = false;
            // v2.5.0 兜底候选：买得起但超标准的食物（多个候选里取花费最低的）。
            // 标准内一无所获时放行它——优先级：余额可负担 > 伙食标准（标准是节约偏好，不是绝食令）。
            Thing fallbackSource = null;
            ThingDef fallbackDef = null;
            float fallbackCost = 0f;
            if (curOverBudgetOnly)
            {
                fallbackSource = curSource;
                fallbackDef = curDef;
                fallbackCost = lastCost;
            }
            // 临时禁止记录（搜索结束后原样恢复；整个流程同步执行，其他系统观察不到）
            var toRestore = new List<KeyValuePair<CompForbiddable, bool>>();
            try
            {
                for (int i = 0; i < MaxResearchAttempts; i++)
                {
                    // v2.4.3：库存里的食物不检查禁止标记（重搜永远原地踏步，旧实现只能整体否决，
                    // 囚犯守着地图上买得起的食物饿死）。买不起/超标准的库存食物先丢到地上——落地后
                    // 就能被临时禁止，重搜自然落到次优选。
                    // 有意设计：即使最终仍整体否决，丢出来的食物也不收回库存——收回会导致下个
                    // 思考周期重复"丢出→否决"的搬运循环；让它留在地上（可正常被搬走/吃完）。
                    if (curSource.ParentHolder is Pawn_InventoryTracker inv && inv.pawn == eater)
                    {
                        Thing beforeDrop = curSource;
                        if (!inv.innerContainer.TryDrop(curSource, eater.Position, eater.Map,
                                ThingPlaceMode.Near, out Thing dropped) || dropped == null)
                            break; // 丢不出来（理论上不会发生）：放弃重搜，走否决/兜底
                        curSource = dropped;
                        curDef = dropped.def;
                        // 兜底若指向刚丢出的那件，同步刷新为落地后的 Thing（TryDrop 整堆丢出时
                        // 通常是同一实例，这里防御性刷新，避免引用到已不在原位的对象）
                        if (fallbackSource == beforeDrop)
                        { fallbackSource = curSource; fallbackDef = curDef; }
                    }
                    // v2.5.0：当前候选只是"超标准但买得起"→ 记为/更新兜底（取花费最低者），
                    // 然后照常排除它，继续找标准内的食物
                    if (curOverBudgetOnly && (fallbackSource == null || lastCost <= fallbackCost))
                    {
                        fallbackSource = curSource;
                        fallbackDef = curDef;
                        fallbackCost = lastCost;
                    }
                    // 买不起/超标准的当前候选 → 临时禁止它再重搜，让搜索落到次优选（通常更便宜）
                    var comp = curSource.TryGetComp<CompForbiddable>();
                    if (comp == null) break; // 营养膏机等无法禁止的来源：无法排除，只能否决/兜底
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

                    // 没有更多候选，或搜出同一个 → 放弃
                    if (!found || nextSource == null || nextSource == curSource) break;
                    curSource = nextSource;
                    curDef = nextDef;
                    if (!ShouldBlock(eater, curDef, curSource, out lastCost))
                    {
                        // v2.5.0：买得起还要再过伙食标准——标准之内才真正接受
                        if (!IsOverMealBudget(eater, curDef, curSource, out lastCost))
                        { accepted = true; break; }
                        curOverBudgetOnly = true;
                    }
                    else curOverBudgetOnly = false;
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

            // v2.5.0 U3：标准内没有任何可得食物，但存在"买得起只是超标准"的兜底 → 放行。
            // 余额可负担 > 伙食标准：标准是节约偏好，绝不能因此饿死囚犯。
            // 静默放行，不发"吃不起饭"消息/警报（那不是穷，是标准低）。
            if (fallbackSource != null)
            {
                foodSource = fallbackSource;
                foodDef = fallbackDef;
                __result = true;
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message($"[PPTE2] {eater.LabelShortCap} found no food within the meal budget; allowing {fallbackDef?.label ?? "?"} (over budget but affordable).");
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
        /// 该食物对这囚犯是否"要收钱"；要收钱则按实际会吃掉的份数（生食/肉干一次吃多份）
        /// 输出估算餐费 cost。与 <see cref="Harmony_Ingest.ShouldCharge"/> 的豁免口径一致
        /// （暴动/越狱免费、非营养食物不收、全局全免/免费清单/每囚犯豁免不收）。
        /// 不含赊账开关与余额判断——那是 <see cref="ShouldBlock"/> 的事；
        /// v2.5.0 伙食标准（<see cref="IsOverMealBudget"/>）与它共用本判定。
        /// </summary>
        private static bool TryGetChargedCost(Pawn eater, ThingDef foodDef, Thing foodSource, out float cost)
        {
            cost = 0f;
            if (eater == null || !PrisonersPayToEat2Manager.IsTicketSubject(eater)) return false;
            var s = PrisonersPayToEat2Mod.Settings;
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
            return true;
        }

        /// <summary>
        /// True when the eater is a colony prisoner who must pay for this meal but can't, and
        /// meal-credit (debt) is off. Mirrors the exemption logic in
        /// <see cref="Harmony_Ingest.ShouldCharge"/> (riot/prison-break skip, ingestible check)
        /// so the two layers agree on who is chargeable.
        /// cost 输出按实际会吃掉的份数估算的餐费（生食/肉干一次会吃多份）。
        /// internal：v2.4.3 起 Patch_BestFoodSourceOnMap（营养膏机缺料回退路径）也复用它。
        /// </summary>
        internal static bool ShouldBlock(Pawn eater, ThingDef foodDef, Thing foodSource, out float cost)
        {
            cost = 0f;
            if (!TryGetChargedCost(eater, foodDef, foodSource, out cost)) return false;
            // Debt enabled → the Ingested layer lets them eat on credit; don't starve them here.
            if (PrisonersPayToEat2Mod.Settings.allowMealDebt) return false;
            float available = PrisonersPayToEat2Manager.Current?.AvailableBalance(eater) ?? 0f;
            return available < cost;
        }

        /// <summary>
        /// v2.5.0 U3 伙食标准：食物要收钱，但单餐饭票花费超过该囚犯的上限
        /// （<see cref="PrisonersPayToEat2Manager.EffectiveMealMaxPrice"/>，0 = 不限）。
        /// 免费/豁免食物不花钱，天然不受标准约束；与余额无关（买不买得起是 ShouldBlock 的事）。
        /// 调用方必须保证"余额可负担 &gt; 伙食标准"的优先级——本方法只回答"超没超标"。
        /// </summary>
        internal static bool IsOverMealBudget(Pawn eater, ThingDef foodDef, Thing foodSource, out float cost)
        {
            cost = 0f;
            if (!TryGetChargedCost(eater, foodDef, foodSource, out cost)) return false;
            float max = PrisonersPayToEat2Manager.Current?.EffectiveMealMaxPrice(eater) ?? 0f;
            return max > 0f && cost > max;
        }
    }

    /// <summary>
    /// v2.4.3：营养膏机缺料时原版 JobGiver_GetFood 会改用 <see cref="FoodUtility.BestFoodSourceOnMap"/>
    /// 重新选食物（这条路径不经过 TryFindBestFoodSourceFor 的外层结果，主补丁拦不到）。
    /// 不补的话：囚犯买得起营养膏 → 膏机缺料 → 回退选中买不起的餐 → 走过去空嚼 →
    /// 被 Ingested 前缀拦下 → 工作结束 → 下个思考周期重复，形成走路空转循环。
    ///
    /// 注意：TryFindBestFoodSourceFor 内部也会调用本方法（带 allowDispenserFull: true），
    /// 本补丁绝不能否决那次内部调用——否则外层搜索会在主补丁的"排除重搜"逻辑生效前
    /// 就被掏空结果，等于把 v2.4.2 的便宜食物回退功能弄没了。只有 JobGiver_GetFood 的
    /// 回退调用会把两种膏机都排除（allowDispenserFull/Empty 均 false），用它做路径识别。
    /// （否决后 job 为 null，囚犯原地等待，不消耗任何东西。）
    /// </summary>
    [HarmonyPatch(typeof(FoodUtility), nameof(FoodUtility.BestFoodSourceOnMap))]
    public static class Patch_BestFoodSourceOnMap
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn getter, Pawn eater, ref Thing __result, ref ThingDef foodDef,
            bool __8, bool __9) // __8=allowDispenserFull, __9=allowDispenserEmpty（按位置注入）
        {
            if (__result == null) return;
            // 只拦 JobGiver_GetFood 的膏机缺料回退（两种膏机都被排除）；主搜索的内部调用
            // (allowDispenserFull: true) 以及其他搜索用途一律放行
            if (__8 || __9) return;
            if (eater == null || !eater.Spawned) return;
            // 躺着（睡醒探测等）不否决，理由同主补丁
            if (eater.GetPosture().Laying()) return;
            if (!Harmony_FoodSearch.ShouldBlock(eater, foodDef, __result, out float cost)) return;
            Harmony_Ingest.NotifyBlocked(eater, cost,
                PrisonersPayToEat2Manager.Current?.AvailableBalance(eater) ?? 0f);
            __result = null;
        }
    }
}
