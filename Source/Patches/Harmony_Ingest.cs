using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Charges colony prisoners meal tickets whenever they eat.
    /// Cost comes from <see cref="MarketPriceHelper.TicketCost(Thing, Pawn)"/>; balances support
    /// fractional tickets. When tickets run out and meal credit is enabled (default) the meal is
    /// still eaten but the balance goes negative (debt); wages and other income repay the debt
    /// first. When credit is disabled the meal is refused entirely (food is kept, not wasted).
    /// Riot/escaping prisoners skip the check when ignoreDuringRiot is on.
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
    public static class Harmony_Ingest
    {
        // 单价在前缀里算出，供扣款和"没钱不吃"的拦截判断共用；份数先按饥饿度估算，
        // 进食结束后用 stackCount 的实际差值修正（见 Postfix）。
        private class IngestEvent
        {
            public float unitCost;
            public int units = 1;      // 估算份数（用于前置拦截判断；尸体等堆叠不变的场景也用它计费）
            public int stackBefore;    // 进食前的堆叠数，用于事后精确算份数
            public bool consumable;    // 前缀时可正常食用（未被销毁、未在燃烧）
            public bool drugPurchase; // v2.5.1：自主购买的成瘾品，严格付款且不允许赊账
            public bool applicable;
            public float TicketCost => unitCost * units;
        }

        private static readonly ConditionalWeakTable<Thing, IngestEvent> pending = new ConditionalWeakTable<Thing, IngestEvent>();
        // v2.4.6：CWT 没有 Count；用镜像计数让"不适用"路径（全图动物/殖民者的每一餐都会走到）
        // 在表空时跳过带锁的 Remove。表只在一次 Ingested 的前后缀之间非空，计数严格跟住增删。
        private static int pendingCount;

        // 赊账关闭时"没钱不吃"的提示节流：同一囚犯每 0.1 天最多弹一次消息
        // （进食尝试会随饥饿周期反复发生，不节流会刷屏）。
        // v2.4.2 起主要触发点移到 Harmony_FoodSearch 的否决路径（搜索被否决后根本不会
        // 走到 Ingested，这里只剩"绕过搜索"的兜底路径）。
        private static readonly Dictionary<int, int> lastBlockedMsgTick = new Dictionary<int, int>();
        private const int BlockedMsgIntervalTicks = 6000;

        // 赊账吃饭的欠账消息节流：同一囚犯每 0.5 天最多一条（穷囚犯每顿饭都赊账，
        // 不节流会按"每顿一条"刷屏）。飘字不受影响，每顿都有。
        private static readonly Dictionary<int, int> lastCreditMsgTick = new Dictionary<int, int>();
        private const int CreditMsgIntervalTicks = 30000;

        /// <summary>读档/换存档时清空进程级节流表（thingIDNumber 跨存档会复用，不能留着）。</summary>
        public static void ResetTransientState()
        {
            lastBlockedMsgTick.Clear();
            lastCreditMsgTick.Clear();
            // pending 以 Thing 引用为键（跨存档不复用），事实上只在单次 Ingested 调用期间非空；
            // 镜像计数归零即可，弱引用条目随旧存档的 Thing 被 GC 自然回收
            pendingCount = 0;
        }

        [HarmonyPrefix]
        public static bool Prefix(Thing __instance, Pawn ingester)
        {
            // v2.4.4：先判定再分配。本补丁对全图所有 pawn（殖民者/动物/访客）的每一餐都会
            // 触发，绝大多数不适用本 MOD——旧实现无条件 new IngestEvent()，动物多的存档里
            // 是持续的 GC 压力。不适用时零分配。
            if (!ShouldCharge(ingester, __instance, out float unitCost))
            {
                // 防御性清理：若上一次 Ingested 异常中断留下了条目，别让这次误扣费
                // （v2.4.6：表空时跳过带锁的 CWT Remove——绝大多数进食走这条路）
                if (pendingCount > 0 && pending.Remove(__instance)) pendingCount--;
                return true;
            }
            var evt = new IngestEvent();
            evt.applicable = true;
            evt.unitCost = unitCost;
            evt.units = CountUnits.Estimate(ingester, __instance);
            evt.stackBefore = __instance.stackCount;
            evt.consumable = !__instance.Destroyed && __instance.IngestibleNow;
            evt.drugPurchase = DrugPurchaseSystem.TryGetPurchase(ingester, __instance, out evt.unitCost);
            if (evt.drugPurchase) evt.units = 1;

            // 成瘾品交易永远要求实际付款；普通食物才遵循赊账设置。
            if (evt.drugPurchase || !PrisonersPayToEat2Mod.Settings.allowMealDebt)
            {
                var mgr = PrisonersPayToEat2Manager.Current;
                float available = mgr?.AvailableBalance(ingester) ?? 0f;
                if (available < evt.TicketCost)
                {
                    if (evt.drugPurchase) DrugPurchaseSystem.NotifyBlocked(ingester, evt.TicketCost);
                    else NotifyBlocked(ingester, evt.TicketCost, available);
                    return false;
                }
            }

            if (pendingCount > 0 && pending.Remove(__instance)) pendingCount--;
            pending.Add(__instance, evt);
            pendingCount++;
            return true;
        }

        /// <summary>
        /// 按实际吃掉的份数计费。份数优先用进食前后的 stackCount 差值反推（生食 / 肉干等
        /// 一次会吃多份，饿极了可能十几份）；差值取不到时退回前缀的估算值——
        /// 尸体每次只吃掉一个部位且 numTaken = 0、堆叠不变，这种按 1 份计（与原行为一致）。
        /// 不用 hook IngestedCalculateAmounts：它是 protected 且被 Corpse / Plant 重写。
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(Thing __instance, Pawn ingester)
        {
            // v2.4.6：表空 = 本次进食前缀未登记（不适用/被拦），跳过带锁的 CWT 查询
            if (pendingCount == 0) return;
            if (!pending.TryGetValue(__instance, out var evt) || !evt.applicable)
            {
                // 防御性清理（前缀异常中断留下的条目）；Remove 命中才递减镜像计数
                if (pending.Remove(__instance)) pendingCount--;
                return;
            }
            pending.Remove(__instance);
            pendingCount--;
            if (!evt.consumable) return; // 前缀时已销毁/在燃烧：原版报错空返，没有消耗任何食物

            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            int units;
            // v2.4.3：销毁 ≠ 整叠吃光——ingestible 的 outcomeDoers 可能在只吃 1 份时销毁整叠
            // （旧实现按 stackBefore 整叠计费会多收）。销毁时用估算份数封顶（估算与原版取份数
            // 算法一致），差值可得时仍以差值为准。
            if (__instance.Destroyed) units = Mathf.Min(evt.stackBefore, Mathf.Max(1, evt.units));
            else if (evt.stackBefore > __instance.stackCount) units = evt.stackBefore - __instance.stackCount;
            else units = evt.units;                                                  // 堆叠未变（尸体等）

            float cost = evt.unitCost * units;
            if (evt.drugPurchase) { units = 1; cost = evt.unitCost; }
            float available = mgr.AvailableBalance(ingester);

            if (available >= cost)
            {
                mgr.PayWithSupport(ingester, cost);
                if (evt.drugPurchase) DrugPurchaseSystem.CompletePurchase(ingester);
                if (ingester.Spawned)
                    MoteMaker.ThrowText(ingester.DrawPos, ingester.Map, "-" + cost.ToString("0.##"), new Color(1f, 0.7f, 0.3f));
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message($"[PPTE2] {ingester.LabelShortCap} ate {units}x {__instance.LabelNoCount} for {cost:0.##} tickets. balance={mgr.Balance(ingester):0.##}");
                return;
            }

            // 成瘾品交易不允许欠款；正常情况下前缀已拦住，这里仅处理摄入瞬间的余额变化。
            if (evt.drugPurchase)
            {
                DrugPurchaseSystem.NotifyBlocked(ingester, cost);
                return;
            }

            // 余额不足但赊账开启：吃进嘴里，余额扣成负数（欠款），工资等收入优先还债。
            // 赊账关闭时余额不足已被前缀拦截，走不到这里。
            if (PrisonersPayToEat2Mod.Settings.allowMealDebt)
            {
                mgr.PayWithSupport(ingester, cost);
                float debt = cost - available;
                if (ingester.Spawned)
                {
                    MoteMaker.ThrowText(ingester.DrawPos, ingester.Map, "-" + cost.ToString("0.##"), new Color(1f, 0.7f, 0.3f));
                    // 欠款部分用红色"欠款 +X"标注（旧的红色"+X!"容易被误读成进账）
                    MoteMaker.ThrowText(ingester.DrawPos + new UnityEngine.Vector3(0f, 0f, 0.35f), ingester.Map,
                        "PPTE2_MoteDebt".Translate(debt.ToString("0.##")), Color.red);
                }
                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Warning($"[PPTE2] {ingester.LabelShortCap} ate {units}x {__instance.LabelNoCount} on credit: need={cost:0.##} paid={available:0.##} debt={debt:0.##}");
                // 欠账消息节流：每囚犯每 0.5 天最多一条（穷囚犯每顿都赊，不节流会刷屏）
                int nowTick = Find.TickManager.TicksGame;
                if (!lastCreditMsgTick.TryGetValue(ingester.thingIDNumber, out int lastCredit)
                    || nowTick - lastCredit >= CreditMsgIntervalTicks)
                {
                    lastCreditMsgTick[ingester.thingIDNumber] = nowTick;
                    Messages.Message("PPTE2_MealOnCredit".Translate(ingester.LabelShortCap,
                            __instance.LabelNoCount, debt.ToString("0.##"), PPTEName.Ticket),
                        ingester, MessageTypeDefOf.RejectInput);
                }
                // 欠账压力（心情 -5；同 def 不叠加，只刷新持续时间）
                var debtThought = PrisonersPayToEat2Manager.GetThought("PPTE2_MealDebt");
                if (debtThought != null)
                    ingester.needs?.mood?.thoughts?.memories?.TryGainMemory(debtThought);
                return;
            }

            // 赊账关闭、前缀放行但实际份数超出估算（理论上不会发生：估算与原版取份数的
            // 算法一致）。食物已经吃掉了，这里仍按实际份数扣款，避免变成白吃。
            mgr.PayWithSupport(ingester, cost);
            Log.Warning($"[PPTE2] {ingester.LabelShortCap} ate {units}x {__instance.LabelNoCount} for {cost:0.##} tickets but could only cover {available:0.##} (meal credit disabled); balance can go negative.");
        }

        /// <summary>
        /// 赊账关闭且余额不足时的拒绝提示（带节流）。
        /// internal：v2.4.2 起 Harmony_FoodSearch 的否决路径也复用它（搜索层否决才是主路径，
        /// 否则囚犯"静默挨饿"，玩家完全收不到反馈）。
        /// </summary>
        internal static void NotifyBlocked(Pawn ingester, float cost, float balance)
        {
            if (PrisonersPayToEat2Mod.Settings.logVerbose)
                Log.Warning($"[PPTE2] {ingester.LabelShortCap} couldn't eat: need={cost:0.##} has={balance:0.##} (meal credit disabled, refused)");

            int now = Find.TickManager.TicksGame;
            if (lastBlockedMsgTick.TryGetValue(ingester.thingIDNumber, out int last)
                && now - last < BlockedMsgIntervalTicks) return;
            lastBlockedMsgTick[ingester.thingIDNumber] = now;

            Messages.Message("PPTE2_NoTicketsBlocked".Translate(ingester.LabelShortCap,
                    cost.ToString("0.##"), PPTEName.Ticket, balance.ToString("0.##")),
                ingester, MessageTypeDefOf.RejectInput);
            // v2.4.5：RimTalk 联动——吃不起饭被拦下时让囚犯开口（自带冷却与 API 节流）
            RimTalkBridge.TalkMealBlocked(ingester, cost);
        }

        private static bool ShouldCharge(Pawn ingester, Thing food, out float ticketCost)
        {
            ticketCost = 0f;
            if (ingester == null || food == null) return false;
            if (!PrisonersPayToEat2Manager.IsTicketSubject(ingester))
            {
                // 顺带清理拦截提示的节流记录（释放/招募/越狱后不再需要）。
                // v2.4.5：Count 守卫——本路径对全图所有动物/殖民者的每一餐都触发，
                // 表通常为空，空表 Remove 纯属浪费。
                if (lastBlockedMsgTick.Count > 0)
                    lastBlockedMsgTick.Remove(ingester.thingIDNumber);
                return false;
            }
            var s = PrisonersPayToEat2Mod.Settings;
            if (s.ignoreDuringRiot && (ingester.MentalStateDef != null || InPrisonBreak(ingester)))
                return false;
            // v2.5.1：仅对本次自主购买登记的成瘾品收费，其他药物的药品方案行为保持原样。
            if (DrugPurchaseSystem.TryGetPurchase(ingester, food, out ticketCost)) return true;
            if (!IsChargeableFood(food.def)) return false;
            // 免付费：每囚犯豁免 / 全局豁免（任何食物免费、尸体免费、营养膏免费）
            if (PrisonersPayToEat2Manager.Current?.IsExempt(ingester, FeeCategory.Food, food.def) == true)
                return false;

            ticketCost = MarketPriceHelper.TicketCost(food, ingester);
            return true;
        }

        /// <summary>
        /// 只对"能提供营养的可摄入物"收费：啤酒/仙馔等含营养的照收，
        /// 而魔鬼素、精神茶、醒神药等营养为 0 的药品不该被当成饭收费
        /// （与设置页食物定价列表的过滤条件一致）。
        /// </summary>
        internal static bool IsChargeableFood(ThingDef def)
            => def != null && def.ingestible != null && def.IsNutritionGivingIngestible;

        internal static bool InPrisonBreak(Pawn p)
        {
            if (p?.mindState == null || p.Map == null) return false;
            var lord = p.Map.lordManager?.LordOf(p); // escape lords carry a LordJob named *PrisonBreak*
            return lord != null && lord.LordJob != null
                && lord.LordJob.GetType().Name.Contains("PrisonBreak");
        }
    }

    /// <summary>
    /// 估算一次进食会吃掉几份。逻辑与原版 <c>Thing.IngestedCalculateAmounts</c> 一致
    /// （<c>CeilToInt(饥饿度 / 单份营养)</c>，再被 stackCount 和 maxNumToIngestAtOnce 夹住）。
    /// 正餐的 maxNumToIngestAtOnce = 1，生食 / 肉干等没有该限制，所以份数可能远大于 1。
    /// 仅用于"买不买得起"的前置判断；实际扣费以后缀里 stackCount 的差值为准。
    /// </summary>
    internal static class CountUnits
    {
        public static int Estimate(Pawn eater, Thing food)
        {
            if (eater == null || food == null || food.def == null) return 1;

            float nutritionPerUnit = FoodUtility.NutritionForEater(eater, food);
            if (nutritionPerUnit <= 0.0001f) return 1;

            float wanted = eater.needs?.food?.NutritionWanted
                           ?? (food.GetStatValue(StatDefOf.Nutrition) * food.stackCount);
            var job = eater.jobs?.curJob;
            if (job != null)
            {
                if (job.ingestTotalCount)
                    wanted = food.GetStatValue(StatDefOf.Nutrition) * food.stackCount;
                else if (job.overeat)
                    wanted = Mathf.Max(wanted, 0.75f);
            }

            int units = Mathf.CeilToInt(wanted / nutritionPerUnit);
            units = Mathf.Min(units, food.stackCount);
            int cap = food.def.ingestible?.maxNumToIngestAtOnce ?? 0;
            if (cap > 0) units = Mathf.Min(units, cap);
            return Mathf.Max(units, 1);
        }
    }
}