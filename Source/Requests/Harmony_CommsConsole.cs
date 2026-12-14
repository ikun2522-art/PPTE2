using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>通讯台右键：为囚犯索要生活费 / 联系派系赎回囚犯（两个独立功能与冷却）。</summary>
    [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.GetFloatMenuOptions))]
    public static class Harmony_CommsConsole
    {
        [HarmonyPostfix]
        public static IEnumerable<FloatMenuOption> Postfix(IEnumerable<FloatMenuOption> __result,
            Building_CommsConsole __instance, Pawn myPawn)
        {
            foreach (var o in __result) yield return o;

            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null) yield break;
            if (myPawn == null || (!myPawn.IsColonistPlayerControlled && !myPawn.IsSlaveOfColony)) yield break;
            if (!__instance.CanUseCommsNow) yield break;
            if (!myPawn.CanReach(__instance, PathEndMode.Touch, Danger.Deadly)) yield break;

            var console = __instance;
            if (s.enableFactionRequest && FactionRequestSystem.AnyEligiblePrisoner(console.Map))
                yield return new FloatMenuOption("PPTE2_RequestTicketsOption".Translate(),
                    () => Find.WindowStack.Add(new Dialog_RequestTickets(console, myPawn)));
            if (s.enableFactionRedemption && FactionRedemptionSystem.AnyEligiblePrisoner(console.Map))
                yield return new FloatMenuOption("PPTE2_RedemptionOption".Translate(),
                    () => Find.WindowStack.Add(new Dialog_RedeemPrisoner(console, myPawn)));
        }
    }
}
