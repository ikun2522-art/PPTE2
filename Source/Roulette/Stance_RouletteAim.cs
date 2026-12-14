using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 反戈瞄准姿势：只是举起枪指向对手的过场，不携带 Verb。
    /// 这样原版渲染会画出"瞄准"的持枪角度，而 Stance_Busy 到期不会调用开火逻辑，
    /// 真正开不开枪、打没打中由 RouletteTracker 的反戈分支决定。
    /// </summary>
    public class Stance_RouletteAim : Stance_Busy
    {
        public Stance_RouletteAim() { }

        public Stance_RouletteAim(int ticks, LocalTargetInfo focusTarg) : base(ticks, focusTarg, null) { }
    }
}
