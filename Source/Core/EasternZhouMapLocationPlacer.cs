using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Places map locations declared in this mod's EasternZhou.xml settings Def.</summary>
    internal static class EasternZhouMapLocationPlacer
    {
        private const string MarkerDefPrefix = "HR_HistoricalLandmark_";
        private const string GenericCityMarkerDef = "HR_MapMarker_City";
        private const string LocalMarkerDef = "RimHistory_EasternZhouMapMarker";
        private const string MarkerInterfaceName = "HistoricalRimWorld.World.IHistoricalMapLocation";
        private static Dictionary<string, EasternZhouMapLocationPresentation> presentations =
            new Dictionary<string, EasternZhouMapLocationPresentation>(StringComparer.Ordinal);

        internal static bool TryGetPresentation(WorldObject worldObject,
            out EasternZhouMapLocationPresentation presentation)
        {
            presentation = null;
            if (worldObject == null || !worldObject.Tile.Valid || worldObject.def == null) return false;
            return presentations.TryGetValue(PresentationKey((int)worldObject.Tile, worldObject.def.defName),
                out presentation);
        }

        public static void Place(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (world?.grid?.Surface == null)
            {
                Log.Warning("[RimHistory] Cannot place XML map locations: world surface is unavailable.");
                return;
            }
            if (settings == null)
            {
                Log.Warning("[RimHistory] Cannot place XML map locations: no settings Def matched scenario '"
                    + (Find.Scenario?.name ?? "<none>") + "'. Check scenarioName in EasternZhou.xml.");
                return;
            }
            if (settings.locations == null || settings.locations.Count == 0)
            {
                Log.Warning("[RimHistory] Settings Def '" + settings.defName + "' has no XML map locations.");
                return;
            }

            AzimuthalEquidistantProjection projection = new AzimuthalEquidistantProjection(
                settings.centerLatitude, settings.centerLongitude);
            int placed = 0;
            HashSet<int> randomizedPassTiles = new HashSet<int>();
            Log.Message("[RimHistory] Reading " + settings.locations.Count + " XML map location(s) from settings Def '"
                + settings.defName + "'.");
            foreach (EasternZhouMapLocation location in settings.locations)
            {
                if (location == null) continue;
                try
                {
                    if (PlaceOne(world, settings, projection, location, randomizedPassTiles)) placed++;
                }
                catch (Exception exception)
                {
                    Log.Warning("[RimHistory] Could not place XML map location " + location.defName + ": "
                        + exception.GetBaseException().Message);
                }
            }
            Log.Message("[RimHistory] Placed " + placed + " XML-defined Eastern Zhou map location(s).");
        }

        private static bool PlaceOne(World world, EasternZhouWorldMapSettingsDef settings,
            AzimuthalEquidistantProjection projection, EasternZhouMapLocation location,
            HashSet<int> randomizedPassTiles)
        {
            var projected = projection.Project(location.latitude, location.longitude);
            var gameCoordinate = projection.Unproject(
                projected.degreeX * settings.scaleFactor, projected.degreeY * settings.scaleFactor);
            int tileId = FindTileForLocation(world, settings, location);
            if (tileId < 0) return false;

            if (location.renderAsMapOverlay)
            {
                if (randomizedPassTiles.Add(tileId))
                    EasternZhouPassSpecialMapElementAssigner.Assign(world, tileId, location.defName,
                        location.randomSpecialMapElementCount);
                Log.Message("[RimHistory] Registered tile overlay '" + location.label
                    + "' at tile " + tileId + ".");
                return true;
            }

            WorldObjectDef markerDef = FindMarkerDef(location);
            if (markerDef == null)
            {
                Log.Warning("[RimHistory] No world object marker is available for landmark " + location.defName + ".");
                return false;
            }

            WorldObject marker = WorldObjectMaker.MakeWorldObject(markerDef);
            if (marker == null) return false;
            string localizedLabel = location.label;
            Faction faction = location.factionDef == null ? null : world.factionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item != null && item.def == location.factionDef);
            if (marker is EasternZhouMapMarker localMarker)
            {
                ConfigureLocalMarker(localMarker, location, localizedLabel, faction);
            }
            else
            {
                Type markerInterface = marker.GetType().GetInterfaces()
                    .FirstOrDefault(item => item.FullName == MarkerInterfaceName);
                if (markerInterface == null)
                {
                    Log.Warning("[RimHistory] Marker " + markerDef.defName + " does not support historical location data.");
                    return false;
                }

                Invoke(marker, "SetHistoricalLabel", localizedLabel);
                Invoke(marker, "SetHistoricalDescription", location.description);
                Invoke(marker, "SetHistoricalLandmark", location.defName);
                Invoke(marker, "SetHistoricalGeoCoordinates", location.latitude, location.longitude,
                    gameCoordinate.historicalLatitude, gameCoordinate.historicalLongitude, settings.scaleFactor);
                marker.SetFaction(faction);
                if (faction != null) Invoke(marker, "SetHistoricalFactionColor", faction.Color);
            }

            marker.Tile = new PlanetTile(tileId, world.grid.Surface);
            WorldObject existing = world.worldObjects.AllWorldObjects.FirstOrDefault(item =>
                item != null && item != marker && item.Tile == marker.Tile && item.def == markerDef);
            if (existing != null)
            {
                if (existing is EasternZhouMapMarker existingLocal)
                    ConfigureLocalMarker(existingLocal, location, localizedLabel, faction);
                existing.SetFaction(faction);
                Log.Message("[RimHistory] Refreshed XML map location '" + location.label
                    + "' on Tile " + tileId + " instead of adding a duplicate.");
                return true;
            }

            world.worldObjects.Add(marker);
            Log.Message("[RimHistory] Added XML map location '" + location.label + "' using "
                + markerDef.defName + " at tile " + tileId + " (projected "
                + gameCoordinate.historicalLatitude.ToString("0.####") + "°, "
                + gameCoordinate.historicalLongitude.ToString("0.####") + "°).");
            return true;
        }

        public static void RestoreExisting(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (world?.grid?.Surface == null || world.worldObjects == null || settings?.locations == null)
                return;

            var expectedByKey = new Dictionary<string, List<EasternZhouMapLocation>>(StringComparer.Ordinal);
            var refreshedPresentations =
                new Dictionary<string, EasternZhouMapLocationPresentation>(StringComparer.Ordinal);
            foreach (EasternZhouMapLocation location in settings.locations)
            {
                if (location == null) continue;
                if (location.renderAsMapOverlay)
                {
                    int overlayTileId = FindTileForLocation(world, settings, location);
                    if (overlayTileId >= 0)
                        EasternZhouPassSpecialMapElementAssigner.Assign(world, overlayTileId,
                            location.defName, location.randomSpecialMapElementCount);
                    continue;
                }
                int tileId = FindTileForLocation(world, settings, location);
                if (tileId < 0) continue;
                WorldObjectDef markerDef = FindMarkerDef(location);
                if (markerDef == null) continue;
                string key = PresentationKey(tileId, markerDef.defName);
                if (!expectedByKey.TryGetValue(key, out List<EasternZhouMapLocation> matches))
                    expectedByKey[key] = matches = new List<EasternZhouMapLocation>();
                matches.Add(location);
                if (!refreshedPresentations.ContainsKey(key))
                {
                    Faction mappedFaction = location.factionDef == null ? null
                        : world.factionManager?.AllFactionsListForReading
                            .FirstOrDefault(item => item != null && item.def == location.factionDef);
                    refreshedPresentations[key] = new EasternZhouMapLocationPresentation(
                        location.label, mappedFaction?.Color);
                }
            }
            presentations = refreshedPresentations;

            var restoredIds = new HashSet<string>(StringComparer.Ordinal);
            int restored = 0;
            foreach (WorldObject worldObject in world.worldObjects.AllWorldObjects.ToList())
            {
                if (worldObject == null || !worldObject.Tile.Valid
                    || worldObject.Tile.Layer != world.grid.Surface)
                    continue;

                EasternZhouMapLocation location = null;
                EasternZhouMapMarker marker = worldObject as EasternZhouMapMarker;
                string savedId = marker?.HistoricalLocationId;
                if (!string.IsNullOrWhiteSpace(savedId))
                    location = settings.locations.FirstOrDefault(item => item?.defName == savedId);

                if (location == null)
                {
                    string key = PresentationKey((int)worldObject.Tile, worldObject.def?.defName);
                    if (expectedByKey.TryGetValue(key, out List<EasternZhouMapLocation> candidates))
                        location = candidates.FirstOrDefault(item => item != null
                            && !restoredIds.Contains(item.defName));
                }
                if (location == null || location.renderAsMapOverlay || !restoredIds.Add(location.defName)) continue;

                Faction faction = location.factionDef == null ? null
                    : world.factionManager?.AllFactionsListForReading
                        .FirstOrDefault(item => item != null && item.def == location.factionDef);
                if (marker != null)
                {
                    ConfigureLocalMarker(marker, location, location.label, faction);
                }
                else
                {
                    RestoreExternalMarker(worldObject, location, settings, faction);
                }
                restored++;
            }
            Log.Message("[RimHistory] Restored XML names, factions, and colors on "
                + restored + " Eastern Zhou map marker(s) after world initialization.");
        }

        private static string PresentationKey(int tileId, string worldObjectDefName) =>
            tileId + "|" + (worldObjectDefName ?? string.Empty);

        private static void ConfigureLocalMarker(EasternZhouMapMarker marker,
            EasternZhouMapLocation location, string label, Faction faction)
        {
            marker.Configure(location.defName, label, location.description, faction?.Color);
            marker.SetFaction(faction);
        }

        private static void RestoreExternalMarker(WorldObject marker,
            EasternZhouMapLocation location, EasternZhouWorldMapSettingsDef settings, Faction faction)
        {
            var projection = new AzimuthalEquidistantProjection(settings.centerLatitude, settings.centerLongitude);
            var projected = projection.Project(location.latitude, location.longitude);
            var gameCoordinate = projection.Unproject(
                projected.degreeX * settings.scaleFactor, projected.degreeY * settings.scaleFactor);
            Invoke(marker, "SetHistoricalLabel", location.label);
            Invoke(marker, "SetHistoricalDescription", location.description);
            Invoke(marker, "SetHistoricalLandmark", location.defName);
            Invoke(marker, "SetHistoricalGeoCoordinates", location.latitude, location.longitude,
                gameCoordinate.historicalLatitude, gameCoordinate.historicalLongitude, settings.scaleFactor);
            if (faction != null) Invoke(marker, "SetHistoricalFactionColor", faction.Color);
            marker.SetFaction(faction);
        }

        internal static int FindTileForLocation(World world, EasternZhouWorldMapSettingsDef settings,
            EasternZhouMapLocation location)
        {
            if (world?.grid?.Surface == null || settings == null || location == null) return -1;
            AzimuthalEquidistantProjection projection = new AzimuthalEquidistantProjection(
                settings.centerLatitude, settings.centerLongitude);
            var projected = projection.Project(location.latitude, location.longitude);
            var gameCoordinate = projection.Unproject(
                projected.degreeX * settings.scaleFactor, projected.degreeY * settings.scaleFactor);
            return FindNearestTile(world, gameCoordinate.historicalLongitude, gameCoordinate.historicalLatitude);
        }

        private static WorldObjectDef FindMarkerDef(EasternZhouMapLocation location)
        {
            if (location.worldObjectDef != null) return location.worldObjectDef;

            string landmarkDefName = location.defName;
            string suffix = landmarkDefName.StartsWith("HR_Landmark_", StringComparison.Ordinal)
                ? landmarkDefName.Substring("HR_Landmark_".Length)
                : landmarkDefName;
            return DefDatabase<WorldObjectDef>.GetNamedSilentFail(MarkerDefPrefix + suffix)
                ?? DefDatabase<WorldObjectDef>.GetNamedSilentFail(GenericCityMarkerDef)
                ?? DefDatabase<WorldObjectDef>.GetNamedSilentFail(LocalMarkerDef);
        }

        private static void Invoke(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            method?.Invoke(target, arguments);
        }

        private static int FindNearestTile(World world, double longitude, double latitude)
        {
            Vector3 target = ToUnitVector(longitude, latitude);
            int nearest = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int tileId = 0; tileId < world.grid.TilesCount; tileId++)
            {
                Vector2 coordinate = world.grid.Surface.LongLatOf(tileId);
                float distance = (ToUnitVector(coordinate.x, coordinate.y) - target).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = tileId;
            }
            return nearest;
        }

        private static Vector3 ToUnitVector(double longitude, double latitude)
        {
            double lon = longitude * Math.PI / 180d;
            double lat = latitude * Math.PI / 180d;
            double cosLat = Math.Cos(lat);
            return new Vector3((float)(Math.Sin(lon) * cosLat), (float)Math.Sin(lat),
                (float)(-Math.Cos(lon) * cosLat));
        }
    }

    internal sealed class EasternZhouMapLocationPresentation
    {
        public readonly string Label;
        public readonly Color? FactionColor;

        public EasternZhouMapLocationPresentation(string label, Color? factionColor)
        {
            Label = label;
            FactionColor = factionColor;
        }
    }

    [HarmonyPatch]
    internal static class EasternZhouMapMarkerLabelPresentationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            EasternZhouWorldObjectGetterTargets.GetStringGetters();

        private static void Postfix(WorldObject __instance, ref string __result)
        {
            if (EasternZhouMapLocationPlacer.TryGetPresentation(__instance,
                    out EasternZhouMapLocationPresentation presentation)
                && !string.IsNullOrWhiteSpace(presentation.Label))
                __result = presentation.Label;
        }
    }

    [HarmonyPatch]
    internal static class EasternZhouMapMarkerColorPresentationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            EasternZhouWorldObjectGetterTargets.GetColorGetters();

        private static void Postfix(WorldObject __instance, ref Color __result)
        {
            if (EasternZhouMapLocationPlacer.TryGetPresentation(__instance,
                    out EasternZhouMapLocationPresentation presentation)
                && presentation.FactionColor.HasValue)
                __result = presentation.FactionColor.Value;
        }
    }

    internal static class EasternZhouWorldObjectGetterTargets
    {
        public static IEnumerable<MethodBase> GetStringGetters() =>
            GetGetters(new[] { nameof(WorldObject.Label), nameof(WorldObject.LabelCap),
                nameof(WorldObject.LabelShort), nameof(WorldObject.LabelShortCap) });

        public static IEnumerable<MethodBase> GetColorGetters() =>
            GetGetters(new[] { nameof(WorldObject.ExpandingIconColor) });

        private static IEnumerable<MethodBase> GetGetters(IEnumerable<string> propertyNames)
        {
            string[] names = propertyNames.ToArray();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types.Where(type => type != null).ToArray();
                }
                catch { continue; }

                foreach (Type type in types)
                {
                    if (type == null || type.IsAbstract || !typeof(WorldObject).IsAssignableFrom(type))
                        continue;
                    foreach (string name in names)
                    {
                        PropertyInfo property = type.GetProperty(name,
                            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        MethodInfo getter = property?.GetGetMethod();
                        if (getter != null && !getter.IsAbstract) yield return getter;
                    }
                }
            }
        }
    }

    /// <summary>Reapplies XML identity after a world is loaded from a new-game save.</summary>
    [HarmonyPatch(typeof(World), "FinalizeInit", new[] { typeof(bool) })]
    internal static class EasternZhouMapMarkerRestorePatch
    {
        private static void Postfix(World __instance)
        {
            if (__instance == null || Find.Scenario == null
                || Find.Scenario.name != "先秦") return;
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            if (settings != null)
            {
                // Map-editor Marker changes must also reach pre-existing saves. Only the
                // local-layout metadata is refreshed here, never the player's live map.
                EasternZhouTerrainEditLoader.RefreshLocalTerrainLayouts(__instance, settings);
                foreach (Map map in Find.Maps ?? new List<Map>())
                    map?.GetComponent<HistoricalZoneOverlayMapComponent>()?.RebuildCache();
                EasternZhouMapLocationPlacer.RestoreExisting(__instance, settings);
            }
        }
    }
}
