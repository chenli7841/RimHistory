using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using UnityEngine;
using Verse;
using RimHistory.Core.DynamicPopulation;

namespace RimHistory.Core
{
    internal static class EasternZhouTerrainEditLoader
    {
        private const double MaximumTileDistanceDegrees = 5d;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>Refreshes imported local-layout metadata on existing worlds without rewriting their world tiles.</summary>
        public static void RefreshLocalTerrainLayouts(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (world?.grid?.Surface == null || settings == null) return;
            string path = Path.Combine(GenFilePaths.ConfigFolderPath,
                "HistoricalRimWorld", "MapEdits", "HR_Scenario_EasternZhou_770BCE.xml");
            if (!File.Exists(path)) return;
            try
            {
                XmlDocument document = new XmlDocument { XmlResolver = null };
                document.Load(path);
                XmlElement root = document.DocumentElement;
                if (root == null || root.Name != "HistoricalMapEdits") return;
                var projection = new AzimuthalEquidistantProjection(settings.centerLatitude, settings.centerLongitude);
                TileSpatialIndex tileIndex = new TileSpatialIndex(world);
                int applied = ApplyLocalTerrainLayouts(world, settings, projection, tileIndex,
                    root.SelectNodes("LocalTerrainLayout"), out int skipped, false);
                Log.Message("[RimHistory] Refreshed " + applied + " existing-world local terrain layout(s) and Marker data from the map editor export."
                    + (skipped > 0 ? " Skipped " + skipped + " invalid entry(s)." : string.Empty));
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not refresh local Marker data on the existing world: "
                    + exception.GetBaseException().Message);
            }
        }

        public static void Apply(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (world?.grid?.Surface == null || settings == null) return;

            string path = Path.Combine(GenFilePaths.ConfigFolderPath,
                "HistoricalRimWorld", "MapEdits", "HR_Scenario_EasternZhou_770BCE.xml");
            if (!File.Exists(path))
            {
                Log.Warning("[RimHistory] Eastern Zhou terrain edits were not found at " + path + ".");
                return;
            }

            try
            {
                XmlDocument document = new XmlDocument { XmlResolver = null };
                document.Load(path);
                XmlElement root = document.DocumentElement;
                if (root == null || root.Name != "HistoricalMapEdits")
                    throw new InvalidDataException("The root element must be HistoricalMapEdits.");

                XmlNodeList entries = root.SelectNodes("TerrainOverride");
                XmlNodeList biomeEntries = root.SelectNodes("BiomeOverride");
                XmlNodeList tileMutatorEntries = root.SelectNodes("TileMutatorOverride");
                XmlNodeList riverEntries = root.SelectNodes("RiverPath");
                XmlNodeList roadEntries = root.SelectNodes("RoadPath");
                XmlNodeList localTerrainEntries = root.SelectNodes("LocalTerrainLayout");
                if ((entries == null || entries.Count == 0)
                    && (biomeEntries == null || biomeEntries.Count == 0)
                    && (tileMutatorEntries == null || tileMutatorEntries.Count == 0)
                    && (riverEntries == null || riverEntries.Count == 0)
                    && (roadEntries == null || roadEntries.Count == 0)
                    && (localTerrainEntries == null || localTerrainEntries.Count == 0))
                {
                    Log.Warning("[RimHistory] Eastern Zhou map edit file contains no supported map entries.");
                    return;
                }

                var projection = new AzimuthalEquidistantProjection(
                    settings.centerLatitude, settings.centerLongitude);
                TileSpatialIndex tileIndex = new TileSpatialIndex(world);
                HashSet<int> occupiedTiles = new HashSet<int>();
                int applied = 0;
                int skipped = 0;

                foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
                {
                    XmlElement entry = node as XmlElement;
                    if (entry == null
                        || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                        || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                        || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d
                        || !Enum.TryParse(entry.GetAttribute("terrain"), false, out Hilliness terrain)
                        || !Enum.IsDefined(typeof(Hilliness), terrain))
                    {
                        skipped++;
                        continue;
                    }

                    var point = projection.Project(latitude, longitude);
                    var projected = projection.Unproject(
                        point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                    int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                        projected.historicalLatitude, out double distance);
                    if (tileId < 0 || distance > MaximumTileDistanceDegrees || !occupiedTiles.Add(tileId))
                    {
                        skipped++;
                        continue;
                    }

                    world.grid.Surface.Tiles[tileId].hilliness = terrain;
                    applied++;
                }

                int appliedBiomes = ApplyBiomeOverrides(world, settings, projection, tileIndex,
                    biomeEntries, out int skippedBiomes);
                int appliedTileMutators = ApplyTileMutatorOverrides(world, settings, projection, tileIndex,
                    tileMutatorEntries, out int skippedTileMutators);
                int appliedLocalLayouts = ApplyLocalTerrainLayouts(world, settings, projection, tileIndex,
                    localTerrainEntries, out int skippedLocalLayouts);
                int appliedRivers = ApplyRiverPaths(world, settings, projection, tileIndex,
                    riverEntries, out int skippedRivers);
                int appliedRoads = ApplyRoadPaths(world, settings, projection, tileIndex,
                    roadEntries, out int skippedRoads);
                world.pathGrid?.RecalculateAllLayersPathCosts();
                world.renderer?.SetAllLayersDirty();

                Log.Message("[RimHistory] Applied " + applied + " terrain override(s), "
                    + appliedBiomes + " biome override(s), " + appliedTileMutators
                    + " tile mutator override(s), " + appliedLocalLayouts
                    + " local tile mountain layout(s), " + appliedRivers + " river path(s), and "
                    + appliedRoads + " road path(s) from the Eastern Zhou map edit file"
                    + (skipped + skippedBiomes + skippedTileMutators
                        + skippedLocalLayouts + skippedRivers + skippedRoads == 0 ? "." : "; skipped "
                        + skipped + " terrain, " + skippedBiomes + " biome, " + skippedTileMutators
                    + " tile mutator, " + skippedLocalLayouts
                        + " local layout, " + skippedRivers + " river, and " + skippedRoads + " road entry(s)."));
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not load Eastern Zhou terrain edits: "
                    + exception.GetBaseException().Message);
            }
        }

        private static int ApplyLocalTerrainLayouts(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped, bool registerVillageConstructions = true)
        {
            skipped = 0;
            int applied = 0;
            int appliedMarkers = 0;
            int skippedMarkers = 0;
            EasternZhouLocalTerrainLayoutWorldComponent component =
                world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (component == null)
            {
                int entryCount = entries?.Count ?? 0;
                skipped = entryCount;
                if (entryCount > 0)
                    Log.Warning("[RimHistory] Could not load tile mountain layouts: world component is unavailable.");
                return 0;
            }

            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                string cells = entry != null && entry.HasAttribute("cells")
                    ? entry.GetAttribute("cells") : null;
                string soilCells = entry != null && entry.HasAttribute("soilCells")
                    ? entry.GetAttribute("soilCells") : null;
                if (entry == null
                    || !int.TryParse(entry.GetAttribute("gridWidth"), NumberStyles.Integer, Invariant, out int width)
                    || !int.TryParse(entry.GetAttribute("gridHeight"), NumberStyles.Integer, Invariant, out int height)
                    || !EasternZhouLocalTerrainLayout.IsValidGrid(width, height)
                    || (cells != null && !EasternZhouLocalTerrainLayout.IsValidData(cells, width, height))
                    || (soilCells != null && !EasternZhouLocalTerrainLayout.IsValidSoilData(soilCells, width, height))
                    || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                    || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                    || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Ignored an invalid saved local tile mountain layout.");
                    continue;
                }

                List<EasternZhouBattleMarker> markers = ParseBattleMarkers(entry, width, height,
                    out int skippedInEntry);
                List<IntVec3> geyserCells = ParseSteamGeysers(entry, width, height,
                    out int skippedGeysersInEntry);
                geyserCells.AddRange(markers
                    .Where(marker => string.Equals(marker.Type, "SteamGeyser", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(marker.Type, "Geyser", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(marker => marker.Cells));
                geyserCells = geyserCells.Distinct().ToList();
                skippedMarkers += skippedInEntry;
                var point = projection.Project(latitude, longitude);
                var projected = projection.Unproject(
                    point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                    projected.historicalLatitude, out double distance);
                if (tileId < 0 || distance > MaximumTileDistanceDegrees)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped a local tile mountain layout at "
                        + longitude.ToString("0.####", Invariant) + "°, "
                        + latitude.ToString("0.####", Invariant) + "°; no nearby world tile was found.");
                    continue;
                }

                component.SetLayout(tileId, cells, width, height, markers, geyserCells, soilCells);
                foreach (XmlNode villageNode in registerVillageConstructions
                    ? entry.SelectNodes("VillageConstruction") : new XmlDocument().ChildNodes)
                {
                    if (!(villageNode is XmlElement villageElement)) continue;
                    VillageConstructionProject project = ParseVillageConstruction(villageElement, width, height);
                    if (!VillageConstructionService.Register(world, tileId, project))
                    {
                        Log.Error("[RimHistory][VCS] Village configuration '" + (project?.VillageId ?? "<unknown>")
                            + "' on Tile " + tileId + " was rejected: "
                            + (project?.ConfigError ?? "existing settlement conflict or missing runtime definition") + ".");
                    }
                    else Log.Message("[RimHistory][VCS] Loaded village construction '" + project.DisplayName
                        + "' (" + project.VillageId + ") on Tile " + tileId + ": construction="
                        + project.ConstructionCells.Count + " template cells, public=" + project.PublicSpaceCells.Count
                        + ", reserved=" + project.ReservedCells.Count + ".");
                }
                appliedMarkers += markers.Count;
                Log.Message("[RimHistory] Loaded local terrain layout for Tile " + tileId + " ("
                    + width + "x" + height + "): clear=" + (cells ?? string.Empty).Count(cell => cell == '2')
                    + ", mountain=" + (cells ?? string.Empty).Count(cell => cell == '1')
                    + ", deep-water=" + (cells ?? string.Empty).Count(cell => cell == '3')
                    + ", river=" + (cells ?? string.Empty).Count(cell => cell == '4')
                    + ", battle markers=" + markers.Count + ", steam geysers=" + geyserCells.Count + ".");
                if (skippedGeysersInEntry > 0)
                    Log.Warning("[RimHistory] Skipped " + skippedGeysersInEntry
                        + " invalid steam geyser cell(s) in the local tile map for Tile " + tileId + ".");
                applied++;
            }
            if (skippedMarkers > 0)
                Log.Error("[RimHistory] Skipped " + skippedMarkers
                    + " invalid BattleMarker definition(s) in the Eastern Zhou map edit file.");
            Log.Message("[RimHistory] Loaded " + appliedMarkers + " battle marker(s) with local tile map templates.");
            return applied;
        }

        private static VillageConstructionProject ParseVillageConstruction(XmlElement element, int width, int height)
        {
            var project = new VillageConstructionProject
            {
                VillageId = element.GetAttribute("villageId"),
                DisplayName = element.GetAttribute("displayName"),
                SchemaVersion = ReadVillageInt(element, "schemaVersion", 1),
                Enabled = !element.HasAttribute("enabled") || !string.Equals(element.GetAttribute("enabled"), "false", StringComparison.OrdinalIgnoreCase),
                TemplateWidth = width,
                TemplateHeight = height,
                ConstructionCells = ParseVillageCells(element.GetAttribute("constructionCells"), width, height),
                PublicSpaceCells = ParseVillageCells(element.GetAttribute("publicSpaceCells"), width, height),
                ReservedCells = ParseVillageCells(element.GetAttribute("reservedCells"), width, height),
                RequiredHomes = ReadVillageInt(element, "requiredHomes", 6),
                RequiredBeds = ReadVillageInt(element, "requiredBeds", 20),
                MinRoomArea = ReadVillageInt(element, "minRoomArea", 12),
                BedsPerHome = ReadVillageInt(element, "bedsPerHome", 4),
                Population = ReadVillageInt(element, "population", 20),
                StableTicksRequired = ReadVillageInt(element, "stableTicks", 600)
            };
            project.EntranceCell = ReadVillageCell(element, "entranceX", "entranceZ", width, height);
            project.ArrivalHintCell = ReadVillageCell(element, "arrivalHintX", "arrivalHintZ", width, height);
            foreach (XmlNode activityNode in element.SelectNodes("ActivityArea"))
            {
                if (!(activityNode is XmlElement activityElement)) continue;
                project.ActivityAreas.Add(new VillageActivityArea
                {
                    Id = activityElement.GetAttribute("id"),
                    Type = activityElement.GetAttribute("type"),
                    Cells = ParseVillageCells(activityElement.GetAttribute("cells"), width, height),
                    Capacity = ReadVillageInt(activityElement, "capacity", 1),
                    Enabled = !activityElement.HasAttribute("enabled")
                        || !string.Equals(activityElement.GetAttribute("enabled"), "false", StringComparison.OrdinalIgnoreCase)
                });
                if (HasInvalidVillageCells(activityElement.GetAttribute("cells"), width, height))
                {
                    project.ConfigError = "活动区包含无效或超出范围的格子坐标";
                    project.HasExportError = true;
                    project.Status = VillageConstructionStatus.ConfigurationError;
                }
            }
            if (string.IsNullOrWhiteSpace(project.DisplayName)) project.DisplayName = project.VillageId;
            project.Validate();
            if (project.HasExportError || HasInvalidVillageCells(element.GetAttribute("constructionCells"), width, height)
                || HasInvalidVillageCells(element.GetAttribute("publicSpaceCells"), width, height)
                || HasInvalidVillageCells(element.GetAttribute("reservedCells"), width, height))
            {
                project.ConfigError = "村庄区域包含无效或超出范围的格子坐标";
                project.HasExportError = true;
                project.Status = VillageConstructionStatus.ConfigurationError;
            }
            return project;
        }

        private static int ReadVillageInt(XmlElement element, string name, int fallback) =>
            int.TryParse(element.GetAttribute(name), NumberStyles.Integer, Invariant, out int value) ? value : fallback;

        private static int ReadVillageCell(XmlElement element, string xName, string zName, int width, int height)
        {
            if (!int.TryParse(element.GetAttribute(xName), NumberStyles.Integer, Invariant, out int x)
                || !int.TryParse(element.GetAttribute(zName), NumberStyles.Integer, Invariant, out int z)
                || x < 0 || x >= width || z < 0 || z >= height) return -1;
            return z * width + x;
        }

        private static List<int> ParseVillageCells(string value, int width, int height)
        {
            var result = new List<int>();
            var seen = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(value)) return result;
            foreach (string token in value.Split(new[] { ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] endpoints = token.Split(':');
                string[] pair = endpoints[0].Split(',');
                if (pair.Length != 2
                    || !int.TryParse(pair[0], NumberStyles.Integer, Invariant, out int x)
                    || !int.TryParse(pair[1], NumberStyles.Integer, Invariant, out int z)) continue;
                int maxX = x, maxZ = z;
                if (endpoints.Length > 1)
                {
                    string[] end = endpoints[1].Split(',');
                    if (endpoints.Length != 2 || end.Length != 2
                        || !int.TryParse(end[0], NumberStyles.Integer, Invariant, out maxX)
                        || !int.TryParse(end[1], NumberStyles.Integer, Invariant, out maxZ)) continue;
                }
                if (x < 0 || z < 0 || maxX < x || maxZ < z || maxX >= width || maxZ >= height) continue;
                for (int cellZ = z; cellZ <= maxZ; cellZ++)
                for (int cellX = x; cellX <= maxX; cellX++)
                {
                    int index = cellZ * width + cellX;
                    if (seen.Add(index)) result.Add(index);
                }
            }
            return result;
        }

        private static bool HasInvalidVillageCells(string value, int width, int height)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (string token in value.Split(new[] { ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] endpoints = token.Split(':');
                string[] start = endpoints[0].Split(',');
                if (start.Length != 2 || !int.TryParse(start[0], NumberStyles.Integer, Invariant, out int x)
                    || !int.TryParse(start[1], NumberStyles.Integer, Invariant, out int z)
                    || x < 0 || z < 0 || x >= width || z >= height) return true;
                if (endpoints.Length == 1) continue;
                string[] end = endpoints[1].Split(',');
                if (endpoints.Length != 2 || end.Length != 2
                    || !int.TryParse(end[0], NumberStyles.Integer, Invariant, out int maxX)
                    || !int.TryParse(end[1], NumberStyles.Integer, Invariant, out int maxZ)
                    || maxX < x || maxZ < z || maxX >= width || maxZ >= height) return true;
            }
            return false;
        }

        private static List<IntVec3> ParseSteamGeysers(XmlElement layout, int gridWidth,
            int gridHeight, out int skipped)
        {
            skipped = 0;
            var cells = new List<IntVec3>();
            var seen = new HashSet<IntVec3>();
            if (layout == null) return cells;

            // The editor can export either individual SteamGeyser/Geyser nodes,
            // or a SteamGeysers/Geysers container with Cell (or li) children.
            foreach (XmlNode node in layout.ChildNodes)
            {
                XmlElement element = node as XmlElement;
                if (element == null) continue;
                bool isSingle = element.Name == "SteamGeyser" || element.Name == "Geyser"
                    || element.Name == "SteamGeyserCell";
                bool isContainer = element.Name == "SteamGeysers" || element.Name == "Geysers"
                    || element.Name == "SteamGeyserCells" || element.Name == "SteamGeyserPositions";
                if (!isSingle && !isContainer) continue;

                if (isSingle && (element.HasAttribute("x") || element.HasAttribute("z")))
                {
                    AddGeyserCell(element, gridWidth, gridHeight, cells, seen, ref skipped);
                    continue;
                }

                XmlNodeList children = element.SelectNodes("Cell | li | SteamGeyser | Geyser");
                foreach (XmlNode child in children ?? new XmlDocument().ChildNodes)
                    AddGeyserCell(child as XmlElement, gridWidth, gridHeight, cells, seen, ref skipped);
            }
            return cells;
        }

        private static void AddGeyserCell(XmlElement element, int gridWidth, int gridHeight,
            List<IntVec3> cells, HashSet<IntVec3> seen, ref int skipped)
        {
            if (element == null
                || !int.TryParse(element.GetAttribute("x"), NumberStyles.Integer, Invariant, out int x)
                || !int.TryParse(element.GetAttribute("z"), NumberStyles.Integer, Invariant, out int z)
                || x < 0 || x >= gridWidth || z < 0 || z >= gridHeight)
            {
                skipped++;
                return;
            }
            IntVec3 cell = new IntVec3(x, 0, z);
            if (seen.Add(cell)) cells.Add(cell);
        }

        private static List<EasternZhouBattleMarker> ParseBattleMarkers(XmlElement layout,
            int gridWidth, int gridHeight, out int skipped)
        {
            skipped = 0;
            List<EasternZhouBattleMarker> markers = new List<EasternZhouBattleMarker>();
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (XmlNode node in layout.SelectNodes("BattleMarker"))
            {
                XmlElement entry = node as XmlElement;
                string id = entry?.GetAttribute("id");
                var marker = new EasternZhouBattleMarker
                {
                    Id = id,
                    Type = entry?.GetAttribute("type"),
                    Shape = entry?.GetAttribute("shape")
                };
                bool validCells = entry != null;
                foreach (XmlNode cellNode in entry?.SelectNodes("Cell") ?? new XmlDocument().ChildNodes)
                {
                    XmlElement cellElement = cellNode as XmlElement;
                    if (cellElement == null
                        || !int.TryParse(cellElement.GetAttribute("x"), NumberStyles.Integer, Invariant, out int x)
                        || !int.TryParse(cellElement.GetAttribute("z"), NumberStyles.Integer, Invariant, out int z)
                        || x < 0 || x >= gridWidth || z < 0 || z >= gridHeight)
                    {
                        validCells = false;
                        break;
                    }
                    marker.Cells.Add(new IntVec3(x, 0, z));
                }

                if (!validCells || !marker.IsValid(gridWidth, gridHeight) || !ids.Add(marker.Id))
                {
                    skipped++;
                    Log.Error("[RimHistory] Invalid or duplicate BattleMarker '"
                        + (string.IsNullOrWhiteSpace(id) ? "<empty id>" : id)
                        + "' in tile template at " + layout.GetAttribute("longitude") + "°, "
                        + layout.GetAttribute("latitude") + "°. Expected a unique ID, type, Point/Zone shape, "
                        + "and valid template Cell coordinates.");
                    continue;
                }
                markers.Add(marker);
            }
            return markers;
        }

        private static int ApplyBiomeOverrides(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped)
        {
            skipped = 0;
            int applied = 0;
            HashSet<int> occupiedTiles = new HashSet<int>();
            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                if (entry == null
                    || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                    || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                    || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                {
                    skipped++;
                    continue;
                }

                string biomeDefName = entry.GetAttribute("biome");
                BiomeDef biome = DefDatabase<BiomeDef>.GetNamedSilentFail(biomeDefName);
                if (biome == null)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped Eastern Zhou biome override with missing BiomeDef '"
                        + biomeDefName + "'.");
                    continue;
                }

                var point = projection.Project(latitude, longitude);
                var projected = projection.Unproject(
                    point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                    projected.historicalLatitude, out double distance);
                if (tileId < 0 || distance > MaximumTileDistanceDegrees || !occupiedTiles.Add(tileId))
                {
                    skipped++;
                    continue;
                }

                Tile tile = world.grid.Surface.Tiles[tileId];
                if (tile == null)
                {
                    skipped++;
                    continue;
                }
                tile.PrimaryBiome = biome;
                applied++;
            }
            return applied;
        }

        private static int ApplyTileMutatorOverrides(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped)
        {
            skipped = 0;
            int applied = 0;
            HashSet<string> unavailableMutators = new HashSet<string>(StringComparer.Ordinal);
            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                if (entry == null
                    || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                    || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                    || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                {
                    skipped++;
                    continue;
                }

                string mutatorName = entry.GetAttribute("mutator").Trim();
                bool psychicSerenity = string.Equals(mutatorName, "PsychicSerenity", StringComparison.Ordinal);
                TileMutatorDef mutator = psychicSerenity || string.IsNullOrWhiteSpace(mutatorName)
                    ? null : DefDatabase<TileMutatorDef>.GetNamedSilentFail(mutatorName);
                if (mutator == null && !psychicSerenity)
                {
                    skipped++;
                    if (!string.IsNullOrWhiteSpace(mutatorName) && unavailableMutators.Add(mutatorName))
                        Log.Warning("[RimHistory] Skipped tile mutator override: TileMutatorDef '"
                            + mutatorName + "' is unavailable (the required DLC or mod may not be active).");
                    continue;
                }

                var point = projection.Project(latitude, longitude);
                var projected = projection.Unproject(
                    point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                    projected.historicalLatitude, out double distance);
                if (tileId < 0 || distance > MaximumTileDistanceDegrees)
                {
                    skipped++;
                    continue;
                }

                Tile tile = world.grid.Surface.Tiles[tileId];
                if (tile == null)
                {
                    skipped++;
                    continue;
                }
                if (psychicSerenity)
                {
                    world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        ?.AddPsychicSerenityTiles(new[] { tileId });
                    applied++;
                    continue;
                }
                if (tile.mutatorsNullable?.Contains(mutator) == true) continue;
                tile.AddMutator(mutator);
                applied++;
            }
            return applied;
        }

        private static int ApplyTileSpecialMapElements(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped)
        {
            skipped = 0;
            int applied = 0;
            EasternZhouLocalTerrainLayoutWorldComponent component =
                world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                string elementId = entry?.GetAttribute("elementId").Trim();
                if (entry == null || (elementId != "PsychicSerenity" && elementId != "RestfulSanctuary"
                    && elementId != "WildlifeSanctuary" && elementId != "MineralizedForest"
                    && elementId != "RareFaunaHabitat" && elementId != "PerpetualShield"
                    && elementId != "EternalTornado" && elementId != "MeteorConvergence"
                    && elementId != "PsychicSanctuary"))
                {
                    skipped++;
                    continue;
                }
                if (component == null
                    || !double.TryParse(entry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                    || !double.TryParse(entry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                    || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                {
                    skipped++;
                    continue;
                }

                var point = projection.Project(latitude, longitude);
                var projected = projection.Unproject(
                    point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                    projected.historicalLatitude, out double distance);
                if (tileId < 0 || distance > MaximumTileDistanceDegrees)
                {
                    skipped++;
                    continue;
                }

                bool alreadyApplied;
                if (elementId == "PsychicSerenity")
                {
                    alreadyApplied = component.IsPsychicSerenityTile(tileId);
                    component.AddPsychicSerenityTiles(new[] { tileId });
                }
                else if (elementId == "RestfulSanctuary")
                {
                    alreadyApplied = component.IsRestfulSanctuaryTile(tileId);
                    component.AddRestfulSanctuaryTiles(new[] { tileId });
                }
                else if (elementId == "MineralizedForest")
                {
                    alreadyApplied = component.IsMineralizedForestTile(tileId);
                    component.AddMineralizedForestTiles(new[] { tileId });
                }
                else if (elementId == "RareFaunaHabitat")
                {
                    alreadyApplied = component.IsRareFaunaHabitatTile(tileId);
                    component.AddRareFaunaHabitatTiles(new[] { tileId });
                }
                else if (elementId == "PerpetualShield")
                {
                    alreadyApplied = component.IsPerpetualShieldTile(tileId);
                    component.AddPerpetualShieldTiles(new[] { tileId });
                }
                else if (elementId == "EternalTornado")
                {
                    alreadyApplied = component.IsEternalTornadoTile(tileId);
                    component.AddEternalTornadoTiles(new[] { tileId });
                }
                else if (elementId == "MeteorConvergence")
                {
                    alreadyApplied = component.IsMeteorConvergenceTile(tileId);
                    component.AddMeteorConvergenceTiles(new[] { tileId });
                }
                else if (elementId == "PsychicSanctuary")
                {
                    alreadyApplied = component.IsPsychicSanctuaryTile(tileId);
                    component.AddPsychicSanctuaryTiles(new[] { tileId });
                }
                else
                {
                    alreadyApplied = component.IsWildlifeSanctuaryTile(tileId);
                    component.AddWildlifeSanctuaryTiles(new[] { tileId });
                }
                if (!alreadyApplied)
                {
                    applied++;
                    Log.Message("[RimHistory] Applied " + elementId + " from exported Tile "
                        + entry.GetAttribute("tileIdAtExport") + " to world Tile " + tileId + ".");
                }
            }
            return applied;
        }

        private static int ApplyRiverPaths(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped)
        {
            skipped = 0;
            int applied = 0;
            EasternZhouLocalTerrainLayoutWorldComponent worldComponent =
                world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            worldComponent?.ClearRiverDisplayNames();
            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                if (entry == null) continue;
                string id = entry.GetAttribute("id");
                string displayName = entry.GetAttribute("displayName").Trim();
                string riverDefName = entry.GetAttribute("riverDefName");
                RiverDef river = DefDatabase<RiverDef>.GetNamedSilentFail(riverDefName);
                XmlNodeList pointNodes = entry.SelectNodes("Point");
                if (string.IsNullOrWhiteSpace(id) || river == null || pointNodes == null
                    || pointNodes.Count < 2 || pointNodes.Count > 512)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped an Eastern Zhou river path with an invalid ID, RiverDef, or waypoint count.");
                    continue;
                }

                List<int> waypointTiles = new List<int>();
                bool valid = true;
                foreach (XmlNode pointNode in pointNodes)
                {
                    XmlElement point = pointNode as XmlElement;
                    if (point == null
                        || !double.TryParse(point.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                        || !double.TryParse(point.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                        || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                    {
                        valid = false;
                        break;
                    }

                    var projectedPoint = projection.Project(latitude, longitude);
                    var projected = projection.Unproject(projectedPoint.degreeX * settings.scaleFactor,
                        projectedPoint.degreeY * settings.scaleFactor);
                    int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                        projected.historicalLatitude, out double distance);
                    if (tileId < 0 || distance > MaximumTileDistanceDegrees)
                    {
                        valid = false;
                        break;
                    }
                    if (waypointTiles.Count == 0 || waypointTiles[waypointTiles.Count - 1] != tileId)
                        waypointTiles.Add(tileId);
                }

                if (!valid || waypointTiles.Count < 2
                    || !TryBuildTileRoute(world.grid, waypointTiles, out List<int> route))
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped Eastern Zhou river path '" + id
                        + "': its points could not be projected or connected on this world grid.");
                    continue;
                }

                try
                {
                    for (int index = 1; index < route.Count; index++)
                        world.grid.OverlayRiver(new PlanetTile(route[index - 1], world.grid.Surface),
                            new PlanetTile(route[index], world.grid.Surface), river);
                    worldComponent?.AddRiverDisplayName(route, displayName);
                    applied++;
                    Log.Message("[RimHistory] Applied river path '" + id + "' with " + route.Count
                        + " world tile(s) using RiverDef '" + river.defName + "'.");
                }
                catch (Exception exception)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Could not apply Eastern Zhou river path '" + id + "': "
                        + exception.GetBaseException().Message);
                }
            }
            return applied;
        }

        private static int ApplyRoadPaths(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, TileSpatialIndex tileIndex,
            XmlNodeList entries, out int skipped)
        {
            skipped = 0;
            int applied = 0;
            world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.ClearRoadDisplayNames();
            foreach (XmlNode node in entries ?? new XmlDocument().ChildNodes)
            {
                XmlElement entry = node as XmlElement;
                if (entry == null) continue;
                string id = entry.GetAttribute("id");
                string roadDefName = entry.GetAttribute("roadDefName");
                string displayName = entry.GetAttribute("displayName").Trim();
                RoadDef road = DefDatabase<RoadDef>.GetNamedSilentFail(roadDefName);
                XmlNodeList pointNodes = entry.SelectNodes("Point");
                if (string.IsNullOrWhiteSpace(id) || road == null || pointNodes == null
                    || pointNodes.Count < 2 || pointNodes.Count > 512)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped an Eastern Zhou road path with an invalid ID, RoadDef, or waypoint count.");
                    continue;
                }

                List<int> waypointTiles = new List<int>();
                bool valid = true;
                foreach (XmlNode pointNode in pointNodes)
                {
                    XmlElement point = pointNode as XmlElement;
                    if (point == null
                        || !double.TryParse(point.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                        || !double.TryParse(point.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                        || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                    {
                        valid = false;
                        break;
                    }

                    var projectedPoint = projection.Project(latitude, longitude);
                    var projected = projection.Unproject(projectedPoint.degreeX * settings.scaleFactor,
                        projectedPoint.degreeY * settings.scaleFactor);
                    int tileId = tileIndex.FindNearest(projected.historicalLongitude,
                        projected.historicalLatitude, out double distance);
                    if (tileId < 0 || distance > MaximumTileDistanceDegrees)
                    {
                        valid = false;
                        break;
                    }
                    if (waypointTiles.Count == 0 || waypointTiles[waypointTiles.Count - 1] != tileId)
                        waypointTiles.Add(tileId);
                }

                if (!valid || waypointTiles.Count < 2
                    || !TryBuildTileRoute(world.grid, waypointTiles, out List<int> route))
                {
                    skipped++;
                    Log.Warning("[RimHistory] Skipped Eastern Zhou road path '" + id
                        + "': its points could not be projected or connected on this world grid.");
                    continue;
                }

                try
                {
                    for (int index = 1; index < route.Count; index++)
                        world.grid.OverlayRoad(new PlanetTile(route[index - 1], world.grid.Surface),
                            new PlanetTile(route[index], world.grid.Surface), road);
                    world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                        ?.AddRoadDisplayName(route, displayName);
                    applied++;
                    Log.Message("[RimHistory] Applied road path '" + id + "' with " + route.Count
                        + " world tile(s) using RoadDef '" + road.defName + "'.");
                }
                catch (Exception exception)
                {
                    skipped++;
                    Log.Warning("[RimHistory] Could not apply Eastern Zhou road path '" + id + "': "
                        + exception.GetBaseException().Message);
                }
            }
            return applied;
        }

        private static bool TryBuildTileRoute(WorldGrid grid, IList<int> waypointTiles, out List<int> route)
        {
            route = new List<int> { waypointTiles[0] };
            HashSet<int> routeTiles = new HashSet<int> { waypointTiles[0] };
            for (int index = 1; index < waypointTiles.Count; index++)
            {
                if (!TryFindShortestTilePath(grid, waypointTiles[index - 1], waypointTiles[index],
                    out List<int> segment)) return false;
                foreach (int tileId in segment.Skip(1))
                {
                    if (!routeTiles.Add(tileId)) return false;
                    route.Add(tileId);
                }
            }
            return route.Count > 1;
        }

        private static bool TryFindShortestTilePath(WorldGrid grid, int start, int end, out List<int> path)
        {
            path = null;
            if (start == end) { path = new List<int> { start }; return true; }
            Queue<int> queue = new Queue<int>();
            Dictionary<int, int> previous = new Dictionary<int, int> { [start] = start };
            List<PlanetTile> neighbors = new List<PlanetTile>(8);
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                neighbors.Clear();
                grid.GetTileNeighbors(new PlanetTile(current, grid.Surface), neighbors);
                foreach (PlanetTile neighbor in neighbors)
                {
                    int next = (int)neighbor;
                    if (previous.ContainsKey(next)) continue;
                    previous[next] = current;
                    if (next == end)
                    {
                        List<int> reversed = new List<int> { end };
                        int cursor = end;
                        while (cursor != start)
                        {
                            cursor = previous[cursor];
                            reversed.Add(cursor);
                        }
                        reversed.Reverse();
                        path = reversed;
                        return true;
                    }
                    queue.Enqueue(next);
                }
            }
            return false;
        }

        private static Vector3 ToUnitVector(double longitude, double latitude)
        {
            double lon = longitude * Math.PI / 180d;
            double lat = latitude * Math.PI / 180d;
            double cosLat = Math.Cos(lat);
            return new Vector3((float)(Math.Sin(lon) * cosLat), (float)Math.Sin(lat),
                (float)(-Math.Cos(lon) * cosLat));
        }

        internal sealed class TileSpatialIndex
        {
            private readonly Node root;

            public TileSpatialIndex(World world)
            {
                TilePoint[] points = new TilePoint[world.grid.TilesCount];
                for (int tileId = 0; tileId < points.Length; tileId++)
                {
                    Vector2 coordinate = world.grid.Surface.LongLatOf(tileId);
                    points[tileId] = new TilePoint(tileId, ToUnitVector(coordinate.x, coordinate.y));
                }
                root = Build(points, 0, points.Length, 0);
            }

            public int FindNearest(double longitude, double latitude, out double angularDistance)
            {
                TilePoint best = default(TilePoint);
                double distanceSquared = double.PositiveInfinity;
                Search(root, ToUnitVector(longitude, latitude), ref best, ref distanceSquared);
                angularDistance = Math.Acos(Math.Max(-1d, Math.Min(1d,
                    1d - distanceSquared / 2d))) * 180d / Math.PI;
                return root == null ? -1 : best.TileId;
            }

            private static Node Build(TilePoint[] points, int start, int end, int axis)
            {
                if (start >= end) return null;
                Array.Sort(points, start, end - start, new AxisComparer(axis));
                int middle = start + (end - start) / 2;
                return new Node(points[middle], axis,
                    Build(points, start, middle, (axis + 1) % 3),
                    Build(points, middle + 1, end, (axis + 1) % 3));
            }

            private static void Search(Node node, Vector3 target, ref TilePoint best, ref double bestDistanceSquared)
            {
                if (node == null) return;
                double dx = node.Point.Position.x - target.x;
                double dy = node.Point.Position.y - target.y;
                double dz = node.Point.Position.z - target.z;
                double distanceSquared = dx * dx + dy * dy + dz * dz;
                if (distanceSquared < bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    best = node.Point;
                }

                double difference = AxisValue(target, node.Axis) - AxisValue(node.Point.Position, node.Axis);
                Node first = difference < 0d ? node.Left : node.Right;
                Node second = difference < 0d ? node.Right : node.Left;
                Search(first, target, ref best, ref bestDistanceSquared);
                if (difference * difference < bestDistanceSquared)
                    Search(second, target, ref best, ref bestDistanceSquared);
            }

            private static double AxisValue(Vector3 value, int axis) =>
                axis == 0 ? value.x : axis == 1 ? value.y : value.z;

            private sealed class Node
            {
                public readonly TilePoint Point;
                public readonly int Axis;
                public readonly Node Left;
                public readonly Node Right;
                public Node(TilePoint point, int axis, Node left, Node right)
                { Point = point; Axis = axis; Left = left; Right = right; }
            }

            private struct TilePoint
            {
                public readonly int TileId;
                public readonly Vector3 Position;
                public TilePoint(int tileId, Vector3 position) { TileId = tileId; Position = position; }
            }

            private sealed class AxisComparer : IComparer<TilePoint>
            {
                private readonly int axis;
                public AxisComparer(int axis) { this.axis = axis; }
                public int Compare(TilePoint left, TilePoint right) =>
                    AxisValue(left.Position, axis).CompareTo(AxisValue(right.Position, axis));
            }
        }
    }
}
