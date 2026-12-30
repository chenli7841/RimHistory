using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>Immutable runtime geometry and O(1) cell lookup for a protected settlement.</summary>
    public sealed class ProtectedSettlementArea
    {
        private readonly ProtectedSettlementCellMask mask;

        public string SettlementId { get; }
        public CellRect Bounds { get; }
        public int CellCount => mask.ProtectedCellCount;
        public int MapWidth => mask.Width;
        public int MapHeight => mask.Height;
        public bool IsFailClosed => mask.IsFailClosed;

        internal ProtectedSettlementArea(string settlementId, CellRect bounds, ProtectedSettlementCellMask mask)
        {
            SettlementId = settlementId;
            Bounds = bounds;
            this.mask = mask;
        }

        public bool Contains(IntVec3 cell) => mask.IsProtected(cell);

        public bool Intersects(CellRect rect)
        {
            CellRect clipped = Clip(rect);
            if (clipped.IsEmpty) return false;
            for (int z = clipped.minZ; z <= clipped.maxZ; z++)
            for (int x = clipped.minX; x <= clipped.maxX; x++)
                if (mask.IsProtected(x, z)) return true;
            return false;
        }

        public bool ContainsAll(CellRect rect)
        {
            if (rect.IsEmpty || rect.minX < 0 || rect.minZ < 0
                || rect.maxX >= MapWidth || rect.maxZ >= MapHeight) return false;
            for (int z = rect.minZ; z <= rect.maxZ; z++)
            for (int x = rect.minX; x <= rect.maxX; x++)
                if (!mask.IsProtected(x, z)) return false;
            return true;
        }

        private CellRect Clip(CellRect rect)
        {
            int minX = Math.Max(0, rect.minX);
            int minZ = Math.Max(0, rect.minZ);
            int maxX = Math.Min(MapWidth - 1, rect.maxX);
            int maxZ = Math.Min(MapHeight - 1, rect.maxZ);
            return minX > maxX || minZ > maxZ
                ? CellRect.Empty
                : CellRect.FromLimits(minX, minZ, maxX, maxZ);
        }
    }

    /// <summary>Compact persisted-geometry expansion; lookup is a bounds check plus array read.</summary>
    internal sealed class ProtectedSettlementCellMask
    {
        private readonly bool[] protectedCells;
        public int Width { get; }
        public int Height { get; }
        public int ProtectedCellCount { get; }
        public bool IsFailClosed { get; }

        private ProtectedSettlementCellMask(int width, int height, bool[] cells, int count, bool failClosed)
        {
            Width = width;
            Height = height;
            protectedCells = cells;
            ProtectedCellCount = count;
            IsFailClosed = failClosed;
        }

        public bool IsProtected(IntVec3 cell) => IsProtected(cell.x, cell.z);

        public bool IsProtected(int x, int z) =>
            x >= 0 && z >= 0 && x < Width && z < Height && protectedCells[z * Width + x];

        public static ProtectedSettlementArea Build(Map map, CivilianSettlementState state)
        {
            int width = map?.Size.x ?? 0;
            int height = map?.Size.z ?? 0;
            if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue)
                return null;

            SettlementRegionRecord region = state?.Region;
            if (region == null || !region.IsValidForMap(width, height))
            {
                SettlementLog.Error("Settlement region is missing or invalid; settlement area unavailable. "
                    + "SettlementId=" + (state?.SettlementId ?? "<unknown>") + "; Tile="
                    + (state?.TileId ?? -1) + "; Map=" + width + "x" + height + ".");
                return null;
            }

            bool[] cells = new bool[width * height];
            int count = 0;
            CellRect bounds = CellRect.FromLimits(region.MinX, region.MinZ,
                region.MinX + region.Width - 1, region.MinZ + region.Height - 1);
            if (region.Shape == SettlementRegionShape.Rectangle)
            {
                for (int z = region.MinZ; z < region.MinZ + region.Height; z++)
                for (int x = region.MinX; x < region.MinX + region.Width; x++)
                {
                    cells[z * width + x] = true;
                    count++;
                }
            }
            else
            {
                foreach (int index in region.CustomCellIndices)
                {
                    cells[index] = true;
                    count++;
                }
            }
            return new ProtectedSettlementArea(state.SettlementId, bounds,
                new ProtectedSettlementCellMask(width, height, cells, count, false));
        }
    }

    public sealed class MapComponent_ProtectedSettlement : MapComponent
    {
        private List<Thing> identifiedBuildings = new List<Thing>();
        private List<string> identifiedBuildingIds = new List<string>();
        private readonly Dictionary<string, Thing> buildingsById = new Dictionary<string, Thing>();
        public CivilianSettlementState SettlementState { get; private set; }
        public ProtectedSettlementArea ProtectedArea { get; private set; }
        public bool HasProtectedSettlement => ProtectedArea != null;
        public int ProtectedCellCount => ProtectedArea?.CellCount ?? 0;
        public int GameplayCellCount => map.cellIndices.NumGridCells;
        public float ProtectedAreaRatio => map.cellIndices.NumGridCells == 0 ? 0f
            : ProtectedCellCount / (float)map.cellIndices.NumGridCells;

        public MapComponent_ProtectedSettlement(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            RebuildFromWorldRecord();
            if (SettlementState?.VillageProject != null)
            {
                SettlementState.LifecycleState = SettlementLifecycleState.Generated;
                SettlementState.RuntimeState = SettlementRuntimeState.ActiveMap;
            }
            if (SettlementState != null && SettlementState.RuntimeState == SettlementRuntimeState.NeverGenerated
                && SettlementState.LifecycleState == SettlementLifecycleState.Generated)
                SettlementState.RuntimeState = SettlementRuntimeState.ActiveMap;
            // Do not perform a full village housing/reachability scan while a map is being
            // finalized. MapComponentTick will run the normal throttled scan after loading.
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref identifiedBuildings, "dpsIdentifiedBuildings", LookMode.Reference);
            Scribe_Collections.Look(ref identifiedBuildingIds, "dpsIdentifiedBuildingIds", LookMode.Value);
            // Region geometry is owned and saved by the WorldComponent. Rebuild this map-local cache
            // from that authoritative record after load instead of duplicating serialized state.
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                RebuildFromWorldRecord();
                RebuildBuildingIndex();
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            VillageConstructionProject project = SettlementState?.VillageProject;
            if (project == null || !project.Enabled || Find.TickManager == null) return;
            VillageConstructionService.Scan(map);
            if (!project.DiscoveredNoticeSent && Find.TickManager.TicksGame > 0)
            {
                project.DiscoveredNoticeSent = true;
                Messages.Message("此处旧邑需要修缮。请在标记区域内建设住房，并保留公共空地与通行道路。条件满足后，居民将返回。",
                    MessageTypeDefOf.NeutralEvent, false);
            }
        }

        public override void MapComponentDraw()
        {
            base.MapComponentDraw();
            VillageConstructionService.DrawOverlay(map, SettlementState?.VillageProject);
        }

        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();
            VillageConstructionProject project = SettlementState?.VillageProject;
            if (project == null || !project.Enabled) return;
            VillageFoodSupplyService.DrawOverlay(map, SettlementState.SettlementId);
            VillageHousingSubQuestRuntime housing = project.HousingSubQuest;
            Rect panel = new Rect(12f, 110f, 410f, 222f);
            Widgets.DrawMenuSection(panel);
            string status = housing?.Status == VillageHousingSubQuestStatus.Completed ? "已完成"
                : housing?.Status == VillageHousingSubQuestStatus.ClosedIncomplete ? "已结束：部分完成"
                : housing?.Status == VillageHousingSubQuestStatus.ReceivingVillagers ? "村民正在入住"
                : housing?.Activated == true ? "筹备中"
                : project.Status == VillageConstructionStatus.Active ? "村庄已入住"
                : project.Status == VillageConstructionStatus.Arriving ? "居民正在抵达"
                : project.Status == VillageConstructionStatus.ArrivalPending ? "等待居民抵达"
                : project.Status == VillageConstructionStatus.ReadyPending ? "条件稳定确认中"
                : project.Status == VillageConstructionStatus.ConfigurationError ? "配置错误" : "建设中";
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 6f, 360f, 24f), project.DisplayName + " · " + status);
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 30f, 394f, 23f), housing?.Activated == true
                ? "有效住宅 " + housing.ValidHouseCount + "间　有效睡眠位置 "
                    + Math.Min(housing.TotalValidSleepingSlots, housing.TargetPopulation) + "/" + housing.TargetPopulation
                : "合格住宅 " + project.CachedHomeCount + "/" + project.RequiredHomes
                    + "　有效床位 " + project.CachedBedCount + "/" + project.RequiredBeds);
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 53f, 394f, 22f), housing?.Activated == true
                ? "已入住 " + housing.HousedVillagerCount + "/" + housing.TargetPopulation
                    + "　正在入住 " + housing.PendingArrivalCount + "　无住所 " + housing.UnhousedVillagerCount
                : "居民 " + project.CachedResidentCount + "　已分配床位 " + project.CachedAssignedResidentCount
                    + "　暂无床位 " + project.CachedResidentsWithoutBeds);
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 76f, 394f, 22f), housing?.Activated == true
                ? "可分配睡眠位置 " + housing.AvailableSleepingSlots
                : "入口可达 " + (project.CachedReachability ? "通过" : "未通过")
                    + "　公共空地 " + (project.CachedPublicSpaceClear ? "通过" : "被占用")
                    + "　保留区 " + (project.CachedReservedSpaceClear ? "通过" : "被占用"));
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 99f, 394f, 22f),
                "活动区可用 " + project.CachedAvailableActivityAreas + "/" + project.CachedEnabledActivityAreas
                + "　临时休息区 " + (project.CachedTemporaryRestAvailable ? "可用" : "未配置，使用安全位置"));
            string checks = project.Status == VillageConstructionStatus.ConfigurationError
                ? "配置问题：" + (project.ConfigError ?? "村庄配置无效")
                : project.FailureReasons.Count == 0 ? "修缮状态：住房条件正常"
                : "修缮问题：" + string.Join("；", project.FailureReasons.Take(2));
            if (project.Status == VillageConstructionStatus.ReadyPending)
                checks = "稳定确认 " + Mathf.Min(project.StableTicks, project.StableTicksRequired) + "/" + project.StableTicksRequired + " tick";
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 122f, 394f, 38f), checks);
            Widgets.Label(new Rect(panel.x + 8f, panel.y + 160f, 394f, 22f), housing?.Activated == true
                ? "入住房间需完整封闭、至少 " + (VillageHousingSubQuestService.TryGetConfiguration(project, out HistoricalVillageHousingSubQuestDef config)
                    ? config.minimumRoomArea : 6) + " 格且有完整屋顶。"
                : "到达进度 " + project.ResidentsArrived + "/" + project.Population
                    + "　活动区中的站位和容量会按当前行为动态释放。");
            Rect toggle = new Rect(panel.x + 8f, panel.yMax - 29f, 82f, 24f);
            if (Widgets.ButtonText(toggle, VillageConstructionService.VillageOverlayVisible ? "隐藏区域" : "显示区域"))
                VillageConstructionService.VillageOverlayVisible = !VillageConstructionService.VillageOverlayVisible;
            if (Widgets.ButtonText(new Rect(panel.x + 96f, panel.yMax - 29f, 82f, 24f), "立即检查"))
                VillageConstructionService.ForceCheck(map);
            if (Widgets.ButtonText(new Rect(panel.x + 188f, panel.yMax - 29f, 96f, 24f), "定位住房问题"))
            {
                if (project.MaintenanceTargetCellIndex >= 0 && project.MaintenanceTargetCellIndex < map.cellIndices.NumGridCells)
                    Find.CameraDriver.JumpToCurrentMapLoc(map.cellIndices.IndexToCell(project.MaintenanceTargetCellIndex));
            }
            if (Widgets.ButtonText(new Rect(panel.x + 292f, panel.yMax - 29f, 110f, 24f), "定位村庄入口"))
            {
                IntVec3 entry = project.MapCell(map, project.EntranceCell);
                if (entry.InBounds(map)) Find.CameraDriver.JumpToCurrentMapLoc(entry);
            }

            VillageFoodSupplyDef foodDef = VillageFoodSupplyService.ConfigurationFor(SettlementState.SettlementId);
            if (foodDef != null)
            {
                Rect foodPanel = new Rect(12f, panel.yMax + 8f, 410f, 208f);
                Widgets.DrawMenuSection(foodPanel);
                Widgets.Label(new Rect(foodPanel.x + 8f, foodPanel.y + 6f, 394f, 24f), "村民食物供应");
                string foodSummary = VillageFoodSupplyService.Describe(map, SettlementState.SettlementId);
                string[] summaryLines = foodSummary.Split('\n');
                Widgets.Label(new Rect(foodPanel.x + 8f, foodPanel.y + 30f, 394f, 142f),
                    string.Join("\n", summaryLines.Take(6)));
                List<IntVec3> foodCells = VillageFoodSupplyService.GetLocatedCells(map, SettlementState.SettlementId);
                if (Widgets.ButtonText(new Rect(foodPanel.x + 8f, foodPanel.yMax - 30f, 180f, 24f), "定位村民食物供应区"))
                {
                    VillageConstructionService.VillageOverlayVisible = true;
                    if (foodCells.Count > 0) Find.CameraDriver.JumpToCurrentMapLoc(foodCells[foodCells.Count / 2]);
                }
                Widgets.Label(new Rect(foodPanel.x + 196f, foodPanel.yMax - 29f, 206f, 24f), foodCells.Count == 0
                    ? "未配置供应区，村民正常生活" : "供应区域已标出，食物会实际消耗");
            }
        }

        public bool RegisterRegion(CivilianSettlementState state)
        {
            if (state == null || !map.Tile.Valid || (int)map.Tile != state.TileId
                || !state.HasSettlement) return false;
            SettlementState = state;
            ProtectedArea = ProtectedSettlementCellMask.Build(map, state);
            SettlementLog.Debug("Protected area mask rebuilt. SettlementId=" + state.SettlementId
                + "; Tile=" + state.TileId + "; ProtectedCells=" + ProtectedCellCount + ".");
            return ProtectedArea != null;
        }

        public void ClearRegion()
        {
            SettlementState = null;
            ProtectedArea = null;
        }

        public void RegisterSettlementBuilding(Thing building, string buildingId)
        {
            if (!(building is Building) || string.IsNullOrWhiteSpace(buildingId)) return;
            int index = identifiedBuildingIds.IndexOf(buildingId);
            if (index >= 0)
            {
                while (identifiedBuildings.Count <= index) identifiedBuildings.Add(null);
                identifiedBuildings[index] = building;
            }
            else
            {
                identifiedBuildings.Add(building);
                identifiedBuildingIds.Add(buildingId);
            }
            buildingsById[buildingId] = building;
        }

        public Thing GetSettlementBuilding(string buildingId)
        {
            if (buildingsById.TryGetValue(buildingId, out Thing building)
                && building != null && !building.Destroyed) return building;
            return null;
        }

        private void RebuildBuildingIndex()
        {
            buildingsById.Clear();
            identifiedBuildings = identifiedBuildings ?? new List<Thing>();
            identifiedBuildingIds = identifiedBuildingIds ?? new List<string>();
            int count = Math.Min(identifiedBuildings.Count, identifiedBuildingIds.Count);
            for (int i = 0; i < count; i++)
            {
                Thing thing = identifiedBuildings[i];
                string id = identifiedBuildingIds[i];
                if (thing != null && !thing.Destroyed && !string.IsNullOrWhiteSpace(id))
                    buildingsById[id] = thing;
            }
        }

        private void RebuildFromWorldRecord()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return;
            WorldComponent_DynamicPopulation registry = Find.World.GetComponent<WorldComponent_DynamicPopulation>();
            CivilianSettlementState state = registry?.GetByTile((int)map.Tile);
            if (state == null || !state.HasSettlement) return;

            SettlementState = state;
            if (state.VillageProject != null && (state.Region == null || !state.Region.IsValidForMap(map.Size.x, map.Size.z)))
            {
                VillageConstructionProject project = state.VillageProject;
                List<IntVec3> cells = project.MapCells(map, project.ConstructionCells);
                if (cells.Count == 0)
                {
                    project.ConfigError = "建设范围投影到实际地图后为空";
                    project.Status = VillageConstructionStatus.ConfigurationError;
                    return;
                }
                int minX = cells.Min(c => c.x), maxX = cells.Max(c => c.x);
                int minZ = cells.Min(c => c.z), maxZ = cells.Max(c => c.z);
                state.Region = new SettlementRegionRecord
                {
                    MapWidth = map.Size.x, MapHeight = map.Size.z, MinX = minX, MinZ = minZ,
                    Width = maxX - minX + 1, Height = maxZ - minZ + 1,
                    Shape = SettlementRegionShape.CustomMask,
                    CustomCellIndices = cells.Select(map.cellIndices.CellToIndex).Distinct().ToList()
                };
                ResidentGenerationVersionForVillage(state);
            }
            // Only Reserved or Generated states promise a fixed footprint. If that promise exists
            // but its geometry is missing or damaged, report the problem.
            if (state.Region != null || state.LifecycleState == SettlementLifecycleState.Reserved
                || state.LifecycleState == SettlementLifecycleState.Generated)
                RegisterRegion(state);
        }

        private static void ResidentGenerationVersionForVillage(CivilianSettlementState state)
        {
            state.ResidentGenerationVersion = Math.Max(1, state.ResidentGenerationVersion);
            state.Residents = state.Residents ?? new List<CivilianResidentRecord>();
        }
    }

    public static class SettlementRegionService
    {
        public static bool HasSettlement(Map map) => HasProtectedSettlement(map);
        public static bool IsSettlementCell(Map map, IntVec3 cell) => IsProtectedCell(map, cell);
        public static bool IntersectsSettlementArea(Map map, CellRect rect) => IntersectsProtectedArea(map, rect);

        public static bool TryGetSettlementAt(Map map, IntVec3 cell, out CivilianSettlementState settlement)
        {
            settlement = IsSettlementCell(map, cell) ? GetComponent(map)?.SettlementState : null;
            return settlement != null;
        }

        public static bool HasProtectedSettlement(Map map) => GetComponent(map)?.HasProtectedSettlement == true;
        public static bool IsProtectedCell(Map map, IntVec3 cell) => GetComponent(map)?.ProtectedArea?.Contains(cell) == true;
        public static bool IsGameplayCell(Map map, IntVec3 cell) => map != null
            && cell.x >= 0 && cell.z >= 0 && cell.x < map.Size.x && cell.z < map.Size.z
           ;

        public static bool IntersectsProtectedArea(Map map, CellRect rect) =>
            GetComponent(map)?.ProtectedArea?.Intersects(rect) == true;

        public static bool IsEntirelyGameplayArea(Map map, CellRect rect)
        {
            if (map == null || rect.IsEmpty || rect.minX < 0 || rect.minZ < 0
                || rect.maxX >= map.Size.x || rect.maxZ >= map.Size.z) return false;
            return true;
        }

        public static bool TryGetProtectedArea(Map map, out ProtectedSettlementArea area)
        {
            area = GetComponent(map)?.ProtectedArea;
            return area != null;
        }

        public static int ProtectedCellCount(Map map) => GetComponent(map)?.ProtectedCellCount ?? 0;
        public static int GameplayCellCount(Map map) => GetComponent(map)?.GameplayCellCount ?? 0;
        public static float ProtectedAreaRatio(Map map) => GetComponent(map)?.ProtectedAreaRatio ?? 0f;

        private static MapComponent_ProtectedSettlement GetComponent(Map map) =>
            map?.GetComponent<MapComponent_ProtectedSettlement>();
    }
}
