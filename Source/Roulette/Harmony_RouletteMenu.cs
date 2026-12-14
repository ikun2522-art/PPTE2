using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>右键轮盘赌桌组织比赛；右键附近囚犯也可以快捷打开同一面板。</summary>
    [HarmonyPatch]
    public static class Harmony_RouletteMenu
    {
        private static System.Reflection.MethodBase TargetMethod()
            => AccessTools.Method(typeof(FloatMenuMakerMap), "GetOptions");

        [HarmonyPostfix]
        public static void Postfix(ref FloatMenuContext __2, List<FloatMenuOption> __result)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableRoulette || __result == null) return;
            var ctx = __2;
            if (ctx == null) return;
            var organizer = ctx.FirstSelectedPawn;
            if (organizer == null || !organizer.IsColonistPlayerControlled) return;

            Thing table = null;
            var things = ctx.ClickedThings;
            if (things != null)
                for (int i = 0; i < things.Count; i++)
                    if (things[i] is Building_RouletteTable)
                    {
                        table = things[i];
                        break;
                    }

            Pawn presetA = null;
            if (table == null)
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
                table = RouletteTracker.FindRouletteTable(presetA.Map, presetA.Position, 14f);
                if (table == null) return;
            }

            string reason = null;
            if (RouletteTracker.MatchInProgress || ArenaFightTracker.FightInProgress)
                reason = "PPTE2_RouletteNA_InProgress";
            else if (!(table is Building_RouletteTable building) || building.Gun == null)
                reason = "PPTE2_RouletteNeedGun";

            string label = "PPTE2_RouletteOption".Translate();
            if (reason != null)
            {
                __result.Add(new FloatMenuOption(label + " (" + reason.Translate() + ")", null) { Disabled = true });
                return;
            }
            var chosenTable = table;
            __result.Add(new FloatMenuOption(label,
                () => Find.WindowStack.Add(new Window_RouletteSetup(organizer, chosenTable, presetA))));
        }
    }
}
