using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Loads the map editor's per-tile elevation and temperature range overrides.</summary>
    internal static class EasternZhouTileRangeOverrideLoader
    {
        private const string Elevation = "Elevation";
        private const string MinimumTemperature = "MinimumTemperature";
        private const string MaximumTemperature = "MaximumTemperature";
        private const float MaximumElevationMeters = 5000f;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly FieldInfo CachedMinimumTemperature = typeof(Tile).GetField(
            "cachedMinTemp", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CachedMaximumTemperature = typeof(Tile).GetField(
            "cachedMaxTemp", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void Apply(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (world?.grid?.Surface == null || settings == null) return;
            string path = Path.Combine(GenFilePaths.ConfigFolderPath,
                "HistoricalRimWorld", "MapEdits", "HR_Scenario_EasternZhou_770BCE.xml");
            if (!File.Exists(path)) return;

            try
            {
                XmlDocument document = new XmlDocument { XmlResolver = null };
                document.Load(path);
                XmlNodeList entries = document.DocumentElement?.SelectNodes("TileRangeOverride");
                if (entries == null || entries.Count == 0) return;

                var projection = new AzimuthalEquidistantProjection(
                    settings.centerLatitude, settings.centerLongitude);
                var tileIndex = new EasternZhouTerrainEditLoader.TileSpatialIndex(world);
                EasternZhouLocalTerrainLayoutWorldComponent component =
                    world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                if (component == null)
                {
                    Log.Warning("[RimHistory] Could not apply tile elevation/temperature ranges because the world component is unavailable.");
                    return;
                }

                int skipped = 0;
                var elevationTiles = new HashSet<int>();
                var mappedRanges = new List<MappedRange>();
                foreach (XmlNode node in entries)
                {
                    XmlElement entry = node as XmlElement;
                    if (entry == null
                        || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                        || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                        || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d
                        || !int.TryParse(entry.GetAttribute("radius"), NumberStyles.Integer, Invariant, out int radius)
                        || radius < 1 || radius > 6
                        || !float.TryParse(entry.GetAttribute("minimum"), NumberStyles.Float, Invariant, out float minimum)
                        || !float.TryParse(entry.GetAttribute("maximum"), NumberStyles.Float, Invariant, out float maximum)
                        || float.IsNaN(minimum) || float.IsInfinity(minimum)
                        || float.IsNaN(maximum) || float.IsInfinity(maximum) || minimum > maximum)
                    {
                        skipped++;
                        continue;
                    }

                    string kind = entry.GetAttribute("kind");
                    if ((kind == Elevation && (minimum < 0f || maximum > 1f))
                        || ((kind == MinimumTemperature || kind == MaximumTemperature)
                            && (minimum < -100f || maximum > 100f))
                        || (kind != Elevation && kind != MinimumTemperature && kind != MaximumTemperature))
                    {
                        skipped++;
                        continue;
                    }

                    // tileIdAtExport belongs to the editor's source world grid. The new historical
                    // projection changes the target tile location, so resolve the historical coordinates
                    // into this generated world's surface instead of reusing that source ID.
                    var point = projection.Project(latitude, longitude);
                    var projected = projection.Unproject(
                        point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                    int centerTileId = tileIndex.FindNearest(projected.historicalLongitude,
                        projected.historicalLatitude, out double distance);
                    if (centerTileId < 0 || distance > 5d)
                    {
                        skipped++;
                        continue;
                    }

                    Log.Message("[RimHistory] Tile range '" + kind + "' from exported Tile "
                        + entry.GetAttribute("tileIdAtExport") + " at historical coordinates "
                        + latitude.ToString("0.####", Invariant) + "N "
                        + longitude.ToString("0.####", Invariant) + "E is centered on world Tile "
                        + centerTileId + " with radius " + radius + ".");

                    mappedRanges.Add(new MappedRange
                    {
                        CenterTileId = centerTileId,
                        Radius = radius,
                        Kind = kind,
                        Minimum = minimum,
                        Maximum = maximum,
                        TileIds = TilesWithinRadius(world.grid, centerTileId, radius),
                        SeedIndex = mappedRanges.Count
                    });
                }

                // Apply every elevation range before any temperature range. The editor stores
                // elevation fractions, while RimWorld stores tile elevations in meters.
                foreach (MappedRange range in mappedRanges)
                {
                    if (range.Kind != Elevation) continue;
                    float minimumMeters = range.Minimum * MaximumElevationMeters;
                    float maximumMeters = range.Maximum * MaximumElevationMeters;
                    foreach (int tileId in range.TileIds)
                    {
                        Tile tile = world.grid.Surface.Tiles[tileId];
                        if (tile == null) continue;
                        Rand.PushState(unchecked((range.CenterTileId * 73856093) ^ (tileId * 19349663)
                            ^ (range.SeedIndex * 83492791) ^ StableHash(range.Kind)));
                        try { tile.elevation = Rand.Range(minimumMeters, maximumMeters); }
                        finally { Rand.PopState(); }
                        elevationTiles.Add(tileId);
                    }
                }

                int appliedTemperatureRanges = 0;
                int appliedTemperatureTiles = 0;
                foreach (MappedRange range in mappedRanges)
                {
                    if (range.Kind == Elevation) continue;
                    foreach (int tileId in range.TileIds)
                    {
                        Tile tile = world.grid.Surface.Tiles[tileId];
                        if (tile == null) continue;

                        Rand.PushState(unchecked((range.CenterTileId * 73856093) ^ (tileId * 19349663)
                            ^ (range.SeedIndex * 83492791) ^ StableHash(range.Kind)));
                        float sample;
                        try { sample = Rand.Range(range.Minimum, range.Maximum); }
                        finally { Rand.PopState(); }

                        EasternZhouTileClimateOverride current = component.GetClimateOverride(tileId);
                        bool hasMinimum = current?.HasMinimumTemperature ?? false;
                        float tileMinimum = current?.MinimumTemperature ?? 0f;
                        bool hasMaximum = current?.HasMaximumTemperature ?? false;
                        float tileMaximum = current?.MaximumTemperature ?? 0f;
                        if (range.Kind == MinimumTemperature)
                        {
                            tileMinimum = hasMaximum ? Math.Min(sample, tileMaximum) : sample;
                            hasMinimum = true;
                        }
                        else
                        {
                            tileMaximum = hasMinimum ? Math.Max(sample, tileMinimum) : sample;
                            hasMaximum = true;
                        }

                        component.SetClimateOverride(tileId, hasMinimum, tileMinimum, hasMaximum, tileMaximum);
                        float resultingMinimum = hasMinimum ? tileMinimum : tile.MinTemperature;
                        float resultingMaximum = hasMaximum ? tileMaximum : tile.MaxTemperature;
                        if (resultingMinimum <= resultingMaximum)
                            tile.temperature = (resultingMinimum + resultingMaximum) * 0.5f;

                        if (hasMinimum) CachedMinimumTemperature?.SetValue(tile, (float?)tileMinimum);
                        if (hasMaximum) CachedMaximumTemperature?.SetValue(tile, (float?)tileMaximum);
                        appliedTemperatureTiles++;
                    }
                    appliedTemperatureRanges++;
                }

                if (mappedRanges.Count > 0 || skipped > 0)
                    Log.Message("[RimHistory] Applied " + elevationTiles.Count
                        + " unique elevation tile(s) from XML ranges scaled to 0-5000 m first, then "
                        + appliedTemperatureRanges
                        + " tile temperature range setting(s) across " + appliedTemperatureTiles
                        + " tile application(s) from the Eastern Zhou map edit file"
                        + (skipped == 0 ? "." : "; skipped " + skipped + " invalid or unmappable range setting(s)."));
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not load tile elevation/temperature ranges: "
                    + exception.GetBaseException().Message);
            }
        }

        public static void ReapplyTemperatureCaches(World world)
        {
            if (world?.grid?.Surface == null) return;
            EasternZhouLocalTerrainLayoutWorldComponent component =
                world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (component == null) return;

            int applied = 0;
            foreach (EasternZhouTileClimateOverride value in component.GetClimateOverrides())
            {
                if (value == null || !value.IsValid || value.TileId >= world.grid.TilesCount) continue;
                Tile tile = world.grid.Surface.Tiles[value.TileId];
                if (tile == null) continue;
                if (value.HasMinimumTemperature)
                    CachedMinimumTemperature?.SetValue(tile, (float?)value.MinimumTemperature);
                if (value.HasMaximumTemperature)
                    CachedMaximumTemperature?.SetValue(tile, (float?)value.MaximumTemperature);
                applied++;
            }

            Log.Message("[RimHistory] Reapplied explicit minimum/maximum temperature bounds to "
                + applied + " edited world tile(s) after world generation.");
        }

        private static List<int> TilesWithinRadius(WorldGrid grid, int centerTileId, int radius)
        {
            var visited = new HashSet<int> { centerTileId };
            var frontier = new Queue<Tuple<int, int>>();
            var neighbors = new List<PlanetTile>(8);
            frontier.Enqueue(Tuple.Create(centerTileId, 0));
            while (frontier.Count > 0)
            {
                Tuple<int, int> current = frontier.Dequeue();
                if (current.Item2 >= radius) continue;
                neighbors.Clear();
                grid.GetTileNeighbors(new PlanetTile(current.Item1, grid.Surface), neighbors);
                foreach (PlanetTile neighbor in neighbors)
                {
                    int tileId = (int)neighbor;
                    if (visited.Add(tileId)) frontier.Enqueue(Tuple.Create(tileId, current.Item2 + 1));
                }
            }
            return new List<int>(visited);
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                foreach (char character in value) hash = hash * 31 + character;
                return hash;
            }
        }

        private sealed class MappedRange
        {
            public int CenterTileId;
            public int Radius;
            public int SeedIndex;
            public string Kind;
            public float Minimum;
            public float Maximum;
            public List<int> TileIds;
        }
    }
}
