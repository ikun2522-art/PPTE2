using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Adds a single meal-ticket control to a selected colony prisoner's gizmo row: one button that
    /// opens the prisoner ticket menu (give/take tickets, individual settings, ransom approval).
    /// All mod-specific gizmos live inside that menu instead of cluttering the gizmo row.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Harmony_UI
    {
        // v2.4.4：GizmoGridDrawer 每帧对选中的 pawn 重取一次 GetGizmos。旧实现每帧
        // new Command_Action + 两次 Translate + 字符串拼接。现在 Command_Action 按
        // thingIDNumber 缓存，"待批赎身 (!)" 标记只在状态变化时刷新标签。
        // thingIDNumber 跨存档会复用，故在读档/开新档时清空（Manager.ResetTransientState）。
        private static readonly Dictionary<int, Command_Action> gizmoCache = new Dictionary<int, Command_Action>();
        private static string cachedBaseLabel;
        private static string cachedPendingLabel;
        private static string cachedDesc;

        public static void ResetTransientState()
        {
            gizmoCache.Clear();
            cachedBaseLabel = null;
            cachedPendingLabel = null;
            cachedDesc = null;
        }

        [HarmonyPostfix]
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            foreach (var g in __result) yield return g;

            if (!ShouldShow(__instance)) yield break;

            yield return PrisonerMenuGizmo(__instance);
        }

        private static bool ShouldShow(Pawn p)
        {
            if (p == null) return false;
            if (!p.IsPrisonerOfColony) return false;
            if (Find.Selector == null) return false;
            foreach (var sel in Find.Selector.SelectedObjects)
            {
                if (sel == p) return true;
            }
            return false;
        }

        private static Gizmo PrisonerMenuGizmo(Pawn p)
        {
            // mark the button when a ransom request awaits the player's decision
            var d = PrisonersPayToEat2Manager.Current?.DataFor(p);
            bool ransomPending = d != null && d.ransomRequested && PrisonersPayToEat2Mod.Settings.enableRansom;
            if (cachedBaseLabel == null)
            {
                cachedBaseLabel = "PPTE2_GizmoMenu".Translate();
                cachedPendingLabel = cachedBaseLabel + " (!)";
                cachedDesc = "PPTE2_GizmoMenuDesc".Translate();
            }
            int id = p.thingIDNumber;
            if (!gizmoCache.TryGetValue(id, out var cmd))
            {
                cmd = new Command_Action
                {
                    defaultDesc = cachedDesc,
                    icon = PPTETextures.Ticket,
                    groupKey = 8978100,
                    action = () => Find.WindowStack.Add(new Window_PrisonerMenu(p)),
                };
                cmd.defaultLabel = ransomPending ? cachedPendingLabel : cachedBaseLabel;
                gizmoCache[id] = cmd;
                return cmd;
            }
            var want = ransomPending ? cachedPendingLabel : cachedBaseLabel;
            if (cmd.defaultLabel != want) cmd.defaultLabel = want;
            return cmd;
        }
    }
}
