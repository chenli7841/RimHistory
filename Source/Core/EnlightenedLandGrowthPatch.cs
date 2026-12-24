using HarmonyLib;
using Verse;

namespace RimHistory.Core
{
    internal static class EnlightenedLandUtility
    {
        public static bool AppliesTo(Pawn pawn)
        {
            if (pawn?.DevelopmentalStage != DevelopmentalStage.Child || !pawn.Tile.Valid || Find.World == null)
                return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsEnlightenedLandTile((int)pawn.Tile) == true;
        }
    }

    /// <summary>Doubles child growth-point accumulation on Enlightened Land tiles.</summary>
    [HarmonyPatch(typeof(Pawn_AgeTracker), "get_GrowthPointsFactor")]
    internal static class EnlightenedLandGrowthPointsPatch
    {
        private static void Postfix(Pawn ___pawn, ref float __result)
        {
            if (EnlightenedLandUtility.AppliesTo(___pawn))
                __result *= 2f;
        }
    }
}
