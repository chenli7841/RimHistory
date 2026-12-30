using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    /// <summary>
    /// A world tile first visited after the colony was created normally falls
    /// back to RimWorld's 200x200 map size. Keep the Zheng accession tile in
    /// step with the player's established map size when its map is generated.
    /// </summary>
    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    internal static class ZhengAccessionMapSizePatch
    {
        private const string EventId = "HE_ZhengWuGongAccession";
        private const int FallbackMapSize = 250;

        private static void Prefix(ref IntVec3 __0, MapParent __1)
        {
            if (__1 == null || !__1.Tile.Valid) return;

            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(EventId);
            if (instance == null || instance.targetTileId < 0 || (int)__1.Tile != instance.targetTileId) return;

            int mapSize = GetEstablishedMapSize();
            if (mapSize <= 0) mapSize = FallbackMapSize;

            IntVec3 requestedSize = new IntVec3(mapSize, 1, mapSize);
            if (__0 == requestedSize) return;

            IntVec3 previousSize = __0;
            __0 = requestedSize;
            Log.Message("[RimHistory] Set the first generated Zheng accession map on Tile "
                + instance.targetTileId + " to " + mapSize + "x" + mapSize
                + " to match the established colony map size (was " + previousSize.x + "x" + previousSize.z + ").");
        }

        private static int GetEstablishedMapSize()
        {
            // Existing player maps retain their actual generated dimensions in
            // the save, so they remain authoritative when GameInitData is gone.
            Map establishedMap = Find.Maps?.Where(map => map != null && !map.Disposed && !map.IsPocketMap)
                .OrderByDescending(map => map.mapPawns?.FreeColonistsSpawned?.Count ?? 0)
                .FirstOrDefault();
            int existingSize = establishedMap?.Size.x ?? 0;
            if (existingSize > 0) return existingSize;

            int configuredSize = Find.GameInitData?.mapSize ?? 0;
            return configuredSize > 0 ? configuredSize : FallbackMapSize;
        }
    }
}
