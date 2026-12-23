using HarmonyLib;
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

namespace RimHistory.Core
{
    /// <summary>Restores legacy native world-feature labels and tile membership, without terrain tints.</summary>
    internal static class EasternZhouWorldFeatureLayoutLoader
    {
        private const string ScenarioId = "HR_Scenario_EasternZhou_770BCE";
        private const int MaximumFeatures = 10000;
        private const int MaximumTileReferences = 200000;
        private const int MaximumElementsPerFeature = 64;
        private const double MaximumTileDistanceDegrees = 5d;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly HashSet<string> FeatureTerrainMutators = new HashSet<string>(StringComparer.Ordinal)
        { "Valley", "Chasm", "Cliffs", "Hollow", "Basin", "Plateau", "Cavern" };
        private static World pendingLabelRefreshWorld;

        public static int Apply(World world, EasternZhouWorldMapSettingsDef mapSettings)
        {
            if (world?.grid?.Surface == null || world.features == null || mapSettings == null) return 0;
            string path = Path.Combine(GenFilePaths.ConfigFolderPath,
                "HistoricalRimWorld", "WorldFeatures", "Layouts", ScenarioId + ".xml");
            if (!File.Exists(path))
            {
                Log.Warning("[RimHistory] Saved world feature layout was not found at " + path + ".");
                return 0;
            }

            try
            {
                FileInfo info = new FileInfo(path);
                if (info.Length <= 0 || info.Length > 64L * 1024L * 1024L)
                    throw new InvalidDataException("Feature layout XML is empty or exceeds 64 MB.");

                XmlDocument document = new XmlDocument { XmlResolver = null };
                XmlReaderSettings readerSettings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null
                };
                using (FileStream stream = File.OpenRead(path))
                using (XmlReader reader = XmlReader.Create(stream, readerSettings))
                    document.Load(reader);

                XmlElement root = document.DocumentElement;
                if (root == null || root.Name != "HistoricalWorldFeatureLayouts"
                    || !int.TryParse(root.GetAttribute("schemaVersion"), NumberStyles.Integer, Invariant, out int schemaVersion)
                    || schemaVersion < 1 || schemaVersion > 3
                    || root.GetAttribute("scenarioId") != ScenarioId)
                    throw new InvalidDataException("Feature layout schema or scenario ID does not match.");

                XmlNodeList featureNodes = root.SelectNodes("Feature");
                if (featureNodes == null || featureNodes.Count > MaximumFeatures)
                    throw new InvalidDataException("Feature layout count exceeds the configured limit.");
                int totalReferences = 0;
                foreach (XmlNode featureNode in featureNodes)
                {
                    totalReferences += (featureNode as XmlElement)?.SelectNodes("Tile")?.Count ?? 0;
                    XmlNodeList elements = (featureNode as XmlElement)?.SelectNodes("Element");
                    if (elements?.Count > MaximumElementsPerFeature)
                        throw new InvalidDataException("A feature has too many map element options.");
                }
                if (totalReferences > MaximumTileReferences)
                    throw new InvalidDataException("Feature tile reference count exceeds the configured limit.");

                EasternZhouTerrainEditLoader.TileSpatialIndex tileIndex =
                    new EasternZhouTerrainEditLoader.TileSpatialIndex(world);
                AzimuthalEquidistantProjection projection = new AzimuthalEquidistantProjection(
                    mapSettings.centerLatitude, mapSettings.centerLongitude);
                EnsureRawFeatureMap(world.grid.Surface);

                int restoredFeatures = 0;
                int restoredTileReferences = 0;
                int appliedTerrainTiles = 0;
                int appliedPsychicSerenityTiles = 0;
                int appliedRestfulSanctuaryTiles = 0;
                int appliedWildlifeSanctuaryTiles = 0;
                int appliedMineralizedForestTiles = 0;
                int appliedRareFaunaHabitatTiles = 0;
                int appliedPerpetualShieldTiles = 0;
                int appliedEternalTornadoTiles = 0;
                int appliedMeteorConvergenceTiles = 0;
                int appliedPsychicSanctuaryTiles = 0;
                HashSet<int> claimedTiles = new HashSet<int>();
                HashSet<string> unavailableDefs = new HashSet<string>(StringComparer.Ordinal);
                foreach (XmlNode node in featureNodes)
                {
                    XmlElement entry = node as XmlElement;
                    string name = entry?.GetAttribute("name").Trim();
                    string featureId = entry?.GetAttribute("id").Trim();
                    string featureDefName = entry?.GetAttribute("featureDefName").Trim();
                    XmlNodeList tileNodes = entry?.SelectNodes("Tile");
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(featureDefName)
                        || tileNodes == null || tileNodes.Count == 0)
                    {
                        Log.Warning("[RimHistory] Skipped an incomplete saved world feature layout.");
                        continue;
                    }

                    FeatureDef featureDef = DefDatabase<FeatureDef>.GetNamedSilentFail(featureDefName);
                    if (featureDef == null)
                    {
                        if (unavailableDefs.Add(featureDefName))
                            Log.Warning("[RimHistory] Skipped saved world feature(s): FeatureDef '"
                                + featureDefName + "' is unavailable.");
                        continue;
                    }

                    List<int> memberTiles = new List<int>();
                    HashSet<int> featureTiles = new HashSet<int>();
                    foreach (XmlNode tileNode in tileNodes)
                    {
                        XmlElement tileEntry = tileNode as XmlElement;
                        if (tileEntry == null
                            || !double.TryParse(tileEntry.GetAttribute("longitude"), NumberStyles.Float, Invariant, out double longitude)
                            || !double.TryParse(tileEntry.GetAttribute("latitude"), NumberStyles.Float, Invariant, out double latitude)
                            || longitude < -180d || longitude > 180d || latitude < -90d || latitude > 90d)
                            continue;

                        var point = projection.Project(latitude, longitude);
                        var gameCoordinate = projection.Unproject(
                            point.degreeX * mapSettings.scaleFactor, point.degreeY * mapSettings.scaleFactor);
                        int tileId = tileIndex.FindNearest(gameCoordinate.historicalLongitude,
                            gameCoordinate.historicalLatitude, out double distance);
                        if (tileId < 0 || distance > MaximumTileDistanceDegrees || !featureTiles.Add(tileId))
                            continue;
                        if (!claimedTiles.Add(tileId))
                        {
                            Log.Warning("[RimHistory] Tile " + tileId
                                + " was already assigned to another saved feature; skipped duplicate membership.");
                            continue;
                        }
                        memberTiles.Add(tileId);
                    }
                    if (memberTiles.Count == 0) continue;

                    WorldFeature feature = new WorldFeature(featureDef, world.grid.Surface) { name = name };
                    if (feature.uniqueID < 0 || feature.uniqueID >= ushort.MaxValue)
                    {
                        Log.Warning("[RimHistory] World feature ID exceeded the tile map limit; stopped restoring feature layouts.");
                        break;
                    }
                    if (float.TryParse(entry.GetAttribute("drawAngle"), NumberStyles.Float, Invariant, out float drawAngle))
                        feature.drawAngle = drawAngle;

                    world.features.features.Add(feature);
                    foreach (int tileId in memberTiles)
                    {
                        world.grid.Surface.Tiles[tileId].feature = feature;
                        WriteRawFeatureReference(world.grid.Surface, tileId, feature.uniqueID);
                    }
                    appliedTerrainTiles += ApplyTerrainElements(world, memberTiles, entry,
                        string.IsNullOrWhiteSpace(featureId) ? featureDefName + "|" + name : featureId);
                    string stableElementId = string.IsNullOrWhiteSpace(featureId)
                        ? featureDefName + "|" + name : featureId;
                    appliedPsychicSerenityTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "PsychicSerenity");
                    appliedRestfulSanctuaryTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "RestfulSanctuary");
                    appliedWildlifeSanctuaryTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "WildlifeSanctuary");
                    appliedMineralizedForestTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "MineralizedForest");
                    appliedRareFaunaHabitatTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "RareFaunaHabitat");
                    appliedPerpetualShieldTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "PerpetualShield");
                    appliedEternalTornadoTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "EternalTornado");
                    appliedMeteorConvergenceTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "MeteorConvergence");
                    appliedPsychicSanctuaryTiles += ApplySpecialMapElementElements(world, memberTiles, entry,
                        stableElementId, "PsychicSanctuary");
                    RecalculateFeatureGeometry(world, feature, memberTiles);
                    restoredFeatures++;
                    restoredTileReferences += memberTiles.Count;
                }

                if (restoredFeatures > 0)
                {
                    pendingLabelRefreshWorld = world;
                    world.renderer?.SetAllLayersDirty();
                }
                Log.Message("[RimHistory] Restored " + restoredFeatures + " native world feature label(s) across "
                    + restoredTileReferences + " tile(s), and applied feature terrain elements to "
                    + appliedTerrainTiles + " tile(s), Psychic Serenity to " + appliedPsychicSerenityTiles
                    + " tile(s), and Restful Sanctuary to " + appliedRestfulSanctuaryTiles
                    + " tile(s), Wildlife Sanctuary to " + appliedWildlifeSanctuaryTiles
                      + " tile(s), Mineralized Forest to " + appliedMineralizedForestTiles
                    + " tile(s), Rare Fauna Habitat to " + appliedRareFaunaHabitatTiles
                    + " tile(s), Perpetual Shield to " + appliedPerpetualShieldTiles
                    + " tile(s), Eternal Tornado to " + appliedEternalTornadoTiles
                    + " tile(s), Meteor Convergence to " + appliedMeteorConvergenceTiles
                    + " tile(s), Psychic Sanctuary to " + appliedPsychicSanctuaryTiles
                    + " tile(s) from " + path + "; saved terrain colors were ignored.");
                return restoredFeatures;
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not load saved world feature layouts: "
                    + exception.GetBaseException().Message);
                return 0;
            }
        }

        private static int ApplyTerrainElements(World world, List<int> tileIds, XmlElement featureEntry,
            string stableFeatureId)
        {
            XmlNodeList nodes = featureEntry?.SelectNodes("Element");
            if (nodes == null || nodes.Count == 0) return 0;
            List<FeatureTerrainOption> options = new List<FeatureTerrainOption>();
            foreach (XmlNode node in nodes)
            {
                XmlElement element = node as XmlElement;
                if (element == null || element.GetAttribute("group") != "Terrain") continue;
                string optionName = element.GetAttribute("optionDefName").Trim();
                TileMutatorDef mutator = DefDatabase<TileMutatorDef>.GetNamedSilentFail(optionName);
                if (mutator == null || !FeatureTerrainMutators.Contains(mutator.defName)) continue;
                if (!float.TryParse(element.GetAttribute("chance"), NumberStyles.Float, Invariant, out float chance))
                    chance = 1f;
                if (float.IsNaN(chance) || float.IsInfinity(chance) || chance <= 0f) continue;
                options.Add(new FeatureTerrainOption(mutator, Mathf.Clamp01(chance)));
            }
            if (options.Count == 0) return 0;

            int applied = 0;
            foreach (int tileId in tileIds)
            {
                if (tileId < 0 || tileId >= world.grid.Surface.TilesCount) continue;
                Tile tile = world.grid.Surface.Tiles[tileId];
                if (tile?.PrimaryBiome == null) continue;
                System.Random random = new System.Random(CreateTerrainSeed(world, tileId, stableFeatureId));
                List<TileMutatorDef> valid = options
                    .Where(option => (option.Def.biomeWhitelist == null || option.Def.biomeWhitelist.Count == 0
                            || option.Def.biomeWhitelist.Contains(tile.PrimaryBiome))
                        && random.NextDouble() <= option.Chance)
                    .Select(option => option.Def).ToList();
                if (valid.Count == 0) continue;

                TileMutatorDef chosen = valid[random.Next(valid.Count)];
                List<TileMutatorDef> mutators = tile.mutatorsNullable ?? new List<TileMutatorDef>();
                mutators.RemoveAll(mutator => mutator != null && FeatureTerrainMutators.Contains(mutator.defName));
                mutators.Add(chosen);
                tile.mutatorsNullable = mutators;
                tile.hilliness = chosen.defName == "Plateau" ? Hilliness.Flat : Hilliness.Mountainous;
                applied++;
            }
            return applied;
        }

        private static int ApplySpecialMapElementElements(World world, List<int> tileIds,
            XmlElement featureEntry, string stableFeatureId, string elementId)
        {
            XmlNodeList nodes = featureEntry?.SelectNodes("Element");
            if (nodes == null || nodes.Count == 0) return 0;
            List<XmlElement> matchingElements = nodes.Cast<XmlNode>()
                .OfType<XmlElement>()
                .Where(element => element.GetAttribute("optionDefName").Trim() == elementId).ToList();
            if (matchingElements.Count == 0) return 0;
            EasternZhouLocalTerrainLayoutWorldComponent component =
                world.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (component == null) return 0;

            int applied = 0;
            foreach (int tileId in tileIds)
            {
                bool selected = false;
                foreach (XmlElement element in matchingElements)
                {
                    if (!float.TryParse(element.GetAttribute("chance"), NumberStyles.Float,
                        Invariant, out float chance)) chance = 1f;
                    if (float.IsNaN(chance) || float.IsInfinity(chance) || chance <= 0f) continue;
                    chance = Mathf.Clamp01(chance);
                    System.Random random = new System.Random(CreateTerrainSeed(world, tileId,
                        stableFeatureId + "|" + elementId + "|" + matchingElements.IndexOf(element)));
                    if (random.NextDouble() <= chance) { selected = true; break; }
                }
                bool alreadyApplied = elementId == "PsychicSerenity"
                    ? component.IsPsychicSerenityTile(tileId)
                    : elementId == "RestfulSanctuary"
                        ? component.IsRestfulSanctuaryTile(tileId)
                        : elementId == "WildlifeSanctuary"
                            ? component.IsWildlifeSanctuaryTile(tileId)
                            : elementId == "MineralizedForest"
                                ? component.IsMineralizedForestTile(tileId)
                                : elementId == "RareFaunaHabitat"
                                    ? component.IsRareFaunaHabitatTile(tileId)
                                    : elementId == "PerpetualShield"
                                        ? component.IsPerpetualShieldTile(tileId)
                                        : elementId == "EternalTornado"
                                            ? component.IsEternalTornadoTile(tileId)
                                            : elementId == "MeteorConvergence"
                                                ? component.IsMeteorConvergenceTile(tileId)
                                                : component.IsPsychicSanctuaryTile(tileId);
                if (!selected || alreadyApplied) continue;
                if (elementId == "PsychicSerenity") component.AddPsychicSerenityTiles(new[] { tileId });
                else if (elementId == "RestfulSanctuary") component.AddRestfulSanctuaryTiles(new[] { tileId });
                else if (elementId == "WildlifeSanctuary") component.AddWildlifeSanctuaryTiles(new[] { tileId });
                else if (elementId == "MineralizedForest") component.AddMineralizedForestTiles(new[] { tileId });
                else if (elementId == "RareFaunaHabitat") component.AddRareFaunaHabitatTiles(new[] { tileId });
                else if (elementId == "PerpetualShield") component.AddPerpetualShieldTiles(new[] { tileId });
                else if (elementId == "EternalTornado") component.AddEternalTornadoTiles(new[] { tileId });
                else if (elementId == "MeteorConvergence") component.AddMeteorConvergenceTiles(new[] { tileId });
                else if (elementId == "PsychicSanctuary") component.AddPsychicSanctuaryTiles(new[] { tileId });
                else continue;
                applied++;
            }
            return applied;
        }

        private static int CreateTerrainSeed(World world, int tileId, string featureId)
        {
            unchecked
            {
                uint hash = 2166136261;
                string seed = (world?.info?.seedString ?? string.Empty) + "|HR_FEATURE_TERRAIN|"
                    + tileId.ToString(CultureInfo.InvariantCulture) + "|" + (featureId ?? string.Empty);
                foreach (byte value in System.Text.Encoding.UTF8.GetBytes(seed))
                {
                    hash ^= value;
                    hash *= 16777619;
                }
                return (int)hash;
            }
        }

        private sealed class FeatureTerrainOption
        {
            public readonly TileMutatorDef Def;
            public readonly float Chance;
            public FeatureTerrainOption(TileMutatorDef def, float chance) { Def = def; Chance = chance; }
        }

        private static void EnsureRawFeatureMap(SurfaceLayer surface)
        {
            int requiredLength = surface.TilesCount * 2;
            if (surface.tileFeature != null && surface.tileFeature.Length == requiredLength) return;
            surface.tileFeature = new byte[requiredLength];
            for (int index = 0; index < requiredLength; index++) surface.tileFeature[index] = byte.MaxValue;
        }

        private static void WriteRawFeatureReference(SurfaceLayer surface, int tileId, int featureId)
        {
            int offset = tileId * 2;
            ushort value = (ushort)featureId;
            surface.tileFeature[offset] = (byte)(value & 0xFF);
            surface.tileFeature[offset + 1] = (byte)(value >> 8);
        }

        private static void RecalculateFeatureGeometry(World world, WorldFeature feature, List<int> memberTiles)
        {
            Vector3 sum = Vector3.zero;
            foreach (int tileId in memberTiles)
            {
                Vector2 coordinate = world.grid.Surface.LongLatOf(tileId);
                sum += ToUnitVector(coordinate.x, coordinate.y);
            }
            Vector3 center = sum.sqrMagnitude < 1e-8f
                ? ToUnitVector(world.grid.Surface.LongLatOf(memberTiles[0]).x,
                    world.grid.Surface.LongLatOf(memberTiles[0]).y)
                : sum.normalized;
            feature.drawCenter = center * WorldGrid.PlanetRadius;

            PlanetTile centerTile = new PlanetTile(memberTiles[0], world.grid.Surface);
            float radius = 0f;
            foreach (int tileId in memberTiles)
                radius = Mathf.Max(radius, world.grid.ApproxDistanceInTiles(
                    centerTile, new PlanetTile(tileId, world.grid.Surface)));
            feature.maxDrawSizeInTiles = Mathf.Max(1f, radius * 2f + 1f);
        }

        private static Vector3 ToUnitVector(double longitude, double latitude)
        {
            double lon = longitude * Math.PI / 180d;
            double lat = latitude * Math.PI / 180d;
            double cosLat = Math.Cos(lat);
            return new Vector3((float)(Math.Sin(lon) * cosLat), (float)Math.Sin(lat),
                (float)(-Math.Cos(lon) * cosLat));
        }

        public static void RefreshPendingLabels(World world)
        {
            if (world == null || !ReferenceEquals(world, pendingLabelRefreshWorld)) return;
            try
            {
                WorldFeatures refreshed = new WorldFeatures();
                if (world.features?.features != null)
                    refreshed.features.AddRange(world.features.features);
                world.features = refreshed;
                refreshed.UpdateFeatures();
                pendingLabelRefreshWorld = null;
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory] Could not refresh world feature labels: "
                    + exception.GetBaseException().Message);
            }
        }
    }

    [HarmonyPatch(typeof(WorldInterface), nameof(WorldInterface.WorldInterfaceOnGUI))]
    internal static class EasternZhouWorldFeatureLabelRefreshPatch
    {
        private static void Postfix() => EasternZhouWorldFeatureLayoutLoader.RefreshPendingLabels(Find.World);
    }
}
