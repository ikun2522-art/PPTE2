using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 医疗费（v2.5.0 U1）：囚犯被治疗要付饭票——吃饭/娱乐/卫生之外的第四收费支柱。
    ///
    /// 挂在 <see cref="TendUtility.DoTend"/> 后缀：原版所有"执行一次治疗"（医生治疗、
    /// 自我治疗、无药治疗）都汇聚到这个方法，每次消耗 1 份药品（medicine 为 null =
    /// 无药治疗，只收基础服务费）。费用 = (基础服务费 medicalTendFee + 药品市价) ×
    /// 医疗费倍率 medicalFeeMultiplier。
    ///
    /// 与进食扣费的关键差异：付不起时**不拦治疗**（人命关天，区别于吃饭的"没钱不吃"
    /// 前缀拦截）——赊账关闭且余额不足时免费放行（殖民地慈善），不扣款不记欠款，
    /// 只飘一次灰色小字提示（节流）。
    ///
    /// 注意：DoTend 对全图所有 pawn（殖民者/动物/访客）的每次治疗都会触发，
    /// 所有分配与开销都必须放在 IsTicketSubject 判定之后（同 Harmony_Ingest 的教训）。
    /// </summary>
    [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
    public static class Harmony_MedicalFees
    {
        // 收费消息节流：同一囚犯每 0.5 天最多一条（重伤囚犯一天内被反复治疗，
        // 不节流会按"每次治疗一条"刷屏）。飘字不受影响，每次治疗都有。
        private static readonly Dictionary<int, int> lastChargedMsgTick = new Dictionary<int, int>();
        private const int ChargedMsgIntervalTicks = 30000;

        // 慈善放行提示节流：同一囚犯每 0.5 天最多飘一次灰色小字
        // （穷囚犯每次治疗都触发慈善路径，不节流同样会刷屏）。
        private static readonly Dictionary<int, int> lastCharityMoteTick = new Dictionary<int, int>();
        private const int CharityMoteIntervalTicks = 30000;

        /// <summary>读档/换存档时清空进程级节流表（thingIDNumber 跨存档会复用，不能留着）。</summary>
        public static void ResetTransientState()
        {
            lastChargedMsgTick.Clear();
            lastCharityMoteTick.Clear();
        }

        // 注入参数用位置名（AI_DEV_NOTES §7.10）：__0 = doctor，__1 = patient，
        // __2 = medicine（可为 null = 无药治疗）。医生是谁不影响计费，不注入 __0。
        [HarmonyPostfix]
        public static void Postfix(Pawn __1, Medicine __2)
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableMedicalFees) return;
            var patient = __1;
            // 快速退出：非付费主体（殖民者/动物/访客等）零分配返回
            if (patient == null || !PrisonersPayToEat2Manager.IsTicketSubject(patient)) return;
            // 与进食扣费一致：暴动/越狱期间豁免
            if (settings.ignoreDuringRiot && (patient.MentalStateDef != null || Harmony_Ingest.InPrisonBreak(patient)))
                return;
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) return;
            // 免付费：每囚犯"强制免费" / 全局医疗豁免（强制收费覆盖全局豁免）
            if (mgr.IsExempt(patient, FeeCategory.Medical)) return;

            // 药费 = 药品基础市价（每次 DoTend 消耗 1 份）；无药治疗只收基础服务费
            float medicineCost = __2 != null ? __2.def.BaseMarketValue : 0f;
            float cost = (settings.medicalTendFee + medicineCost) * settings.medicalFeeMultiplier;
            if (cost <= 0f) return;

            // 赊账关闭且付不起 → 殖民地慈善：免费放行，不扣款不记欠款
            if (!settings.allowMealDebt && mgr.AvailableBalance(patient) < cost)
            {
                NotifyCharity(patient, cost);
                return;
            }

            // 儿童可动用父母饭票（PayWithSupport 内部按 childPayMode 分摊），记支出流水
            mgr.PayWithSupport(patient, cost);
            if (patient.Spawned)
                MoteMaker.ThrowText(patient.DrawPos, patient.Map, "-" + cost.ToString("0.##"), new Color(1f, 0.7f, 0.3f));

            // 收费消息节流：每囚犯每 0.5 天最多一条
            int now = Find.TickManager.TicksGame;
            if (!lastChargedMsgTick.TryGetValue(patient.thingIDNumber, out int lastCharged)
                || now - lastCharged >= ChargedMsgIntervalTicks)
            {
                lastChargedMsgTick[patient.thingIDNumber] = now;
                Messages.Message("PPTE2_MedicalFeeCharged".Translate(
                        patient.LabelShortCap, cost.ToString("0.##"), PPTEName.Ticket),
                    patient, MessageTypeDefOf.NeutralEvent);
            }
            if (settings.logVerbose)
                Log.Message($"[PPTE2] {patient.LabelShortCap} tended for {cost:0.##} tickets (tend={settings.medicalTendFee:0.##} + medicine={medicineCost:0.##}) x{settings.medicalFeeMultiplier:0.##}. balance={mgr.Balance(patient):0.##}");
        }

        /// <summary>付不起医疗费时的慈善放行提示：灰色小字飘字，带节流（每次治疗都会走到这里）。</summary>
        private static void NotifyCharity(Pawn patient, float cost)
        {
            if (PrisonersPayToEat2Mod.Settings.logVerbose)
                Log.Message($"[PPTE2] {patient.LabelShortCap} received charity tend: cost {cost:0.##} waived (meal credit disabled, balance insufficient)");

            int now = Find.TickManager.TicksGame;
            if (lastCharityMoteTick.TryGetValue(patient.thingIDNumber, out int last)
                && now - last < CharityMoteIntervalTicks) return;
            lastCharityMoteTick[patient.thingIDNumber] = now;

            if (patient.Spawned)
                MoteMaker.ThrowText(patient.DrawPos, patient.Map,
                    "PPTE2_MedicalCharityMote".Translate(cost.ToString("0.##"), PPTEName.Ticket), Color.gray);
        }
    }
}
