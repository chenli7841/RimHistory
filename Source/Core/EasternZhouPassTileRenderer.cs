using HarmonyLib;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Highlights historical passes as gold tiles with a six-pointed star.</summary>
    internal static class EasternZhouPassTileRenderer
    {
        private const float TileSurfaceOffset = 0.06f;
        private const float StarSurfaceOffset = 0.16f;
        private static readonly List<Vector3> tileVertices = new List<Vector3>(8);
        private static readonly Dictionary<int, List<EasternZhouMapLocation>> locationsByTile =
            new Dictionary<int, List<EasternZhouMapLocation>>();
        private static World cachedWorld;
        private static EasternZhouWorldMapSettingsDef cachedSettings;
        private static Mesh overlayMesh;
        private static bool dirty = true;

        public static EasternZhouMapLocation GetPassAtTile(int tileId)
        {
            World world = Find.World;
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            if (!WorldRendererUtility.WorldSelected || world?.grid?.Surface == null || settings == null)
                return null;
            EnsureBuilt(world, settings);
            return locationsByTile.TryGetValue(tileId, out List<EasternZhouMapLocation> locations)
                ? locations.FirstOrDefault() : null;
        }

        public static void Draw()
        {
            World world = Find.World;
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            if (!WorldRendererUtility.WorldSelected || world?.grid?.Surface == null || settings == null) return;

            EnsureBuilt(world, settings);
            if (overlayMesh == null || overlayMesh.vertexCount == 0) return;

            Material material = WorldMaterials.VertexColorTransparent;
            if (material != null)
                Graphics.DrawMesh(overlayMesh, Matrix4x4.identity, material, WorldCameraManager.WorldLayer);
        }

        private static void EnsureBuilt(World world, EasternZhouWorldMapSettingsDef settings)
        {
            if (!ReferenceEquals(world, cachedWorld) || !ReferenceEquals(settings, cachedSettings))
            {
                cachedWorld = world;
                cachedSettings = settings;
                dirty = true;
            }
            if (dirty) Rebuild(world, settings);
        }

        private static void Rebuild(World world, EasternZhouWorldMapSettingsDef settings)
        {
            dirty = false;
            if (overlayMesh != null)
            {
                Object.Destroy(overlayMesh);
                overlayMesh = null;
            }
            locationsByTile.Clear();
            if (world?.grid?.Surface == null || settings?.locations == null) return;

            var projection = new AzimuthalEquidistantProjection(
                settings.centerLatitude, settings.centerLongitude);
            foreach (EasternZhouMapLocation location in settings.locations)
            {
                if (location == null || !location.renderAsMapOverlay) continue;
                try
                {
                    var point = projection.Project(location.latitude, location.longitude);
                    var coordinate = projection.Unproject(
                        point.degreeX * settings.scaleFactor, point.degreeY * settings.scaleFactor);
                    int tileId = FindNearestTile(world, coordinate.historicalLongitude,
                        coordinate.historicalLatitude);
                    if (tileId < 0) continue;
                    if (!locationsByTile.TryGetValue(tileId, out List<EasternZhouMapLocation> tileLocations))
                    {
                        tileLocations = new List<EasternZhouMapLocation>();
                        locationsByTile.Add(tileId, tileLocations);
                    }
                    tileLocations.Add(location);
                }
                catch (System.Exception exception)
                {
                    Log.Warning("[RimHistory] Could not project historical pass '" + location.label
                        + "' for its world tile overlay: " + exception.GetBaseException().Message);
                }
            }

            if (locationsByTile.Count == 0) return;
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Color32> colors = new List<Color32>();
            List<int> triangles = new List<int>();
            Color32 tileColor = new Color32(222, 174, 57, 155);
            Color32 starColor = new Color32(255, 243, 197, 255);

            foreach (int tileId in locationsByTile.Keys)
            {
                tileVertices.Clear();
                world.grid.GetTileVertices(tileId, tileVertices);
                if (tileVertices.Count >= 3)
                    AddTileFill(world, tileId, tileColor, vertices, normals, colors, triangles);
                AddHexagram(world, tileId, starColor, vertices, normals, colors, triangles);
            }

            if (vertices.Count == 0) return;
            overlayMesh = new Mesh
            {
                name = "RimHistory Eastern Zhou Pass Tile Overlays",
                indexFormat = IndexFormat.UInt32
            };
            overlayMesh.SetVertices(vertices);
            overlayMesh.SetNormals(normals);
            overlayMesh.SetColors(colors);
            overlayMesh.SetTriangles(triangles, 0, true);
            Log.Message("[RimHistory] Built gold hexagram overlays for " + locationsByTile.Count + " mountain-pass tile(s).");
        }

        private static void AddTileFill(World world, int tileId, Color32 color,
            List<Vector3> vertices, List<Vector3> normals, List<Color32> colors, List<int> triangles)
        {
            tileVertices.Clear();
            world.grid.GetTileVertices(tileId, tileVertices);
            Vector3 tileCenter = world.grid.GetTileCenter(tileId);
            Vector3 centerNormal = tileCenter.normalized;
            Vector3 center = centerNormal * (tileCenter.magnitude + TileSurfaceOffset);
            int first = vertices.Count;
            vertices.Add(center);
            normals.Add(centerNormal);
            colors.Add(color);
            foreach (Vector3 vertex in tileVertices)
            {
                vertices.Add(vertex.normalized * (vertex.magnitude + TileSurfaceOffset));
                normals.Add(vertex.normalized);
                colors.Add(color);
            }
            for (int index = 0; index < tileVertices.Count; index++)
            {
                int edgeA = first + index + 1;
                int edgeB = first + ((index + 1) % tileVertices.Count) + 1;
                AddDoubleSidedTriangle(first, edgeA, edgeB, triangles);
            }
        }

        private static void AddHexagram(World world, int tileId, Color32 color,
            List<Vector3> vertices, List<Vector3> normals, List<Color32> colors, List<int> triangles)
        {
            Vector3 tileCenter = world.grid.GetTileCenter(tileId);
            Vector3 normal = tileCenter.normalized;
            Vector3 tangentX = Vector3.Cross(Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward,
                normal).normalized;
            Vector3 tangentY = Vector3.Cross(normal, tangentX).normalized;
            Vector3 center = normal * (tileCenter.magnitude + StarSurfaceOffset);
            float outerRadius = WorldGrid.PlanetRadius * 0.003f;
            float innerRadius = outerRadius * 0.42f;
            int first = vertices.Count;
            vertices.Add(center);
            normals.Add(normal);
            colors.Add(color);

            for (int index = 0; index < 12; index++)
            {
                float angle = Mathf.PI * 0.5f + index * Mathf.PI / 6f;
                float radius = index % 2 == 0 ? outerRadius : innerRadius;
                Vector3 point = center + tangentX * (Mathf.Cos(angle) * radius)
                    + tangentY * (Mathf.Sin(angle) * radius);
                vertices.Add(point);
                normals.Add(normal);
                colors.Add(color);
            }
            for (int index = 0; index < 12; index++)
                AddDoubleSidedTriangle(first, first + index + 1,
                    first + ((index + 1) % 12) + 1, triangles);
        }

        private static void AddDoubleSidedTriangle(int a, int b, int c, List<int> triangles)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(b);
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
            double lon = longitude * System.Math.PI / 180d;
            double lat = latitude * System.Math.PI / 180d;
            double cosLat = System.Math.Cos(lat);
            return new Vector3((float)(System.Math.Sin(lon) * cosLat), (float)System.Math.Sin(lat),
                (float)(-System.Math.Cos(lon) * cosLat));
        }
    }

    [HarmonyPatch(typeof(WorldDrawLayerBase), nameof(WorldDrawLayerBase.Render))]
    internal static class EasternZhouPassTileOverlayPatch
    {
        private static void Postfix(WorldDrawLayerBase __instance)
        {
            if (__instance is WorldDrawLayer_Terrain)
                EasternZhouPassTileRenderer.Draw();
        }
    }
}
