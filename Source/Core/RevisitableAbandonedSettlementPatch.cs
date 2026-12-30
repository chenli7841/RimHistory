using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    /// <summary>
    /// Player-abandoned settlements should leave an empty, reusable tile. The vanilla AbandonedCamp
    /// world object both blocks settling and causes a later visit to reuse the abandoned-site map.
    /// This runs after the vanilla abandonment utility has removed the old map and created its marker,
    /// so the next visit generates a clean map from the tile's normal biome and terrain settings.
    /// </summary>
    [HarmonyPatch]
    internal static class RevisitableAbandonedSettlementPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(SettlementAbandonUtility),
            "Abandon", new[] { typeof(MapParent) });

        private static void Postfix(MapParent __0)
        {
            MapParent abandonedParent = __0;
            if (abandonedParent == null || Find.WorldObjects == null || !abandonedParent.Tile.Valid) return;

            int tileId = (int)abandonedParent.Tile;
            WorldObject[] abandonedMarkers = Find.WorldObjects.AllWorldObjects
                .Where(worldObject => worldObject != null
                    && worldObject != abandonedParent
                    && worldObject.Tile == abandonedParent.Tile
                    && worldObject.def?.defName != null
                    && worldObject.def.defName.StartsWith("Abandoned", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            foreach (WorldObject marker in abandonedMarkers)
                Find.WorldObjects.Remove(marker);

            if (abandonedMarkers.Length > 0)
                Log.Message("[RimHistory] Removed " + abandonedMarkers.Length
                    + " abandoned-site marker(s) from tile " + tileId
                    + "; the tile can be visited and settled again with a freshly generated map.");
        }
    }
}
