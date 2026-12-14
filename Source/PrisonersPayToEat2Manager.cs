using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace PrisonersPayToEat2
{
    /// <summary>囚犯社会行为类型（借款/抢劫/乞讨）。</summary>
    public enum SocialFeatureKind { Loan, Robbery, Begging }

    /// <summary>每囚犯对某社会行为的设置：跟随全局 / 强制允许 / 强制禁止。</summary>
    public enum PPTE2SocialSetting { Follow, Allow, Deny }

    /// <summary>儿童饭票扣费模式：先自己的 / 先父母的 / 合并钱包。</summary>
    public enum ChildPayMode { OwnFirst, ParentFirst, MergedPool }

    /// <summary>收费类别（免付费判定用）：食物 / 娱乐 / 卫生 / 医疗（v2.5.0）。</summary>
    public enum FeeCategory { Food, Joy, Hygiene, Medical }

    /// <summary>
    /// 一条未还清的囚犯间借款记录。还款由借方收入自动触发（见
    /// <see cref="PrisonersPayToEat2Manager.AddTickets"/>），还清后从列表移除；
    /// 借方被释放/死亡/越狱则记为坏账（贷方心情减益）。
    /// </summary>
    public class LoanRecord : IExposable
    {
        public int borrowerId;
        public int lenderId;
        public float principal;   // 原始借款额（展示用）
        public float owed;        // 剩余应还（本金+利息）
        public int createdTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref borrowerId, "borrowerId", 0);
            Scribe_Values.Look(ref lenderId, "lenderId", 0);
            Scribe_Values.Look(ref principal, "principal", 0f);
            Scribe_Values.Look(ref owed, "owed", 0f);
            Scribe_Values.Look(ref createdTick, "createdTick", 0);
        }
    }

    /// <summary>
    /// Per-prisoner state. Stored in <see cref="PrisonersPayToEat2Manager"/> keyed by Pawn.thingIDNumber.
    /// </summary>
    public class PrisonerTicketData : IExposable
    {
        public float ticketBalance;
        public float foodMultiplier = 1.0f;   // overrides global food price multiplier
        public float wageMultiplier = 1.0f;   // overrides global wage multiplier
        public PieceRateMode wageMode = PieceRateMode.Follow; // per-prisoner hourly/piece-rate override
        public bool organHarvestOverride;     // explicit per-prisoner override of the global toggle
        public bool organHarvestOverrideEnabled;
        public bool kidneyTaken;
        public bool lungLobeTaken;
        public bool organSaleRequested;              // 囚犯请求卖器官换饭票，等待玩家批准
        public string organSaleRequestedKey;         // 请求的是哪个器官（Kidney / LungLobe）
        public int organSaleDeniedUntilTick = -1;    // 拒绝后的冷却到期时刻（TicksGame）；-1 = 无冷却
        public float ransomTicketOverride;    // ransom tickets needed; 0 = follow global setting
        public float ransomMinDaysOverride;   // minimum days imprisoned; 0 = follow global setting
        public bool ransomRequested;          // prisoner asked to buy freedom, awaiting player decision
        public int ransomDeniedUntilTick = -1; // rejection cooldown (TicksGame); -1 = none
        public PPTE2SocialSetting loanSetting = PPTE2SocialSetting.Follow;     // 借款
        public PPTE2SocialSetting robberySetting = PPTE2SocialSetting.Follow;  // 抢劫
        public PPTE2SocialSetting beggingSetting = PPTE2SocialSetting.Follow;  // 乞讨
        public PPTE2SocialSetting childPaySetting = PPTE2SocialSetting.Follow; // 父母代付（仅儿童）
        public PPTE2SocialSetting workSetting    = PPTE2SocialSetting.Follow;     // 强制工作（内置劳工系统）
        // 免付费：Follow=跟随全局设置，Allow=该类费用全免，Deny=强制收费（覆盖全局豁免）
        public PPTE2SocialSetting foodFeeSetting    = PPTE2SocialSetting.Follow;  // 食物费
        public PPTE2SocialSetting joyFeeSetting     = PPTE2SocialSetting.Follow;  // 娱乐费
        public PPTE2SocialSetting hygieneFeeSetting = PPTE2SocialSetting.Follow;  // 卫生费
        public int requestCooldownUntilTick = -1; // 派系索要冷却到期时刻（TicksGame）；-1 = 无冷却
        public bool playerLoanRequested;               // 囚犯请求向玩家借款，等待玩家在「囚犯饭票」菜单批准
        // 社会行为发起冷却（存档持久化；记录上次发起时的 TicksGame，-1 = 从未发起）
        public int lastLoanAttemptTick = -1;
        public int lastRobAttemptTick = -1;
        public int lastBegAttemptTick = -1;

        // ===== v2.5.0 =====
        public PPTE2SocialSetting medicalFeeSetting = PPTE2SocialSetting.Follow; // 医疗费三态
        public float mealMaxPriceOverride;      // 单餐饭票上限（0 = 跟随全局 defaultMealMaxPrice）
        public float lifetimeEarned;            // 累计进账（工资/器官/索要/乞讨/借款/发放等）
        public float lifetimeSpent;             // 累计支出（吃饭/娱乐/卫生/医疗/赎身/罚款等）
        public float lifetimeFines;             // 累计罚款（lifetimeSpent 的子集，单列展示）
        public int lastAutoReliefTick = -1;     // 上次自动救济（TicksGame）
        public int lastFineTick = -1;           // 上次被罚（满勤奖"今日无罚单"判定）
        public bool isInformant;                // 二五仔（线人）；出狱/死亡自动失效（IsInformantActive）
        public bool informantExposed;           // 线人已暴露：失效并留档
        public int protectionPaidUntilTick = -1; // 狱霸保护费已缴至（TicksGame）
        public int lastArenaFightTick = -1;     // 上次参加斗兽（参赛间隔冷却）

        // ===== v2.5.1 =====
        public PPTE2SocialSetting drugPurchaseSetting = PPTE2SocialSetting.Follow;
        public int lastDrugPurchaseTick = -1;
        public int drugPurchaseThingId = -1;
        public float drugPurchasePrice;
        public int drugPurchaseExpireTick = -1;
        public int lastRouletteTick = -1;
        public int redemptionCooldownUntilTick = -1;
        public bool redemptionInProgress;
        // 卖肉 / 卖植入物（自愿交易请求；手术成功才结算）
        public bool fleshSaleRequested;
        public int fleshSaleRequestedPartIndex = -1;
        public bool implantSaleRequested;
        public string implantSaleRequestedDefName;
        public int implantSaleRequestedPartIndex = -1;
        public string implantSaleApprovedDefName;
        public int implantSaleApprovedPartIndex = -1;
        public int bodySaleDeniedUntilTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ticketBalance, "ticketBalance", 0f);
            Scribe_Values.Look(ref foodMultiplier, "foodMultiplier", 1.0f);
            Scribe_Values.Look(ref wageMultiplier, "wageMultiplier", 1.0f);
            Scribe_Values.Look(ref wageMode, "wageMode", PieceRateMode.Follow);
            Scribe_Values.Look(ref organHarvestOverride, "organHarvestOverride", false);
            Scribe_Values.Look(ref organHarvestOverrideEnabled, "organHarvestOverrideEnabled", false);
            Scribe_Values.Look(ref kidneyTaken, "kidneyTaken", false);
            Scribe_Values.Look(ref lungLobeTaken, "lungLobeTaken", false);
            Scribe_Values.Look(ref organSaleRequested, "organSaleRequested", false);
            Scribe_Values.Look(ref organSaleRequestedKey, "organSaleRequestedKey", null);
            Scribe_Values.Look(ref organSaleDeniedUntilTick, "organSaleDeniedUntilTick", -1);
            Scribe_Values.Look(ref ransomTicketOverride, "ransomTicketOverride", 0f);
            Scribe_Values.Look(ref ransomMinDaysOverride, "ransomMinDaysOverride", 0f);
            Scribe_Values.Look(ref ransomRequested, "ransomRequested", false);
            Scribe_Values.Look(ref ransomDeniedUntilTick, "ransomDeniedUntilTick", -1);
            Scribe_Values.Look(ref loanSetting, "loanSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref robberySetting, "robberySetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref beggingSetting, "beggingSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref childPaySetting, "childPaySetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref workSetting, "workSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref foodFeeSetting, "foodFeeSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref joyFeeSetting, "joyFeeSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref hygieneFeeSetting, "hygieneFeeSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref requestCooldownUntilTick, "requestCooldownUntilTick", -1);
            Scribe_Values.Look(ref playerLoanRequested, "playerLoanRequested", false);
            Scribe_Values.Look(ref lastLoanAttemptTick, "lastLoanAttemptTick", -1);
            Scribe_Values.Look(ref lastRobAttemptTick, "lastRobAttemptTick", -1);
            Scribe_Values.Look(ref lastBegAttemptTick, "lastBegAttemptTick", -1);
            // v2.5.0
            Scribe_Values.Look(ref medicalFeeSetting, "medicalFeeSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref mealMaxPriceOverride, "mealMaxPriceOverride", 0f);
            Scribe_Values.Look(ref lifetimeEarned, "lifetimeEarned", 0f);
            Scribe_Values.Look(ref lifetimeSpent, "lifetimeSpent", 0f);
            Scribe_Values.Look(ref lifetimeFines, "lifetimeFines", 0f);
            Scribe_Values.Look(ref lastAutoReliefTick, "lastAutoReliefTick", -1);
            Scribe_Values.Look(ref lastFineTick, "lastFineTick", -1);
            Scribe_Values.Look(ref isInformant, "isInformant", false);
            Scribe_Values.Look(ref informantExposed, "informantExposed", false);
            Scribe_Values.Look(ref protectionPaidUntilTick, "protectionPaidUntilTick", -1);
            Scribe_Values.Look(ref lastArenaFightTick, "lastArenaFightTick", -1);
            // v2.5.1
            Scribe_Values.Look(ref drugPurchaseSetting, "drugPurchaseSetting", PPTE2SocialSetting.Follow);
            Scribe_Values.Look(ref lastDrugPurchaseTick, "lastDrugPurchaseTick", -1);
            Scribe_Values.Look(ref drugPurchaseThingId, "drugPurchaseThingId", -1);
            Scribe_Values.Look(ref drugPurchasePrice, "drugPurchasePrice", 0f);
            Scribe_Values.Look(ref drugPurchaseExpireTick, "drugPurchaseExpireTick", -1);
            Scribe_Values.Look(ref lastRouletteTick, "lastRouletteTick", -1);
            Scribe_Values.Look(ref redemptionCooldownUntilTick, "redemptionCooldownUntilTick", -1);
            Scribe_Values.Look(ref redemptionInProgress, "redemptionInProgress", false);
            Scribe_Values.Look(ref fleshSaleRequested, "fleshSaleRequested", false);
            Scribe_Values.Look(ref fleshSaleRequestedPartIndex, "fleshSaleRequestedPartIndex", -1);
            Scribe_Values.Look(ref implantSaleRequested, "implantSaleRequested", false);
            Scribe_Values.Look(ref implantSaleRequestedDefName, "implantSaleRequestedDefName", null);
            Scribe_Values.Look(ref implantSaleRequestedPartIndex, "implantSaleRequestedPartIndex", -1);
            Scribe_Values.Look(ref implantSaleApprovedDefName, "implantSaleApprovedDefName", null);
            Scribe_Values.Look(ref implantSaleApprovedPartIndex, "implantSaleApprovedPartIndex", -1);
            Scribe_Values.Look(ref bodySaleDeniedUntilTick, "bodySaleDeniedUntilTick", -1);
        }
    }

    /// <summary>
    /// Central store of all prisoner ticket balances and per-prisoner settings.
    /// Survives save/load as a GameComponent.
    /// </summary>
    public class PrisonersPayToEat2Manager : GameComponent
    {
        private Dictionary<int, PrisonerTicketData> data = new Dictionary<int, PrisonerTicketData>();

        // Fractional wage accumulator for Prison Labor work, keyed by pawn.thingIDNumber.
        // We credit tickets continuously as work ticks accumulate (see PrisonLaborWageTicker),
        // so a prisoner never misses pay just because the hourly snapshot happened mid-lunch.
        private Dictionary<int, float> workWageAccum = new Dictionary<int, float>();

        // Transient (not serialized) research contribution tracking for piece-rate billing:
        // project -> contributing pawn -> research speed * ticks. Cleared on load and when a
        // project completes (see PieceRateWorker.DistributeResearch).
        public Dictionary<ResearchProjectDef, Dictionary<Pawn, float>> researchContrib =
            new Dictionary<ResearchProjectDef, Dictionary<Pawn, float>>();

        // Tick (TicksGame) at which each pawn became a prisoner of the colony, keyed by
        // pawn.thingIDNumber. Used for the ransom minimum-imprisonment-time requirement.
        private Dictionary<int, int> prisonStartTick = new Dictionary<int, int>();

        // v2.5.0 狱霸：每张地图的在任狱霸（map.uniqueID → pawn.thingIDNumber）。
        // 有效性由 PrisonBossTicker 周期校验（GetBoss 查不到/不再合格 → 重新推选）。
        public Dictionary<int, int> bossByMap = new Dictionary<int, int>();

        // v2.5.1：进行中的轮盘赌（含弹仓、当前回合与已托管的观众注单），随存档保存。
        public RouletteMatch rouletteMatch;

        // 未还清的囚犯间借款（借方还清后移除；坏账由 PrisonerSocialTicker 清扫）。
        public List<LoanRecord> loans = new List<LoanRecord>();

        // v2.4.4：首次捕获教学信是否已发（存档持久化，每个存档只发一次）。
        public bool tutorialLetterSent;

        // Meal-ticket health-status hediff maintenance (see EnsureTicketHediffs).
        private static HediffDef ticketHediffDef;
        private int lastHediffCheckTick = -1;
        private int lastHediffSweepTick = -1; // v2.4.3：全图 spawned 扫描单独降频

        public PrisonersPayToEat2Manager() { }
        public PrisonersPayToEat2Manager(Game game) { }

        // game 可能为 null（主菜单、读档早期），此时不应抛 NRE 而应返回 null 让调用方跳过
        public static PrisonersPayToEat2Manager For(Game game) => game?.GetComponent<PrisonersPayToEat2Manager>();

        // v2.4.6：按 Game 实例缓存组件引用。Game.GetComponent<T> 是 components 列表的线性扫描，
        // 而 Current 在进食扣费/食物搜索否决/工资结算/UI 等热路径上每次事件被调用多次；
        // 同一 Game 存活期内组件集合不变，读档/开新档是另一个 Game 实例，缓存随之自动失效。
        private static Game cachedComponentGame;
        private static PrisonersPayToEat2Manager cachedComponent;

        public static PrisonersPayToEat2Manager Current
        {
            get
            {
                var game = Verse.Current.Game;
                if (game == cachedComponentGame) return cachedComponent;
                cachedComponentGame = game;
                cachedComponent = For(game);
                return cachedComponent;
            }
        }

        public PrisonerTicketData DataFor(Pawn p)
        {
            if (p == null) return null;
            int id = p.thingIDNumber;
            if (!data.TryGetValue(id, out var d))
            {
                d = new PrisonerTicketData { ticketBalance = PrisonersPayToEat2Mod.Settings.startingTicketsPerPrisoner };
                data[id] = d;
            }
            return d;
        }

        public void AddTickets(Pawn p, float amount)
        {
            // v2.4.3：null pawn（DataFor 会返回 null）与 NaN/Infinity 一律拒绝——
            // float.TryParse("NaN") 解析成功且 NaN <= 0 为 false，UI 层可能漏进来；
            // NaN 余额会让所有比较恒为 false（永远买不起饭），还会经 RepayLoans 传染贷方，
            // 并随存档持久化无法自愈。
            if (p == null || float.IsNaN(amount) || float.IsInfinity(amount) || amount == 0f) return;
            var d = DataFor(p);
            d.ticketBalance += amount;
            // NaN 防御的最后一道：任何上游运算失误（乘除溢出）都不能把余额写坏
            if (float.IsNaN(d.ticketBalance) || float.IsInfinity(d.ticketBalance))
            {
                Log.ErrorOnce($"[PPTE2] NaN/Infinity ticket balance for {p.LabelShortCap}; resetting to 0.", 88123654);
                d.ticketBalance = 0f;
                return;
            }
            // v2.5.0 经济流水：正=进账，负=支出。囚犯间转账（还款/抢劫分成）直接改余额不经过
            // 本方法，不会重复计数；借款/抢劫到手经过本方法，按"进账"记（文档注明流水含借贷）。
            if (amount > 0f) d.lifetimeEarned += amount; else d.lifetimeSpent += -amount;
            // 赊账开启时允许余额为负（欠款由之后工资/卖器官等收入自动优先偿还，
            // 因为收入只是加到余额上，负数先被填平）；关闭时保持旧行为：余额不低于 0。
            if (d.ticketBalance < 0f)
            {
                if (!PrisonersPayToEat2Mod.Settings.allowMealDebt)
                    d.ticketBalance = 0f;
                return; // 赊账欠款还没填平，先不还借款
            }
            // 余额为正且填平了赊账欠款后，剩余部分优先偿还囚犯间借款
            RepayLoans(p, d);
        }

        /// <summary>
        /// 用借方余额自动偿还借款：还给贷方，直到还清。
        /// 借方收入（工资/卖器官/乞讨/玩家发放）都会经由 <see cref="AddTickets"/> 走到这里。
        /// v2.4.2：还款保留「吃饭底金」（loanRepayKeepBalance）——只动用余额中超出保留线的部分。
        /// 之前是把正余额 100% 扣还，借方在还清前一分钱都留不住：赊账关时一边打工一边饿死，
        /// 赊账开时每顿饭都刷一次欠账心情减益，形成还款死循环。
        /// </summary>
        // v2.4.3：还款扫描节流。工资逐 tick 发放（≥0.01 即结）会让 RepayLoans 高频触发
        // FindPawnById 的全图+世界扫描，负债囚犯多时开销可观；同一借方每 1500 tick 最多扫一次。
        private const int RepayScanIntervalTicks = 1500;
        private readonly Dictionary<int, int> lastRepayScanTick = new Dictionary<int, int>();

        private void RepayLoans(Pawn borrower, PrisonerTicketData d)
        {
            if (loans.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            if (lastRepayScanTick.TryGetValue(borrower.thingIDNumber, out int lastScan)
                && now - lastScan < RepayScanIntervalTicks) return;
            float reserve = Mathf.Max(0f, PrisonersPayToEat2Mod.Settings.loanRepayKeepBalance);
            for (int i = loans.Count - 1; i >= 0; i--)
            {
                var loan = loans[i];
                if (loan.borrowerId != borrower.thingIDNumber) continue;
                if (loan.owed <= 0f) { loans.RemoveAt(i); continue; }
                lastRepayScanTick[borrower.thingIDNumber] = now; // 真要处理这笔借款才记节流
                float repayable = d.ticketBalance - reserve;
                if (repayable <= 0f) break; // 余额在保留线以下：先吃饭，暂停还贷

                var lender = FindPawnById(loan.lenderId);
                if (lender == null)
                {
                    // v2.4.3：FindPawnById 已覆盖未生成（休眠舱/容器/被背负）与世界层
                    // （商队/运输舱）的存活 pawn，找不到基本等于真死/被移除——债务随之作废。
                    // 不能挂起等贷方回来：贷方真死时这笔债会永久挡住借方赎身（CanRansom 检查
                    // HasOutstandingLoans）。贷方"消失"的心情减益不适用（人都没了）；借方的
                    // 借款负担思想在这里清掉。
                    loans.RemoveAt(i);
                    ClearLoanBurdenThought(borrower);
                    continue;
                }

                float pay = Mathf.Min(loan.owed, repayable);
                d.ticketBalance -= pay;
                loan.owed -= pay;
                DataFor(lender).ticketBalance += pay;
                if (loan.owed > 0f) continue;

                // 还清：移除借方的"借款负担"，贷方获得"借款还清"（心情 +5）
                ClearLoanBurdenThought(borrower);
                var repaidThought = GetThought("PPTE2_LoanRepaid");
                if (repaidThought != null)
                    lender.needs?.mood?.thoughts?.memories?.TryGainMemory(repaidThought, borrower);
                Messages.Message("PPTE2_LoanRepaidMsg".Translate(
                        borrower.LabelShortCap, lender.LabelShortCap, loan.principal.ToString("0.##"), PPTEName.Ticket),
                    borrower, MessageTypeDefOf.PositiveEvent);
                loans.RemoveAt(i);
            }
        }

        /// <summary>移除借方的"借款负担"心情（还清或债务作废时调用）。</summary>
        private static void ClearLoanBurdenThought(Pawn borrower)
        {
            var loanTakenDef = GetThought("PPTE2_LoanTaken");
            if (loanTakenDef != null)
                borrower?.needs?.mood?.thoughts?.memories?.RemoveMemoriesOfDef(loanTakenDef);
        }

        public float Balance(Pawn p) => DataFor(p)?.ticketBalance ?? 0f;

        public float GetWorkWageAccum(int pawnId)
        {
            return workWageAccum.TryGetValue(pawnId, out float v) ? v : 0f;
        }

        public void SetWorkWageAccum(int pawnId, float value)
        {
            if (value <= 0.0001f) workWageAccum.Remove(pawnId);
            else workWageAccum[pawnId] = value;
        }

        // ================= 儿童父母代付 =================

        /// <summary>是否为儿童（用原版成人判定取反；成人年龄线可被 MOD 调整，跟随游戏定义）。</summary>
        public static bool IsChild(Pawn p)
            => p != null && p.ageTracker != null && !p.ageTracker.Adult;

        /// <summary>是否有在押、存活的直接父母（生父母/养父母）。不分配内存，可高频调用。</summary>
        public static bool HasImprisonedParent(Pawn child)
        {
            if (child?.relations == null) return false;
            var direct = child.relations.DirectRelations;
            for (int i = 0; i < direct.Count; i++)
            {
                var rel = direct[i];
                if (rel == null || rel.def != PawnRelationDefOf.Parent) continue;
                var parent = rel.otherPawn;
                if (parent != null && !parent.Dead && parent.IsPrisonerOfColony) return true;
            }
            return false;
        }

        /// <summary>
        /// 谁必须为殖民地的食物付费。
        ///
        /// 殖民地囚犯永远要付。例外是 Biotech 里囚犯生下的婴儿：原版从不给这种新生儿囚犯身份
        /// （婴儿 life stage 是 claimable，连抓捕都不允许，且保留母亲原派系），所以不特殊处理的话
        /// 婴儿会一直白吃殖民地食物。把这种婴儿算作付费主体后，现有的父母代付逻辑
        /// （<see cref="ChildParentPayActive"/>）会自动从在押父母账上结算。
        /// 已被收养的婴儿是自由殖民者，排除；奴隶也排除。
        /// </summary>
        public static bool IsTicketSubject(Pawn p)
        {
            if (p == null || p.Dead) return false;
            if (p.IsPrisonerOfColony) return true;
            if (!IsChild(p) || p.IsColonist || p.IsSlaveOfColony) return false;
            return HasImprisonedParent(p);
        }

        /// <summary>儿童的父母：本殖民地、在押、存活的直接父母（生父母/养父母都算，原版父母关系）。</summary>
        public List<Pawn> SupportingParents(Pawn child)
        {
            var result = new List<Pawn>();
            SupportingParentsNonAlloc(child, result);
            return result;
        }

        /// <summary>
        /// 无分配版本：把结果填进调用方提供的列表（Alert 等每帧路径用可复用列表避免 GC 压力）。
        /// 返回父母数量。
        /// </summary>
        public int SupportingParentsNonAlloc(Pawn child, List<Pawn> outList)
        {
            outList?.Clear();
            if (outList == null || child == null || child.relations == null) return 0;
            var direct = child.relations.DirectRelations;
            for (int i = 0; i < direct.Count; i++)
            {
                var rel = direct[i];
                if (rel == null || rel.def != PawnRelationDefOf.Parent) continue;
                var parent = rel.otherPawn;
                if (parent == null || parent.Dead) continue;
                if (!parent.IsPrisonerOfColony) continue;
                outList.Add(parent);
            }
            return outList.Count;
        }

        /// <summary>父母代付是否对该儿童生效（全局开关 × 每囚犯设置 × 至少一位在押父母）。</summary>
        public bool ChildParentPayActive(Pawn child) => ChildParentPayActive(child, scratchParents);

        // v2.4.3：热路径（食物搜索否决/警报刷新）每次调用都各分配一个 List，改用共享暂存列表。
        // RimWorld 主线程单线程执行，且本列表仅在单个调用内短暂持有结果，无重入风险。
        private readonly List<Pawn> scratchParents = new List<Pawn>(4);

        private bool ChildParentPayActive(Pawn child, List<Pawn> scratch)
        {
            if (!IsChild(child)) return false;
            if (!PrisonersPayToEat2Mod.Settings.enableChildParentPay) return false;
            if (DataFor(child).childPaySetting == PPTE2SocialSetting.Deny) return false;
            return SupportingParentsNonAlloc(child, scratch) > 0;
        }

        /// <summary>父母的可用饭票合计（正余额之和；负余额的父母不参与代付）。</summary>
        public float ParentTotalBalance(Pawn child)
        {
            float total = 0f;
            foreach (var parent in SupportingParents(child))
                total += Mathf.Max(0f, Balance(parent));
            return total;
        }

        /// <summary>父母的名字列表（UI 显示用，逗号分隔）。</summary>
        public string SupportingParentNames(Pawn child)
        {
            var names = new List<string>();
            foreach (var parent in SupportingParents(child))
                names.Add(parent.LabelShortCap);
            return string.Join(", ", names.ToArray());
        }

        /// <summary>
        /// 可用余额：儿童自己的正余额 + 在押父母的正余额（父母代付生效时）；其余情况等于自己的余额。
        /// 用于"买不买得起饭"的判断与社会行为（乞讨/借款）的"穷不穷"触发。
        /// v2.4.3：父母列表走共享暂存（SupportingParentsNonAlloc），不再每次调用分配两个 List。
        /// </summary>
        public float AvailableBalance(Pawn p)
        {
            if (p == null) return 0f;
            float own = Mathf.Max(0f, Balance(p));
            if (!ChildParentPayActive(p, scratchParents)) return own;
            float total = own;
            for (int i = 0; i < scratchParents.Count; i++)
                total += Mathf.Max(0f, Balance(scratchParents[i]));
            return total;
        }

        /// <summary>
        /// 支付饭费或赎身费（含父母代付）。按全局 <see cref="ChildPayMode"/> 决定扣款顺序：
        /// 先自己 = 自己的正余额优先，父母补差；先父母 = 父母按余额比例分摊，自己补差；
        /// 合并钱包 = 孩子与父母按各自正余额比例共同分摊。
        /// 超出家庭可用部分由儿童自己承担（赊账欠款）。无父母代付的普通囚犯行为与原赊账扣款一致。
        /// </summary>
        public void PayWithSupport(Pawn p, float cost)
        {
            if (cost <= 0f) return;
            var d = DataFor(p);
            // v2.5.0 流水：儿童的父母代付部分一并记在孩子头上（简化统计，避免拆账噪音）
            d.lifetimeSpent += cost;
            float remaining = cost;
            if (!ChildParentPayActive(p))
            {
                d.ticketBalance -= remaining;
                return;
            }
            var parents = SupportingParents(p);
            float parentTotal = ParentTotalBalance(p);

            switch (PrisonersPayToEat2Mod.Settings.childPayMode)
            {
                case ChildPayMode.ParentFirst:
                    SplitPay(parents, Mathf.Min(remaining, parentTotal));
                    remaining -= Mathf.Min(remaining, parentTotal);
                    break;
                case ChildPayMode.MergedPool:
                {
                    float pool = Mathf.Max(0f, d.ticketBalance) + parentTotal;
                    var members = new List<Pawn> { p };
                    members.AddRange(parents);
                    SplitPay(members, Mathf.Min(remaining, pool));
                    remaining -= Mathf.Min(remaining, pool);
                    break;
                }
                default: // OwnFirst
                    float ownPay = Mathf.Min(Mathf.Max(0f, d.ticketBalance), remaining);
                    d.ticketBalance -= ownPay;
                    remaining -= ownPay;
                    SplitPay(parents, Mathf.Min(remaining, parentTotal));
                    remaining -= Mathf.Min(remaining, parentTotal);
                    break;
            }
            d.ticketBalance -= remaining; // 超出家庭可用部分成为孩子的欠款
        }

        /// <summary>把 amount 按各 pawn 的正余额比例分摊扣款（最后一个吃下浮点余量）。</summary>
        private static void SplitPay(List<Pawn> pawns, float amount)
        {
            if (pawns == null || pawns.Count == 0 || amount <= 0f) return;
            var mgr = Current;
            var weights = new List<float>(pawns.Count);
            float total = 0f;
            for (int i = 0; i < pawns.Count; i++)
            {
                float w = Mathf.Max(0f, mgr.Balance(pawns[i]));
                weights.Add(w);
                total += w;
            }
            if (total <= 0f) return;
            float remaining = amount;
            for (int i = 0; i < pawns.Count; i++)
            {
                float pay = i == pawns.Count - 1 ? remaining : amount * (weights[i] / total);
                if (pay > 0f) mgr.DataFor(pawns[i]).ticketBalance -= pay;
                remaining -= pay;
                if (remaining <= 0.0001f) break;
            }
        }

        // ================= 免付费豁免（食物/娱乐/卫生） =================

        /// <summary>
        /// 该囚犯当前是否免除某类费用。优先级：
        /// 每囚犯"强制免费" > 每囚犯"强制收费" > 全局类别豁免 > 食物内容豁免（尸体/营养膏）。
        /// foodDef 仅在判定食物内容豁免时传入（尸体、营养膏）；对营养膏机这类没有实体 Thing
        /// 的来源，直接传餐品 def 也能正确命中免费清单。
        /// </summary>
        public bool IsExempt(Pawn p, FeeCategory category, ThingDef foodDef = null)
        {
            if (p == null) return false;
            var s = PrisonersPayToEat2Mod.Settings;
            var d = DataFor(p);
            var setting = category switch
            {
                FeeCategory.Food => d.foodFeeSetting,
                FeeCategory.Joy => d.joyFeeSetting,
                FeeCategory.Medical => d.medicalFeeSetting,
                _ => d.hygieneFeeSetting
            };
            if (setting == PPTE2SocialSetting.Allow) return true;   // 强制免费
            if (setting == PPTE2SocialSetting.Deny) return false;   // 强制收费（覆盖全局豁免）
            // Follow：看全局
            switch (category)
            {
                case FeeCategory.Food:
                    if (s.freeAllFood) return true;
                    if (foodDef == null) return false;
                    return s.FreeFoodSet.Contains(foodDef.defName); // v2.4.4：HashSet 缓存，替换 List 线性扫描
                case FeeCategory.Joy: return s.freeJoyAll;
                case FeeCategory.Medical: return s.freeMedicalAll;
                default: return s.freeHygieneAll;
            }
        }

        // ================= v2.5.0 新系统辅助 API =================

        /// <summary>罚款：扣饭票并计入累计罚款/最近被罚时刻（满勤奖据此判断"今日无罚单"）。
        /// 罚款不接受"付不起"——余额可成负数（赊账关闭时 AddTickets 触底为 0）。</summary>
        public void RecordFine(Pawn p, float amount)
        {
            if (p == null || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            var d = DataFor(p);
            d.lifetimeFines += amount;
            d.lastFineTick = Find.TickManager.TicksGame;
            AddTickets(p, -amount);
        }

        /// <summary>v2.5.0 伙食标准：该囚犯的单餐饭票上限。0 = 不限。个人覆盖 &gt; 全局默认。</summary>
        public float EffectiveMealMaxPrice(Pawn p)
        {
            var d = DataFor(p);
            if (d != null && d.mealMaxPriceOverride > 0f) return d.mealMaxPriceOverride;
            return Mathf.Max(0f, PrisonersPayToEat2Mod.Settings?.defaultMealMaxPrice ?? 0f);
        }

        // ---- 狱霸（PrisonBossTicker 驱动） ----

        /// <summary>该地图现任狱霸（失效返回 null：死亡/出狱/被招募/不在本图）。</summary>
        public Pawn GetBoss(Map map)
        {
            if (map == null || bossByMap.Count == 0) return null;
            if (!bossByMap.TryGetValue(map.uniqueID, out int id)) return null;
            var p = FindPawnById(id);
            if (p == null || p.Dead || !p.IsPrisonerOfColony || p.Map != map) return null;
            return p;
        }

        public int GetBossId(Map map)
            => map != null && bossByMap.TryGetValue(map.uniqueID, out int id) ? id : -1;

        public bool IsBoss(Pawn p)
        {
            if (p == null || bossByMap.Count == 0) return false;
            foreach (var kv in bossByMap)
                if (kv.Value == p.thingIDNumber) return true;
            return false;
        }

        public void SetBoss(Map map, Pawn boss)
        {
            if (map == null || boss == null) return;
            bossByMap[map.uniqueID] = boss.thingIDNumber;
        }

        public void ClearBoss(Map map)
        {
            if (map != null && bossByMap.Count > 0) bossByMap.Remove(map.uniqueID);
        }

        // ---- 二五仔/线人（InformantTicker 驱动） ----

        /// <summary>该囚犯是否是在职线人。暴露/出狱/死亡即失效。</summary>
        public bool IsInformantActive(Pawn p)
        {
            if (p == null || p.Dead || !p.IsPrisonerOfColony) return false;
            var d = DataFor(p);
            return d != null && d.isInformant && !d.informantExposed;
        }

        /// <summary>该地图上是否有在职线人（情报列显示与越狱预警的总闸门）。</summary>
        public bool HasActiveInformant(Map map)
        {
            if (map == null || !PrisonersPayToEat2Mod.Settings.enableInformants) return false;
            var prisoners = map.mapPawns?.PrisonersOfColony;
            if (prisoners == null) return false;
            for (int i = 0; i < prisoners.Count; i++)
                if (IsInformantActive(prisoners[i])) return true;
            return false;
        }

        // ================= 囚犯社会行为（借款/抢劫/乞讨） =================

        /// <summary>读取某个社会行为的每囚犯设置（跟随全局/允许/禁止）。</summary>
        public PPTE2SocialSetting FeatureSetting(Pawn p, SocialFeatureKind kind)
            => FeatureSetting(DataFor(p), kind);

        /// <summary>热路径重载（v2.4.6）：调用方已持有该囚犯的数据，免去重复字典查找。</summary>
        public PPTE2SocialSetting FeatureSetting(PrisonerTicketData d, SocialFeatureKind kind)
        {
            return kind switch
            {
                SocialFeatureKind.Loan => d.loanSetting,
                SocialFeatureKind.Robbery => d.robberySetting,
                _ => d.beggingSetting
            };
        }

        /// <summary>设置某个社会行为的每囚犯覆盖。</summary>
        public void SetFeatureSetting(Pawn p, SocialFeatureKind kind, PPTE2SocialSetting value)
        {
            var d = DataFor(p);
            switch (kind)
            {
                case SocialFeatureKind.Loan: d.loanSetting = value; break;
                case SocialFeatureKind.Robbery: d.robberySetting = value; break;
                default: d.beggingSetting = value; break;
            }
        }

        /// <summary>某囚犯是否被允许发起某社会行为（全局开关 × 每囚犯覆盖）。</summary>
        public bool FeatureAllowed(Pawn p, SocialFeatureKind kind)
        {
            if (p == null) return false;
            var s = PrisonersPayToEat2Mod.Settings;
            bool global = kind switch
            {
                SocialFeatureKind.Loan => s.enableLoans,
                SocialFeatureKind.Robbery => s.enableRobbery,
                _ => s.enableBegging
            };
            if (!global) return false;
            return FeatureSetting(p, kind) switch
            {
                PPTE2SocialSetting.Allow => true,
                PPTE2SocialSetting.Deny => false,
                _ => true
            };
        }

        /// <summary>贷方对借方的借款利率：好感度越低利率越高（可配置公式，钳上下限）。</summary>
        public float LoanInterestFor(Pawn lender, Pawn borrower)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            float opinion = lender?.relations?.OpinionOf(borrower) ?? 0f;
            return Mathf.Clamp(s.loanInterestBase - opinion * s.loanInterestPerOpinion,
                s.loanInterestMin, s.loanInterestMax);
        }

        /// <summary>
        /// 生成一笔囚犯间借款：借方立即到账，贷方立即扣款，记录待还金额（本金+利息）。
        /// 返回实际放款额（赊账关闭时贷方余额不能被扣成负数，按贷方可动用余额封顶，
        /// 避免凭空增发饭票；封顶后为 0 则不放款）。
        /// </summary>
        public float MakeLoan(Pawn borrower, Pawn lender, float amount, float interest)
        {
            if (amount <= 0f || borrower == null || lender == null) return 0f;
            if (!PrisonersPayToEat2Mod.Settings.allowMealDebt)
                amount = Mathf.Min(amount, Mathf.Max(0f, Balance(lender)));
            if (amount <= 0f) return 0f;
            AddTickets(borrower, amount);
            AddTickets(lender, -amount);
            loans.Add(new LoanRecord
            {
                borrowerId = borrower.thingIDNumber,
                lenderId = lender.thingIDNumber,
                principal = amount,
                owed = amount * (1f + interest),
                createdTick = Find.TickManager.TicksGame
            });
            // 借款负担（心情 -4）；还清时由 RepayLoans 移除
            var loanThought = GetThought("PPTE2_LoanTaken");
            if (loanThought != null)
                borrower.needs?.mood?.thoughts?.memories?.TryGainMemory(loanThought, lender);
            return amount;
        }

        /// <summary>该囚犯是否还有未还清的借款（有借款不能赎身，防止"借票赎身跑路"）。</summary>
        public bool HasOutstandingLoans(Pawn p)
        {
            if (p == null) return false;
            foreach (var loan in loans)
                if (loan.borrowerId == p.thingIDNumber && loan.owed > 0.001f) return true;
            return false;
        }

        /// <summary>该囚犯未还清的借款总额（UI 展示用）。</summary>
        public float OutstandingOwed(Pawn p)
        {
            if (p == null) return 0f;
            float sum = 0f;
            foreach (var loan in loans)
                if (loan.borrowerId == p.thingIDNumber) sum += loan.owed;
            return sum;
        }

        /// <summary>玩家借款（实为无息救济）的申请金额：补足到触发线，封顶 maxLoanAmount。</summary>
        public float PlayerLoanAmountFor(Pawn p)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            // 只有父母代付生效的儿童才按家庭可用余额计算；普通囚犯保留含欠款的原算法。
            float available = ChildParentPayActive(p) ? AvailableBalance(p) : Balance(p);
            return Mathf.Min(s.maxLoanAmount,
                Mathf.Max(1f, s.loanTriggerBalance - available));
        }

        /// <summary>
        /// 囚犯请求向玩家借款。v2.4.2 起不再弹强制暂停窗口（囚犯一多会刷屏）：
        /// 置请求标记，由玩家在「囚犯饭票」菜单里逐笔批准/拒绝。
        /// v2.4.4：普通消息改为信封提醒——消息流一闪而过，不盯屏幕的玩家会错过待批请求；
        /// 信封停在右上角直到处理，点击跳转到该囚犯。请求待批期间不重复发信。
        /// </summary>
        public void RequestPlayerLoan(Pawn p)
        {
            var d = DataFor(p);
            if (d.playerLoanRequested) return; // 已有待处理请求，不重复发信
            d.playerLoanRequested = true;
            Find.LetterStack.ReceiveLetter(
                "PPTE2_PlayerLoanRequestLetterLabel".Translate(),
                "PPTE2_PlayerLoanRequestMsg".Translate(
                    p.LabelShortCap, PlayerLoanAmountFor(p).ToString("0.##"), PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                p != null && p.Spawned ? new LookTargets(p) : null);
        }

        /// <summary>玩家同意借出饭票（无息、纯救济，不产生借贷记录）。</summary>
        public void ApprovePlayerLoan(Pawn p)
        {
            var d = DataFor(p);
            d.playerLoanRequested = false;
            float amount = PlayerLoanAmountFor(p);
            AddTickets(p, amount);
            Messages.Message("PPTE2_PlayerLoanApproved".Translate(
                    p.LabelShortCap, amount.ToString("0.##"), PPTEName.Ticket),
                p, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>玩家拒绝借出饭票。</summary>
        public void RejectPlayerLoan(Pawn p)
        {
            DataFor(p).playerLoanRequested = false;
            Messages.Message("PPTE2_PlayerLoanRejected".Translate(p.LabelShortCap),
                p, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 按 thingIDNumber 找存活的 pawn。v2.4.3 起覆盖三层：各图已生成 pawn、
        /// 各图未生成但地图持有的 pawn（休眠舱/运输舱位/容器/被背负——AllPawns 含
        /// AllPawnsSpawned 之外的这部分）、世界层存活 pawn（商队/飞行中的运输舱）。
        /// 旧实现只扫 AllPawnsSpawned，会把"暂时不可见"误判成"消失"：躺休眠舱的贷方
        /// 债权被作废、运输途中的借方被记坏账。找不到 ≈ 死亡/被世界 GC 移除。
        /// </summary>
        public static Pawn FindPawnById(int id)
        {
            if (id <= 0) return null;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                var all = map.mapPawns.AllPawns;
                for (int i = 0; i < all.Count; i++)
                {
                    var p = all[i];
                    if (p != null && p.thingIDNumber == id) return p;
                }
            }
            var world = Find.WorldPawns;
            if (world != null)
            {
                foreach (var p in world.AllPawnsAlive)
                    if (p != null && p.thingIDNumber == id) return p;
            }
            return null;
        }

        /// <summary>
        /// 同 <see cref="FindPawnById"/>，但允许命中已死亡的 pawn（查地图上的尸体与世界层死者）。
        /// 抢劫打架结算用：受害者被打死时尸体还在图上，不给结算就等于"打死白打"。
        /// 返回的 pawn 可能 Dead，调用方自行区分。
        /// </summary>
        public static Pawn FindPawnByIdAllowDead(int id)
        {
            var p = FindPawnById(id);
            if (p != null) return p;
            if (id <= 0) return null;
            // 地图上的尸体（Corpse.InnerPawn）
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                var corpses = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
                for (int i = 0; i < corpses.Count; i++)
                {
                    if (corpses[i] is Corpse c && c.InnerPawn != null && c.InnerPawn.thingIDNumber == id)
                        return c.InnerPawn;
                }
            }
            // 世界层死者（死在商队/运输途中等）
            var world = Find.WorldPawns;
            if (world != null)
            {
                foreach (var dead in world.AllPawnsDead)
                    if (dead != null && dead.thingIDNumber == id) return dead;
            }
            return null;
        }

        /// <summary>
        /// 每日清理 data 里"人已经彻底消失"的条目（死亡/被世界 GC 移除的过客囚犯），
        /// 防止长线存档里该表只增不删。有未决请求（卖器官/赎身/向玩家借款）或牵扯未清
        /// 借款（无论借方还是贷方）的条目保留——它们的余额/状态还有意义。
        /// 注意：被释放但还活着的 pawn 仍能被 FindPawnById 找到，条目保留（再被捕时
        /// 余额延续旧值，符合直觉）。
        /// </summary>
        public void PruneTicketData()
        {
            if (data.Count == 0) return;
            var stale = new List<int>();
            foreach (var kv in data)
            {
                var d = kv.Value;
                if (d == null) { stale.Add(kv.Key); continue; }
                if (d.organSaleRequested || d.ransomRequested || d.playerLoanRequested
                    || d.fleshSaleRequested || d.implantSaleRequested) continue;
                if (FindPawnById(kv.Key) != null) continue;
                bool inLoans = false;
                for (int i = 0; i < loans.Count; i++)
                {
                    var loan = loans[i];
                    if (loan != null && (loan.borrowerId == kv.Key || loan.lenderId == kv.Key))
                    { inLoans = true; break; }
                }
                if (!inLoans) stale.Add(kv.Key);
            }
            foreach (int id in stale) data.Remove(id);
        }

        // 社会行为思想的延迟缓存（defs 加载完成后才可取）
        private static readonly Dictionary<string, ThoughtDef> thoughtCache = new Dictionary<string, ThoughtDef>();

        /// <summary>获取本 mod 定义的社会行为思想（见 Defs/ThoughtDefs），找不到返回 null。</summary>
        public static ThoughtDef GetThought(string defName)
        {
            if (defName == null) return null;
            if (!thoughtCache.TryGetValue(defName, out var def))
            {
                def = DefDatabase<ThoughtDef>.GetNamedSilentFail(defName);
                if (def != null) thoughtCache[defName] = def;
            }
            return def;
        }

        public float EffectiveFoodMultiplier(Pawn p) => DataFor(p)?.foodMultiplier ?? 1.0f;
        public float EffectiveWageMultiplier(Pawn p) => DataFor(p)?.wageMultiplier ?? 1.0f;

        public bool CanHarvestOrgans(Pawn p)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            var d = DataFor(p);
            if (d.organHarvestOverrideEnabled) return d.organHarvestOverride;
            return s.enableOrganHarvest;
        }

        // Mark organ taken after a successful surgery, prevents re-harvest
        public void MarkOrganTaken(Pawn p, string organKey)
        {
            var d = DataFor(p);
            if (organKey == "Kidney") d.kidneyTaken = true;
            else if (organKey == "LungLobe") d.lungLobeTaken = true;
        }

        public bool IsOrganTaken(Pawn p, string organKey)
        {
            var d = DataFor(p);
            return organKey == "Kidney" ? d.kidneyTaken
                 : organKey == "LungLobe" ? d.lungLobeTaken
                 : false;
        }

        // ================= 囚犯主动卖器官（见 OrganSaleTicker） =================

        /// <summary>器官在 UI/消息里的本地化名称（走原版 BodyPartDef 标签）。</summary>
        public static string OrganLabel(string organKey)
        {
            string defName = organKey == "LungLobe" ? "Lung" : organKey;
            var def = DefDatabase<BodyPartDef>.GetNamedSilentFail(defName);
            return def != null ? def.LabelCap.ToString() : organKey;
        }

        /// <summary>
        /// 该囚犯现在还能卖哪个器官（优先肾，其次肺）。返回 false 表示两个都卖过 / 不够安全 /
        /// 已被关闭。只对殖民地囚犯开放，与手术列表的可用性判断保持一致。
        /// </summary>
        public bool CanSellOrgan(Pawn p, out string organKey)
        {
            organKey = null;
            if (p == null || p.Dead || !p.IsPrisonerOfColony) return false;
            if (!CanHarvestOrgans(p)) return false;
            if (p.health?.hediffSet == null) return false;

            foreach (string key in new[] { "Kidney", "LungLobe" })
            {
                if (IsOrganTaken(p, key)) continue;
                string recipeDefName = key == "Kidney"
                    ? OrganHarvestHelper.RecipeDefKidney
                    : OrganHarvestHelper.RecipeDefLungLobe;
                var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(recipeDefName);
                if (recipe?.Worker == null) continue;
                if (!recipe.Worker.GetPartsToApplyOn(p, recipe).Any()) continue;
                organKey = key;
                return true;
            }
            return false;
        }

        /// <summary>囚犯提出卖器官换饭票（等待玩家在囚犯菜单里批准）。v2.4.4：消息改信封提醒。</summary>
        public void RequestOrganSale(Pawn p, string organKey)
        {
            var d = DataFor(p);
            if (d.organSaleRequested) return;
            d.organSaleRequested = true;
            d.organSaleRequestedKey = organKey;
            Find.LetterStack.ReceiveLetter(
                "PPTE2_OrganSaleRequestLetterLabel".Translate(),
                "PPTE2_OrganSaleRequestMsg".Translate(
                    p.LabelShortCap, OrganLabel(organKey), PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                p != null && p.Spawned ? new LookTargets(p) : null);
            // v2.4.5：RimTalk 联动——囚犯提出卖器官时的绝望自白
            RimTalkBridge.TalkOrganSalePlea(p, OrganLabel(organKey));
        }

        /// <summary>玩家拒绝：清掉请求并进入冷却。</summary>
        public void RejectOrganSale(Pawn p)
        {
            var d = DataFor(p);
            d.organSaleRequested = false;
            d.organSaleRequestedKey = null;
            d.organSaleDeniedUntilTick = Find.TickManager.TicksGame + OrganSaleTicker.DenyCooldownTicks;
            Messages.Message("PPTE2_OrganSaleRejected".Translate(p.LabelShortCap),
                p, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 玩家批准：给该囚犯挂上对应医疗账单（医生执行，手术成功才发饭票）。
        /// 器官在这期间已经不可用（被摘/状态变化）时作废请求并返回 false。
        /// </summary>
        public bool TryApproveOrganSale(Pawn p)
        {
            if (p == null) return false;
            var d = DataFor(p);
            if (d == null || !d.organSaleRequested) return false;
            string organKey = d.organSaleRequestedKey;
            if (!OrganSaleTicker.WantsToSellOrgan(p, this))
            {
                d.organSaleRequested = false;
                d.organSaleRequestedKey = null;
                Messages.Message("PPTE2_OrganSaleNoLongerNeeded".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.NeutralEvent);
                return false;
            }
            d.organSaleRequested = false;
            d.organSaleRequestedKey = null;

            string recipeDefName = organKey == "LungLobe"
                ? OrganHarvestHelper.RecipeDefLungLobe
                : OrganHarvestHelper.RecipeDefKidney;
            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(recipeDefName);
            if (recipe?.Worker == null || p.Dead || p.BillStack == null || p.health?.hediffSet == null)
            {
                Messages.Message("PPTE2_OrganSaleNoLongerPossible".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.RejectInput);
                return false;
            }

            var part = recipe.Worker.GetPartsToApplyOn(p, recipe).FirstOrDefault();
            if (part == null)
            {
                Messages.Message("PPTE2_OrganSaleNoLongerPossible".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.RejectInput);
                return false;
            }

            var bill = new Bill_Medical(recipe, null);
            p.BillStack.AddBill(bill);
            bill.Part = part;
            Messages.Message("PPTE2_OrganSaleApproved".Translate(
                    p.LabelShortCap, OrganLabel(organKey), PPTEName.Ticket),
                p, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        // ================= 自愿卖肉 / 卖植入物 =================

        public BodyPartRecord FleshSaleRequestPart(Pawn p)
        {
            var d = DataFor(p);
            if (d == null || !d.fleshSaleRequested) return null;
            return BodySaleHelper.PartByIndex(p, d.fleshSaleRequestedPartIndex);
        }

        public Hediff ImplantSaleRequestHediff(Pawn p)
        {
            var d = DataFor(p);
            if (d == null || !d.implantSaleRequested) return null;
            return BodySaleHelper.FindRequestedImplant(p, d.implantSaleRequestedDefName, d.implantSaleRequestedPartIndex);
        }

        /// <summary>当前还能卖肉的第一个部位（不设次数上限，只看部位血量是否大于 1）。</summary>
        public bool CanSellFlesh(Pawn p, out BodyPartRecord part)
        {
            part = null;
            if (p == null || p.Dead || !p.IsPrisonerOfColony) return false;
            if (!CanHarvestOrgans(p)) return false;
            if (p.health?.hediffSet == null) return false;
            foreach (var candidate in p.health.hediffSet.GetNotMissingParts())
            {
                if (!BodySaleHelper.IsSellableFleshPart(p, candidate)) continue;
                part = candidate;
                return true;
            }
            return false;
        }

        public bool CanSellImplant(Pawn p, out Hediff hediff)
        {
            hediff = null;
            if (p == null || p.Dead || !p.IsPrisonerOfColony) return false;
            if (!CanHarvestOrgans(p)) return false;
            if (p.health?.hediffSet == null) return false;
            foreach (var h in p.health.hediffSet.hediffs)
            {
                if (!BodySaleHelper.IsSellableImplant(p, h)) continue;
                hediff = h;
                return true;
            }
            return false;
        }

        public void RequestFleshSale(Pawn p, BodyPartRecord part)
        {
            var d = DataFor(p);
            if (d == null || d.fleshSaleRequested || part == null) return;
            d.fleshSaleRequested = true;
            d.fleshSaleRequestedPartIndex = BodySaleHelper.IndexOfPart(p, part);
            Find.LetterStack.ReceiveLetter(
                "PPTE2_FleshSaleRequestLetterLabel".Translate(),
                "PPTE2_FleshSaleRequestMsg".Translate(
                    p.LabelShortCap, BodySaleHelper.FleshPartLabel(part), PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                p.Spawned ? new LookTargets(p) : null);
        }

        public void RequestImplantSale(Pawn p, Hediff hediff)
        {
            var d = DataFor(p);
            if (d == null || d.implantSaleRequested || hediff?.def == null) return;
            d.implantSaleRequested = true;
            d.implantSaleRequestedDefName = hediff.def.defName;
            d.implantSaleRequestedPartIndex = BodySaleHelper.IndexOfPart(p, hediff.Part);
            Find.LetterStack.ReceiveLetter(
                "PPTE2_ImplantSaleRequestLetterLabel".Translate(),
                "PPTE2_ImplantSaleRequestMsg".Translate(
                    p.LabelShortCap, hediff.LabelCap, PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                p.Spawned ? new LookTargets(p) : null);
        }

        public void RejectBodySale(Pawn p)
        {
            var d = DataFor(p);
            if (d == null) return;
            ClearBodySaleRequest(d);
            d.implantSaleApprovedDefName = null;
            d.implantSaleApprovedPartIndex = -1;
            d.bodySaleDeniedUntilTick = Find.TickManager.TicksGame + OrganSaleTicker.DenyCooldownTicks;
            Messages.Message("PPTE2_BodySaleRejected".Translate(p.LabelShortCap),
                p, MessageTypeDefOf.NeutralEvent);
        }

        public bool TryApproveFleshSale(Pawn p)
        {
            if (p == null) return false;
            var d = DataFor(p);
            if (d == null || !d.fleshSaleRequested) return false;
            var part = BodySaleHelper.PartByIndex(p, d.fleshSaleRequestedPartIndex);
            if (!OrganSaleTicker.WantsToSellBodyPart(p, this) || part == null
                || !BodySaleHelper.IsSellableFleshPart(p, part))
            {
                ClearBodySaleRequest(d);
                Messages.Message("PPTE2_OrganSaleNoLongerNeeded".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.NeutralEvent);
                return false;
            }
            ClearBodySaleRequest(d);

            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(BodySaleHelper.RecipeDefFleshSale);
            if (recipe?.Worker == null || p.BillStack == null
                || !recipe.Worker.GetPartsToApplyOn(p, recipe).Contains(part))
            {
                Messages.Message("PPTE2_OrganSaleNoLongerPossible".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.RejectInput);
                return false;
            }

            var bill = new Bill_Medical(recipe, null);
            p.BillStack.AddBill(bill);
            bill.Part = part;
            Messages.Message("PPTE2_FleshSaleApproved".Translate(
                    p.LabelShortCap, BodySaleHelper.FleshPartLabel(part), PPTEName.Ticket),
                p, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        public bool TryApproveImplantSale(Pawn p)
        {
            if (p == null) return false;
            var d = DataFor(p);
            if (d == null || !d.implantSaleRequested) return false;
            var hediff = BodySaleHelper.FindRequestedImplant(
                p, d.implantSaleRequestedDefName, d.implantSaleRequestedPartIndex);
            if (!OrganSaleTicker.WantsToSellBodyPart(p, this) || hediff == null)
            {
                ClearBodySaleRequest(d);
                Messages.Message("PPTE2_OrganSaleNoLongerNeeded".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.NeutralEvent);
                return false;
            }
            var part = hediff.Part;
            d.implantSaleApprovedDefName = d.implantSaleRequestedDefName;
            d.implantSaleApprovedPartIndex = d.implantSaleRequestedPartIndex;
            ClearBodySaleRequest(d);

            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(BodySaleHelper.RecipeDefImplantSale);
            if (recipe?.Worker == null || p.BillStack == null
                || !recipe.Worker.GetPartsToApplyOn(p, recipe).Contains(part))
            {
                Messages.Message("PPTE2_OrganSaleNoLongerPossible".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.RejectInput);
                return false;
            }

            var bill = new Bill_Medical(recipe, null);
            p.BillStack.AddBill(bill);
            bill.Part = part;
            Messages.Message("PPTE2_ImplantSaleApproved".Translate(
                    p.LabelShortCap, hediff.LabelCap, PPTEName.Ticket),
                p, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        private static void ClearBodySaleRequest(PrisonerTicketData d)
        {
            if (d == null) return;
            d.fleshSaleRequested = false;
            d.fleshSaleRequestedPartIndex = -1;
            d.implantSaleRequested = false;
            d.implantSaleRequestedDefName = null;
            d.implantSaleRequestedPartIndex = -1;
        }

        // ================= Ransom (赎身) =================

        /// <summary>Tickets the prisoner must pay to buy freedom (per-prisoner override wins).</summary>
        public float EffectiveRansomCost(Pawn p)
        {
            var d = DataFor(p);
            if (d.ransomTicketOverride > 0f) return d.ransomTicketOverride;
            return PrisonersPayToEat2Mod.Settings.ransomTicketCost;
        }

        /// <summary>Minimum days imprisoned before ransom is allowed (override wins).</summary>
        public float EffectiveRansomMinDays(Pawn p)
        {
            var d = DataFor(p);
            if (d.ransomMinDaysOverride > 0f) return d.ransomMinDaysOverride;
            return PrisonersPayToEat2Mod.Settings.ransomMinDays;
        }

        /// <summary>Whole days since the pawn became a prisoner (0 when unknown).</summary>
        public float ImprisonedDays(Pawn p)
        {
            if (p == null) return 0f;
            if (!prisonStartTick.TryGetValue(p.thingIDNumber, out int start)) return 0f;
            return Mathf.Max(0f, (Find.TickManager.TicksGame - start) / 60000f);
        }

        /// <summary>True when available balance (儿童含父母代付) and imprisonment-time requirements are met.</summary>
        public bool CanRansom(Pawn p)
        {
            if (p == null || !p.IsPrisonerOfColony) return false;
            if (DataFor(p).redemptionInProgress) return false;
            if (AvailableBalance(p) < EffectiveRansomCost(p)) return false;
            if (HasOutstandingLoans(p)) return false; // 有未还清的借款不能赎身
            if (ImprisonedDays(p) < EffectiveRansomMinDays(p)) return false;
            return true;
        }

        public bool HasPrisonStartTick(int pawnId) => prisonStartTick.ContainsKey(pawnId);
        public void SetPrisonStartTick(int pawnId, int tick) => prisonStartTick[pawnId] = tick;
        public void RemovePrisonStartTick(int pawnId) => prisonStartTick.Remove(pawnId);

        /// <summary>Forget imprisonment start for pawns that are no longer prisoners (released/recruited/escaped/dead).</summary>
        public void PrunePrisonStartTicks(HashSet<int> livePrisonerIds)
        {
            if (livePrisonerIds == null) return;
            var stale = new List<int>();
            foreach (int id in prisonStartTick.Keys)
                if (!livePrisonerIds.Contains(id)) stale.Add(id);
            foreach (int id in stale) prisonStartTick.Remove(id);
        }

        /// <summary>Clear per-session request state when a pawn starts a fresh imprisonment.</summary>
        public void ResetRansomSession(int pawnId)
        {
            if (!data.TryGetValue(pawnId, out var d)) return;
            d.ransomRequested = false;
            d.ransomDeniedUntilTick = -1;
            d.playerLoanRequested = false; // 上一段关押期间遗留的待批借款请求一并作废
            // v2.4.3：待批准的卖器官请求同样属于"上一段关押"的会话状态；不清掉的话，
            // 囚犯带着旧请求被释放、再次被捕后请求直接复活（期间该器官可能早已被摘走）。
            d.organSaleRequested = false;
            d.organSaleRequestedKey = null;
            d.organSaleDeniedUntilTick = -1;
            d.fleshSaleRequested = false;
            d.fleshSaleRequestedPartIndex = -1;
            d.implantSaleRequested = false;
            d.implantSaleRequestedDefName = null;
            d.implantSaleRequestedPartIndex = -1;
            d.implantSaleApprovedDefName = null;
            d.implantSaleApprovedPartIndex = -1;
            d.bodySaleDeniedUntilTick = -1;
            // v2.5.0：线人身份与狱霸保护费同样属于"上一段关押"的会话状态，重新入狱时清零
            d.isInformant = false;
            d.informantExposed = false;
            d.protectionPaidUntilTick = -1;
        }

        /// <summary>The prisoner asks to buy freedom; the player must approve before release.
        /// v2.4.4：消息改信封提醒（点击信封跳转到该囚犯）。</summary>
        public void RequestRansom(Pawn p)
        {
            var d = DataFor(p);
            if (d.ransomRequested) return;
            d.ransomRequested = true;
            float cost = EffectiveRansomCost(p);
            Find.LetterStack.ReceiveLetter(
                "PPTE2_RansomRequestLetterLabel".Translate(),
                "PPTE2_RansomRequestMsg".Translate(
                    p.LabelShortCap, cost.ToString("0.##"), PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                p != null && p.Spawned ? new LookTargets(p) : null);
            // v2.4.5：RimTalk 联动——赎身恳求
            RimTalkBridge.TalkRansomPlea(p, cost);
        }

        /// <summary>
        /// Player approves the ransom: the prisoner pays the tickets and is released immediately
        /// (same as a warden releasing them). Returns false (and voids the request) when the
        /// requirements are no longer met, e.g. the balance dropped since the request.
        /// </summary>
        public bool TryApproveRansom(Pawn p)
        {
            var d = DataFor(p);
            if (!d.ransomRequested) return false;
            if (!CanRansom(p))
            {
                d.ransomRequested = false;
                d.ransomDeniedUntilTick = -1;
                Messages.Message("PPTE2_RansomNoLongerEligible".Translate(p.LabelShortCap),
                    p, MessageTypeDefOf.RejectInput);
                return false;
            }

            float cost = EffectiveRansomCost(p);
            PayWithSupport(p, cost); // 儿童可用父母饭票代付赎身费
            d.ransomRequested = false;
            d.ransomDeniedUntilTick = -1;
            prisonStartTick.Remove(p.thingIDNumber);
            GenGuest.PrisonerRelease(p); // automatic release
            Messages.Message("PPTE2_RansomApproved".Translate(
                p.LabelShortCap, cost.ToString("0.##"), PPTEName.Ticket), p, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        /// <summary>Player rejects the request; the prisoner may ask again after a cooldown.</summary>
        public void RejectRansom(Pawn p)
        {
            var d = DataFor(p);
            d.ransomRequested = false;
            d.ransomDeniedUntilTick = Find.TickManager.TicksGame + RansomTicker.DenyCooldownTicks;
            Messages.Message("PPTE2_RansomRejected".Translate(p.LabelShortCap),
                p, MessageTypeDefOf.NeutralEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref data, "data", LookMode.Value, LookMode.Deep);
            if (data == null) data = new Dictionary<int, PrisonerTicketData>();
            Scribe_Collections.Look(ref workWageAccum, "workWageAccum", LookMode.Value, LookMode.Value);
            if (workWageAccum == null) workWageAccum = new Dictionary<int, float>();
            Scribe_Collections.Look(ref prisonStartTick, "prisonStartTick", LookMode.Value, LookMode.Value);
            if (prisonStartTick == null) prisonStartTick = new Dictionary<int, int>();
            // List<T> 必须用单 lookMode 重载；写成 (LookMode.Value, LookMode.Deep) 会绑定到
            // params object[] ctorArgs 重载，导致实际按 LookMode.Value 序列化 IExposable 元素
            // （Scribe_Values 直接报错返回），借款记录会在存读档后全部丢失。
            Scribe_Collections.Look(ref loans, "loans", LookMode.Deep);
            if (loans == null) loans = new List<LoanRecord>();
            // v2.5.0 狱霸表（map.uniqueID → pawn.thingIDNumber）
            Scribe_Collections.Look(ref bossByMap, "bossByMap", LookMode.Value, LookMode.Value);
            if (bossByMap == null) bossByMap = new Dictionary<int, int>();
            Scribe_Values.Look(ref tutorialLetterSent, "tutorialLetterSent", false);
            Scribe_Deep.Look(ref rouletteMatch, "rouletteMatch");
            // research contributions are transient; drop stale refs on load
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                researchContrib.Clear();
            // 渲染动画状态是临时的，读档后旧 pawn ID 的动画不能套到新存档上
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                PptAnim.ResetAll();
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            PrisonLaborWageTicker.Tick();
            RansomTicker.Tick();
            OrganSaleTicker.Tick();
            PrisonerSocialTicker.Tick();
            TortureFearBridge.Tick(); // v2.4.5：COF Execute 联动（杀鸡儆猴恐惧窗口扫描，内部自带节流）
            // v2.5.0：新周期任务（全部自带节流/开关守卫）
            AutoReliefTicker.Tick();      // 自动救济（每 1500 tick）
            FinesBonusTracker.Tick();     // 满勤奖（每日）
            PrisonBossTicker.Tick();      // 狱霸推选/保护费（每 5000 tick + 每日）
            InformantTicker.Tick();       // 二五仔暴露判定（每 30000 tick）
            ArenaFightTracker.Tick();     // 斗兽场巡检（每 60 tick，无比赛时零开销）
            DrugPurchaseSystem.Tick();
            RouletteTracker.Tick();
            EnsureTicketHediffs();
            // v2.4.3：每日清理 data 里人已彻底消失（死亡/被世界 GC）的条目，防长线存档膨胀。
            // 独立于此处的各 ticker 开关（赎身关闭时也要清）。
            if (Find.TickManager.TicksGame % 60000 == 0)
            {
                PruneTicketData();
                // v2.4.5：Geneva Checklist 联动——每日巡检（强迫劳动/债务饥饿罪行登记）
                GenevaBridge.DailyCheck(this);
            }
        }

        // 读档 / 开新档时清空进程级缓存。这些表以 thingIDNumber 为键（读档后编号会复用），
        // 且读档不会重载程序集，所以必须显式清理：
        //  - 上一局遗留的"进行中打架"会在新存档里被补结算，凭空转账；
        //  - 上一局的借款/抢劫/乞讨冷却与提示节流会错误继承到本局囚犯身上。
        public override void LoadedGame() => ResetTransientState();
        public override void StartedNewGame() => ResetTransientState();

        private void ResetTransientState()
        {
            researchContrib.Clear();
            lastRepayScanTick.Clear();
            PrisonerSocialTicker.ResetTransientState();
            PrisonLaborWageTicker.ResetTransientState();
            Harmony_Ingest.ResetTransientState();
            PrisonerJoyCharge.ResetTransientState();
            HygieneBridge.ResetTransientState();
            // v2.4.4：以 thingIDNumber 为键的 UI 缓存一并清理（编号跨存档复用）
            Harmony_UI.ResetTransientState();
            PawnColumnWorker_TicketBalance.ResetTransientState();
            // v2.4.5：联动模块的进程级状态（RimTalk 对话节流、COF 恐惧窗口）
            RimTalkBridge.ResetTransientState();
            TortureFearBridge.ResetTransientState();
            // v2.5.0：新系统的进程级状态（消息节流/基线表/空缺计时/进行中的比赛/列缓存）
            AutoReliefTicker.ResetTransientState();
            Harmony_MedicalFees.ResetTransientState();
            FinesBonusTracker.ResetTransientState();
            PrisonBossTicker.ResetTransientState();
            InformantTicker.ResetTransientState();
            IntelColumnCache.ResetTransientState();
            PawnColumnWorker_Ledger.ResetTransientState();
            ArenaFightTracker.ResetTransientState();
        }

        /// <summary>
        /// Keeps the meal-ticket "health status" hediff in sync: adds it to every colony prisoner
        /// (so the balance shows in their health tab) and removes leftovers from pawns that are no
        /// longer prisoners (released / recruited / escaped / dead).
        /// </summary>
        private void EnsureTicketHediffs()
        {
            int now = Find.TickManager.TicksGame;
            // v2.4.5：120 → 300 tick。每轮对每个在押囚犯做三件幂等守卫（工作设置补全/娱乐条同步/
            // hediff 补齐），它们只在捕获、设置切换等罕见事件后才真正有活干；300 tick（现实 5 秒）
            // 的巡检延迟玩家无感知，大地图多囚犯存档里开销省一半以上。
            if (now - lastHediffCheckTick < 300) return;
            lastHediffCheckTick = now;

            if (ticketHediffDef == null)
            {
                // not cached while defs are still loading (null is retried next check)
                ticketHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail("PPTE2_MealTickets");
                if (ticketHediffDef == null) return;
            }

            foreach (var map in Find.Maps)
            {
                if (map == null) continue;

                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    if (pawn == null || pawn.Dead) continue;
                    // 内置劳工系统：兜底补齐囚犯缺失的 tracker / 工作设置
                    // （捕获时的 SetGuestStatus 补丁是主路径，这里覆盖老存档与例外路径）
                    PrisonerWorkSystem.EnsurePrisonerSetup(pawn);
                    // 囚犯娱乐条（原版 Joy 需求）：与设置开关保持一致，开关切换后补建/移除
                    PrisonerJoyNeedControl.SyncPrisoner(pawn);
                    // 未生成的囚犯（容器 / 休眠舱 / 跨图转移中）不会出现在 AllPawnsSpawned 里，
                    // 这里单独补 hediff，别让健康页余额消失
                    EnsureTicketHediff(pawn);
                }

                // v2.4.3：全图 spawned 扫描（给囚犯所生的婴儿补 hediff、给不再是付费主体的人
                // 摘除残留 hediff）从每 120 tick 降到每 600 tick——这两类事件都极罕见，
                // 而旧实现每 2 秒就对每张图的全部 spawned pawn 做一次 IsTicketSubject 检查，
                // 大地图袭击期（500+ pawn）是持续的可测开销。
                if (now - lastHediffSweepTick < 600) continue;
                foreach (var pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (pawn == null || pawn.Dead) continue;
                    var set = pawn.health?.hediffSet;
                    if (set == null) continue;
                    if (!IsTicketSubject(pawn))
                    {
                        var stale = set.GetFirstHediffOfDef(ticketHediffDef);
                        if (stale != null) pawn.health.RemoveHediff(stale);
                        continue;
                    }
                    EnsureTicketHediff(pawn);
                }
            }
            // 所有图都扫完一轮才记时间（任一图执行了全量扫描即视为本周期已完成）
            if (now - lastHediffSweepTick >= 600) lastHediffSweepTick = now;
        }

        private void EnsureTicketHediff(Pawn pawn)
        {
            var set = pawn?.health?.hediffSet;
            if (set == null) return;
            if (set.GetFirstHediffOfDef(ticketHediffDef) == null)
                pawn.health.AddHediff(HediffMaker.MakeHediff(ticketHediffDef, pawn));
        }

        // ================= Dev 调试钩子（v2.4.4，见 DevDebugActions） =================

        /// <summary>Dev 调试：只读遍历全部饭票数据（数据健康校验用）。</summary>
        internal IEnumerable<KeyValuePair<int, PrisonerTicketData>> DebugAllData => data;

        /// <summary>Dev 调试：绕过 120/600 tick 节流，立即执行一轮 hediff 巡检。</summary>
        internal void DebugForceHediffSweep()
        {
            lastHediffCheckTick = -1000;
            lastHediffSweepTick = -1000;
            EnsureTicketHediffs();
        }

        /// <summary>设置页切换"囚犯娱乐条"后调用：立刻同步所有在押囚犯的 Joy 需求（巡检也会兜底）。</summary>
        public void SyncAllPrisonerJoyNeeds()
        {
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                var prisoners = map.mapPawns.PrisonersOfColony;
                for (int i = 0; i < prisoners.Count; i++)
                    PrisonerJoyNeedControl.SyncPrisoner(prisoners[i]);
            }
        }
    }
}