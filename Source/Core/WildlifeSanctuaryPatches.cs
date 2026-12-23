using HarmonyLib;
using RimWorld;
using System;
using System.Reflection;
using Verse;

namespace RimHistory.Core
{
    internal static class WildlifeSanctuaryUtility
    {
        public const float AnimalDensityMultiplier = 3f;
        public const float MigrationFrequencyMultiplier = 3f;

        public static bool IsMarked(Map map)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsWildlifeSanctuaryTile((int)map.Tile) == true;
        }
    }

    [HarmonyPatch(typeof(WildAnimalSpawner), "get_DesiredAnimalDensity")]
    internal static class WildlifeSanctuaryAnimalDensityPatch
    {
        private static readonly FieldInfo MapField = AccessTools.Field(typeof(WildAnimalSpawner), "map");

        private static void Postfix(WildAnimalSpawner __instance, ref float __result)
        {
            Map map = MapField?.GetValue(__instance) as Map;
            if (WildlifeSanctuaryUtility.IsMarked(map))
                __result *= WildlifeSanctuaryUtility.AnimalDensityMultiplier;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.ChanceFactorNow))]
    internal static class WildlifeSanctuaryMigrationFrequencyPatch
    {
        private static void Postfix(IncidentWorker __instance, IIncidentTarget target, ref float __result)
        {
            if (__instance is IncidentWorker_HerdMigration && WildlifeSanctuaryUtility.IsMarked(target as Map))
                __result *= WildlifeSanctuaryUtility.MigrationFrequencyMultiplier;
        }
    }

    /// <summary>Allows the vanilla herd-migration incident on a sanctuary tile even where its base def excludes the biome.</summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.CanFireNow))]
    internal static class WildlifeSanctuaryMigrationBiomePatch
    {
        private static readonly MethodInfo CanFireNowSub =
            AccessTools.Method(typeof(IncidentWorker_HerdMigration), "CanFireNowSub");

        private static bool Prefix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
        {
            if (!(__instance is IncidentWorker_HerdMigration)
                || !WildlifeSanctuaryUtility.IsMarked(parms?.target as Map)) return true;
            if (CanFireNowSub == null) return true;

            try
            {
                __result = (bool)CanFireNowSub.Invoke(__instance, new object[] { parms });
                return false;
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not check herd migration availability for Wildlife Sanctuary: "
                    + exception.GetBaseException().Message);
                return true;
            }
        }
    }
}
