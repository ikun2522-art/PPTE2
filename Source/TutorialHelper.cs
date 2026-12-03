using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// v2.4.4：首次捕获囚犯的教学信。每个存档只在第一次捕获时发一次（标记存于
    /// <see cref="PrisonersPayToEat2Manager.tutorialLetterSent"/> 随档保存），
    /// 三句话说清饭票经济循环与管理入口，解决新玩家"囚犯为什么挨饿"的第一断点。
    /// 配套的 ConceptDef（Defs/ConceptDefs/PPTE2_Concepts.xml）进入游戏内帮助（按 ? 可查）。
    /// </summary>
    public static class TutorialHelper
    {
        /// <summary>囚犯被捕入殖民地时调用（Patch_GuestStatusPrisonerSetup）。非首次直接返回。</summary>
        public static void NotifyFirstCapture(Pawn prisoner)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null || mgr.tutorialLetterSent) return;
            mgr.tutorialLetterSent = true;
            Find.LetterStack.ReceiveLetter(
                "PPTE2_TutorialLabel".Translate(PPTEName.Ticket), // 标题含 {0} 占位符，必须传票名
                "PPTE2_TutorialText".Translate(PPTEName.Ticket),
                LetterDefOf.NeutralEvent,
                prisoner != null && prisoner.Spawned ? new LookTargets(prisoner) : null);
        }
    }
}
