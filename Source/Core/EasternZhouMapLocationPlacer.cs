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
                    EasternZhouPassSpecialMapElementAssigner.Assign(world, tileId, location.defName);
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
                localMarker.Configure(localizedLabel, location.description, faction?.Color);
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
                if (faction != null) Invoke(marker, "SetHistoricalFactionColor", faction.Color);
            }

            marker.Tile = new PlanetTile(tileId, world.grid.Surface);
            world.worldObjects.Add(marker);
            Log.Message("[RimHistory] Added XML map location '" + location.label + "' using "
                + markerDef.defName + " at tile " + tileId + " (projected "
                + gameCoordinate.historicalLatitude.ToString("0.####") + "°, "
                + gameCoordinate.historicalLongitude.ToString("0.####") + "°).");
            return true;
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
}
