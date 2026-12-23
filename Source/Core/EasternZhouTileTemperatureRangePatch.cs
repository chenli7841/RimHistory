using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    [HarmonyPatch(typeof(Tile), "get_MinTemperature")]
    internal static class EasternZhouTileMinimumTemperatureRangePatch
    {
        private static bool Prefix(Tile __instance, ref float __result)
        {
            if (__instance == null || !__instance.tile.Valid) return true;
            World world = Current.CreatingWorld ?? Find.World;
            if (world?.grid?.Surface == null || __instance.tile.Layer != world.grid.Surface) return true;
            EasternZhouTileClimateOverride value = world
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetClimateOverride((int)__instance.tile);
            if (value?.HasMinimumTemperature != true) return true;
            __result = value.MinimumTemperature;
            return false;
        }
    }

    [HarmonyPatch(typeof(Tile), "get_MaxTemperature")]
    internal static class EasternZhouTileMaximumTemperatureRangePatch
    {
        private static bool Prefix(Tile __instance, ref float __result)
        {
            if (__instance == null || !__instance.tile.Valid) return true;
            World world = Current.CreatingWorld ?? Find.World;
            if (world?.grid?.Surface == null || __instance.tile.Layer != world.grid.Surface) return true;
            EasternZhouTileClimateOverride value = world
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetClimateOverride((int)__instance.tile);
            if (value?.HasMaximumTemperature != true) return true;
            __result = value.MaximumTemperature;
            return false;
        }
    }
}
