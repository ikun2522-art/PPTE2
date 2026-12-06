using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 自动救济（v2.5.0 U5）：余额见底的在押囚犯自动发放饭票，
    /// 免去大户监狱里玩家逐个点开囚犯手动发钱的微操。
    ///
    /// 每 1500 tick（= 现实 25 秒 / 游戏 1/40 天）扫一轮全图在押囚犯：
    /// 可用余额低于触发线（autoReliefThreshold）、且距上次救济已超过冷却天数
    /// （autoReliefCooldownDays，持久化在 <see cref="PrisonerTicketData.lastAutoReliefTick"/>）
    /// 的囚犯，发放 autoReliefAmount 张饭票。
    ///
    /// 跳过规则（与进食扣费的豁免语义保持一致）：
    ///  - 精神崩溃 / 越狱进行中的囚犯（人都失控了，发钱没意义）；
    ///  - 已由父母代付供养、且父母合计正余额高于触发线的儿童——他们不缺钱。
    /// 总开关 enableAutoRelief 默认关闭：自动发钱应是玩家的主动选择。
    /// </summary>
    public static class AutoReliefTicker
    {
        private const int CheckStride = 1500;        // 每 1500 tick 扫一轮
        private const int MsgIntervalTicks = 60000;  // 发放消息每囚犯每天最多一条

        // 发放消息的进程级节流表（thingIDNumber → TicksGame）。
        // 救济是否发放本身由持久化的 lastAutoReliefTick 控制，本表只管消息不刷屏；
        // thingIDNumber 跨存档会复用，读档时必须清空（见 ResetTransientState）。
        private static readonly Dictionary<int, int> lastMsgTick = new Dictionary<int, int>();

        /// <summary>主循环入口：由 Manager.GameComponentTick 调用（每 tick）。内部自带降频。</summary>
        public static void Tick()
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableAutoRelief) return;
            int now = Find.TickManager.TicksGame;
            if (now % CheckStride != 0) return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;

            float threshold = settings.autoReliefThreshold;
            float amount = settings.autoReliefAmount;
            if (amount <= 0f) return; // 发放额配成 0/负数时整轮跳过（发钱不是扣钱）
            int cooldownTicks = Mathf.Max(0, Mathf.RoundToInt(settings.autoReliefCooldownDays * 60000f));

            foreach (var map in Find.Maps)
            {
                if (map == null) continue;
                var prisoners = map.mapPawns.PrisonersOfColony; // 原版缓存列表
                for (int i = 0; i < prisoners.Count; i++)
                {
                    var pawn = prisoners[i];
                    // PrisonersOfColony 可能含未生成的囚犯（休眠舱/容器/跨图转移中，AI_DEV_NOTES §6.1.1），
                    // 必须先过滤再解引用
                    if (pawn == null || pawn.Dead || !pawn.Spawned) continue;
                    if (pawn.MentalStateDef != null) continue;             // 精神崩溃中
                    if (Harmony_Ingest.InPrisonBreak(pawn)) continue;      // 越狱进行中
                    // 可用余额含父母代付（儿童），达标即不穷
                    if (mgr.AvailableBalance(pawn) >= threshold) continue;

                    var d = mgr.DataFor(pawn);
                    // 冷却判定：-1 = 从未救济过，直接放行
                    if (d.lastAutoReliefTick >= 0 && now - d.lastAutoReliefTick < cooldownTicks) continue;
                    // 儿童已由父母代付供养且父母合计正余额高于触发线：他们不缺钱，跳过
                    // （AvailableBalance 一般已覆盖此情形，这里是兜底——如代付设置刚切换的边界帧）
                    if (mgr.ChildParentPayActive(pawn) && mgr.ParentTotalBalance(pawn) > threshold) continue;

                    mgr.AddTickets(pawn, amount); // 自动记进账流水
                    d.lastAutoReliefTick = now;
                    // 入账飘字每次都有（绿色 "+X"），与进食扣费的橙色 "-X" 对应
                    MoteMaker.ThrowText(pawn.DrawPos, map, "+" + amount.ToString("0.##"), new Color(0.35f, 0.95f, 0.35f));

                    // 发放消息节流：每囚犯每天最多一条
                    if (!lastMsgTick.TryGetValue(pawn.thingIDNumber, out int lastMsg)
                        || now - lastMsg >= MsgIntervalTicks)
                    {
                        lastMsgTick[pawn.thingIDNumber] = now;
                        Messages.Message("PPTE2_AutoReliefGiven".Translate(
                                pawn.LabelShortCap, amount.ToString("0.##"), PPTEName.Ticket),
                            pawn, MessageTypeDefOf.PositiveEvent);
                    }
                    if (settings.logVerbose)
                        Log.Message($"[PPTE2] auto-relief: granted {amount:0.##} tickets to {pawn.LabelShortCap}. balance={mgr.Balance(pawn):0.##}");
                }
            }
        }

        /// <summary>读档/换存档时清空进程级节流表（thingIDNumber 跨存档会复用，不能留着）。</summary>
        public static void ResetTransientState()
        {
            lastMsgTick.Clear();
        }
    }
}
