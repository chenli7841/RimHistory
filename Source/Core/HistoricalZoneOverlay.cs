using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;
using RimHistory.Core.DynamicPopulation;

namespace RimHistory.Core
{
    public enum HistoricalZoneOverlayMode { Off, Overview, Focused, Detailed }

    public sealed class HistoricalZoneOverlayDefinition : Def
    {
        public string markerId;
        public string villageProjectArea;
        public string visualCategory = "Generic";
        public string colorOverride;
        public bool showLabel = true;
        public bool showInOverview = true;
        public bool showOnFirstVisit = true;
        public int displayPriority;
        public float fillOpacity = 0.16f;
        public float borderOpacity = 0.9f;
        public string relatedHistoricalEventId;
        public bool enabled = true;

        public string MarkerId => markerId;
        public string Label => label;
        public bool Overview => showInOverview;
        public bool FirstVisit => showOnFirstVisit;
        public int Priority => displayPriority;
        public Color Color
        {
            get
            {
                if (!colorOverride.NullOrEmpty() && ColorUtility.TryParseHtmlString(colorOverride, out Color custom)) return custom;
                switch (visualCategory)
                {
                    case "ResidentialConstruction": return ParseColor("#69B9ED");
                    case "VillageFoodSupply": return ParseColor("#83BD72");
                    case "CeremonyGround": return ParseColor("#E7C35B");
                    case "OfficialPosition": return ParseColor("#B59BDB");
                    case "CrowdPosition": return ParseColor("#D9A0CD");
                    case "GuardPosition": return ParseColor("#D58B82");
                    case "PlayerObservation": return ParseColor("#56C7C5");
                    case "BanquetGround": return ParseColor("#E7A36B");
                    case "BanquetFoodSupply": return ParseColor("#B9CB64");
                    default: return ParseColor("#B5BDC5");
                }
            }
        }

        public override void PostLoad()
        {
            base.PostLoad();
            if (markerId.NullOrEmpty()) Log.Warning("[RimHistory] HZO definition " + defName + " has no Marker ID and will be ignored.");
            if (label.NullOrEmpty()) label = markerId.NullOrEmpty() ? defName : markerId;
            if (!new[] { "ResidentialConstruction", "VillageFoodSupply", "CeremonyGround", "OfficialPosition",
                "CrowdPosition", "GuardPosition", "PlayerObservation", "BanquetGround", "BanquetFoodSupply",
                "RoadPreparation", "RiverCrossing", "DecorationPreparation", "RescueArea", "BurialArea",
                "HistoricalActivity", "Generic" }.Contains(visualCategory))
            {
                Log.Warning("[RimHistory] HZO definition " + defName + " has unknown category '" + visualCategory + "'. Using Generic.");
                visualCategory = "Generic";
            }
            if (!colorOverride.NullOrEmpty() && !ColorUtility.TryParseHtmlString(colorOverride, out Color _))
            {
                Log.Warning("[RimHistory] HZO definition " + defName + " has invalid color override '" + colorOverride + "'.");
                colorOverride = null;
            }
            fillOpacity = Mathf.Clamp(fillOpacity, 0f, 1f);
            borderOpacity = Mathf.Clamp(borderOpacity, 0f, 1f);
        }

        private static Color ParseColor(string html) => ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.gray;
    }

    internal sealed class HistoricalZoneOverlayRuntime
    {
        public HistoricalZoneOverlayDefinition Definition;
        public List<IntVec3> Cells;
        public Mesh Mesh;
        public Mesh BorderMesh;
        public IntVec3 LabelCell;
        public float LastFillAlpha = -1f;
        public float LastBorderAlpha = -1f;
    }

    /// <summary>Map-local, presentation-only rendering for authored historical Zone markers.</summary>
    public sealed class HistoricalZoneOverlayMapComponent : MapComponent
    {
        private static readonly HashSet<string> LoggedMarkerWarnings = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<HistoricalZoneOverlayRuntime> zones = new List<HistoricalZoneOverlayRuntime>();
        private readonly HashSet<string> focusedMarkerIds = new HashSet<string>(StringComparer.Ordinal);
        private HistoricalZoneOverlayMode mode = HistoricalZoneOverlayMode.Off;
        private bool cacheBuilt;
        private bool hasApplicableDefinitions;
        private bool debugShowAllZones;
        private bool debugShowAllPoints;
        private bool restoreFocusAfterTargeting;
        private HistoricalZoneOverlayMode previousTargetingMode;
        private string[] previousTargetingMarkers = Array.Empty<string>();
        private Material overlayMaterial;

        public HistoricalZoneOverlayMapComponent(Map map) : base(map) { }

        public HistoricalZoneOverlayMode Mode => mode;
        public string[] CaptureFocusedMarkerIds() => focusedMarkerIds.ToArray();

        public void InvalidateVillageAreas()
        {
            foreach (HistoricalZoneOverlayRuntime zone in zones)
            {
                if (zone?.Mesh != null) UnityEngine.Object.Destroy(zone.Mesh);
                if (zone?.BorderMesh != null) UnityEngine.Object.Destroy(zone.BorderMesh);
            }
            zones.Clear();
            cacheBuilt = false;
        }

        public void RestoreOverlayState(HistoricalZoneOverlayMode previousMode, IEnumerable<string> previousFocusedMarkerIds)
        {
            focusedMarkerIds.Clear();
            foreach (string id in previousFocusedMarkerIds ?? Enumerable.Empty<string>())
                if (!id.NullOrEmpty()) focusedMarkerIds.Add(id);
            mode = Enum.IsDefined(typeof(HistoricalZoneOverlayMode), previousMode)
                ? previousMode : HistoricalZoneOverlayMode.Off;
        }

        public bool FocusMarkersUntilTargetingEnds(IEnumerable<string> markerIds)
        {
            previousTargetingMode = mode;
            previousTargetingMarkers = CaptureFocusedMarkerIds();
            if (!FocusMarkers(markerIds)) return false;
            restoreFocusAfterTargeting = true;
            return true;
        }

        public bool HasVisibleZones
        {
            get
            {
                EnsureCache();
                return zones.Count > 0;
            }
        }

        // Used by the always-running map button. This is intentionally a cheap
        // eligibility check and must never build cell lists or meshes.
        public bool HasOverlayForMap => hasApplicableDefinitions && (!cacheBuilt || zones.Count > 0);

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            hasApplicableDefinitions = map != null && !map.Disposed && map.Tile.Valid
                && DefDatabase<HistoricalZoneOverlayDefinition>.AllDefsListForReading
                    .Any(item => item != null && item.enabled && IsDefinitionForMap(item, map));
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            RestoreTemporaryFocusIfFinished();
        }

        private void RestoreTemporaryFocusIfFinished()
        {
            if (!restoreFocusAfterTargeting || Find.Targeter?.IsTargeting == true) return;
            RestoreOverlayState(previousTargetingMode, previousTargetingMarkers);
            restoreFocusAfterTargeting = false;
            previousTargetingMarkers = Array.Empty<string>();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref mode, "historicalZoneOverlayMode", HistoricalZoneOverlayMode.Off);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (!Enum.IsDefined(typeof(HistoricalZoneOverlayMode), mode)) mode = HistoricalZoneOverlayMode.Off;
                // Match the vanilla pollution overlay: authored areas are off
                // after loading and only render after the player toggles them.
                mode = HistoricalZoneOverlayMode.Off;
                cacheBuilt = false;
                focusedMarkerIds.Clear();
            }
        }

        public override void MapRemoved()
        {
            ReleaseCache();
            base.MapRemoved();
        }

        public override void MapComponentDraw()
        {
            base.MapComponentDraw();
            if (CanDraw())
            {
                EnsureCache();
                foreach (HistoricalZoneOverlayRuntime zone in VisibleZones())
                {
                    if (zone.Mesh == null) continue;
                    float opacity = mode == HistoricalZoneOverlayMode.Focused ? zone.Definition.fillOpacity * 1.75f
                        : mode == HistoricalZoneOverlayMode.Detailed && zone.Definition.Overview ? zone.Definition.fillOpacity * 0.5f
                        : mode == HistoricalZoneOverlayMode.Detailed ? zone.Definition.fillOpacity * 0.75f : zone.Definition.fillOpacity;
                    float multiplier = Mathf.Clamp(RimHistory.RimHistoryMod.CurrentSettings.HistoricalZoneFillOpacityMultiplier, 0.25f, 2f);
                    UpdateMeshAlpha(zone, opacity, zone.Definition.borderOpacity, multiplier);
                    Graphics.DrawMesh(zone.Mesh, Matrix4x4.identity, GetMaterial(), 0);
                    if (RimHistory.RimHistoryMod.CurrentSettings.ShowHistoricalZoneBorders && zone.BorderMesh != null)
                        Graphics.DrawMesh(zone.BorderMesh, Matrix4x4.identity, GetMaterial(), 0);
                }
            }
            if (map != null && !map.Disposed && Find.CurrentMap == map)
                HistoricalBuildingPlanService.DrawPlacementPreviewOutline(map);
        }

        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            RestoreTemporaryFocusIfFinished();
            if (map == null || map.Disposed || Find.CurrentMap != map) return;
            Camera camera = Find.Camera;
            if (camera == null) return;
            if (CanDraw()) EnsureCache();
            if (CanDraw() && RimHistory.RimHistoryMod.CurrentSettings.ShowHistoricalZoneLabels)
            {
                List<Rect> occupied = new List<Rect>();
                foreach (HistoricalZoneOverlayRuntime zone in VisibleZones().Where(item => item.Definition.showLabel).OrderByDescending(item => item.Definition.Priority))
                {
                    if (Find.CameraDriver != null && Find.CameraDriver.CellSizePixels < 5f
                        && mode != HistoricalZoneOverlayMode.Focused && zone.Definition.Priority < 50) continue;
                    Vector3 screen = camera.WorldToScreenPoint(zone.LabelCell.ToVector3Shifted());
                    if (screen.z <= 0f) continue;
                    float uiScale = Mathf.Max(0.5f, Prefs.UIScale);
                    float x = screen.x / uiScale;
                    float y = (Screen.height - screen.y) / uiScale;
                    float width = Mathf.Clamp(Text.CalcSize(zone.Definition.Label).x + 18f, 96f, 230f);
                    Rect labelRect = new Rect(x - width / 2f, y - 15f, width, 30f);
                    if (!new Rect(0f, 0f, UI.screenWidth, UI.screenHeight).Overlaps(labelRect)
                        || occupied.Any(other => other.Overlaps(labelRect))) continue;
                    occupied.Add(labelRect);
                    Color oldColor = GUI.color;
                    TextAnchor oldAnchor = Text.Anchor;
                    GameFont oldFont = Text.Font;
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    Text.Font = GameFont.Small;
                    Widgets.DrawBoxSolid(labelRect, new Color(0.025f, 0.03f, 0.04f, 0.74f));
                    Widgets.Label(labelRect, zone.Definition.Label);
                    Text.Font = oldFont;
                    Text.Anchor = oldAnchor;
                    GUI.color = oldColor;
                }
            }
            if (debugShowAllPoints) DrawDebugPoints(camera);
        }

        public void ToggleOverview()
        {
            EnsureCache();
            if (!HasVisibleZones) return;
            focusedMarkerIds.Clear();
            mode = mode == HistoricalZoneOverlayMode.Off ? HistoricalZoneOverlayMode.Overview : HistoricalZoneOverlayMode.Off;
        }

        public void ShowDetailed()
        {
            EnsureCache();
            if (!HasVisibleZones) return;
            focusedMarkerIds.Clear();
            mode = HistoricalZoneOverlayMode.Detailed;
        }

        public bool FocusMarkers(IEnumerable<string> markerIds, bool replace = true)
        {
            EnsureCache();
            string[] requested = (markerIds ?? Enumerable.Empty<string>()).Where(id => !id.NullOrEmpty()).Distinct().ToArray();
            string[] available = requested.Where(id => zones.Any(zone => zone.Definition.MarkerId == id)).ToArray();
            if (available.Length == 0) return false;
            if (replace) focusedMarkerIds.Clear();
            foreach (string id in available) focusedMarkerIds.Add(id);
            mode = HistoricalZoneOverlayMode.Focused;
            return true;
        }

        public bool FocusMatchingCells(IEnumerable<IntVec3> cells)
        {
            HashSet<IntVec3> requested = new HashSet<IntVec3>(cells ?? Enumerable.Empty<IntVec3>());
            HistoricalZoneOverlayRuntime match = zones.FirstOrDefault(zone => requested.SetEquals(zone.Cells));
            return match != null && FocusMarkers(new[] { match.Definition.MarkerId });
        }

        public void RebuildCache()
        {
            ReleaseCache();
            EnsureCache();
        }

        public void ShowAllZonesForDebug()
        {
            debugShowAllZones = true;
            RebuildCache();
            mode = HistoricalZoneOverlayMode.Detailed;
        }

        public void ShowAllPointsForDebug()
        {
            debugShowAllPoints = true;
        }

        public string GetStatus()
        {
            EnsureCache();
            return "map=" + map?.uniqueID + ", tile=" + map?.Tile + ", mode=" + mode
                + ", configured=" + DefDatabase<HistoricalZoneOverlayDefinition>.AllDefsListForReading.Count(item => item != null && item.enabled)
                + ", cached=" + zones.Count + ", visible=" + VisibleZones().Count()
                + ", focused=" + string.Join(",", focusedMarkerIds)
                + ", cells=" + zones.Sum(zone => zone.Cells.Count);
        }

        private bool CanDraw() => map != null && !map.Disposed && Find.CurrentMap == map
            && RimHistory.RimHistoryMod.CurrentSettings?.EnableHistoricalZoneOverlay == true
            && mode != HistoricalZoneOverlayMode.Off;

        private IEnumerable<HistoricalZoneOverlayRuntime> VisibleZones()
        {
            IEnumerable<HistoricalZoneOverlayRuntime> visible = zones;
            if (mode == HistoricalZoneOverlayMode.Overview) visible = visible.Where(zone => zone.Definition.Overview);
            else if (mode == HistoricalZoneOverlayMode.Focused) visible = visible.Where(zone => focusedMarkerIds.Contains(zone.Definition.MarkerId));
            return visible.OrderBy(zone => zone.Definition.Priority);
        }

        private void EnsureCache()
        {
            if (cacheBuilt || map == null || map.Disposed || !map.Tile.Valid) return;
            cacheBuilt = true;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouLocalTerrainLayout layout = layouts?.GetLayout((int)map.Tile);
            if (layout == null) return;
            foreach (HistoricalZoneOverlayDefinition definition in DefDatabase<HistoricalZoneOverlayDefinition>.AllDefsListForReading
                .Where(item => item != null && item.enabled && IsDefinitionForMap(item, map)))
            {
                List<IntVec3> cells = null;
                if (definition.villageProjectArea?.StartsWith("Functional:", StringComparison.Ordinal) == true)
                {
                    VillageConstructionProject project = VillageConstructionService.GetProject(map);
                    cells = GetVillageProjectCells(project, definition.villageProjectArea, map);
                    if (cells.Count > 0) AddZoneRuntime(definition, cells);
                    continue;
                }
                EasternZhouBattleMarker marker = layout.Markers?.FirstOrDefault(item => item != null
                    && string.Equals(item.Id, definition.MarkerId, StringComparison.Ordinal));
                if (marker == null)
                {
                    VillageConstructionProject villageProject = VillageConstructionService.GetProject(map);
                    cells = GetVillageProjectCells(villageProject, definition.villageProjectArea, map);
                    if (cells.Count > 0)
                    {
                        AddZoneRuntime(definition, cells);
                        continue;
                    }
                    LogMarkerWarning("missing:" + map.Tile + ":" + definition.MarkerId,
                        "[RimHistory] HZO skipped missing marker '" + definition.MarkerId + "' on tile " + map.Tile + ".");
                    continue;
                }
                if (marker.Shape != "Zone")
                {
                    LogMarkerWarning("shape:" + map.Tile + ":" + marker.Id,
                        "[RimHistory] HZO skipped marker '" + marker.Id + "' on tile " + map.Tile + " because it is " + marker.Shape + ", not Zone.");
                    continue;
                }
                cells = layouts.GetZoneCells(map, marker.Id).Where(cell => cell.InBounds(map)).Distinct().ToList();
                if (cells.Count == 0)
                {
                    LogMarkerWarning("empty:" + map.Tile + ":" + marker.Id,
                        "[RimHistory] HZO skipped empty zone marker '" + marker.Id + "' on tile " + map.Tile + ".");
                    continue;
                }
                AddZoneRuntime(definition, cells);
            }
            if (debugShowAllZones)
            {
                foreach (EasternZhouBattleMarker marker in layout.Markers ?? new List<EasternZhouBattleMarker>())
                {
                    if (marker == null || marker.Shape != "Zone" || zones.Any(zone => zone.Definition.MarkerId == marker.Id)) continue;
                    List<IntVec3> cells = layouts.GetZoneCells(map, marker.Id).Where(cell => cell.InBounds(map)).Distinct().ToList();
                    if (cells.Count == 0) continue;
                    HistoricalZoneOverlayDefinition debugDefinition = new HistoricalZoneOverlayDefinition
                    {
                        defName = "HZO_Debug_" + marker.Id,
                        label = marker.Id,
                        markerId = marker.Id,
                        visualCategory = "Generic",
                        colorOverride = "#FF40D0",
                        showLabel = true,
                        showInOverview = true,
                        displayPriority = 1000
                    };
                    HistoricalZoneOverlayRuntime runtime = new HistoricalZoneOverlayRuntime
                    {
                        Definition = debugDefinition,
                        Cells = cells,
                        LabelCell = FindLabelCell(cells)
                    };
                    runtime.Mesh = BuildMeshes(runtime, out Mesh borderMesh);
                    runtime.BorderMesh = borderMesh;
                    zones.Add(runtime);
                }
            }
        }

        private static List<IntVec3> GetVillageProjectCells(VillageConstructionProject project,
            string areaSource, Map targetMap)
        {
            if (project == null || !project.Enabled || areaSource.NullOrEmpty() || targetMap == null)
                return new List<IntVec3>();
            List<int> source = areaSource == "Construction" ? project.ConstructionCells
                : areaSource == "PublicSpace" ? project.PublicSpaceCells
                : areaSource == "Reserved" ? project.ReservedCells
                : null;
            if (areaSource.StartsWith("Functional:", StringComparison.Ordinal))
                return HistoricalVillageBlueprintService.GetAreaCells(project, targetMap, areaSource.Substring("Functional:".Length));
            return source == null ? new List<IntVec3>()
                : project.MapCells(targetMap, source).Where(cell => cell.InBounds(targetMap)).Distinct().ToList();
        }

        private void AddZoneRuntime(HistoricalZoneOverlayDefinition definition, List<IntVec3> cells)
        {
            if (definition == null || cells == null || cells.Count == 0) return;
            HistoricalZoneOverlayRuntime runtime = new HistoricalZoneOverlayRuntime
            {
                Definition = definition,
                Cells = cells,
                LabelCell = FindLabelCell(cells)
            };
            runtime.Mesh = BuildMeshes(runtime, out Mesh borderMesh);
            runtime.BorderMesh = borderMesh;
            zones.Add(runtime);
        }

        private static bool IsDefinitionForMap(HistoricalZoneOverlayDefinition definition, Map targetMap)
        {
            if (definition == null || targetMap == null || definition.relatedHistoricalEventId.NullOrEmpty()) return true;
            HistoricalEventDef eventDef = DefDatabase<HistoricalEventDef>.GetNamedSilentFail(definition.relatedHistoricalEventId);
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            EasternZhouMapLocation location = eventDef == null || settings?.locations == null ? null
                : settings.locations.FirstOrDefault(item => item != null && item.defName == eventDef.locationId);
            if (location == null) return false;
            int expectedTile = EasternZhouMapLocationPlacer.FindTileForLocation(Find.World, settings, location);
            return expectedTile >= 0 && targetMap.Tile.Valid && (int)targetMap.Tile == expectedTile;
        }

        private static void LogMarkerWarning(string key, string message)
        {
            if (LoggedMarkerWarnings.Add(key)) Log.Warning(message);
        }

        private void DrawDebugPoints(Camera camera)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouLocalTerrainLayout layout = layouts?.GetLayout((int)map.Tile);
            if (layout?.Markers == null) return;
            Color oldColor = GUI.color;
            TextAnchor oldAnchor = Text.Anchor;
            foreach (EasternZhouBattleMarker marker in layout.Markers.Where(item => item != null && item.Shape == "Point"))
            {
                if (!layouts.TryGetPointCell(map, marker.Id, out IntVec3 cell)) continue;
                Vector3 screen = camera.WorldToScreenPoint(cell.ToVector3Shifted());
                if (screen.z <= 0f) continue;
                float scale = Mathf.Max(0.5f, Prefs.UIScale);
                float x = screen.x / scale;
                float y = (Screen.height - screen.y) / scale;
                Rect markerRect = new Rect(x - 5f, y - 5f, 10f, 10f);
                Widgets.DrawBoxSolid(markerRect, new Color(1f, 0.2f, 0.9f, 0.95f));
                Rect labelRect = new Rect(x + 7f, y - 8f, 220f, 24f);
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(labelRect, marker.Id + "  (" + cell.x + ", " + cell.z + ")");
            }
            Text.Anchor = oldAnchor;
            GUI.color = oldColor;
        }

        private static IntVec3 FindLabelCell(List<IntVec3> cells)
        {
            HashSet<IntVec3> remaining = new HashSet<IntVec3>(cells);
            List<IntVec3> largest = cells;
            while (remaining.Count > 0)
            {
                IntVec3 start = remaining.First();
                List<IntVec3> component = new List<IntVec3>();
                Queue<IntVec3> queue = new Queue<IntVec3>();
                remaining.Remove(start);
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    IntVec3 cell = queue.Dequeue();
                    component.Add(cell);
                    IntVec3[] adjacent = { new IntVec3(cell.x - 1, 0, cell.z), new IntVec3(cell.x + 1, 0, cell.z),
                        new IntVec3(cell.x, 0, cell.z - 1), new IntVec3(cell.x, 0, cell.z + 1) };
                    foreach (IntVec3 neighbor in adjacent)
                        if (remaining.Remove(neighbor)) queue.Enqueue(neighbor);
                }
                if (component.Count > largest.Count || ReferenceEquals(largest, cells)) largest = component;
            }
            float x = (float)largest.Average(cell => cell.x);
            float z = (float)largest.Average(cell => cell.z);
            return largest.OrderBy(cell => (cell.x - x) * (cell.x - x) + (cell.z - z) * (cell.z - z)).First();
        }

        private static Mesh BuildMeshes(HistoricalZoneOverlayRuntime zone, out Mesh borderMesh)
        {
            HashSet<IntVec3> set = new HashSet<IntVec3>(zone.Cells);
            List<Vector3> vertices = new List<Vector3>(zone.Cells.Count * 4);
            List<Color32> colors = new List<Color32>(zone.Cells.Count * 4);
            List<int> triangles = new List<int>(zone.Cells.Count * 6);
            List<Vector3> borderVertices = new List<Vector3>();
            List<Color32> borderColors = new List<Color32>();
            List<int> borderTriangles = new List<int>();
            float y = AltitudeLayer.MetaOverlays.AltitudeFor();
            Color32 fill = new Color32((byte)(zone.Definition.Color.r * 255f), (byte)(zone.Definition.Color.g * 255f), (byte)(zone.Definition.Color.b * 255f), 40);
            Color32 border = new Color32(fill.r, fill.g, fill.b, 225);
            float borderWidth = 0.045f;
            foreach (IntVec3 cell in zone.Cells)
            {
                float left = cell.x;
                float right = cell.x + 1f;
                float bottom = cell.z;
                float top = cell.z + 1f;
                AddQuad(vertices, colors, triangles,
                    new Vector3(left, y, bottom), new Vector3(left, y, top),
                    new Vector3(right, y, top), new Vector3(right, y, bottom), fill);
                if (!set.Contains(new IntVec3(cell.x - 1, 0, cell.z)))
                    AddQuad(borderVertices, borderColors, borderTriangles, new Vector3(left, y + 0.01f, bottom), new Vector3(left, y + 0.01f, top), new Vector3(left + borderWidth, y + 0.01f, top), new Vector3(left + borderWidth, y + 0.01f, bottom), border);
                if (!set.Contains(new IntVec3(cell.x + 1, 0, cell.z)))
                    AddQuad(borderVertices, borderColors, borderTriangles, new Vector3(right - borderWidth, y + 0.01f, bottom), new Vector3(right - borderWidth, y + 0.01f, top), new Vector3(right, y + 0.01f, top), new Vector3(right, y + 0.01f, bottom), border);
                if (!set.Contains(new IntVec3(cell.x, 0, cell.z - 1)))
                    AddQuad(borderVertices, borderColors, borderTriangles, new Vector3(left, y + 0.01f, bottom), new Vector3(left, y + 0.01f, bottom + borderWidth), new Vector3(right, y + 0.01f, bottom + borderWidth), new Vector3(right, y + 0.01f, bottom), border);
                if (!set.Contains(new IntVec3(cell.x, 0, cell.z + 1)))
                    AddQuad(borderVertices, borderColors, borderTriangles, new Vector3(left, y + 0.01f, top - borderWidth), new Vector3(left, y + 0.01f, top), new Vector3(right, y + 0.01f, top), new Vector3(right, y + 0.01f, top - borderWidth), border);
            }
            borderMesh = borderVertices.Count > 0 ? CreateMesh("RimHistory HZO border " + zone.Definition.MarkerId, borderVertices, borderColors, borderTriangles) : null;
            return CreateMesh("RimHistory HZO fill " + zone.Definition.MarkerId, vertices, colors, triangles);
        }

        private static Mesh CreateMesh(string name, List<Vector3> vertices, List<Color32> colors, List<int> triangles)
        {
            Mesh mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static void AddQuad(List<Vector3> vertices, List<Color32> colors, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
            triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
        }

        private static void UpdateMeshAlpha(HistoricalZoneOverlayRuntime zone, float opacity, float borderOpacity, float multiplier)
        {
            Mesh mesh = zone?.Mesh;
            if (mesh == null) return;
            float fill = Mathf.Clamp01(opacity * multiplier);
            float border = Mathf.Clamp01(borderOpacity * multiplier);
            if (Mathf.Abs(zone.LastFillAlpha - fill) >= 0.002f)
            {
                zone.LastFillAlpha = fill;
                Color32[] colors = mesh.colors32;
                if (colors != null && colors.Length > 0)
                {
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(fill * 255f), 0, 255);
                    for (int i = 0; i < colors.Length; i++) colors[i].a = alpha;
                    mesh.colors32 = colors;
                }
            }
            if (zone.BorderMesh != null && Mathf.Abs(zone.LastBorderAlpha - border) >= 0.002f)
            {
                zone.LastBorderAlpha = border;
                Color32[] colors = zone.BorderMesh.colors32;
                if (colors != null && colors.Length > 0)
                {
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(border * 255f), 0, 255);
                    for (int i = 0; i < colors.Length; i++) colors[i].a = alpha;
                    zone.BorderMesh.colors32 = colors;
                }
            }
        }

        private Material GetMaterial()
        {
            if (overlayMaterial == null) overlayMaterial = WorldMaterials.VertexColorTransparent;
            return overlayMaterial;
        }

        private void ReleaseCache()
        {
            foreach (HistoricalZoneOverlayRuntime zone in zones)
            {
                if (zone?.Mesh != null) UnityEngine.Object.Destroy(zone.Mesh);
                if (zone?.BorderMesh != null) UnityEngine.Object.Destroy(zone.BorderMesh);
            }
            zones.Clear();
            cacheBuilt = false;
            hasApplicableDefinitions = false;
        }
    }

    [HarmonyPatch(typeof(MapInterface), "MapInterfaceOnGUI_BeforeMainTabs")]
    internal static class HistoricalZoneOverlayButtonPatch
    {
        private static void Postfix()
        {
            Map map = Find.CurrentMap;
            if (map == null || map.Disposed || RimHistory.RimHistoryMod.CurrentSettings?.EnableHistoricalZoneOverlay != true) return;
            HistoricalZoneOverlayMapComponent overlay = map.GetComponent<HistoricalZoneOverlayMapComponent>();
            if (overlay?.HasOverlayForMap != true) return;
            Rect button = new Rect(UI.screenWidth - 312f, UI.screenHeight - 116f, 126f, 30f);
            string state = overlay.Mode == HistoricalZoneOverlayMode.Off ? "关" : overlay.Mode == HistoricalZoneOverlayMode.Detailed ? "详细" : "总览";
            if (Widgets.ButtonText(button, "历史区域：" + state)) overlay.ToggleOverview();
            TooltipHandler.TipRegion(button, "显示或隐藏当前地图中的历史功能区域。区域仅用于查看，不影响建造、寻路或原版区域设置。\n右键可显示全部已配置区域。");
            if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && button.Contains(Event.current.mousePosition))
            {
                overlay.ShowDetailed();
                Event.current.Use();
            }
        }
    }

    internal static class HistoricalZoneOverlayDebugActions
    {
        [DebugAction("RimHistory HZO", "Print historical zone overlay status")]
        public static void PrintStatus()
        {
            Map map = Find.CurrentMap;
            HistoricalZoneOverlayMapComponent overlay = map?.GetComponent<HistoricalZoneOverlayMapComponent>();
            Log.Message("[RimHistory] HZO " + (overlay?.GetStatus() ?? "no current map component"));
        }

        [DebugAction("RimHistory HZO", "Rebuild historical zone overlay cache")]
        public static void RebuildCache() => Find.CurrentMap?.GetComponent<HistoricalZoneOverlayMapComponent>()?.RebuildCache();

        [DebugAction("RimHistory HZO", "Show all configured historical zones")]
        public static void ShowDetailed() => Find.CurrentMap?.GetComponent<HistoricalZoneOverlayMapComponent>()?.ShowDetailed();

        [DebugAction("RimHistory HZO", "Show all zone markers (debug)")]
        public static void ShowAllZones() => Find.CurrentMap?.GetComponent<HistoricalZoneOverlayMapComponent>()?.ShowAllZonesForDebug();

        [DebugAction("RimHistory HZO", "Show all point markers (debug)")]
        public static void ShowAllPoints() => Find.CurrentMap?.GetComponent<HistoricalZoneOverlayMapComponent>()?.ShowAllPointsForDebug();

        [DebugAction("RimHistory HZO", "Validate historical zone overlay markers")]
        public static void Validate()
        {
            Map map = Find.CurrentMap;
            HistoricalZoneOverlayMapComponent overlay = map?.GetComponent<HistoricalZoneOverlayMapComponent>();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            foreach (HistoricalZoneOverlayDefinition definition in DefDatabase<HistoricalZoneOverlayDefinition>.AllDefsListForReading)
            {
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, definition.markerId);
                if (marker == null) Log.Warning("[RimHistory] HZO config " + definition.defName + " is missing marker '" + definition.markerId + "' on tile " + map?.Tile + ".");
                else if (marker.Shape != "Zone") Log.Warning("[RimHistory] HZO config " + definition.defName + " refers to non-Zone marker '" + definition.markerId + "'.");
                else if (layouts.GetZoneCells(map, definition.markerId).Count == 0) Log.Warning("[RimHistory] HZO config " + definition.defName + " has an empty zone marker.");
            }
            Log.Message("[RimHistory] HZO validation: " + (overlay?.GetStatus() ?? "no current map component"));
        }
    }
}
