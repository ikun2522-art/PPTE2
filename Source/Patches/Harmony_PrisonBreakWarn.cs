using HarmonyLib;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// F0 二五仔密报（v2.5.0）：原版越狱触发时，若该图有在职线人，额外发一封
    /// 「二五仔密报」信——点名发起者、提及参与人数。这是对原版越狱信的增强预告，
    /// 不阻止越狱本身（越狱 lord 照常建立，囚犯照常开打）。
    ///
    /// 补丁目标是 <see cref="PrisonBreakUtility.StartPrisonBreak(Pawn)"/> 单参重载
    /// （已实测 1.7：postfix 时越狱 lord 已建好）。该方法还有一个 5 参带 ref 的重载，
    /// 必须用 argumentTypes 消歧，否则 Harmony 因歧义拒绝补丁。
    /// </summary>
    [HarmonyPatch(typeof(PrisonBreakUtility), nameof(PrisonBreakUtility.StartPrisonBreak), new System.Type[] { typeof(Pawn) })]
    public static class Harmony_PrisonBreakWarn
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn initiator)
        {
            var settings = PrisonersPayToEat2Mod.Settings;
            if (settings == null || !settings.enableInformants) return;
            if (initiator == null || initiator.Dead) return;
            var map = initiator.Map;
            if (map == null) return;

            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || !mgr.HasActiveInformant(map)) return; // 没线人就没有密报

            // postfix 时越狱 lord 已建好：参与人数 = lord 的 ownedPawns 数（至少含发起者本人）
            int count = 1;
            var lord = map.lordManager?.LordOf(initiator);
            if (lord?.ownedPawns != null && lord.ownedPawns.Count > 0)
                count = lord.ownedPawns.Count;

            Find.LetterStack.ReceiveLetter(
                "PPTE2_BreakWarnLabel".Translate(),
                "PPTE2_BreakWarnText".Translate(initiator.LabelShortCap, count),
                LetterDefOf.ThreatSmall,
                new LookTargets(initiator));
        }
    }
}
