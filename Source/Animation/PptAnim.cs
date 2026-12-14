using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    public enum PptAnimKind
    {
        None,
        RouletteSit,
        RouletteTakeGun,
        RouletteAimSelf,
        RouletteClick,
        RouletteShot,
        RouletteHesitate,
        RouletteExtraShot,
        BetrayAim,
        BetraySeize,
        BetrayDisarm,
        BetrayBeat,
        ArenaFight,
        ArenaCircle,
        ExecutionMelee,
        ExecutionRanged,
        ExecutionUnarmed,
        ExecutionVictim
    }

    public class PptAnimState
    {
        public PptAnimKind kind;
        public int startTick;
        public int duration;
        public int seed;
    }

    /// <summary>
    /// YOYO 风格的程序化渲染动画（不依赖 AnimationDef/美术资源）。
    /// 只在我们的轮盘赌、斗兽场、处决阶段生效；其他时候所有补丁都是空操作。
    /// </summary>
    public static class PptAnim
    {
        public const int ExecutionDuration = 150;
        public const int ExecutionImpactTick = 90;
        public const int RouletteAimTicks = 120;
        public const int RouletteClickTicks = 45;
        public const int RouletteShotTicks = 90;
        public const int RouletteTakeGunTicks = 45;
        public const int RouletteHesitateTicks = 120;

        private static readonly Dictionary<int, PptAnimState> states = new Dictionary<int, PptAnimState>();

        public static void ResetAll() => states.Clear();

        public static void Play(Pawn pawn, PptAnimKind kind, int duration,
            LocalTargetInfo? focus = null, bool setStance = true)
        {
            if (pawn == null || pawn.Dead || pawn.thingIDNumber <= 0) return;
            int now = Find.TickManager.TicksGame;
            states[pawn.thingIDNumber] = new PptAnimState
            {
                kind = kind,
                startTick = now,
                duration = Mathf.Max(1, duration),
                seed = pawn.thingIDNumber
            };
            if (setStance && focus.HasValue && focus.Value.IsValid && pawn.stances != null)
                pawn.stances.SetStance(new Stance_RouletteAim(duration, focus.Value));
        }

        public static void Stop(Pawn pawn, bool clearStance = true)
        {
            if (pawn == null) return;
            states.Remove(pawn.thingIDNumber);
            if (clearStance && pawn.stances?.curStance is Stance_RouletteAim)
                pawn.stances.SetStance(new Stance_Mobile());
        }

        public static bool TryGet(Pawn pawn, out PptAnimState state, out float progress)
        {
            state = null;
            progress = 0f;
            if (pawn == null || pawn.Dead) return false;
            if (!states.TryGetValue(pawn.thingIDNumber, out state) || state == null) return false;
            int elapsed = Find.TickManager.TicksGame - state.startTick;
            if (elapsed < 0 || elapsed > state.duration)
            {
                states.Remove(pawn.thingIDNumber);
                state = null;
                return false;
            }
            progress = Mathf.Clamp01((float)elapsed / state.duration);
            return true;
        }

        public static float BodyAngle(Pawn pawn, PptAnimState s, float progress)
        {
            if (s == null) return 0f;
            int t = Find.TickManager.TicksGame + s.seed * 7;
            switch (s.kind)
            {
                case PptAnimKind.RouletteSit:
                    return Mathf.Sin(t * 0.035f) * 1.5f;
                case PptAnimKind.RouletteTakeGun:
                    return -12f * Sin01(progress);
                case PptAnimKind.RouletteHesitate:
                    return -3f + Mathf.Sin(t * 0.45f) * 2.5f;
                case PptAnimKind.RouletteAimSelf:
                    return 2f + Mathf.Sin(t * 0.28f) * 1.1f;
                case PptAnimKind.RouletteClick:
                case PptAnimKind.RouletteExtraShot:
                    return -4f * Sin01(progress);
                case PptAnimKind.RouletteShot:
                    return -32f * Mathf.Clamp01(progress * 1.4f);
                case PptAnimKind.BetrayAim:
                    return 2f + Mathf.Sin(t * 0.22f) * 1.2f;
                case PptAnimKind.BetraySeize:
                case PptAnimKind.BetrayDisarm:
                case PptAnimKind.BetrayBeat:
                    return 10f * Sin01(progress);
                case PptAnimKind.ArenaCircle:
                    return Mathf.Sin(t * 0.04f) * 2f;
                case PptAnimKind.ExecutionMelee:
                    return ExecutionWindup(progress) * 14f;
                case PptAnimKind.ExecutionRanged:
                    return -3f * Sin01(progress);
                case PptAnimKind.ExecutionUnarmed:
                    return 6f + ExecutionWindup(progress) * 20f;
                case PptAnimKind.ExecutionVictim:
                    return -18f * Mathf.Clamp01(progress * 1.6f);
            }
            return 0f;
        }

        public static Vector3 BodyPos(Pawn pawn, PptAnimState s, float progress)
        {
            if (s == null) return Vector3.zero;
            int t = Find.TickManager.TicksGame + s.seed * 11;
            Vector3 facing = pawn.Rotation.FacingCell.ToVector3();
            switch (s.kind)
            {
                case PptAnimKind.RouletteSit:
                    return new Vector3(0f, 0.006f * Mathf.Sin(t * 0.035f), 0f);
                case PptAnimKind.RouletteTakeGun:
                    return facing * (0.045f * Sin01(progress));
                case PptAnimKind.RouletteHesitate:
                    return -facing * 0.02f + new Vector3(0f, 0.004f * Mathf.Sin(t * 0.5f), 0f);
                case PptAnimKind.RouletteAimSelf:
                    return facing * 0.01f;
                case PptAnimKind.RouletteShot:
                    return new Vector3(0f, -0.09f * Mathf.Clamp01(progress * 1.5f), 0f);
                case PptAnimKind.BetrayAim:
                    return facing * 0.01f;
                case PptAnimKind.BetraySeize:
                case PptAnimKind.BetrayDisarm:
                case PptAnimKind.BetrayBeat:
                    return facing * (0.06f * Sin01(progress));
                case PptAnimKind.ArenaCircle:
                    return new Vector3(0f, 0.004f * Mathf.Sin(t * 0.04f), 0f);
                case PptAnimKind.ExecutionMelee:
                case PptAnimKind.ExecutionUnarmed:
                    return facing * (0.09f * ExecutionWindup(progress));
                case PptAnimKind.ExecutionVictim:
                    return new Vector3(0f, -0.05f * Mathf.Clamp01(progress * 1.6f), 0f);
            }
            return Vector3.zero;
        }

        /// <summary>
        /// 覆盖武器的绘制位置/角度。返回 false = 不干预。
        /// 对自瞄状态把左轮移到头侧并朝上；对处决/决斗做挥砍弧线。
        /// </summary>
        public static bool WeaponPose(Pawn pawn, PptAnimState s, Thing weapon,
            ref Vector3 drawLoc, ref float aimAngle, float progress)
        {
            if (s == null || weapon == null) return false;
            switch (s.kind)
            {
                case PptAnimKind.RouletteTakeGun:
                    {
                        // 从桌面（身前偏低）把枪抬到太阳穴旁，枪口逐渐转向自己。
                        Vector3 front = pawn.Rotation.FacingCell.ToVector3();
                        Vector3 start = pawn.DrawPos + front * 0.45f + new Vector3(0f, 0.12f, 0f);
                        Vector3 end = SelfAimDrawLoc(pawn, weapon);
                        drawLoc = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, progress));
                        // 桌面上的枪是横放的（90°=东），自瞄时转到竖持（0°=北）。
                        aimAngle = Mathf.Lerp(90f, 0f, progress);
                        return true;
                    }
                case PptAnimKind.RouletteHesitate:
                case PptAnimKind.RouletteAimSelf:
                case PptAnimKind.RouletteClick:
                case PptAnimKind.RouletteExtraShot:
                case PptAnimKind.RouletteShot:
                    {
                        float tremble = s.kind == PptAnimKind.RouletteHesitate
                            ? Mathf.Sin(Find.TickManager.TicksGame * 0.6f) * 0.01f
                            : 0f;
                        drawLoc = SelfAimDrawLoc(pawn, weapon)
                                  + new Vector3(tremble, 0f, 0f);
                        // RimWorld 的平面角度 0°=北、90°=东；0 才是枪口朝上。
                        aimAngle = 0f;
                        if (s.kind == PptAnimKind.RouletteClick || s.kind == PptAnimKind.RouletteExtraShot)
                            drawLoc += new Vector3(0f, 0.025f * Sin01(progress), 0f);
                        if (s.kind == PptAnimKind.RouletteShot)
                            drawLoc += new Vector3(0f, 0.04f - 0.09f * Mathf.Clamp01(progress * 1.5f), 0f);
                        return true;
                    }
                case PptAnimKind.BetrayAim:
                    aimAngle += Mathf.Sin(Find.TickManager.TicksGame * 0.3f) * 1.5f;
                    return true;
                case PptAnimKind.ExecutionMelee:
                    {
                        float swing = -55f * Mathf.Clamp01(progress / 0.6f);
                        if (progress > 0.6f)
                            swing = -55f + 110f * Mathf.Clamp01((progress - 0.6f) / 0.25f);
                        aimAngle += swing;
                        drawLoc += pawn.Rotation.FacingCell.ToVector3() * (0.08f * ExecutionWindup(progress));
                        return true;
                    }
                case PptAnimKind.ExecutionRanged:
                    if (progress > 0.55f && progress < 0.7f)
                        drawLoc += new Vector3(0f, 0.04f * Sin01((progress - 0.55f) / 0.15f), 0f);
                    return true;
                case PptAnimKind.ExecutionUnarmed:
                    return false;
                case PptAnimKind.ArenaFight:
                    {
                        if (pawn.stances?.curStance is Stance_Busy busy
                            && busy.verb != null && busy.verb.IsMeleeAttack)
                        {
                            float ticks = Mathf.Clamp(busy.ticksLeft, 0f, 60f);
                            float swing = Mathf.Sin((1f - ticks / 60f) * Mathf.PI) * 45f;
                            aimAngle += swing;
                            drawLoc += pawn.Rotation.FacingCell.ToVector3() * (0.05f * (swing / 45f));
                            return true;
                        }
                        return false;
                    }
            }
            return false;
        }

        /// <summary>
        /// 自瞄时左轮的绘制中心：aimAngle=0 表示枪口朝北（屏幕上方）。
        /// 枪口放在头部东西侧的太阳穴，绘制中心再向南挪半个枪身；
        /// 这样枪是竖持在头侧的，不会以头部为中心横穿面部或后脑。
        /// </summary>
        private static Vector3 SelfAimDrawLoc(Pawn pawn, Thing weapon)
        {
            Vector3 head = pawn.DrawPos + pawn.Drawer.renderer.BaseHeadOffsetAt(pawn.Rotation);
            // 朝西坐姿把枪放在左侧太阳穴，其余方向放在右侧；始终在面向桌子/对手的一侧。
            float sideSign = pawn.Rotation == Rot4.West ? -1f : 1f;
            Vector3 side = new Vector3(sideSign * 0.16f, 0f, 0f);
            float halfLength = 0.28f;
            if (weapon?.Graphic != null)
            {
                var drawSize = weapon.Graphic.drawSize;
                halfLength = Mathf.Clamp(Mathf.Max(drawSize.x, drawSize.y) * 0.30f, 0.20f, 0.34f);
            }
            return head + side + new Vector3(0f, 0.02f, 0f) - new Vector3(0f, 0f, halfLength);
        }

        private static float Sin01(float progress) => Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);

        /// <summary>0 → 蓄力后收；0.6 附近命中；之后收势。</summary>
        private static float ExecutionWindup(float progress)
        {
            if (progress < 0.6f) return Mathf.Clamp01(progress / 0.6f);
            return Mathf.Clamp01(1f - (progress - 0.6f) / 0.4f);
        }
    }
}
