using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// COF's Execute（拷打/处刑，packageId cof.moretorture）软兼容：不引用其程序集，
    /// 仅按 defName 查 HediffDef（"COF_Torture_IsAbusing"，正在被拷打的标记），零反射。
    ///
    /// 联动内容（杀鸡儆猴）：地图上有囚犯正在被拷打时，同图其他囚犯陷入恐惧——
    /// 动机条获得强力每日加成并设保底下限（不敢怠工），持续到最后一次拷打结束后
    /// 0.25 天。恐惧刚开始蔓延时，围观囚犯获得一条短期"目睹同伴受刑"心情减益。
    ///
    /// 检测方式：每 600 tick 扫每张图的在押囚犯列表（量小），发现任一囚犯携带
    /// IsAbusing hediff 即刷新该图的恐惧窗口。处刑建筑在使用过程中同样会给受害者
    /// 挂虐待类 hediff，因此处刑也自然覆盖，无需额外挂钩。
    /// </summary>
    public static class TortureFearBridge
    {
        public const string PackageId = "cof.moretorture";

        /// <summary>正在被拷打的 hediff defName（COF_Torture.Hediffs.Hediff_COF_Torture_IsAbusing）。</summary>
        private const string AbuseHediffDefName = "COF_Torture_IsAbusing";

        private const int ScanIntervalTicks = 600;    // 每 600 tick 扫一次
        private const int FearLingerTicks = 15000;    // 拷打结束后恐惧延续 0.25 天
        public const float FearRisePerDay = 0.15f;    // 恐惧中的动机每日加成
        public const float FearMotivationFloor = 0.55f; // 恐惧中的动机保底（不敢怠工）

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

        // 拷打 hediff def（惰性缓存；def 不存在 = 模组没装/大改，整体停用）
        private static HediffDef _abuseHediffDef;
        private static bool _abuseDefTried;

        private static HediffDef AbuseHediffDef
        {
            get
            {
                if (_abuseDefTried) return _abuseHediffDef;
                _abuseDefTried = true;
                _abuseHediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(AbuseHediffDefName);
                return _abuseHediffDef;
            }
        }

        public static bool Active =>
            Present
            && PrisonersPayToEat2Mod.Settings != null
            && PrisonersPayToEat2Mod.Settings.enableTortureFearIntegration
            && AbuseHediffDef != null;

        // map.uniqueID -> 恐惧窗口结束 tick（TicksGame）
        private static readonly Dictionary<int, int> mapFearUntilTick = new Dictionary<int, int>();
        private static int lastScanTick = -1;

        public static void ResetTransientState()
        {
            mapFearUntilTick.Clear();
            lastScanTick = -1;
        }

        /// <summary>该图当前是否处于杀鸡儆猴恐惧中（动机 Need 每次心跳调用，纯字典查找）。</summary>
        public static bool FearActiveOn(Map map)
        {
            if (map == null || mapFearUntilTick.Count == 0) return false;
            return mapFearUntilTick.TryGetValue(map.uniqueID, out int until)
                && Find.TickManager.TicksGame < until;
        }

        /// <summary>由 Manager.GameComponentTick 逐 tick 调用（内部自带节流）。</summary>
        public static void Tick()
        {
            if (!Active) return;
            int now = Find.TickManager.TicksGame;
            if (now - lastScanTick < ScanIntervalTicks) return;
            lastScanTick = now;

            var maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                var map = maps[m];
                if (map == null || !map.IsPlayerHome) continue;
                // v2.4.6：换用 PrisonersOfColonySpawned 缓存列表（拷打/围观本就只对已生成囚犯有意义），
                // 不再每次调用都全量重建 PrisonersOfColony
                var prisoners = map.mapPawns.PrisonersOfColonySpawned;

                // 找正在被拷打的囚犯（受害者）
                Pawn victim = null;
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var p = prisoners[i];
                    if (p == null || p.Dead) continue;
                    var set = p.health?.hediffSet;
                    if (set != null && set.GetFirstHediffOfDef(AbuseHediffDef) != null)
                    {
                        victim = p;
                        break;
                    }
                }
                if (victim == null) continue;

                bool wasActive = FearActiveOn(map);
                mapFearUntilTick[map.uniqueID] = now + FearLingerTicks;

                // 恐惧刚开始蔓延（false→true 跳变）：围观囚犯获得"目睹同伴受刑"心情减益
                if (!wasActive)
                {
                    var thought = PrisonersPayToEat2Manager.GetThought("PPTE2_WitnessedTorture");
                    if (thought != null)
                    {
                        for (int i = 0; i < prisoners.Count; i++)
                        {
                            var witness = prisoners[i];
                            if (witness == null || witness.Dead || witness == victim) continue;
                            witness.needs?.mood?.thoughts?.memories?.TryGainMemory(thought, victim);
                        }
                    }
                    if (PrisonersPayToEat2Mod.Settings.logVerbose)
                        Log.Message($"[PPTE2] Torture fear spreading on map (victim={victim.LabelShortCap}).");
                }
            }
        }
    }
}
