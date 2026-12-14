using System.Collections.Generic;
using HarmonyLib;
using System.Reflection;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 斗兽场入口：右键斗兽点直接打开编队面板（仿文化 DLC 仪式窗口）；
    /// 右键附近囚犯也可以快捷打开同一面板并预选该囚犯。
    /// </summary>
    [HarmonyPatch]
    public static class Harmony_ArenaMenu
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(FloatMenuMakerMap), "GetOptions");

        [HarmonyPostfix]
        public static void Postfix(ref FloatMenuContext __2, List<FloatMenuOption> __result)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableArena || __result == null) return;
            var ctx = __2;
            if (ctx == null) return;
            var organizer = ctx.FirstSelectedPawn;
            if (organizer == null || !organizer.IsColonistPlayerControlled) return;

            Thing spot = null;
            bool clickedSpot = false;
            var things = ctx.ClickedThings;
            if (things != null)
                for (int i = 0; i < things.Count; i++)
                {
                    var t = things[i];
                    if (t?.def?.defName == "PPTE2_ArenaSpot" && !t.Destroyed)
                    {
                        spot = t;
                        clickedSpot = true;
                        break;
                    }
                }

            Pawn presetA = null;
            if (spot == null)
            {
                var pawns = ctx.ClickedPawns;
                if (pawns != null)
                    for (int i = 0; i < pawns.Count; i++)
                        if (pawns[i] != null && pawns[i].IsPrisonerOfColony)
                        {
                            presetA = pawns[i];
                            break;
                        }
                if (presetA == null) return;
                spot = ArenaFightTracker.FindArenaSpot(presetA.Map, presetA.Position);
                if (spot == null) return;
            }

            string reason = ArenaFightTracker.FightInProgress
                ? "PPTE2_ArenaNA_InProgress"
                : RouletteTracker.MatchInProgress
                    ? "PPTE2_ArenaNA_RouletteInProgress"
                    : null;

            string label = "PPTE2_ArenaOption".Translate();
            var chosenSpot = spot;
            if (reason != null)
            {
                __result.Add(new FloatMenuOption(label + " (" + reason.Translate() + ")", null) { Disabled = true });
            }
            else
            {
                __result.Add(new FloatMenuOption(label,
                    () => Find.WindowStack.Add(new Window_ArenaSetup(organizer, chosenSpot, presetA))));
            }

            // 直接右键斗兽点时才给移除选项；右键囚犯只是快捷组织，避免误拆最近的点。
            if (clickedSpot)
            {
                __result.Add(new FloatMenuOption("PPTE2_ArenaRemoveSpot".Translate(), () =>
                {
                    if (chosenSpot == null || chosenSpot.Destroyed) return;
                    chosenSpot.Destroy(DestroyMode.Deconstruct);
                    Messages.Message("PPTE2_ArenaSpotRemoved".Translate(), MessageTypeDefOf.NeutralEvent, false);
                }));
            }
        }
    }
}
