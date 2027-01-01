using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageConstructionStatus { Building, ReadyPending, ArrivalPending, Arriving, Active, ConfigurationError }
    public enum VillageHousingSubQuestStatus { Inactive, Preparing, ReceivingVillagers, Completed, ClosedIncomplete }
    public enum HistoricalVillageConstructionState { Unregistered, UnderConstruction, ReadyForActivation, Active, Damaged, Inactive, LegacyVillage }
    public enum HistoricalVillagePersistenceState { Loaded, Unloaded, Dormant, Restoring, Removed }

    public sealed class VillageFunctionalAreaRecord : IExposable
    {
        public string AreaId;
        public string AreaType;
        public List<int> CellIndices = new List<int>();
        public void ExposeData()
        {
            Scribe_Values.Look(ref AreaId, "areaId");
            Scribe_Values.Look(ref AreaType, "areaType");
            Scribe_Collections.Look(ref CellIndices, "cellIndices", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) CellIndices = CellIndices ?? new List<int>();
        }
    }

    public sealed class VillageHousingSubQuestRuntime : IExposable
    {
        public string SubQuestId;
        public string ParentEventId;
        public VillageHousingSubQuestStatus Status = VillageHousingSubQuestStatus.Inactive;
        public bool Activated;
        public bool Completed;
        public bool CompletionNotificationSent;
        public long ActivatedTick = -1;
        public long CompletedTick = -1;
        public long NextHousingScanTick;
        public long NextArrivalTick;
        public int LastArrivalNoticeCount;
        public int TargetPopulation;
        public int ValidHouseCount;
        public int TotalValidSleepingSlots;
        public int AvailableSleepingSlots;
        public int ArrivedVillagerCount;
        public int HousedVillagerCount;
        public int PendingArrivalCount;
        public int UnhousedVillagerCount;
        public List<string> DiagnosticNotes = new List<string>();
        public int FinalHousedVillagerCount = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref SubQuestId, "subQuestId");
            Scribe_Values.Look(ref ParentEventId, "parentEventId");
            Scribe_Values.Look(ref Status, "status", VillageHousingSubQuestStatus.Inactive);
            Scribe_Values.Look(ref Activated, "activated", false);
            Scribe_Values.Look(ref Completed, "completed", false);
            Scribe_Values.Look(ref CompletionNotificationSent, "completionNotificationSent", false);
            Scribe_Values.Look(ref ActivatedTick, "activatedTick", -1L);
            Scribe_Values.Look(ref CompletedTick, "completedTick", -1L);
            Scribe_Values.Look(ref NextHousingScanTick, "nextHousingScanTick", 0L);
            Scribe_Values.Look(ref NextArrivalTick, "nextArrivalTick", 0L);
            Scribe_Values.Look(ref LastArrivalNoticeCount, "lastArrivalNoticeCount", 0);
            Scribe_Values.Look(ref TargetPopulation, "targetPopulation", 0);
            Scribe_Values.Look(ref ValidHouseCount, "validHouseCount", 0);
            Scribe_Values.Look(ref TotalValidSleepingSlots, "totalValidSleepingSlots", 0);
            Scribe_Values.Look(ref AvailableSleepingSlots, "availableSleepingSlots", 0);
            Scribe_Values.Look(ref ArrivedVillagerCount, "arrivedVillagerCount", 0);
            Scribe_Values.Look(ref HousedVillagerCount, "housedVillagerCount", 0);
            Scribe_Values.Look(ref PendingArrivalCount, "pendingArrivalCount", 0);
            Scribe_Values.Look(ref UnhousedVillagerCount, "unhousedVillagerCount", 0);
            Scribe_Collections.Look(ref DiagnosticNotes, "diagnosticNotes", LookMode.Value);
            Scribe_Values.Look(ref FinalHousedVillagerCount, "finalHousedVillagerCount", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) DiagnosticNotes = DiagnosticNotes ?? new List<string>();
        }
    }

    /// <summary>Exported tile-editor geometry plus the small amount of runtime state needed to resume arrival.</summary>
    public sealed class VillageConstructionProject : IExposable
    {
        public string VillageId;
        public string HistoricalSiteId;
        public string VillageSlotId;
        public string BlueprintDefName;
        public string BlueprintInstanceId;
        public int BlueprintVersion = 1;
        public IntVec3 BlueprintOrigin = IntVec3.Invalid;
        public Rot4 BlueprintRotation = Rot4.North;
        public HistoricalVillageConstructionState VillageState = HistoricalVillageConstructionState.Unregistered;
        public HistoricalVillagePersistenceState PersistenceState = HistoricalVillagePersistenceState.Loaded;
        public long CreatedGameTick = -1;
        public long ActivatedGameTick = -1;
        public long LastVisitedGameTick = -1;
        public int SnapshotVersion = 1;
        public bool HasEverActivated;
        public bool StandardBlueprintRegistered;
        public List<VillageFunctionalAreaRecord> FunctionalAreas = new List<VillageFunctionalAreaRecord>();
        public int BlueprintRequiredTotal;
        public int BlueprintRequiredComplete;
        public List<string> BlueprintMissingEntries = new List<string>();
        public string DisplayName;
        public bool Enabled = true;
        public int TemplateWidth;
        public int TemplateHeight;
        public int SchemaVersion = 1;
        public List<int> ConstructionCells = new List<int>();
        public List<int> PublicSpaceCells = new List<int>();
        public List<int> ReservedCells = new List<int>();
        public List<VillageActivityArea> ActivityAreas = new List<VillageActivityArea>();
        public int EntranceCell = -1;
        public int ArrivalHintCell = -1;
        public int RequiredHomes = 6;
        public int RequiredBeds = 20;
        public int MinRoomArea = 12;
        public int BedsPerHome = 4;
        public int Population = 20;
        public int TargetPopulation;
        public int StableTicksRequired = 600;
        public VillageConstructionStatus Status = VillageConstructionStatus.Building;
        public int StableTicks;
        public int ResidentsCreated;
        public int ResidentsArrived;
        public int ArrivalTargetPopulation;
        public bool DiscoveredNoticeSent;
        public bool ReadyNoticeSent;
        public bool ArrivedNoticeSent;
        public int LastHousingShortageNoticeTick = -999999;
        public string LastHousingShortageKey;
        public int CachedHomeCount;
        public int CachedBedCount;
        public int CachedResidentCount;
        public int CachedAssignedResidentCount;
        public int CachedResidentsWithoutBeds;
        public int CachedEnabledActivityAreas;
        public int CachedAvailableActivityAreas;
        public bool CachedTemporaryRestAvailable;
        public int MaintenanceTargetCellIndex = -1;
        public List<int> CachedBedCellIndices = new List<int>();
        public VillageHousingSubQuestRuntime HousingSubQuest;
        public bool CachedReachability;
        public bool CachedPublicSpaceClear;
        public bool CachedReservedSpaceClear;
        public int LastCheckTick = -1;
        public string ConfigError;
        public bool HasExportError;
        public List<string> FailureReasons = new List<string>();

        public void UpdateStaticConfigurationFrom(VillageConstructionProject source)
        {
            if (source == null) return;
            DisplayName = source.DisplayName;
            Enabled = source.Enabled;
            TemplateWidth = source.TemplateWidth;
            TemplateHeight = source.TemplateHeight;
            SchemaVersion = source.SchemaVersion;
            ConstructionCells = new List<int>(source.ConstructionCells ?? new List<int>());
            PublicSpaceCells = new List<int>(source.PublicSpaceCells ?? new List<int>());
            ReservedCells = new List<int>(source.ReservedCells ?? new List<int>());
            ActivityAreas = source.ActivityAreas?.Select(area => area?.Clone()).Where(area => area != null).ToList()
                ?? new List<VillageActivityArea>();
            EntranceCell = source.EntranceCell;
            ArrivalHintCell = source.ArrivalHintCell;
            RequiredHomes = source.RequiredHomes;
            RequiredBeds = source.RequiredBeds;
            MinRoomArea = source.MinRoomArea;
            BedsPerHome = source.BedsPerHome;
            Population = source.Population;
            StableTicksRequired = source.StableTicksRequired;
            ConfigError = source.ConfigError;
            HasExportError = source.HasExportError;
            if (!HasExportError && Status == VillageConstructionStatus.ConfigurationError)
                Status = VillageConstructionStatus.Building;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref HistoricalSiteId, "historicalSiteId");
            Scribe_Values.Look(ref VillageSlotId, "villageSlotId");
            Scribe_Values.Look(ref BlueprintDefName, "blueprintDefName");
            Scribe_Values.Look(ref BlueprintInstanceId, "blueprintInstanceId");
            Scribe_Values.Look(ref BlueprintVersion, "blueprintVersion", 1);
            Scribe_Values.Look(ref BlueprintOrigin, "blueprintOrigin", IntVec3.Invalid);
            Scribe_Values.Look(ref BlueprintRotation, "blueprintRotation", Rot4.North);
            Scribe_Values.Look(ref VillageState, "villageConstructionState", HistoricalVillageConstructionState.Unregistered);
            Scribe_Values.Look(ref PersistenceState, "villagePersistenceState", HistoricalVillagePersistenceState.Loaded);
            Scribe_Values.Look(ref CreatedGameTick, "villageCreatedGameTick", -1L);
            Scribe_Values.Look(ref ActivatedGameTick, "villageActivatedGameTick", -1L);
            Scribe_Values.Look(ref LastVisitedGameTick, "villageLastVisitedGameTick", -1L);
            Scribe_Values.Look(ref SnapshotVersion, "villageSnapshotVersion", 1);
            Scribe_Values.Look(ref HasEverActivated, "villageHasEverActivated", false);
            Scribe_Values.Look(ref StandardBlueprintRegistered, "standardBlueprintRegistered", false);
            Scribe_Collections.Look(ref FunctionalAreas, "villageFunctionalAreas", LookMode.Deep);
            Scribe_Values.Look(ref BlueprintRequiredTotal, "blueprintRequiredTotal", 0);
            Scribe_Values.Look(ref BlueprintRequiredComplete, "blueprintRequiredComplete", 0);
            Scribe_Collections.Look(ref BlueprintMissingEntries, "blueprintMissingEntries", LookMode.Value);
            Scribe_Values.Look(ref DisplayName, "displayName");
            Scribe_Values.Look(ref Enabled, "enabled", true);
            Scribe_Values.Look(ref TemplateWidth, "templateWidth", 0);
            Scribe_Values.Look(ref TemplateHeight, "templateHeight", 0);
            Scribe_Values.Look(ref SchemaVersion, "schemaVersion", 1);
            Scribe_Collections.Look(ref ConstructionCells, "constructionCells", LookMode.Value);
            Scribe_Collections.Look(ref PublicSpaceCells, "publicSpaceCells", LookMode.Value);
            Scribe_Collections.Look(ref ReservedCells, "reservedCells", LookMode.Value);
            Scribe_Collections.Look(ref ActivityAreas, "activityAreas", LookMode.Deep);
            Scribe_Values.Look(ref EntranceCell, "entranceCell", -1);
            Scribe_Values.Look(ref ArrivalHintCell, "arrivalHintCell", -1);
            Scribe_Values.Look(ref RequiredHomes, "requiredHomes", 6);
            Scribe_Values.Look(ref RequiredBeds, "requiredBeds", 20);
            Scribe_Values.Look(ref MinRoomArea, "minRoomArea", 12);
            Scribe_Values.Look(ref BedsPerHome, "bedsPerHome", 4);
            Scribe_Values.Look(ref Population, "population", 20);
            Scribe_Values.Look(ref TargetPopulation, "targetPopulation", 0);
            Scribe_Values.Look(ref StableTicksRequired, "stableTicksRequired", 600);
            Scribe_Values.Look(ref Status, "status", VillageConstructionStatus.Building);
            Scribe_Values.Look(ref StableTicks, "stableTicks", 0);
            Scribe_Values.Look(ref ResidentsCreated, "residentsCreated", 0);
            Scribe_Values.Look(ref ResidentsArrived, "residentsArrived", 0);
            Scribe_Values.Look(ref ArrivalTargetPopulation, "arrivalTargetPopulation", 0);
            Scribe_Values.Look(ref DiscoveredNoticeSent, "discoveredNoticeSent", false);
            Scribe_Values.Look(ref ReadyNoticeSent, "readyNoticeSent", false);
            Scribe_Values.Look(ref ArrivedNoticeSent, "arrivedNoticeSent", false);
            Scribe_Values.Look(ref LastHousingShortageNoticeTick, "lastHousingShortageNoticeTick", -999999);
            Scribe_Values.Look(ref LastHousingShortageKey, "lastHousingShortageKey");
            Scribe_Values.Look(ref CachedHomeCount, "cachedHomeCount", 0);
            Scribe_Values.Look(ref CachedBedCount, "cachedBedCount", 0);
            Scribe_Values.Look(ref CachedResidentCount, "cachedResidentCount", 0);
            Scribe_Values.Look(ref CachedAssignedResidentCount, "cachedAssignedResidentCount", 0);
            Scribe_Values.Look(ref CachedResidentsWithoutBeds, "cachedResidentsWithoutBeds", 0);
            Scribe_Values.Look(ref CachedEnabledActivityAreas, "cachedEnabledActivityAreas", 0);
            Scribe_Values.Look(ref CachedAvailableActivityAreas, "cachedAvailableActivityAreas", 0);
            Scribe_Values.Look(ref CachedTemporaryRestAvailable, "cachedTemporaryRestAvailable", false);
            Scribe_Values.Look(ref MaintenanceTargetCellIndex, "maintenanceTargetCellIndex", -1);
            Scribe_Collections.Look(ref CachedBedCellIndices, "cachedBedCellIndices", LookMode.Value);
            Scribe_Deep.Look(ref HousingSubQuest, "historicalHousingSubQuest");
            Scribe_Values.Look(ref CachedReachability, "cachedReachability", false);
            Scribe_Values.Look(ref CachedPublicSpaceClear, "cachedPublicSpaceClear", false);
            Scribe_Values.Look(ref CachedReservedSpaceClear, "cachedReservedSpaceClear", false);
            Scribe_Values.Look(ref LastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref ConfigError, "configError");
            Scribe_Values.Look(ref HasExportError, "hasExportError", false);
            Scribe_Collections.Look(ref FailureReasons, "failureReasons", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                FunctionalAreas = FunctionalAreas ?? new List<VillageFunctionalAreaRecord>();
                BlueprintMissingEntries = BlueprintMissingEntries ?? new List<string>();
                ConstructionCells = ConstructionCells ?? new List<int>();
                PublicSpaceCells = PublicSpaceCells ?? new List<int>();
                ReservedCells = ReservedCells ?? new List<int>();
            ActivityAreas = ActivityAreas ?? new List<VillageActivityArea>();
                FailureReasons = FailureReasons ?? new List<string>();
                CachedBedCellIndices = CachedBedCellIndices ?? new List<int>();
            }
        }

        public bool Validate()
        {
            if (HasExportError)
            {
                ConfigError = string.IsNullOrEmpty(ConfigError) ? "村庄导出区域数据无效" : ConfigError;
                Status = VillageConstructionStatus.ConfigurationError;
                return false;
            }
            ConfigError = null;
            long cellCount = (long)TemplateWidth * TemplateHeight;
            RepairEntranceCellIfOutsideConstruction(cellCount);
            if (SchemaVersion != 1) ConfigError = "不支持的村庄配置版本 " + SchemaVersion;
            else if (string.IsNullOrWhiteSpace(VillageId)) ConfigError = "村庄 ID 为空";
            else if (TemplateWidth <= 0 || TemplateHeight <= 0 || cellCount > 1000000) ConfigError = "模板地图尺寸无效";
            else if (ConstructionCells == null || ConstructionCells.Count == 0) ConfigError = "建设范围为空";
            else if (ConstructionCells.Any(i => i < 0 || i >= cellCount)) ConfigError = "建设范围坐标超出模板地图";
            else if (EntranceCell < 0 || !ConstructionCells.Contains(EntranceCell)) ConfigError = "入口必须位于建设范围内";
            else if ((PublicSpaceCells ?? new List<int>()).Any(i => i < 0 || i >= cellCount || !ConstructionCells.Contains(i))) ConfigError = "公共空地必须位于建设范围内";
            else if ((ReservedCells ?? new List<int>()).Any(i => i < 0 || i >= cellCount)) ConfigError = "剧情保留区坐标超出模板地图";
            else if (ActivityAreas.Any(area => area == null || !area.IsValid || area.Cells.Any(i => i >= cellCount
                || !ConstructionCells.Contains(i) || (ReservedCells ?? new List<int>()).Contains(i)))) ConfigError = "活动区配置无效或位于建设范围外、剧情保留区内";
            else if (ActivityAreas.Select(area => area.Id).Distinct(StringComparer.Ordinal).Count() != ActivityAreas.Count) ConfigError = "活动区 ID 重复";
            else if (RequiredHomes < 1 || RequiredBeds < 1 || Population < 1 || MinRoomArea < 1
                || BedsPerHome < 1 || StableTicksRequired < 1 || RequiredBeds < Population) ConfigError = "住宅、床位、人口或稳定时间参数无效";
            if (ConfigError != null) Status = VillageConstructionStatus.ConfigurationError;
            return ConfigError == null;
        }

        private void RepairEntranceCellIfOutsideConstruction(long cellCount)
        {
            if (TemplateWidth <= 0 || TemplateHeight <= 0 || cellCount <= 0 || cellCount > int.MaxValue
                || ConstructionCells == null || ConstructionCells.Count == 0
                || (EntranceCell >= 0 && EntranceCell < cellCount && ConstructionCells.Contains(EntranceCell))) return;

            bool oldCellValid = EntranceCell >= 0 && EntranceCell < cellCount;
            int targetX = oldCellValid ? EntranceCell % TemplateWidth : TemplateWidth / 2;
            int targetZ = oldCellValid ? EntranceCell / TemplateWidth : TemplateHeight / 2;
            int repairedCell = ConstructionCells.Where(index => index >= 0 && index < cellCount)
                .OrderBy(index =>
                {
                    int dx = index % TemplateWidth - targetX;
                    int dz = index / TemplateWidth - targetZ;
                    return dx * dx + dz * dz;
                })
                .DefaultIfEmpty(-1)
                .First();
            if (repairedCell < 0) return;

            int previousCell = EntranceCell;
            EntranceCell = repairedCell;
            Log.Message("[RimHistory][VillageHousing] Repaired village entrance cell outside construction area. village="
                + (VillageId ?? "<unknown>") + ", previousCell=" + previousCell + ", newCell=" + repairedCell);
        }

        public List<IntVec3> MapCells(Map map, List<int> source)
        {
            var output = new List<IntVec3>();
            if (map == null || source == null || TemplateWidth <= 0 || TemplateHeight <= 0) return output;
            var unique = new HashSet<int>();
            foreach (int index in source)
            {
                if (index < 0 || index >= TemplateWidth * TemplateHeight || !unique.Add(index)) continue;
                int sx = index % TemplateWidth, sz = index / TemplateWidth;
                int x0 = sx * map.Size.x / TemplateWidth;
                int x1 = Math.Max(x0, ((sx + 1) * map.Size.x - 1) / TemplateWidth);
                int mapTemplateZ = TemplateHeight - 1 - sz;
                int z0 = mapTemplateZ * map.Size.z / TemplateHeight;
                int z1 = Math.Max(z0, ((mapTemplateZ + 1) * map.Size.z - 1) / TemplateHeight);
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++) output.Add(new IntVec3(x, 0, z));
            }
            return output;
        }

        public VillageActivityArea FindActivityArea(string id) =>
            ActivityAreas?.FirstOrDefault(area => area != null && area.Enabled && area.Id == id);

        public IEnumerable<VillageActivityArea> GetActivityAreas(string type) =>
            ActivityAreas?.Where(area => area != null && area.Enabled && area.Type == type && area.Cells?.Count > 0)
                ?? Enumerable.Empty<VillageActivityArea>();

        public IntVec3 MapCell(Map map, int index)
        {
            if (map == null || index < 0 || TemplateWidth <= 0 || TemplateHeight <= 0) return IntVec3.Invalid;
            int x = index % TemplateWidth, z = index / TemplateWidth;
            return new IntVec3(Mathf.Clamp((int)((x + 0.5f) * map.Size.x / TemplateWidth), 0, map.Size.x - 1), 0,
                Mathf.Clamp((int)((TemplateHeight - z - 0.5f) * map.Size.z / TemplateHeight), 0, map.Size.z - 1));
        }
    }

    public sealed class VillageActivityArea : IExposable
    {
        public string Id;
        public string Type;
        public List<int> Cells = new List<int>();
        public int Capacity = 1;
        public bool Enabled = true;
        public bool IsValid => !string.IsNullOrWhiteSpace(Id) && Id.Length <= 80
            && new[] { "Farm", "Workshop", "Public", "TemporaryRest" }.Contains(Type)
            && Cells != null && Cells.Count > 0 && Cells.All(cell => cell >= 0)
            && Cells.Distinct().Count() == Cells.Count && Capacity > 0 && Capacity <= 1000;
        public VillageActivityArea Clone() => new VillageActivityArea
        { Id = Id, Type = Type, Cells = Cells == null ? new List<int>() : new List<int>(Cells), Capacity = Capacity, Enabled = Enabled };
        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Type, "type");
            Scribe_Collections.Look(ref Cells, "cells", LookMode.Value);
            Scribe_Values.Look(ref Capacity, "capacity", 1);
            Scribe_Values.Look(ref Enabled, "enabled", true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) Cells = Cells ?? new List<int>();
        }
    }

    public static class VillageConstructionService
    {
        private static readonly HashSet<string> reportedScanGateStates = new HashSet<string>(StringComparer.Ordinal);
        public const int ScanInterval = 2500;
        private static readonly Color ConstructionColor = new Color(0.95f, 0.72f, 0.2f, 0.9f);
        private static readonly Color PublicColor = new Color(0.25f, 0.85f, 0.45f, 0.9f);
        private static readonly Color ReservedColor = new Color(0.35f, 0.65f, 1f, 0.9f);
        private static readonly ConditionalWeakTable<Map, VillageOverlayCache> overlayCaches =
            new ConditionalWeakTable<Map, VillageOverlayCache>();

        private sealed class VillageOverlayCache
        {
            public VillageConstructionProject Project;
            public List<int> ConstructionSource;
            public List<int> PublicSource;
            public List<int> ReservedSource;
            public List<VillageActivityArea> ActivitySource;
            public int MapWidth;
            public int MapHeight;
            public List<IntVec3> ConstructionCells;
            public List<IntVec3> PublicCells;
            public List<IntVec3> ReservedCells;
            public List<(List<IntVec3> Cells, Color Color)> ActivityCells;
            public IntVec3 Entrance;

            public void Rebuild(Map map, VillageConstructionProject project)
            {
                Project = project;
                ConstructionSource = project.ConstructionCells;
                PublicSource = project.PublicSpaceCells;
                ReservedSource = project.ReservedCells;
                ActivitySource = project.ActivityAreas;
                MapWidth = map.Size.x;
                MapHeight = map.Size.z;
                ConstructionCells = project.MapCells(map, ConstructionSource);
                PublicCells = project.MapCells(map, PublicSource);
                ReservedCells = project.MapCells(map, ReservedSource);
                ActivityCells = new List<(List<IntVec3>, Color)>();
                foreach (VillageActivityArea area in ActivitySource ?? new List<VillageActivityArea>())
                    if (area?.Enabled == true && area.Cells?.Count > 0)
                        ActivityCells.Add((project.MapCells(map, area.Cells), ActivityAreaColor(area.Type)));
                Entrance = project.MapCell(map, project.EntranceCell);
            }

            public bool Matches(Map map, VillageConstructionProject project) =>
                ReferenceEquals(Project, project)
                && ReferenceEquals(ConstructionSource, project.ConstructionCells)
                && ReferenceEquals(PublicSource, project.PublicSpaceCells)
                && ReferenceEquals(ReservedSource, project.ReservedCells)
                && ReferenceEquals(ActivitySource, project.ActivityAreas)
                && MapWidth == map.Size.x && MapHeight == map.Size.z;
        }

        public static bool Register(World world, int tileId, VillageConstructionProject project)
        {
            if (world == null || project == null || tileId < 0 || !project.Validate()) return false;
            WorldComponent_DynamicPopulation registry = world.GetComponent<WorldComponent_DynamicPopulation>();
            if (registry == null) return false;
            CivilianSettlementState state = registry.GetByTile(tileId);
            if (state == null)
            {
                var normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")
                    ?? DefDatabase<CivilianSettlementDef>.AllDefsListForReading.FirstOrDefault();
                if (normal == null) { project.ConfigError = "找不到可复用的村庄类型定义"; return false; }
                state = new CivilianSettlementState
                {
                    SettlementId = project.VillageId,
                    TileId = tileId,
                    SettlementDefName = normal.defName,
                    GenerationVersion = 1,
                    GenerationDecision = SettlementGenerationDecision.HasSettlement,
                    LifecycleState = SettlementLifecycleState.Reserved,
                    ResidentCount = project.Population,
                    ResidentGenerationVersion = 1,
                    VillageProject = project
                };
                return registry.RegisterVillageProject(state);
            }
            if (state.VillageProject != null && !string.Equals(state.VillageProject.VillageId, project.VillageId, StringComparison.Ordinal))
            { project.ConfigError = "此 tile 已有另一个村庄项目"; return false; }
            if (state.VillageProject != null)
            {
                state.VillageProject.UpdateStaticConfigurationFrom(project);
                return true;
            }
            if (state.VillageProject == null && state.GenerationDecision != SettlementGenerationDecision.NoSettlement)
            { project.ConfigError = "此 tile 已有另一个聚落，不能安全覆盖其居民与地图记录"; return false; }
            if (state.VillageProject == null)
            {
                CivilianSettlementDef normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal");
                if (normal == null) { project.ConfigError = "找不到可复用的村庄类型定义"; return false; }
                return registry.RegisterVillageProject(new CivilianSettlementState
                {
                    SettlementId = project.VillageId, TileId = tileId, SettlementDefName = normal.defName,
                    GenerationVersion = 1, GenerationDecision = SettlementGenerationDecision.HasSettlement,
                    LifecycleState = SettlementLifecycleState.Reserved, ResidentCount = project.Population,
                    ResidentGenerationVersion = 1, VillageProject = project
                });
            }
            state.VillageProject = project;
            state.SettlementId = project.VillageId;
            state.ResidentCount = project.Population;
            state.ResidentGenerationVersion = 1;
            if (state.GenerationDecision == SettlementGenerationDecision.NoSettlement)
            {
                state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
                state.GenerationVersion = Math.Max(1, state.GenerationVersion);
                state.LifecycleState = SettlementLifecycleState.Reserved;
                state.SettlementDefName = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")?.defName;
            }
            if (string.IsNullOrEmpty(state.SettlementDefName))
                state.SettlementDefName = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal")?.defName;
            state.GenerationDecision = SettlementGenerationDecision.HasSettlement;
            state.LifecycleState = SettlementLifecycleState.Reserved;
            return true;
        }

        public static VillageConstructionProject GetProject(Map map) => map?.Tile.Valid == true
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile)?.VillageProject : null;

        public static void Scan(Map map, bool force = false)
        {
            VillageConstructionProject project = GetProject(map);
            if (project == null)
            {
                ReportScanGateOnce(map, null, "no-world-project", "World registry returned no project");
                return;
            }
            if (!project.Enabled)
            {
                ReportScanGateOnce(map, project, "disabled", "project.Enabled=false");
                return;
            }
            if (!project.Validate())
            {
                ReportScanGateOnce(map, project, "invalid", "ConfigError=" + (project.ConfigError ?? "<none>"));
                return;
            }
            int now = Find.TickManager?.TicksGame ?? 0;
            int previousCheckTick = project.LastCheckTick;
            bool scanDue = force || now - previousCheckTick >= ScanInterval;
            if (!scanDue)
            {
                ReportScanGateOnce(map, project, "not-due", "tick=" + now + ", previousTick=" + previousCheckTick
                    + ", elapsed=" + (now - previousCheckTick) + ", interval=" + ScanInterval);
                return;
            }

            bool housingProject = VillageHousingSubQuestService.TryGetConfiguration(project, out _);
            Log.Message("[RimHistory][VillageHousing][ScanSchedule] entered map scan; tile=" + (int)map.Tile
                + ", map=" + map.uniqueID + ", tick=" + now + ", previousTick=" + previousCheckTick
                + ", forced=" + force + ", housingProject=" + housingProject
                + ", blueprint=" + project.BlueprintInstanceId);
            long scanStartedAt = VillagePerformanceDiagnostics.Begin();
            try
            {
            // RefreshState validates blueprint requirements and enclosed rooms. Running it
            // every map tick made large communal blueprints repeatedly walk room cells and
            // perform reachability checks, causing periodic frame stalls.
            HistoricalVillageBlueprintService.RefreshState(map, project);
            project.LastCheckTick = now;
            if (VillageHousingSubQuestService.TryGetConfiguration(project, out HistoricalVillageHousingSubQuestDef housingDef))
            {
                VillageHousingSubQuestService.Scan(map, project, housingDef, force);
                return;
            }
            int delta = previousCheckTick < 0 ? 0 : Math.Min(ScanInterval * 4, now - previousCheckTick);
            Evaluate(map, project, delta);
            AssignBeds(map, project);
            RefreshMaintenanceMetrics(map, project);
            if (project.Status == VillageConstructionStatus.ArrivalPending || project.Status == VillageConstructionStatus.Arriving)
                TryAdvanceArrival(map, project);
            }
            finally
            {
                VillagePerformanceDiagnostics.Report("VillageConstructionService.Scan", map, scanStartedAt,
                    "blueprint=" + (project.BlueprintDefName ?? "<none>"));
            }
        }

        private static void ReportScanGateOnce(Map map, VillageConstructionProject project, string state, string details)
        {
            string key = (map?.uniqueID ?? -1) + ":" + (project?.VillageId ?? "<none>") + ":" + state;
            if (!reportedScanGateStates.Add(key)) return;
            Log.Message("[RimHistory][VillageHousing][ScanGate] tile=" + (map?.Tile.Valid == true ? (int)map.Tile : -1)
                + ", map=" + (map?.uniqueID ?? -1) + ", project=" + (project?.VillageId ?? "<none>")
                + ", state=" + state + ", " + details);
        }

        public static void Evaluate(Map map, VillageConstructionProject project, int elapsedTicks)
        {
            int previousHomeCount = project.CachedHomeCount;
            int previousBedCount = project.CachedBedCount;
            var zone = new HashSet<IntVec3>(project.MapCells(map, project.ConstructionCells));
            var publicCells = new HashSet<IntVec3>(project.MapCells(map, project.PublicSpaceCells));
            var reservedCells = new HashSet<IntVec3>(project.MapCells(map, project.ReservedCells));
            var reasons = new List<string>();
            bool publicClear = IsClear(map, publicCells), reservedClear = IsClear(map, reservedCells);
            if (!publicClear) reasons.Add("公共空地被阻挡");
            if (!reservedClear) reasons.Add("剧情保留区被占用");

            IntVec3 entrance = project.MapCell(map, project.EntranceCell);
            bool entranceValid = entrance.InBounds(map) && entrance.Standable(map);
            Room entranceRoom = entranceValid ? RegionAndRoomQuery.RoomAt(entrance, map, RegionType.Set_Passable) : null;
            if (entranceRoom?.PsychologicallyOutdoors == false) entranceValid = false;
            if (!entranceValid) reasons.Add("村庄入口不可站立");
            var bedRooms = new Dictionary<Room, List<Building_Bed>>();
            var roomReasons = new List<string>();
            foreach (Room room in zone.Select(c => RegionAndRoomQuery.RoomAt(c, map, RegionType.Set_Passable))
                .Where(r => r != null).Distinct())
            {
                if (room == null || room.PsychologicallyOutdoors || room.CellCount <= 0) continue;
                List<IntVec3> cells = room.Cells.ToList();
                if (cells.Any(c => !zone.Contains(c))) { roomReasons.Add("房间超出建设范围"); continue; }
                if (cells.Count < project.MinRoomArea) { roomReasons.Add("房间面积不足"); continue; }
                if (cells.Any(c => !map.roofGrid.Roofed(c))) { roomReasons.Add("屋顶不完整"); continue; }
                if (cells.Any(c => publicCells.Contains(c) || reservedCells.Contains(c)))
                { roomReasons.Add("住宅占用公共空地或剧情保留区"); continue; }
                List<Building_Bed> beds = cells.SelectMany(c => map.thingGrid.ThingsListAtFast(c))
                    .OfType<Building_Bed>().Where(b => IsSupportedBed(b, project.VillageId)).Distinct().ToList();
                if (beds.Count == 0) { roomReasons.Add("缺少有效床位"); continue; }
                bool reachable = entranceValid && beds.All(b => map.reachability.CanReach(entrance,
                    b.InteractionCell, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)));
                if (!reachable) { roomReasons.Add("无法从入口到达住宅"); continue; }
                bedRooms[room] = beds;
            }
            int homes = bedRooms.Count;
            int bedsCount = bedRooms.Values.Sum(list => Math.Min(project.BedsPerHome, list.Count));
            if (homes < project.RequiredHomes)
            {
                string reason = roomReasons.FirstOrDefault() ?? "合格住宅数量不足";
                reasons.Add(reason + "（住宅 " + homes + "/" + project.RequiredHomes + "）");
            }
            if (bedsCount < project.RequiredBeds)
                reasons.Add("有效床位不足（" + bedsCount + "/" + project.RequiredBeds + "）");
            project.CachedHomeCount = homes;
            project.CachedBedCount = bedsCount;
            project.CachedBedCellIndices = bedRooms.Values.SelectMany(list => list
                    .OrderBy(bed => map.cellIndices.CellToIndex(bed.Position)).Take(project.BedsPerHome))
                .Select(b => map.cellIndices.CellToIndex(b.Position)).Distinct().ToList();
            project.CachedReachability = entranceValid && homes > 0;
            project.CachedPublicSpaceClear = publicClear;
            project.CachedReservedSpaceClear = reservedClear;
            project.FailureReasons = reasons.Distinct().ToList();
            IntVec3 problemCell = !entranceValid ? entrance
                : !publicClear ? FirstBlockedCell(map, publicCells)
                : !reservedClear ? FirstBlockedCell(map, reservedCells)
                : zone.OrderBy(cell => cell.DistanceToSquared(entrance)).DefaultIfEmpty(IntVec3.Invalid).First();
            project.MaintenanceTargetCellIndex = problemCell.InBounds(map) ? map.cellIndices.CellToIndex(problemCell) : -1;
            bool ready = homes >= project.RequiredHomes && bedsCount >= project.RequiredBeds && entranceValid && publicClear && reservedClear;
            if (project.Status == VillageConstructionStatus.Arriving || project.Status == VillageConstructionStatus.Active)
            {
                int now = Find.TickManager?.TicksGame ?? 0;
                if (!ready)
                {
                    string issueKey = string.Join("|", reasons.Distinct().OrderBy(reason => reason, StringComparer.Ordinal));
                    bool firstIssue = string.IsNullOrEmpty(project.LastHousingShortageKey);
                    bool worsened = homes < previousHomeCount || bedsCount < previousBedCount;
                    bool cooldownElapsed = now - project.LastHousingShortageNoticeTick >= 60000;
                    if (firstIssue || worsened || issueKey != project.LastHousingShortageKey && cooldownElapsed)
                    {
                        project.LastHousingShortageNoticeTick = now;
                        Messages.Message(project.DisplayName + "住房出现修缮问题，居民仍留在村中。", MessageTypeDefOf.NeutralEvent, false);
                    }
                    project.LastHousingShortageKey = issueKey;
                }
                else if (!string.IsNullOrEmpty(project.LastHousingShortageKey))
                {
                    project.LastHousingShortageKey = null;
                    Messages.Message(project.DisplayName + "的住房条件已恢复。", MessageTypeDefOf.PositiveEvent, false);
                }
                return;
            }
            if (!ready)
            {
                project.StableTicks = 0;
                project.Status = VillageConstructionStatus.Building;
                return;
            }
            project.Status = VillageConstructionStatus.ReadyPending;
            project.StableTicks = Math.Min(project.StableTicksRequired, project.StableTicks + Math.Max(0, elapsedTicks));
            if (project.StableTicks < project.StableTicksRequired) return;
            project.Status = project.ResidentsCreated == 0 ? VillageConstructionStatus.ArrivalPending : VillageConstructionStatus.Arriving;
            if (project.ArrivalTargetPopulation <= 0)
                project.ArrivalTargetPopulation = Math.Max(project.Population, project.ResidentsCreated);
            if (!project.ReadyNoticeSent)
            {
                project.ReadyNoticeSent = true;
                Messages.Message(project.DisplayName + "住房已经准备妥当，居民正在返回。", MessageTypeDefOf.PositiveEvent, false);
            }
        }

        private static bool IsSupportedBed(Building_Bed bed, string villageId)
        {
            if (bed == null || bed.Destroyed || !bed.Spawned || bed.def.defName != "Bed"
                || bed.Medical || bed.ForPrisoners || bed.ForSlaves || bed.SleepingSlotsCount != 1
                || bed.HitPoints < bed.MaxHitPoints) return false;
            Pawn occupant = bed.GetCurOccupant(0);
            if (occupant != null && (!CivilianResidentIdentity.TryGetResidentSettlementId(occupant, out string occupantVillage)
                || !string.Equals(occupantVillage, villageId, StringComparison.Ordinal))) return false;
            if (bed.OwnersForReading?.Any(owner => owner?.Faction?.IsPlayer == true) == true) return false;
            return true;
        }

        private static bool IsClear(Map map, HashSet<IntVec3> cells)
        {
            foreach (IntVec3 cell in cells)
            foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
            {
                if (thing is Blueprint || thing is Frame) return false;
                ThingDef def = thing.def;
                if (def == null) continue;
                if (def.passability == Traversability.Impassable) return false;
            }
            return true;
        }

        private static IntVec3 FirstBlockedCell(Map map, HashSet<IntVec3> cells)
        {
            foreach (IntVec3 cell in cells)
                foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
                    if (thing is Blueprint || thing is Frame || thing?.def?.passability == Traversability.Impassable) return cell;
            return IntVec3.Invalid;
        }

        private static void AssignBeds(Map map, VillageConstructionProject project)
        {
            CivilianSettlementState state = GetProjectState(map);
            if (state == null) return;
            var zone = new HashSet<IntVec3>(project.MapCells(map, project.ConstructionCells));
            var validBeds = (project.CachedBedCellIndices ?? new List<int>()).Select(index => index >= 0
                    && index < map.cellIndices.NumGridCells ? map.cellIndices.IndexToCell(index).GetEdifice(map) as Building_Bed : null)
                .Where(b => b != null && IsSupportedBed(b, project.VillageId) && zone.Contains(b.Position)).ToList();
            state.Facilities = state.Facilities ?? new List<SettlementFacilityRecord>();
            Dictionary<string, SettlementFacilityRecord> prior = state.Facilities
                .Where(f => f?.FacilityType == SettlementFacilityType.Bed && !string.IsNullOrEmpty(f.FacilityId))
                .GroupBy(f => f.FacilityId).ToDictionary(g => g.Key, g => g.First());
            state.Facilities.RemoveAll(f => f?.FacilityType == SettlementFacilityType.Bed);
            foreach (Building_Bed bed in validBeds)
                state.Facilities.Add(new SettlementFacilityRecord
                {
                    FacilityId = project.VillageId + "_bed_" + map.cellIndices.CellToIndex(bed.Position),
                    SettlementId = state.SettlementId, FacilityType = SettlementFacilityType.Bed,
                    CellIndex = map.cellIndices.CellToIndex(bed.Position),
                    InteractionCellIndex = map.cellIndices.CellToIndex(bed.InteractionCell),
                    Capacity = 1, ThingDefName = bed.def.defName
                });
            HashSet<string> used = new HashSet<string>();
            foreach (CivilianResidentRecord resident in state.Residents.Where(r => r != null && !r.Dead && !r.Departed))
            {
                bool kept = resident.BedFacilityId != null && prior.TryGetValue(resident.BedFacilityId, out SettlementFacilityRecord old)
                    && state.Facilities.Any(f => f.FacilityId == old.FacilityId) && used.Add(old.FacilityId);
                if (kept) continue;
                resident.BedFacilityId = state.Facilities.Select(f => f.FacilityId).FirstOrDefault(id => id != null && used.Add(id));
            }
        }

        private static void RefreshMaintenanceMetrics(Map map, VillageConstructionProject project)
        {
            CivilianSettlementState state = GetProjectState(map);
            List<CivilianResidentRecord> residents = (state?.Residents ?? new List<CivilianResidentRecord>())
                .Where(record => record != null && !record.Dead && !record.Departed).ToList();
            HashSet<string> validBedIds = new HashSet<string>((state?.Facilities ?? new List<SettlementFacilityRecord>())
                .Where(facility => facility?.FacilityType == SettlementFacilityType.Bed
                    && !string.IsNullOrEmpty(facility.FacilityId)).Select(facility => facility.FacilityId), StringComparer.Ordinal);
            project.CachedResidentCount = residents.Count;
            project.CachedAssignedResidentCount = residents.Count(record => !string.IsNullOrEmpty(record.BedFacilityId)
                && validBedIds.Contains(record.BedFacilityId));
            project.CachedResidentsWithoutBeds = Math.Max(0, project.CachedResidentCount - project.CachedAssignedResidentCount);
            List<VillageActivityArea> enabled = (project.ActivityAreas ?? new List<VillageActivityArea>())
                .Where(area => area?.Enabled == true && area.Cells?.Count > 0).ToList();
            project.CachedEnabledActivityAreas = enabled.Count;
            HashSet<IntVec3> reserved = new HashSet<IntVec3>(project.MapCells(map, project.ReservedCells));
            project.CachedAvailableActivityAreas = enabled.Where(area => area.Type != "TemporaryRest")
                .Count(area => project.MapCells(map, area.Cells).Any(cell => cell.Standable(map)
                    && SettlementRegionService.IsProtectedCell(map, cell) && !reserved.Contains(cell)
                    && !map.thingGrid.ThingsListAtFast(cell).Any(thing => thing.def == ThingDefOf.Fire)
                    && CivilianLife.DangerAt(map, cell) != CivilianDanger.Emergency));
            project.CachedTemporaryRestAvailable = enabled.Where(area => area.Type == "TemporaryRest")
                .SelectMany(area => project.MapCells(map, area.Cells)).Any(cell => cell.Standable(map)
                    && SettlementRegionService.IsProtectedCell(map, cell) && !reserved.Contains(cell)
                    && !map.thingGrid.ThingsListAtFast(cell).Any(thing => thing.def == ThingDefOf.Fire)
                    && CivilianLife.DangerAt(map, cell) != CivilianDanger.Emergency);
        }

        private static void TryAdvanceArrival(Map map, VillageConstructionProject project)
        {
            CivilianSettlementState state = GetProjectState(map);
            if (state == null) return;
            Faction faction = CivilianFactionService.GetCivilianFaction();
            CivilianDemographyDef demography = DefDatabase<CivilianDemographyDef>.GetNamedSilentFail("HRW_DefaultCivilianDemography");
            if (faction == null || demography?.Usable != true) return;
            var cells = project.MapCells(map, project.ConstructionCells);
            IntVec3 entry = project.MapCell(map, project.EntranceCell);
            if (!entry.InBounds(map)) return;
            IntVec3 hint = project.MapCell(map, project.ArrivalHintCell);
            var perimeter = new List<IntVec3>();
            for (int x = 0; x < map.Size.x; x++)
            {
                perimeter.Add(new IntVec3(x, 0, 0));
                if (map.Size.z > 1) perimeter.Add(new IntVec3(x, 0, map.Size.z - 1));
            }
            for (int z = 1; z < map.Size.z - 1; z++)
            {
                perimeter.Add(new IntVec3(0, 0, z));
                if (map.Size.x > 1) perimeter.Add(new IntVec3(map.Size.x - 1, 0, z));
            }
            var fireCells = map.listerThings.ThingsOfDef(ThingDefOf.Fire).Select(f => f.Position).ToList();
            var edgeCells = perimeter.Where(c => c.Standable(map) && c.GetFirstPawn(map) == null && c.GetEdifice(map) == null
                && !fireCells.Any(f => f.DistanceToSquared(c) < 100)
                && map.reachability.CanReach(entry, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))
                && !map.mapPawns.AllPawnsSpawned.Any(p => p.Faction?.HostileTo(faction) == true && p.Position.DistanceToSquared(c) < 400))
                .OrderBy(c => hint.IsValid ? c.DistanceToSquared(hint) : c.DistanceToSquared(entry)).ToList();
            if (edgeCells.Count == 0)
            {
                project.Status = VillageConstructionStatus.ArrivalPending;
                project.FailureReasons = new List<string> { "找不到安全且可通行的地图边缘抵达点，系统会稍后重试" };
                return;
            }
            project.Status = VillageConstructionStatus.Arriving;
            if (project.ArrivalTargetPopulation <= 0)
                project.ArrivalTargetPopulation = Math.Max(project.Population, project.ResidentsCreated);
            int target = Math.Max(project.ArrivalTargetPopulation, project.ResidentsCreated);
            int savedResidents = state.Residents.Count(r => r != null
                && r.ResidentId != null && r.ResidentId.StartsWith(project.VillageId + "_resident_", StringComparison.Ordinal));
            project.ResidentsCreated = Math.Max(project.ResidentsCreated, savedResidents);
            int attempts = 0;
            while (project.ResidentsCreated < target && attempts++ < 2 && edgeCells.Count > 0)
            {
                int n = project.ResidentsCreated;
                int seed = SettlementSeedUtility.CreateSeed(Find.World, state.TileId, "VCS:" + project.VillageId + ":" + n, 1);
                Rand.PushState(seed);
                Pawn pawn = null;
                try
                {
                    int age = Rand.RangeInclusive(18, 45);
                    Gender gender = Rand.Bool ? Gender.Male : Gender.Female;
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(demography.pawnKind, faction,
                        PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                        canGeneratePawnRelations: false, allowAddictions: false, allowPregnant: false,
                        forceNoIdeo: true, forceNoBackstory: true, forceNoGear: true, dontGiveWeapon: true,
                        fixedBiologicalAge: age, fixedChronologicalAge: age, fixedGender: gender));
                    if (pawn == null) break;
                    string name = demography.surnames[Rand.Range(0, demography.surnames.Count)]
                        + demography.givenNames[Rand.Range(0, demography.givenNames.Count)];
                    pawn.Name = new NameSingle(name, false);
                    ThingDef clothing = pawn.DevelopmentalStage == DevelopmentalStage.Child ? demography.childApparel : demography.adultApparel;
                    if (clothing != null && pawn.apparel != null && ApparelUtility.HasPartsToWear(pawn, clothing))
                        pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(clothing,
                            clothing.MadeFromStuff ? GenStuff.DefaultStuffFor(clothing) : null), false);
                    string roleProfile = n % 5 < 2 ? "Farmer" : n % 5 == 2 ? "Craftsman" : "Civilian";
                    string roleName = DefDatabase<CivilianResidentRoleDef>.AllDefsListForReading
                        .FirstOrDefault(r => r.activityProfile == roleProfile)?.defName;
                    var record = new CivilianResidentRecord
                    {
                        SettlementId = state.SettlementId, ResidentId = project.VillageId + "_resident_" + n,
                        Name = name, BiologicalAge = age, AppearanceSeed = seed, Gender = gender,
                        PawnKindDefName = demography.pawnKind.defName, RoleDefName = roleName,
                        SpawnCellIndex = map.cellIndices.CellToIndex(edgeCells[0]), ArrivalInProgress = true
                    };
                    CivilianResidentIdentity.Register(pawn, record);
                    GenSpawn.Spawn(pawn, edgeCells[0], map);
                    if (!pawn.Spawned) break;
                    state.Residents.Add(record);
                    project.ResidentsCreated++;
                    Job gotoEntry = JobMaker.MakeJob(JobDefOf.Goto, entry);
                    pawn.jobs.StartJob(gotoEntry, JobCondition.InterruptForced, null, false, true);
                    edgeCells.RemoveAt(0);
                }
                catch (Exception ex) { Log.Warning("[RimHistory][VCS] Resident arrival paused for " + project.VillageId + ": " + ex.Message); break; }
                finally
                {
                    Rand.PopState();
                    if (pawn != null && !pawn.Spawned && !pawn.Destroyed && Find.WorldPawns?.Contains(pawn) != true)
                        pawn.Destroy(DestroyMode.Vanish);
                }
            }
            project.ResidentsArrived = CivilianResidentGenerator.GetSpawnedResidents(map, project.VillageId)
                .Count(p => !p.Downed && SettlementRegionService.IsProtectedCell(map, p.Position));
            if (project.ResidentsCreated >= target && project.ResidentsArrived >= target)
            {
                project.Status = VillageConstructionStatus.Active;
                if (!project.ArrivedNoticeSent)
                {
                    project.ArrivedNoticeSent = true;
                    Messages.Message(project.DisplayName + "的居民已抵达。", MessageTypeDefOf.PositiveEvent, false);
                }
            }
        }

        private static CivilianSettlementState GetProjectState(Map map) => map?.Tile.Valid == true
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile) : null;

        public static void DrawOverlay(Map map, VillageConstructionProject project)
        {
            if (map == null || project == null || !VillageOverlayVisible) return;
            VillageOverlayCache cache = overlayCaches.GetValue(map, _ => new VillageOverlayCache());
            if (!cache.Matches(map, project)) cache.Rebuild(map, project);
            if (cache.ConstructionCells.Count > 0)
                GenDraw.DrawFieldEdges(cache.ConstructionCells, ConstructionColor, null, null, 1);
            if (cache.PublicCells.Count > 0) GenDraw.DrawFieldEdges(cache.PublicCells, PublicColor, null, null, 1);
            if (cache.ReservedCells.Count > 0) GenDraw.DrawFieldEdges(cache.ReservedCells, ReservedColor, null, null, 1);
            foreach (var activity in cache.ActivityCells)
                if (activity.Cells.Count > 0) GenDraw.DrawFieldEdges(activity.Cells, activity.Color, null, null, 1);
            if (cache.Entrance.InBounds(map)) GenDraw.DrawTargetHighlight(cache.Entrance);
        }

        private static Color ActivityAreaColor(string type)
        {
            switch (type)
            {
                case "Farm": return new Color(0.34f, 0.78f, 0.26f, 0.90f);
                case "Workshop": return new Color(0.94f, 0.54f, 0.17f, 0.90f);
                case "Public": return new Color(0.16f, 0.70f, 0.91f, 0.90f);
                case "TemporaryRest": return new Color(0.68f, 0.47f, 0.88f, 0.90f);
                default: return Color.magenta;
            }
        }

        // HZO renders the same saved village regions through cached meshes. Keep the
        // legacy per-frame field-edge overlay opt-in to avoid drawing thousands of
        // duplicate cell edges while designators are active on large maps.
        public static bool VillageOverlayVisible = false;
        public static void ForceCheck(Map map) => Scan(map, true);
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.TryAssignPawn))]
    internal static class VillageBedAssignmentPatch
    {
        private static bool Prefix(CompAssignableToPawn __instance, Pawn pawn)
        {
            Building_Bed bed = __instance?.parent as Building_Bed;
            if (bed == null || pawn?.Faction?.IsPlayer != true || bed.Map == null) return true;
            if (!IsVillageHousingBed(bed)) return true;
            Messages.Message("这张床由村庄居民使用。", MessageTypeDefOf.RejectInput, false);
            return false;
        }

        internal static bool IsVillageHousingBed(Building_Bed bed)
        {
            if (bed?.Map == null || !bed.Map.Tile.Valid) return false;
            CivilianSettlementState state = VillageConstructionServiceState(bed.Map);
            return state?.VillageProject != null && state.Facilities?.Any(f => f?.FacilityType == SettlementFacilityType.Bed
                && f.CellIndex == bed.Map.cellIndices.CellToIndex(bed.Position)) == true;
        }

        private static CivilianSettlementState VillageConstructionServiceState(Map map) => map.Tile.Valid
            ? Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)map.Tile) : null;
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.ForceAddPawn))]
    internal static class VillageBedForcedAssignmentPatch
    {
        private static bool Prefix(CompAssignableToPawn __instance, Pawn pawn)
        {
            Building_Bed bed = __instance?.parent as Building_Bed;
            if (bed == null || pawn?.Faction?.IsPlayer != true || !VillageBedAssignmentPatch.IsVillageHousingBed(bed)) return true;
            Messages.Message("这张床由村庄居民使用。", MessageTypeDefOf.RejectInput, false);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobGiver_GetRest), "TryGiveJob")]
    internal static class VillageBedRestJobPatch
    {
        private static void Postfix(Pawn pawn, ref Job __result)
        {
            if (pawn?.Faction?.IsPlayer == true && __result?.targetA.Thing is Building_Bed bed
                && VillageBedAssignmentPatch.IsVillageHousingBed(bed)) __result = null;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetBedRestFloatMenuOption))]
    internal static class VillageBedManualRestPatch
    {
        private static bool Prefix(Building_Bed __instance, Pawn myPawn, ref FloatMenuOption __result)
        {
            if (myPawn?.Faction?.IsPlayer != true || !VillageBedAssignmentPatch.IsVillageHousingBed(__instance)) return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.GetInspectString))]
    internal static class VillageBedInspectStringPatch
    {
        private static void Postfix(Thing __instance, ref string __result)
        {
            if (!(__instance is Building_Bed bed) || bed.Map == null || !bed.Map.Tile.Valid) return;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)bed.Map.Tile);
            if (state?.VillageProject == null || state.Facilities?.Any(f => f?.FacilityType == SettlementFacilityType.Bed
                && f.CellIndex == bed.Map.cellIndices.CellToIndex(bed.Position)) != true) return;
            __result = (string.IsNullOrEmpty(__result) ? string.Empty : __result + "\n") + "村庄居民使用的床位";
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill), new Type[] { typeof(DamageInfo?), typeof(Hediff) })]
    internal static class VillageResidentDeathPreventionPatch
    {
        private static bool Prefix(Pawn __instance) => !CivilianResidentIdentity.IsSettlementResident(__instance);
    }

    [HarmonyPatch(typeof(MapParent), nameof(MapParent.ShouldRemoveMapNow))]
    internal static class VillageMapRetentionPatch
    {
        private static void Postfix(MapParent __instance, ref bool __result)
        {
            if (__instance?.HasMap != true || !__instance.Tile.Valid) return;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)__instance.Tile);
            if (state?.VillageProject?.Enabled == true
                && !VillageHousingSubQuestService.TryGetConfiguration(state.VillageProject, out _)) __result = false;
        }
    }

}
