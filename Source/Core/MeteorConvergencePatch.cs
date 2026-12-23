using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class MeteorConvergenceUtility
    {
        public const float MeteoriteImpactChanceMultiplier = 5f;

        public static bool IsMarked(Map map)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsMeteorConvergenceTile((int)map.Tile) == true;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.ChanceFactorNow))]
    internal static class MeteorConvergenceIncidentChancePatch
    {
        private static void Postfix(IncidentWorker __instance, IIncidentTarget target, ref float __result)
        {
            if (__instance is IncidentWorker_MeteoriteImpact
                && MeteorConvergenceUtility.IsMarked(target as Map))
                __result *= MeteorConvergenceUtility.MeteoriteImpactChanceMultiplier;
        }
    }
}
