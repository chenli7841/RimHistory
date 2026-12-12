using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public static class SettlementLog
    {
        private const string Prefix = "[HistoricalRimWorld][DPS] ";

        public static void Debug(string message)
        {
            if (RimHistoryMod.CurrentSettings?.EnableDPSDebugLogging == true)
                Log.Message(Prefix + message);
        }

        public static void Warning(string message) => Log.Warning(Prefix + message);
        public static void Error(string message) => Log.Error(Prefix + message);
    }

    /// <summary>Stable FNV-1a seed derivation, independent from CLR hash randomization and Rand state.</summary>
    public static class SettlementSeedUtility
    {
        public const string ExistenceSalt = "DPS_EXISTENCE";
        public const string SettlementTypeSalt = "DPS_SETTLEMENT_TYPE";
        public const string LayoutSalt = "DPS_LAYOUT";
        public const string ResidentSalt = "DPS_RESIDENT";
        public const string AppearanceSalt = "DPS_APPEARANCE";

        public static int CreateSeed(string worldSeed, int tileId, string subsystemSalt, int generationVersion = 1)
        {
            unchecked
            {
                uint hash = 2166136261;
                hash = Append(hash, "HistoricalRimWorld:DPS");
                hash = Append(hash, worldSeed ?? string.Empty);
                hash = Append(hash, tileId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                hash = Append(hash, subsystemSalt ?? string.Empty);
                hash = Append(hash, generationVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return (int)hash;
            }
        }

        private static uint Append(uint hash, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            unchecked
            {
                foreach (byte b in bytes)
                {
                    hash ^= b;
                    hash *= 16777619;
                }
                // Delimiter avoids ambiguous concatenations between adjacent input fields.
                hash ^= 255;
                hash *= 16777619;
            }
            return hash;
        }

        public static int CreateSeed(World world, int tileId, string subsystemSalt, int generationVersion = 1) =>
            CreateSeed(world?.info?.seedString, tileId, subsystemSalt, generationVersion);

        public static string CreateSettlementId(World world, int tileId, int generationVersion = 1)
        {
            int identitySeed = CreateSeed(world, tileId, "DPS_SETTLEMENT_ID", generationVersion);
            return "dps-" + tileId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "-" + unchecked((uint)identitySeed).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public static class HistoricalWorldIntegration
    {
        public static int StartingHistoricalYearBce => HistoricalCalendar.StartingYearBce;
        public static long ElapsedTicks => Find.TickManager?.TicksAbs ?? 0L;
        public static int CurrentHistoricalYearBce => HistoricalCalendar.YearBceAt(ElapsedTicks);

        /// <summary>
        /// Historical region data is not currently represented by a project-wide tile-region API;
        /// a future geography module can register a resolver without duplicating the calendar.
        /// </summary>
        public static Func<int, string> HistoricalRegionResolver { get; set; }

        public static bool TryGetHistoricalRegion(int tileId, out string regionId)
        {
            regionId = HistoricalRegionResolver?.Invoke(tileId);
            return !string.IsNullOrWhiteSpace(regionId);
        }

        public static bool TryGetTileGeography(World world, int tileId, out SettlementTileGeography geography)
        {
            geography = null;
            if (world?.grid?.Surface == null || tileId < 0 || tileId >= world.grid.TilesCount) return false;
            Tile tile = world.grid.Surface[tileId];
            if (tile == null) return false;
            geography = new SettlementTileGeography
            {
                TileId = tileId,
                BiomeDefName = tile.PrimaryBiome?.defName,
                Hilliness = tile.hilliness,
                FeatureDefName = tile.feature?.def?.defName,
                MutatorDefNames = GetMutatorNames(tile),
                HistoricalRegionId = HistoricalRegionResolver?.Invoke(tileId),
                LandmarkDefName = world.landmarks != null
                    ? world.landmarks[new PlanetTile(tileId, world.grid.Surface)]?.def?.defName : null,
                RiverDefNames = GetRiverDefNames(world, tileId, out bool hasRiver, out bool isLake),
                HasRiver = hasRiver,
                IsLake = isLake,
                IsWaterCovered = tile.WaterCovered,
                IsCoastal = tile.IsCoastal
            };
            return true;
        }

        private static List<string> GetRiverDefNames(World world, int tileId, out bool hasRiver, out bool isLake)
        {
            hasRiver = false;
            isLake = false;
            List<string> names = new List<string>();
            PlanetTile tile = new PlanetTile(tileId, world.grid.Surface);
            List<PlanetTile> neighbors = new List<PlanetTile>();
            world.grid.GetTileNeighbors(tile, neighbors);
            foreach (PlanetTile neighbor in neighbors)
            {
                int neighborId = (int)neighbor;
                if (neighborId >= 0 && neighborId < world.grid.TilesCount)
                {
                    Tile neighborTile = world.grid.Surface.Tiles[neighborId];
                    if (neighborTile?.WaterCovered == true && neighborTile.PrimaryBiome?.defName == "Lake")
                        isLake = true;
                }
                RiverDef river = world.grid.GetRiverDef(tile, neighbor, true);
                if (river == null) continue;
                hasRiver = true;
                if (!names.Contains(river.defName)) names.Add(river.defName);
            }
            return names;
        }

        private static List<string> GetMutatorNames(Tile tile)
        {
            List<string> names = new List<string>();
            if (tile.mutatorsNullable != null)
                foreach (TileMutatorDef mutator in tile.mutatorsNullable)
                    if (mutator != null) names.Add(mutator.defName);
            return names;
        }
    }

    public sealed class SettlementTileGeography
    {
        public int TileId { get; internal set; }
        public string BiomeDefName { get; internal set; }
        public Hilliness Hilliness { get; internal set; }
        public string FeatureDefName { get; internal set; }
        public IReadOnlyList<string> MutatorDefNames { get; internal set; }
        public string HistoricalRegionId { get; internal set; }
        public bool? HasRiver { get; internal set; }
        public bool? IsLake { get; internal set; }
        public bool IsWaterCovered { get; internal set; }
        public bool IsCoastal { get; internal set; }
        public string LandmarkDefName { get; internal set; }
        public IReadOnlyList<string> RiverDefNames { get; internal set; }
    }

    public static class HistoricalEventIntegration
    {
        public static bool IsHistoricalEventMap(Map map) => map != null && !map.IsPocketMap
            && map.Tile.Valid && HistoricalEventManager.Current?.GetLiveEventForTile((int)map.Tile) != null;

        public static bool IsReservedHistoricalTile(int tileId)
        {
            if (tileId < 0) return false;
            IEnumerable<HistoricalEventInstance> instances = HistoricalEventManager.Current?.EventsForCurrentScenario;
            if (instances == null) return false;
            foreach (HistoricalEventInstance instance in instances)
                if (instance != null && instance.targetTileId == tileId) return true;
            return false;
        }

        public static bool CanGenerateCivilianSettlement(int tileId) =>
            RimHistoryMod.CurrentSettings?.EnableDynamicPopulationSettlements != false
            && !IsReservedHistoricalTile(tileId);

        public static bool CanGenerateCivilianSettlement(Map map) => map != null && map.Tile.Valid
            && CanGenerateCivilianSettlement((int)map.Tile) && !IsHistoricalEventMap(map);
    }
}
