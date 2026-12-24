using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class WindDriedLandUtility
    {
        public static bool AppliesTo(Corpse corpse)
        {
            if (corpse?.MapHeld == null || !corpse.MapHeld.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsWindDriedLandTile((int)corpse.MapHeld.Tile) == true;
        }
    }

    /// <summary>Halves corpse rot progression on Wind Dried Land.</summary>
    [HarmonyPatch(typeof(CompRottable), "TickInterval")]
    internal static class WindDriedLandRotRatePatch
    {
        private static void Prefix(CompRottable __instance, ref int delta)
        {
            if (__instance?.parent is not Corpse corpse || !WindDriedLandUtility.AppliesTo(corpse)) return;
            if (__instance.Stage == RotStage.Rotting)
            {
                __instance.RotImmediately(RotStage.Dessicated);
                return;
            }
            delta = System.Math.Max(1, delta / 2);
        }
    }

    /// <summary>Immediately advances a newly rotting corpse to its dessicated stage.</summary>
    [HarmonyPatch(typeof(CompRottable), "StageChanged")]
    internal static class WindDriedLandInstantDessicationPatch
    {
        private static void Postfix(CompRottable __instance)
        {
            if (__instance?.parent is Corpse corpse && __instance.Stage == RotStage.Rotting
                && WindDriedLandUtility.AppliesTo(corpse))
                __instance.RotImmediately(RotStage.Dessicated);
        }
    }

    /// <summary>Prevents rotting corpses on marked tiles from generating rot stink.</summary>
    [HarmonyPatch(typeof(GasUtility), nameof(GasUtility.RotStinkToSpawnForCorpse))]
    internal static class WindDriedLandRotStinkPatch
    {
        private static void Postfix(Corpse corpse, ref int __result)
        {
            if (WindDriedLandUtility.AppliesTo(corpse))
                __result = 0;
        }
    }
}
