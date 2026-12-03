using System.Collections.Generic;
using System.Text;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.4.4：Dev 模式快速测试指令（开发调试菜单 → PPTE2 分组），覆盖 MOD 全部功能。
    /// 分两类：Action（直接执行，多为全体/系统级）与 ToolMapForPawns（点选 pawn 执行）。
    /// pawn 类指令默认作用于殖民地囚犯，点到其他 pawn 会打日志并跳过。
    /// 所有结果用 Log.Message("[PPTE2-Dev] ...") 反馈，不受 logVerbose 开关影响。
    /// </summary>
    public static class DevDebugActions
    {
        private const string Category = "PPTE2";

        private static void DevLog(string msg) => Log.Message("[PPTE2-Dev] " + msg);

        private static PrisonersPayToEat2Manager Mgr => PrisonersPayToEat2Manager.Current;

        /// <summary>pawn 类指令的统一门禁：必须是存活的在押囚犯，否则打日志跳过。</summary>
        private static bool CheckPrisoner(Pawn p)
        {
            if (p == null) return false;
            if (p.Dead || !p.IsPrisonerOfColony)
            {
                DevLog($"{p.LabelShortCap} 不是在押囚犯，跳过。");
                return false;
            }
            return true;
        }

        // ================================================================
        //  概览与数据健康
        // ================================================================

        [DebugAction(Category, "概览：打印囚犯经济概览")]
        public static void LogEconomyOverview()
        {
            var mgr = Mgr;
            if (mgr == null) { DevLog("manager 不可用"); return; }
            var sb = new StringBuilder();
            int total = 0;
            float sum = 0f;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                foreach (var p in map.mapPawns.PrisonersOfColony)
                {
                    if (p == null || p.Dead) continue;
                    total++;
                    float bal = mgr.Balance(p);
                    sum += bal;
                    var d = mgr.DataFor(p);
                    sb.AppendLine(
                        $"  {p.LabelShortCap}: 余额={bal:0.##} 欠借款={mgr.OutstandingOwed(p):0.##} " +
                        $"动机={PrisonerWorkSystem.MotivationLevel(p):0.##} 工作={d.workSetting} " +
                        $"待批[赎身={d.ransomRequested} 器官={d.organSaleRequested} 借款={d.playerLoanRequested}] " +
                        $"工种={PrisonLaborBridge.CurrentWorkTypeDef(p)?.defName ?? "-"}");
                }
            }
            DevLog($"在押 {total} 人，余额合计 {sum:0.##}，未还借款 {mgr.loans.Count} 笔：\n{sb}");
        }

        [DebugAction(Category, "概览：校验数据健康（NaN/孤儿条目）")]
        public static void ValidateDataHealth()
        {
            var mgr = Mgr;
            if (mgr == null) { DevLog("manager 不可用"); return; }
            int total = 0, nan = 0, orphan = 0;
            foreach (var kv in mgr.DebugAllData)
            {
                total++;
                if (float.IsNaN(kv.Value.ticketBalance) || float.IsInfinity(kv.Value.ticketBalance)) nan++;
                else if (PrisonersPayToEat2Manager.FindPawnById(kv.Key) == null) orphan++;
            }
            int badLoan = 0;
            foreach (var loan in mgr.loans)
            {
                if (float.IsNaN(loan.owed) || float.IsInfinity(loan.owed) || loan.owed < 0f) badLoan++;
            }
            DevLog($"data 条目={total}（NaN余额={nan}，找不到pawn的孤儿={orphan}，孤儿由每日清理自动处理），借款={mgr.loans.Count}（异常={badLoan}）");
            if (nan > 0 || badLoan > 0) Log.Warning("[PPTE2-Dev] 数据健康校验未通过！");
        }

        // ================================================================
        //  全体经济操作
        // ================================================================

        [DebugAction(Category, "全体：所有囚犯 +100 饭票")]
        public static void GiveAllPrisoners100()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            int n = 0;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                foreach (var p in map.mapPawns.PrisonersOfColony)
                {
                    if (p == null || p.Dead) continue;
                    mgr.AddTickets(p, 100f);
                    n++;
                }
            }
            DevLog($"已给 {n} 名囚犯各发 100 饭票。");
        }

        [DebugAction(Category, "全体：所有囚犯余额清零")]
        public static void ZeroAllPrisoners()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            int n = 0;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                foreach (var p in map.mapPawns.PrisonersOfColony)
                {
                    if (p == null || p.Dead) continue;
                    mgr.DataFor(p).ticketBalance = 0f;
                    n++;
                }
            }
            DevLog($"已把 {n} 名囚犯的余额清零。");
        }

        [DebugAction(Category, "全体：所有囚犯立即饥饿")]
        public static void StarveAllPrisoners()
        {
            int n = 0;
            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                foreach (var p in map.mapPawns.PrisonersOfColony)
                {
                    if (p == null || p.Dead || p.needs?.food == null) continue;
                    p.needs.food.CurLevel = 0f;
                    n++;
                }
            }
            DevLog($"已把 {n} 名囚犯的食物需求清空（他们会立刻去找吃的，触发收费/否决流程）。");
        }

        [DebugAction(Category, "切换：允许赊账吃饭")]
        public static void ToggleMealDebt()
        {
            var s = PrisonersPayToEat2Mod.Settings;
            s.allowMealDebt = !s.allowMealDebt;
            DevLog($"允许赊账吃饭 = {s.allowMealDebt}");
        }

        [DebugAction(Category, "切换：内置劳工系统")]
        public static void ToggleBuiltinLabor()
        {
            var s = PrisonersPayToEat2Mod.Settings;
            bool prev = s.enableBuiltinPrisonLabor;
            s.enableBuiltinPrisonLabor = !prev;
            // 与设置界面同款联动（见 PrisonersPayToEat2Settings 的开关处理）
            if (s.enableBuiltinPrisonLabor && !prev) PrisonerWorkSystem.OnAllowedTypesChanged();
            else if (!s.enableBuiltinPrisonLabor && prev) PrisonerWorkSystem.OnBuiltinLaborDisabled();
            DevLog($"内置劳工系统 = {s.enableBuiltinPrisonLabor}（Prison Labor 安装时内置始终停用）");
        }

        // ================================================================
        //  强制扫描一轮（绕过 tick 节流；内部判定/概率仍生效）
        // ================================================================

        [DebugAction(Category, "强制：工资结算一轮")]
        public static void ForceWageTick()
        {
            var game = Current.Game;
            var mgr = Mgr;
            if (game == null || mgr == null) { DevLog("game/manager 不可用"); return; }
            PrisonLaborWageTicker.TickBody(game, mgr, game.tickManager.TicksGame);
            DevLog("已强制执行一轮工资结算（节流外）。开启 logVerbose 可看到逐人明细。");
        }

        [DebugAction(Category, "强制：社会行为（借/讨/抢）扫描一轮")]
        public static void ForceSocialTick()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            PrisonerSocialTicker.TickBody(mgr, Find.TickManager.TicksGame);
            DevLog("已强制执行一轮社会行为扫描。开启 logVerbose 可看到逐人明细。");
        }

        [DebugAction(Category, "强制：赎身扫描一轮")]
        public static void ForceRansomTick()
        {
            var game = Current.Game;
            var mgr = Mgr;
            if (game == null || mgr == null) return;
            RansomTicker.TickBody(game, mgr, game.tickManager.TicksGame, askNow: true, pruneNow: false);
            DevLog("已强制执行一轮赎身扫描（askNow=true，不含每日清理）。");
        }

        [DebugAction(Category, "强制：卖器官扫描一轮")]
        public static void ForceOrganTick()
        {
            var game = Current.Game;
            var mgr = Mgr;
            if (game == null || mgr == null) return;
            OrganSaleTicker.TickBody(game, mgr, game.tickManager.TicksGame, askNow: true);
            DevLog("已强制执行一轮卖器官扫描（askNow=true）。");
        }

        [DebugAction(Category, "强制：坏账清扫")]
        public static void ForceBadLoanSweep()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            int before = mgr.loans.Count;
            PrisonerSocialTicker.SweepBadLoansNow(mgr);
            DevLog($"坏账清扫完成：{before} → {mgr.loans.Count} 笔。");
        }

        [DebugAction(Category, "强制：饭票 hediff 巡检一轮")]
        public static void ForceHediffSweep()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            mgr.DebugForceHediffSweep();
            DevLog("已强制执行一轮 hediff 巡检（含囚犯设置兜底与娱乐条同步）。");
        }

        // ================================================================
        //  状态打印 / 教学信
        // ================================================================

        [DebugAction(Category, "测试：打印吃不起饭警报结果")]
        public static void LogCantAffordAlert()
        {
            var report = new Alert_PrisonerCantAffordFood().GetReport();
            int n = 0;
            if (report.AllCulprits != null)
                foreach (var c in report.AllCulprits) n++;
            DevLog($"吃不起饭警报：active={report.active}， culprit 数={n}（最便宜收费食物基准价={MarketPriceHelper.CheapestChargeableBaseCostCached():0.###}）");
        }

        [DebugAction(Category, "测试：打印劳作区状态")]
        public static void LogLaborAreaStatus()
        {
            var map = Find.CurrentMap;
            if (map == null) { DevLog("当前无地图"); return; }
            var area = LaborAreaColonistBlock.AreaFor(map);
            if (area == null) { DevLog("当前地图没有劳作区（区域尚未注册）。"); return; }
            int cells = 0;
            foreach (var _ in area.ActiveCells) cells++;
            DevLog($"劳作区存在，格子数={cells}，ID={area.ID}。");
        }

        [DebugAction(Category, "测试：打印卫生费补丁状态")]
        public static void LogHygieneStatus()
        {
            if (!HygieneBridge.Present) { DevLog("未安装 Dubs Bad Hygiene。"); return; }
            DevLog($"DBH 已检测：用量缓存={HygieneBridge.DebugUsageCacheCount}，带收费 patch 的 driver 类型={HygieneBridge.DebugChargedDriverCount}，开关={PrisonersPayToEat2Mod.Settings.enableHygieneFees}");
        }

        [DebugAction(Category, "教学：重发首次捕获教学信")]
        public static void ResendTutorialLetter()
        {
            var mgr = Mgr;
            if (mgr == null) return;
            mgr.tutorialLetterSent = false;
            TutorialHelper.NotifyFirstCapture(null);
            DevLog("教学信已重发（tutorialLetterSent 标记已重置并触发）。");
        }

        // ================================================================
        //  选中 pawn：余额
        // ================================================================

        [DebugAction(Category, "选中：+100 饭票", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnGive100(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr?.AddTickets(p, 100f);
            DevLog($"{p.LabelShortCap} 余额 = {Mgr?.Balance(p):0.##}");
        }

        [DebugAction(Category, "选中：-100 饭票", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnTake100(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr?.AddTickets(p, -100f);
            DevLog($"{p.LabelShortCap} 余额 = {Mgr?.Balance(p):0.##}");
        }

        [DebugAction(Category, "选中：余额清零", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnZeroBalance(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr?.DataFor(p).ticketBalance = 0f;
            DevLog($"{p.LabelShortCap} 余额已清零。");
        }

        [DebugAction(Category, "选中：余额设为 0.5（测试买不起）", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnLowBalance(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr?.DataFor(p).ticketBalance = 0.5f;
            DevLog($"{p.LabelShortCap} 余额 = 0.5（配合「全体：立即饥饿」可测试挨饿/警报/乞讨）。");
        }

        [DebugAction(Category, "选中：打印完整状态", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnPrintStatus(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            var d = mgr.DataFor(p);
            int now = Find.TickManager.TicksGame;
            DevLog($"{p.LabelShortCap}：余额={mgr.Balance(p):0.##} 可用={mgr.AvailableBalance(p):0.##} " +
                $"欠借款={mgr.OutstandingOwed(p):0.##} 动机={PrisonerWorkSystem.MotivationLevel(p):0.##} " +
                $"工作开关={d.workSetting} 工资模式={d.wageMode} 食物倍率={d.foodMultiplier} 工资倍率={d.wageMultiplier}\n" +
                $"  待批[赎身={d.ransomRequested} 器官={d.organSaleRequested}({d.organSaleRequestedKey}) 借款={d.playerLoanRequested}] " +
                $"冷却[赎身还有={Mathf.Max(0, d.ransomDeniedUntilTick - now)} 索要还有={Mathf.Max(0, d.requestCooldownUntilTick - now)}] " +
                $"已摘[肾={d.kidneyTaken} 肺={d.lungLobeTaken}] 服刑={mgr.ImprisonedDays(p):0.#}天 " +
                $"可赎身={mgr.CanRansom(p)} 可卖器官={mgr.CanSellOrgan(p, out _)}");
        }

        // ================================================================
        //  选中 pawn：工资 / 计件
        // ================================================================

        [DebugAction(Category, "选中：发 1 小时工资（按当前工种）", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnPayOneHour(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            var s = PrisonersPayToEat2Mod.Settings;
            var wt = PrisonLaborBridge.CurrentWorkTypeDef(p);
            float wage = s.GetWageForWorkType(wt?.defName) * s.wageMultiplier * mgr.EffectiveWageMultiplier(p);
            mgr.AddTickets(p, wage);
            Need_Motivation.NotifyWage(p, wage);
            DevLog($"{p.LabelShortCap} 按工种 {wt?.defName ?? "(默认)"} 发了 1 小时工资 {wage:0.##}，余额 = {mgr.Balance(p):0.##}");
        }

        [DebugAction(Category, "选中：记 1 件计件产出", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnPieceCredit(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            // 不在工作时退到 Mining，方便随时测（该工种未开计件时 Credit 会拒绝并打日志）
            var wt = PrisonLaborBridge.CurrentWorkTypeDef(p)
                ?? DefDatabase<WorkTypeDef>.GetNamedSilentFail("Mining");
            float before = mgr.Balance(p);
            PieceRateWorker.Credit(p, wt, 1f);
            float gained = mgr.Balance(p) - before;
            DevLog($"{p.LabelShortCap} 计件结算（工种={wt?.defName}）：入账 {gained:0.##}，余额 = {mgr.Balance(p):0.##}" +
                (gained <= 0f ? "（未入账：该工种未开计件 / 总开关关闭 / 工资为 0）" : ""));
        }

        // ================================================================
        //  选中 pawn：社会行为（借款/乞讨/抢劫）
        // ================================================================

        [DebugAction(Category, "选中：立即尝试借款", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnTryLoan(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            PrisonerSocialTicker.DebugForceTry(p, SocialFeatureKind.Loan);
            DevLog($"{p.LabelShortCap} 已强制尝试借款（冷却已清，判定/概率仍生效，失败可再点）。");
        }

        [DebugAction(Category, "选中：立即尝试乞讨", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnTryBeg(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            PrisonerSocialTicker.DebugForceTry(p, SocialFeatureKind.Begging);
            DevLog($"{p.LabelShortCap} 已强制尝试乞讨（冷却已清，概率仍生效，失败可再点）。");
        }

        [DebugAction(Category, "选中：立即尝试抢劫", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnTryRob(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            PrisonerSocialTicker.DebugForceTry(p, SocialFeatureKind.Robbery);
            DevLog($"{p.LabelShortCap} 已强制尝试抢劫（冷却已清；会真的打起来）。");
        }

        [DebugAction(Category, "选中：与同图最富囚犯强制生成一笔借款", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnForceLoan(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            Pawn richest = null;
            float best = 10f; // 至少要有 10 票可借
            foreach (var other in p.Map.mapPawns.PrisonersOfColony)
            {
                if (other == null || other == p || other.Dead) continue;
                float bal = mgr.Balance(other);
                if (bal > best) { best = bal; richest = other; }
            }
            if (richest == null) { DevLog("同图没有余额 >10 的其他囚犯，无法生成借款。"); return; }
            float lent = mgr.MakeLoan(p, richest, 10f, 0.3f);
            DevLog($"已生成借款：{p.LabelShortCap} 向 {richest.LabelShortCap} 借 {lent:0.##}（利率 30%）。当前借款总数 = {mgr.loans.Count}");
        }

        // ================================================================
        //  选中 pawn：赎身 / 卖器官 / 玩家借款 / 派系索要
        // ================================================================

        [DebugAction(Category, "选中：请求赎身", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnRequestRansom(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr.RequestRansom(p);
            DevLog($"{p.LabelShortCap} 已提出赎身请求（直接调用，未校验条件；到菜单或概览条批准）。");
        }

        [DebugAction(Category, "选中：凑齐赎身条件（补饭票+服刑时间）", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnMakeRansomReady(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            float cost = mgr.EffectiveRansomCost(p);
            float lack = cost - mgr.Balance(p);
            if (lack > 0f) mgr.AddTickets(p, lack + 0.01f);
            int minTicks = Mathf.RoundToInt(mgr.EffectiveRansomMinDays(p) * 60000f) + 60000;
            mgr.SetPrisonStartTick(p.thingIDNumber, Find.TickManager.TicksGame - minTicks);
            DevLog($"{p.LabelShortCap} 已凑齐赎身条件（余额补足到 {cost:0.##} 以上，服刑起点前移）。可赎身 = {mgr.CanRansom(p)}");
        }

        [DebugAction(Category, "选中：批准赎身", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnApproveRansom(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            bool ok = Mgr.TryApproveRansom(p);
            DevLog($"{p.LabelShortCap} 批准赎身结果 = {ok}（false = 没有待批请求或条件已不满足）。");
        }

        [DebugAction(Category, "选中：重置赎身冷却", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnResetRansomCooldown(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr.DataFor(p).ransomDeniedUntilTick = -1;
            DevLog($"{p.LabelShortCap} 赎身冷却已重置。");
        }

        [DebugAction(Category, "选中：请求卖器官", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnRequestOrganSale(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var mgr = Mgr;
            if (mgr.CanSellOrgan(p, out string key))
            {
                mgr.RequestOrganSale(p, key);
                DevLog($"{p.LabelShortCap} 请求卖器官（{key}）成功，等待批准。");
            }
            else DevLog($"{p.LabelShortCap} 当前不能卖器官（开关关闭/两个都已摘/部位缺失）。");
        }

        [DebugAction(Category, "选中：批准卖器官", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnApproveOrganSale(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            bool ok = Mgr.TryApproveOrganSale(p);
            DevLog($"{p.LabelShortCap} 批准卖器官结果 = {ok}（true = 已挂医疗账单，手术成功才发饭票）。");
        }

        [DebugAction(Category, "选中：请求向玩家借款", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnRequestPlayerLoan(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr.RequestPlayerLoan(p);
            DevLog($"{p.LabelShortCap} 已请求向玩家借款（到菜单或概览条批准）。");
        }

        [DebugAction(Category, "选中：批准玩家借款", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnApprovePlayerLoan(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr.ApprovePlayerLoan(p);
            DevLog($"{p.LabelShortCap} 玩家借款已批准，余额 = {Mgr.Balance(p):0.##}");
        }

        [DebugAction(Category, "选中：重置派系索要冷却", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnResetRequestCooldown(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            Mgr.DataFor(p).requestCooldownUntilTick = -1;
            DevLog($"{p.LabelShortCap} 派系索要冷却已重置。");
        }

        [DebugAction(Category, "选中：立即向派系索要（范围上限）", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnResolveFactionRequest(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            if (p.Map == null) { DevLog("该囚犯不在地图上。"); return; }
            if (!FactionRequestSystem.FactionEligible(p)) { DevLog("该囚犯的派系不可被索要（玩家派系/非类人/隐藏派系）。"); return; }
            FactionRequestSystem.SilverRange(p, out _, out float max);
            // 打电话者优先用第一个自由殖民者（社交技能影响成功率），没有则用囚犯本人
            Pawn caller = null;
            var colonists = p.Map.mapPawns.FreeColonistsSpawned;
            if (colonists.Count > 0) caller = colonists[0];
            FactionRequestSystem.Resolve(p.Map, p.Position, caller ?? p, p, Mathf.RoundToInt(max));
            DevLog($"{p.LabelShortCap} 已向派系索要 {max:0} 白银（成功率仍走概率，失败则进入冷却；配合「重置派系索要冷却」可反复测）。");
        }

        // ================================================================
        //  选中 pawn：娱乐费 / 动机 / 工作开关
        // ================================================================

        [DebugAction(Category, "选中：计 1 小时娱乐费", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnChargeJoyHour(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            if (p.Map == null) { DevLog("该囚犯不在地图上。"); return; }
            // 找地图上任一娱乐建筑作为计费来源；没有娱乐建筑时按"无建筑"累计（免费，不会扣款）
            Building joySource = null;
            var buildings = p.Map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i] is Building b && b.def.building?.joyKind != null)
                {
                    joySource = b;
                    break;
                }
            }
            float before = Mgr.Balance(p);
            PrisonerJoyCharge.Accumulate(p, PrisonerJoyCharge.SessionTicks, joySource);
            float charged = before - Mgr.Balance(p);
            DevLog($"{p.LabelShortCap} 累计 1 小时娱乐（来源={joySource?.def?.defName ?? "无建筑=免费"}），扣费 {charged:0.##}，余额 = {Mgr.Balance(p):0.##}");
        }

        [DebugAction(Category, "选中：动机 = 0%", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnMotivation0(Pawn p) => SetMotivation(p, 0f);

        [DebugAction(Category, "选中：动机 = 50%", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnMotivation50(Pawn p) => SetMotivation(p, 0.5f);

        [DebugAction(Category, "选中：动机 = 100%", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnMotivation100(Pawn p) => SetMotivation(p, 1f);

        private static void SetMotivation(Pawn p, float level)
        {
            if (!CheckPrisoner(p)) return;
            var need = p.needs?.TryGetNeed<Need_Motivation>();
            if (need == null) { DevLog($"{p.LabelShortCap} 没有动机需求（内置劳工系统/动机开关未开，或非类人）。"); return; }
            need.CurLevel = level;
            DevLog($"{p.LabelShortCap} 动机已设为 {level:0%}。");
        }

        [DebugAction(Category, "选中：切换工作开关（跟随→允许→禁止）", actionType = DebugActionType.ToolMapForPawns)]
        public static void PawnCycleWorkSetting(Pawn p)
        {
            if (!CheckPrisoner(p)) return;
            var d = Mgr.DataFor(p);
            d.workSetting = d.workSetting == PPTE2SocialSetting.Follow ? PPTE2SocialSetting.Allow
                : d.workSetting == PPTE2SocialSetting.Allow ? PPTE2SocialSetting.Deny
                : PPTE2SocialSetting.Follow;
            DevLog($"{p.LabelShortCap} 工作开关 = {d.workSetting}，当前生效 = {PrisonerWorkSystem.IsWorkEnabled(p)}");
        }
    }
}
