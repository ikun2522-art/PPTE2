using HarmonyLib;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 程序化动画的渲染钩子。全部补丁只在 PptAnim 有该囚犯的状态时生效，
    /// 平时对原版/其他动画 MOD 零影响。
    /// </summary>
    [HarmonyPatch(typeof(PawnRenderer), nameof(PawnRenderer.BodyAngle))]
    internal static class Patch_PptBodyAngle
    {
        private static void Postfix(ref float __result, Pawn ___pawn)
        {
            if (PptAnim.TryGet(___pawn, out var s, out float progress))
                __result += PptAnim.BodyAngle(___pawn, s, progress);
        }
    }

    [HarmonyPatch(typeof(PawnRenderer), "GetBodyPos")]
    internal static class Patch_PptBodyPos
    {
        private static void Postfix(ref Vector3 __result, Pawn ___pawn)
        {
            if (PptAnim.TryGet(___pawn, out var s, out float progress))
                __result += PptAnim.BodyPos(___pawn, s, progress);
        }
    }

    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    internal static class Patch_PptWeaponPose
    {
        private static void Prefix(Thing eq, ref Vector3 drawLoc, ref float aimAngle)
        {
            if (eq == null || !(eq.ParentHolder is Pawn_EquipmentTracker tracker)) return;
            var pawn = tracker.pawn;
            if (pawn == null || !PptAnim.TryGet(pawn, out var s, out float progress)) return;
            if (PptAnim.WeaponPose(pawn, s, eq, ref drawLoc, ref aimAngle, progress))
            {
                // 武器绘制在渲染树里可能被复用，位置/角度已按当前状态覆盖。
            }
        }
    }
}
