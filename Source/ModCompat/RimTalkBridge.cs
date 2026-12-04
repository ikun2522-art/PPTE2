using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// RimTalk（AI 对话，packageId cj.rimtalk）软兼容：全反射，不引用其程序集。
    ///
    /// 联动内容：
    ///   1) 向 RimTalk 注册囚犯饭票上下文——pawn 变量 {{pawn.mealtickets}}，以及锚定在
    ///      health 分区后的 "Meal ticket" 段落（余额/欠款/动机/已卖器官/未还借款/吃不起饭），
    ///      让 AI 生成囚犯对话时知道自己的经济处境；
    ///   2) 关键事件主动触发囚犯对话（TalkService.GenerateTalk）——吃不起饭被拦、提出赎身、
    ///      请求卖器官、乞讨、借款、抢劫。每次被接受的调用都会产生一次真实的 LLM API 请求，
    ///      因此每个触发类型按囚犯独立冷却节流（生成被拒时不进入冷却，允许稍后重试）。
    ///
    /// 反射目标（v1.6 程序集确认；1.7 走版本回退加载同一程序集）：
    ///   RimTalk.API.RimTalkPromptAPI.RegisterPawnVariable(string, string, Func&lt;Pawn,string&gt;, string, int)
    ///   RimTalk.API.RimTalkPromptAPI.InjectPawnSection(string, string, ContextCategory, InjectPosition, Func&lt;Pawn,string&gt;, int)
    ///   RimTalk.API.ContextCategories+Pawn.Health（static readonly 字段，锚点实例）
    ///   RimTalk.API.ContextHookRegistry+InjectPosition（枚举，After）
    ///   RimTalk.Service.TalkService.GenerateTalk(TalkRequest)
    ///   RimTalk.Data.TalkRequest(string prompt, Pawn initiator, Pawn recipient, TalkType talkType)
    ///   RimTalk.Source.Data.TalkType（枚举，Event）
    /// 任一解析失败则整体静默停用，只记录一次日志。
    /// </summary>
    public static class RimTalkBridge
    {
        public const string PackageId = "cj.rimtalk";

        /// <summary>对话触发类型（节流按 触发类型×囚犯 独立计算）。</summary>
        public enum TalkTriggerKind : byte
        {
            MealBlocked = 0,
            RansomPlea = 1,
            OrganSale = 2,
            Begging = 3,
            Loan = 4,
            Robbery = 5
        }

        private static bool? _present;
        public static bool Present
        {
            get
            {
                if (_present.HasValue) return _present.Value;
                _present = false;
                foreach (var mc in LoadedModManager.RunningModsListForReading)
                    if (string.Equals(mc.PackageId, PackageId, StringComparison.OrdinalIgnoreCase))
                    { _present = true; break; }
                return _present.Value;
            }
        }

        public static bool Active =>
            Present
            && PrisonersPayToEat2Mod.Settings != null
            && PrisonersPayToEat2Mod.Settings.enableRimTalkIntegration
            && EnsureInit();

        // ================= 反射（惰性解析一次；失败整体停用） =================

        private static bool initTried;
        private static bool initOk;
        private static MethodInfo registerPawnVariable; // RimTalkPromptAPI.RegisterPawnVariable
        private static MethodInfo injectPawnSection;    // RimTalkPromptAPI.InjectPawnSection
        private static object healthAnchor;             // ContextCategories.Pawn.Health 实例
        private static object injectAfter;              // InjectPosition.After 枚举值
        private static ConstructorInfo talkRequestCtor; // TalkRequest(string, Pawn, Pawn, TalkType)
        private static object talkTypeEvent;            // TalkType.Event 枚举值
        private static MethodInfo generateTalk;         // TalkService.GenerateTalk

        private static bool EnsureInit()
        {
            if (initTried) return initOk;
            initTried = true;
            initOk = false;
            try
            {
                var apiType = Type.GetType("RimTalk.API.RimTalkPromptAPI, RimTalk");
                var categoriesType = Type.GetType("RimTalk.API.ContextCategories+Pawn, RimTalk");
                var registryType = Type.GetType("RimTalk.API.ContextHookRegistry, RimTalk");
                var talkServiceType = Type.GetType("RimTalk.Service.TalkService, RimTalk");
                var talkRequestType = Type.GetType("RimTalk.Data.TalkRequest, RimTalk");
                var talkTypeType = Type.GetType("RimTalk.Source.Data.TalkType, RimTalk");
                if (apiType == null || categoriesType == null || registryType == null
                    || talkServiceType == null || talkRequestType == null || talkTypeType == null)
                    return initOk;

                var contextCategoryType = Type.GetType("RimTalk.API.ContextCategory, RimTalk");
                var injectPositionType = registryType.GetNestedType("InjectPosition");
                if (contextCategoryType == null || injectPositionType == null) return initOk;

                registerPawnVariable = apiType.GetMethod("RegisterPawnVariable", BindingFlags.Public | BindingFlags.Static);
                injectPawnSection = apiType.GetMethod("InjectPawnSection", BindingFlags.Public | BindingFlags.Static);
                generateTalk = talkServiceType.GetMethod("GenerateTalk", BindingFlags.Public | BindingFlags.Static);
                talkRequestCtor = talkRequestType.GetConstructor(
                    new[] { typeof(string), typeof(Pawn), typeof(Pawn), talkTypeType });

                var healthField = categoriesType.GetField("Health", BindingFlags.Public | BindingFlags.Static);
                healthAnchor = healthField?.GetValue(null);
                injectAfter = Enum.Parse(injectPositionType, "After");
                talkTypeEvent = Enum.Parse(talkTypeType, "Event");

                initOk = registerPawnVariable != null && injectPawnSection != null && generateTalk != null
                    && talkRequestCtor != null && healthAnchor != null;
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] RimTalk bridge init exception (integration disabled): {ex.Message}");
                initOk = false;
            }
            if (!initOk)
                Log.Warning("[PPTE2] RimTalk detected but its API shape changed; dialogue integration disabled.");
            return initOk;
        }

        // ================= 提示词上下文注册（PPTELateInit 在 Defs 加载完成后调用一次） =================

        /// <summary>向 RimTalk 注册 pawn 变量与上下文段落。重复调用安全（其注册表按 modId 覆盖）。</summary>
        public static void RegisterPromptHooks()
        {
            if (!Active) return;
            try
            {
                // pawn 变量：{{pawn.mealtickets}}（仅供玩家自定义提示词模板使用）
                registerPawnVariable.Invoke(null, new object[]
                {
                    "AAA.PrisonersPayToEat2", "mealtickets",
                    (Func<Pawn, string>)MealTicketVariable,
                    "Meal ticket balance of this prisoner (Prisoners Pay To Eat 2). Empty for non-prisoners.",
                    100
                });

                // 上下文段落：锚定在 health 分区之后，AI 生成囚犯对话时可见
                injectPawnSection.Invoke(null, new object[]
                {
                    "AAA.PrisonersPayToEat2", "Meal ticket",
                    healthAnchor, injectAfter,
                    (Func<Pawn, string>)MealTicketSection,
                    100
                });

                if (PrisonersPayToEat2Mod.Settings.logVerbose)
                    Log.Message("[PPTE2] RimTalk prompt hooks registered (variable + section).");
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] RimTalk prompt hook registration failed: {ex.Message}");
            }
        }

        /// <summary>pawn 变量 {{pawn.mealtickets}}：余额文本，非付费主体返回空串。</summary>
        private static string MealTicketVariable(Pawn pawn)
        {
            if (!PrisonersPayToEat2Manager.IsTicketSubject(pawn)) return "";
            var mgr = PrisonersPayToEat2Manager.Current;
            return mgr == null ? "" : mgr.Balance(pawn).ToString("0.##");
        }

        /// <summary>注入的 "Meal ticket" 段落：囚犯饭票经济状态（一两行，英文给 LLM）。非付费主体返回 null。</summary>
        private static string MealTicketSection(Pawn pawn)
        {
            if (!PrisonersPayToEat2Manager.IsTicketSubject(pawn)) return null;
            var mgr = PrisonersPayToEat2Manager.Current;
            var s = PrisonersPayToEat2Mod.Settings;
            if (mgr == null || s == null) return null;

            float balance = mgr.Balance(pawn);
            var sb = new StringBuilder(96);
            sb.Append("Meal tickets: ").Append(balance.ToString("0.##"));
            sb.Append(" (prisoners here must pay meal tickets for food, earned by working or selling organs)");

            if (balance < -0.001f)
                sb.Append(" | in debt ").Append(balance.ToString("0.##"));

            // 吃不起饭：与挨饿警报同一判定（赊账关闭时才有"买不起"一说）
            if (!s.allowMealDebt)
            {
                float cheapestBase = MarketPriceHelper.CheapestChargeableBaseCostCached();
                if (cheapestBase > 0f)
                {
                    float need = UnityEngine.Mathf.Max(cheapestBase * mgr.EffectiveFoodMultiplier(pawn),
                        MarketPriceHelper.MinTicketCost);
                    if (mgr.AvailableBalance(pawn) < need)
                        sb.Append(" | cannot afford any food right now");
                }
            }

            var d = mgr.DataFor(pawn);
            if (d != null)
            {
                var sold = new List<string>(2);
                if (d.kidneyTaken) sold.Add("kidney");
                if (d.lungLobeTaken) sold.Add("lung lobe");
                if (sold.Count > 0)
                    sb.Append(" | has sold organs for food: ").Append(string.Join(", ", sold));
            }

            float owed = mgr.OutstandingOwed(pawn);
            if (owed > 0.001f)
                sb.Append(" | owes ").Append(owed.ToString("0.##")).Append(" tickets to other prisoners");

            // 动机（内置劳工系统开启时才有意义）
            if (PrisonerWorkSystem.Active && s.enableMotivation && pawn.IsPrisonerOfColony)
            {
                float motivation = PrisonerWorkSystem.MotivationLevel(pawn);
                if (motivation >= 0f)
                    sb.Append(" | work motivation: ").Append(motivation.ToStringPercent());
            }
            return sb.ToString();
        }

        // ================= 事件对话触发 =================

        // 同一囚犯同一触发类型的冷却（TicksGame）。AI 对话真实消耗用户的 LLM API 额度，必须节流。
        private static readonly Dictionary<long, int> lastTalkTick = new Dictionary<long, int>();

        /// <summary>读档/换存档时清空进程级节流表（thingIDNumber 跨存档会复用）。</summary>
        public static void ResetTransientState() => lastTalkTick.Clear();

        private static int CooldownTicks(TalkTriggerKind kind)
        {
            switch (kind)
            {
                case TalkTriggerKind.RansomPlea:
                case TalkTriggerKind.OrganSale:
                case TalkTriggerKind.Loan:
                    return 60000;   // 1 天：这类请求本身就有冷却，双保险
                default:
                    return 30000;   // 0.5 天：吃不起饭/乞讨/抢劫
            }
        }

        /// <summary>
        /// 触发一次囚犯对话（事件驱动，TalkType.Event）。prompt 用第二人称写给 LLM（与 RimTalk
        /// 官方事件提示词同风格）。生成被 RimTalk 拒绝（AI 忙/囚犯睡着/间隔未到）时不进入冷却。
        /// </summary>
        public static void TriggerTalk(TalkTriggerKind kind, Pawn initiator, Pawn recipient, string prompt)
        {
            if (!Active || initiator == null || string.IsNullOrEmpty(prompt)) return;
            if (initiator.Dead || !initiator.Spawned) return;

            int now = Find.TickManager.TicksGame;
            long key = ((long)initiator.thingIDNumber << 8) | (byte)kind;
            if (lastTalkTick.TryGetValue(key, out int last) && now - last < CooldownTicks(kind)) return;

            try
            {
                var request = talkRequestCtor.Invoke(new object[] { prompt, initiator, recipient, talkTypeEvent });
                if (generateTalk.Invoke(null, new object[] { request }) is bool accepted && accepted)
                {
                    lastTalkTick[key] = now;
                    if (PrisonersPayToEat2Mod.Settings.logVerbose)
                        Log.Message($"[PPTE2] RimTalk triggered: {kind} for {initiator.LabelShortCap}.");
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] RimTalk TriggerTalk '{kind}' failed: {ex.Message}");
            }
        }

        // ================= 各事件的提示词（英文，第二人称，与 RimTalk 官方文风一致） =================

        public static void TalkMealBlocked(Pawn prisoner, float cost) =>
            TriggerTalk(TalkTriggerKind.MealBlocked, prisoner, null,
                "You are a prisoner who just tried to eat but could not afford the meal tickets " +
                "and were turned away hungry. Complain or beg out loud about your hunger " +
                "and this colony's pay-to-eat rule.");

        public static void TalkRansomPlea(Pawn prisoner, float cost) =>
            TriggerTalk(TalkTriggerKind.RansomPlea, prisoner, null,
                $"You are a prisoner asking to buy back your freedom with {cost:0.##} meal tickets " +
                "you saved up. Plead your case out loud.");

        public static void TalkOrganSalePlea(Pawn prisoner, string organLabel) =>
            TriggerTalk(TalkTriggerKind.OrganSale, prisoner, null,
                $"You are a prisoner offering to sell your own {organLabel} for meal tickets " +
                "because you cannot afford food. Say something desperate about this decision.");

        public static void TalkBegging(Pawn beggar, Pawn target) =>
            TriggerTalk(TalkTriggerKind.Begging, beggar, target,
                $"You are a starving prisoner begging {target?.LabelShort ?? "someone"} " +
                "for a few meal tickets. Say it out loud.");

        public static void TalkLoan(Pawn borrower, Pawn lender, float amount, float interest) =>
            TriggerTalk(TalkTriggerKind.Loan, borrower, lender,
                $"You just borrowed {amount:0.##} meal tickets from {lender?.LabelShort ?? "another prisoner"} " +
                $"at {interest * 100f:0}% interest because you could not afford food. Say something about it.");

        public static void TalkRobbery(Pawn robber, Pawn victim) =>
            TriggerTalk(TalkTriggerKind.Robbery, robber, victim,
                $"You are a desperate, hungry prisoner shaking down {victim?.LabelShort ?? "another prisoner"} " +
                "for their meal tickets. Threaten them.");
    }
}
