using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Bridges Avius's "Prison Labor" MOD (packageId avius.prisonlabor).
    /// Prison Labor decides which work types a prisoner may do; we just detect "is currently doing
    /// a work job" via <see cref="CurrentWorkTypeDef"/> and pay the wage configured for that type.
    /// (Prison Labor's Need_Motivation.IsPrisonerWorking is never actually set true, so we can't use it.)
    /// </summary>
    public static class PrisonLaborBridge
    {
        public const string PackageId = "avius.prisonlabor";

        private static bool? _present;
        public static bool Present
        {
            get
            {
                if (_present.HasValue) return _present.Value;
                _present = false;
                foreach (var mc in LoadedModManager.RunningModsListForReading)
                {
                    if (mc.PackageId == PackageId) { _present = true; break; }
                }
                return _present.Value;
            }
        }

        /// <summary>True while the prisoner runs a WorkGiver job (mental breaks/escapes excluded).</summary>
        public static bool IsWorking(Pawn pawn)
        {
            if (pawn == null || pawn.Dead) return false;
            if (pawn.InMentalState) return false;
            return CurrentWorkTypeDef(pawn) != null;
        }

        /// <summary>WorkTypeDef of the pawn's current work job, or null when not working.</summary>
        public static WorkTypeDef CurrentWorkTypeDef(Pawn pawn)
        {
            var job = pawn?.jobs?.curJob;
            if (job == null) return null;
            var wg = job.workGiverDef;
            return wg?.workType;
        }
    }

    /// <summary>
    /// Pays out hourly work wages. Runs from <see cref="PrisonersPayToEat2Manager"/>.
    /// Fractions accumulate per tick and are credited immediately (>=0.01) so short shifts still pay;
    /// a leftover fraction is flushed the moment a work session ends.
    /// </summary>
    public static class PrisonLaborWageTicker
    {
        private const int TicksPerHour = 2500;
        private const int CheckStride = 10; // check every 10 ticks to avoid per-tick GC churn

        // remembers whether a pawn was working at the last check, to settle the accumulator
        // the moment a work session ends
        private static readonly Dictionary<int, bool> wasWorking = new Dictionary<int, bool>();

        /// <summary>读档/换存档时清空进程级缓存（thingIDNumber 跨存档会复用，不能留着）。</summary>
        public static void ResetTransientState() => wasWorking.Clear();

        public static void Tick()
        {
            // 工资来源可以是 Prison Labor，也可以是内置劳工系统（v2.3+）
            if (!PrisonerWorkSystem.WorkIncomeEnabled) return;
            var game = Current.Game;
            if (game == null) return;
            var settings = PrisonersPayToEat2Mod.Settings;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            int ticks = game.tickManager.TicksGame;
            if (ticks % CheckStride != 0) return;
            TickBody(game, mgr, ticks);
        }

        // v2.4.4：结算主体与节流分离，Dev 调试指令可绕过节流直接结算一轮（见 DevDebugActions）。
        internal static void TickBody(Game game, PrisonersPayToEat2Manager mgr, int ticks)
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            bool hourlySettle = ticks % TicksPerHour == 0;

            foreach (var map in game.Maps)
            {
                if (map == null) continue;
                // v2.4.6：换用 PrisonersOfColonySpawned（原版持续维护的缓存列表，取用 O(1)）。
                // 本循环每 10 tick 跑一遍，旧实现用的 PrisonersOfColony 每次调用都 Clear+全量过滤
                // 重建（其 AllPawns 还会递归扫描全图容器），是本 MOD 稳态开销的最大头。
                // 未生成的囚犯（休眠舱/容器/跨图转移中）没有进行中的工作，时薪累计与它们无关；
                // 其残留累积由下面的小时级清理（仍走完整列表）兜底。
                var list = map.mapPawns.PrisonersOfColonySpawned;
                for (int i = 0; i < list.Count; i++)
                {
                    var pawn = list[i];
                    if (pawn == null || pawn.Dead) continue;

                    int id = pawn.thingIDNumber;
                    // v2.4.4：IsWorking 内部已调过一次 CurrentWorkTypeDef，旧实现随后再调一次。
                    // 合并为单次查询（Dead 已在上面排除，这里补 InMentalState 即与 IsWorking 等价）。
                    var wt = PrisonLaborBridge.CurrentWorkTypeDef(pawn);
                    bool workingNow = wt != null && !pawn.InMentalState;

                    if (workingNow)
                    {
                        // v2.4.5：DataFor 一次取出复用——旧实现这里 IsPieceRateActive 与
                        // EffectiveWageMultiplier 各自再做一次字典查找（每工作囚犯每 10 tick 两次）。
                        var pd = mgr.DataFor(pawn);
                        if (PieceRateWorker.IsPieceRateActive(pd, wt))
                        {
                            // piece-rate mode: no hourly accrual (settlement happens on the output
                            // hooks); for research we only track contribution and pay on completion
                            if (wt.defName == "Research")
                                PieceRateWorker.RecordResearchContribution(pawn, CheckStride);
                        }
                        else
                        {
                            string workTypeDefName = wt.defName;
                            float wagePerHour = settings.GetWageForWorkType(workTypeDefName);
                            // v2.5.0 技能工资：按工种相关技能平均等级放大（系数 0 / 无相关技能时 Multiplier 返回 1f）
                            float perCheck = wagePerHour * settings.wageMultiplier
                                             * (pd?.wageMultiplier ?? 1f)
                                             * WageSkillHelper.Multiplier(pawn, wt)
                                             * CheckStride / TicksPerHour;

                            float accum = mgr.GetWorkWageAccum(id) + perCheck;
                            if (accum >= 0.01f) // fractional tickets: credit as soon as we have any
                            {
                                mgr.AddTickets(pawn, accum);
                                Need_Motivation.NotifyWage(pawn, accum);
                                if (settings.logVerbose)
                                    Log.Message($"[PPTE2] {pawn.LabelShortCap} earned {accum:0.##} tickets for working {workTypeDefName ?? "??"}. Balance={mgr.Balance(pawn):0.##}");
                                accum = 0f;
                            }
                            mgr.SetWorkWageAccum(id, accum);
                        }
                        wasWorking[id] = true;
                    }
                    else if (wasWorking.TryGetValue(id, out bool was) && was)
                    {
                        // work session ended: flush the leftover fraction so short shifts pay out
                        float accum = mgr.GetWorkWageAccum(id);
                        if (accum >= 0.01f)
                        {
                            mgr.AddTickets(pawn, accum);
                            Need_Motivation.NotifyWage(pawn, accum);
                            if (settings.logVerbose)
                                Log.Message($"[PPTE2] {pawn.LabelShortCap} settled {accum:0.##} leftover work. Balance={mgr.Balance(pawn):0.##}");
                        }
                        mgr.SetWorkWageAccum(id, 0f);
                        wasWorking[id] = false;
                    }
                }
            }

            if (hourlySettle)
            {
                // prune state for prisoners that left the map or died
                // （这里仍用含未生成囚犯的完整列表：休眠舱/转移中的囚犯保留累积，避免途中被清）
                var live = new HashSet<int>();
                foreach (var map in game.Maps)
                {
                    if (map == null) continue;
                    foreach (var p in map.mapPawns.PrisonersOfColony)
                        if (p != null) live.Add(p.thingIDNumber);
                }
                var stale = new List<int>();
                foreach (var kv in wasWorking)
                    if (!live.Contains(kv.Key)) stale.Add(kv.Key);
                foreach (var k in stale) { wasWorking.Remove(k); mgr.SetWorkWageAccum(k, 0f); }
            }
        }
    }
}