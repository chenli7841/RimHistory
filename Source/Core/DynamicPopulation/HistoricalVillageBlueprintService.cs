using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>Bridges the placed HBP record to the existing world-level VCS settlement record.</summary>
    public static class HistoricalVillageBlueprintService
    {
        public const string WarmHomePlanDefName = "RH_EnclosedCommunalVillage_16";
        private static readonly HashSet<int> warnedMissingActivityMarker = new HashSet<int>();

        public static bool CanPlace(HistoricalBuildingPlanInstance instance, HistoricalBuildingPlanDef plan, Map map)
        {
            if (instance == null || plan == null || map?.Tile.Valid != true || !plan.isVillageBlueprint) return true;
            if (plan.historicalSiteId.NullOrEmpty() || plan.villageSlotId.NullOrEmpty()) return false;
            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            if (registry == null) return false;
            CivilianSettlementState atTile = registry?.GetByTile((int)map.Tile);
            VillageConstructionProject project = atTile?.VillageProject;
            if (atTile != null && project == null && atTile.GenerationDecision != SettlementGenerationDecision.NoSettlement)
            {
                Messages.Message("该 Tile 已存在另一项聚落记录，不能安全创建标准村庄实例。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (project?.StandardBlueprintRegistered == true && project.BlueprintInstanceId != instance.instanceId)
            {
                Messages.Message("此村庄建设槽位已经登记了暖居合院。请先使用现有蓝图实例继续施工或修复。",
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }
            string id = plan.villageId.NullOrEmpty() ? plan.historicalSiteId + "_" + plan.villageSlotId : plan.villageId;
            if (project != null && !string.Equals(project.VillageId, id, StringComparison.Ordinal))
            {
                Messages.Message("当前 Tile 的村庄记录 ID 与暖居合院建设槽位不匹配，已拒绝放置以保护现有居民记录。",
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }
            CivilianSettlementState elsewhere = registry?.GetBySettlementId(id);
            if (elsewhere != null && elsewhere.TileId != (int)map.Tile)
            {
                Messages.Message("该村庄建设槽位已在另一张地图登记，不能重复放置。", MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return true;
        }

        public static bool RegisterPlaced(HistoricalBuildingPlanInstance instance, HistoricalBuildingPlanDef plan, Map map)
        {
            if (instance == null || plan == null || map == null || !map.Tile.Valid) return false;
            if (plan.historicalSiteId.NullOrEmpty() || plan.villageSlotId.NullOrEmpty())
            {
                Log.Error("[RimHistory][VCS] Village HBP " + plan.defName + " needs historicalSiteId and villageSlotId.");
                return false;
            }

            WorldComponent_DynamicPopulation registry = Find.World?.GetComponent<WorldComponent_DynamicPopulation>();
            if (registry == null) return false;
            CivilianSettlementState state = registry?.GetByTile((int)map.Tile);
            VillageConstructionProject project = state?.VillageProject;
            string stableId = plan.villageId.NullOrEmpty() ? plan.historicalSiteId + "_" + plan.villageSlotId : plan.villageId;
            if (project != null && !string.Equals(project.VillageId, stableId, StringComparison.Ordinal))
            {
                Log.Error("[RimHistory][VCS] Existing village ID '" + project.VillageId
                    + "' conflicts with HBP slot ID '" + stableId + "' on tile " + map.Tile + ".");
                return false;
            }
            if (project == null)
            {
                // This is a map-specific project record, not a new population system. It keeps the existing
                // VCS resident registry and creates only a footprint-bounded project when no editor project exists.
                CivilianSettlementDef normal = DefDatabase<CivilianSettlementDef>.GetNamedSilentFail("HRW_Settlement_Normal");
                if (normal == null)
                {
                    Log.Error("[RimHistory][VCS] Cannot register village blueprint because HRW_Settlement_Normal is missing.");
                    return false;
                }
                project = new VillageConstructionProject
                {
                    VillageId = stableId,
                    DisplayName = plan.label,
                    TemplateWidth = map.Size.x,
                    TemplateHeight = map.Size.z,
                    ConstructionCells = new List<int>(),
                    RequiredHomes = plan.villageFunctionalAreas?.Count(area => area?.areaType == "ResidentialRoom") ?? 4,
                    RequiredBeds = Math.Max(1, plan.targetPopulation),
                    Population = Math.Max(1, plan.targetPopulation),
                    MinRoomArea = 6,
                    BedsPerHome = Math.Max(1, plan.targetPopulation / Math.Max(1,
                        plan.villageFunctionalAreas?.Count(area => area?.areaType == "ResidentialRoom") ?? 4)),
                    StableTicksRequired = 1
                };
                for (int z = 0; z < plan.height; z++)
                for (int x = 0; x < plan.width; x++)
                {
                    IntVec3 cell = HistoricalBuildingPlanService.TransformLocalCell(instance.anchorCell, x, z,
                        plan.width, plan.height, instance.rotation);
                    if (cell.InBounds(map)) project.ConstructionCells.Add((map.Size.z - 1 - cell.z) * map.Size.x + cell.x);
                }
                project.EntranceCell = (map.Size.z - 1 - instance.anchorCell.z) * map.Size.x + instance.anchorCell.x;
                project.Validate();
                state = new CivilianSettlementState
                {
                    SettlementId = stableId,
                    TileId = (int)map.Tile,
                    SettlementDefName = normal.defName,
                    GenerationVersion = 1,
                    GenerationDecision = SettlementGenerationDecision.HasSettlement,
                    LifecycleState = SettlementLifecycleState.Reserved,
                    ResidentCount = project.Population,
                    ResidentGenerationVersion = 1,
                    VillageProject = project
                };
                if (!registry.RegisterVillageProject(state))
                {
                    Log.Error("[RimHistory][VCS] Failed to register placed village HBP " + plan.defName + " on tile " + map.Tile + ".");
                    return false;
                }
            }

            project.HistoricalSiteId = plan.historicalSiteId;
            project.VillageSlotId = plan.villageSlotId;
            project.BlueprintDefName = plan.defName;
            project.BlueprintInstanceId = instance.instanceId;
            project.BlueprintVersion = Math.Max(1, plan.blueprintVersion);
            project.BlueprintOrigin = HistoricalBuildingPlanService.TransformLocalCell(instance.anchorCell, 0, 0,
                plan.width, plan.height, instance.rotation);
            project.BlueprintRotation = instance.rotation;
            project.TargetPopulation = Math.Max(1, plan.targetPopulation);
            project.Population = project.TargetPopulation;
            project.RequiredHomes = Math.Max(1, plan.villageFunctionalAreas?.Count(area => area?.areaType == "ResidentialRoom") ?? 4);
            project.RequiredBeds = project.TargetPopulation;
            project.BedsPerHome = Math.Max(1, (int)Math.Ceiling(project.TargetPopulation / (double)project.RequiredHomes));
            HistoricalVillageBlueprintArea entranceArea = plan.villageFunctionalAreas?.FirstOrDefault(area => area?.areaType == "EntranceArea");
            if (entranceArea != null)
            {
                IntVec3 entrance = HistoricalBuildingPlanService.TransformLocalCell(instance.anchorCell,
                    (entranceArea.minX + entranceArea.maxX) / 2, Math.Min(entranceArea.maxZ, entranceArea.minZ + 1),
                    plan.width, plan.height, instance.rotation);
                if (entrance.InBounds(map)) project.EntranceCell = (map.Size.z - 1 - entrance.z) * map.Size.x + entrance.x;
            }
            project.StandardBlueprintRegistered = true;
            project.VillageState = HistoricalVillageConstructionState.UnderConstruction;
            project.PersistenceState = HistoricalVillagePersistenceState.Loaded;
            if (project.CreatedGameTick < 0) project.CreatedGameTick = Find.TickManager?.TicksGame ?? 0;
            project.FunctionalAreas = BuildAreas(plan, instance, map);
            map.GetComponent<HistoricalZoneOverlayMapComponent>()?.InvalidateVillageAreas();
            IsActivityCell(map, project, instance.anchorCell);
            project.LastCheckTick = -1;
            project.HousingSubQuest ??= new VillageHousingSubQuestRuntime
            {
                SubQuestId = "ZW_Accession_VillageHousing",
                ParentEventId = "HE_ZhengWuGongAccession",
                TargetPopulation = project.TargetPopulation
            };
            Log.Message("[RimHistory][VCS] Registered standard village " + project.VillageId + " at site "
                + project.HistoricalSiteId + ", slot " + project.VillageSlotId + ", tile " + map.Tile
                + ", rotation " + project.BlueprintRotation + ".");
            return true;
        }

        public static void MigrateExistingBlueprint(Map map)
        {
            if (map?.Tile.Valid != true) return;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (project?.StandardBlueprintRegistered == true) return;
            HistoricalBuildingPlanInstance instance = WorldComponent_HistoricalBuildingPlans.Current?.instances
                ?.Where(item => item != null && item.targetTileId == (int)map.Tile
                    && item.state != HistoricalBuildingPlanState.Available && item.state != HistoricalBuildingPlanState.Cancelled
                    && item.state != HistoricalBuildingPlanState.Unavailable)
                .FirstOrDefault(item => DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(item.planDefName)?.isVillageBlueprint == true);
            if (instance == null) return;
            HistoricalBuildingPlanDef plan = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(instance.planDefName);
            if (RegisterPlaced(instance, plan, map))
                Log.Message("[RimHistory][VCS] Migrated village registration from saved HBP instance " + instance.instanceId
                    + " on tile " + map.Tile + ". Existing resident records were retained.");
        }

        private static List<VillageFunctionalAreaRecord> BuildAreas(HistoricalBuildingPlanDef plan,
            HistoricalBuildingPlanInstance instance, Map map)
        {
            var result = new List<VillageFunctionalAreaRecord>();
            foreach (HistoricalVillageBlueprintArea area in plan.villageFunctionalAreas ?? new List<HistoricalVillageBlueprintArea>())
            {
                if (area == null || area.areaId.NullOrEmpty() || area.areaType.NullOrEmpty()) continue;
                var record = new VillageFunctionalAreaRecord { AreaId = area.areaId, AreaType = area.areaType };
                IEnumerable<IntVec2> localCells = area.localCells?.Count > 0
                    ? area.localCells
                    : area.localRectangles?.Count > 0
                        ? area.localRectangles.SelectMany(rect => Enumerable.Range(rect.minZ, rect.maxZ - rect.minZ + 1)
                            .SelectMany(z => Enumerable.Range(rect.minX, rect.maxX - rect.minX + 1).Select(x => new IntVec2(x, z))))
                        : Enumerable.Range(area.minZ, Math.Max(0, area.maxZ - area.minZ + 1))
                            .SelectMany(z => Enumerable.Range(area.minX, Math.Max(0, area.maxX - area.minX + 1)).Select(x => new IntVec2(x, z)));
                foreach (IntVec2 local in localCells.Distinct())
                {
                    IntVec3 cell = HistoricalBuildingPlanService.TransformLocalCell(instance.anchorCell, local.x, local.z,
                        plan.width, plan.height, instance.rotation);
                    if (cell.InBounds(map)) record.CellIndices.Add(map.cellIndices.CellToIndex(cell));
                }
                if (record.CellIndices.Count > 0) result.Add(record);
            }
            return result;
        }

        public static void RefreshState(Map map, VillageConstructionProject project)
        {
            if (map == null || project == null || !project.StandardBlueprintRegistered) return;
            HistoricalBuildingPlanInstance instance = HistoricalBuildingPlanService.Get(project.BlueprintInstanceId);
            if (instance == null || instance.targetTileId != (int)map.Tile || instance.mapUniqueId != map.uniqueID)
            {
                if (project.HasEverActivated) project.VillageState = HistoricalVillageConstructionState.Damaged;
                else project.VillageState = HistoricalVillageConstructionState.UnderConstruction;
                return;
            }
            HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(instance.instanceId);
            project.BlueprintRequiredTotal = progress.requiredTotal;
            project.BlueprintRequiredComplete = progress.requiredComplete;
            project.BlueprintMissingEntries = progress.missingEntries.Take(24).ToList();
            bool complete = instance.currentlyMeetsRequirements && FunctionalRoomsAreValid(map, project, instance);
            if (complete)
            {
                project.VillageState = HistoricalVillageConstructionState.Active;
                project.HasEverActivated = true;
                if (project.ActivatedGameTick < 0) project.ActivatedGameTick = Find.TickManager?.TicksGame ?? 0;
            }
            else project.VillageState = project.HasEverActivated
                ? HistoricalVillageConstructionState.Damaged : HistoricalVillageConstructionState.UnderConstruction;
        }

        private static bool FunctionalRoomsAreValid(Map map, VillageConstructionProject project,
            HistoricalBuildingPlanInstance instance)
        {
            List<VillageFunctionalAreaRecord> homes = project.FunctionalAreas?.Where(area => area?.AreaType == "ResidentialRoom").ToList()
                ?? new List<VillageFunctionalAreaRecord>();
            if (homes.Count < Math.Max(1, project.RequiredHomes)) return false;
            IntVec3 entrance = project.MapCell(map, project.EntranceCell);
            if (!entrance.InBounds(map) || !entrance.Standable(map)) return false;
            HistoricalBuildingPlanDef plan = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(project.BlueprintDefName);
            if (plan == null) return false;
            bool hasUsableExteriorDoor = false;
            foreach (HistoricalBuildingPlanEntrySnapshot doorEntry in instance.layout.Where(entry => entry?.required == true
                && entry.thingDefName == "Door"))
            {
                IntVec3 doorCell = HistoricalBuildingPlanService.TransformLocalCell(instance.anchorCell,
                    doorEntry.x + (plan.width - 1) / 2, doorEntry.z + (plan.height - 1) / 2,
                    plan.width, plan.height, instance.rotation);
                Building_Door door = doorCell.InBounds(map) ? doorCell.GetEdifice(map) as Building_Door : null;
                if (door == null) continue;
                List<IntVec3> sides = GenAdj.CardinalDirections.Select(direction => door.Position + direction)
                    .Where(cell => cell.InBounds(map) && cell.Standable(map)).ToList();
                bool hasIndoorSide = sides.Any(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable)?.PsychologicallyOutdoors == false);
                bool hasOutdoorSide = sides.Any(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable)?.PsychologicallyOutdoors != false);
                if (hasIndoorSide && hasOutdoorSide) { hasUsableExteriorDoor = true; break; }
            }
            if (!hasUsableExteriorDoor) return false;
            foreach (VillageFunctionalAreaRecord area in homes)
            {
                List<IntVec3> cells = GetAreaCells(project, map, area.AreaId);
                if (cells.Count == 0) return false;
                Room room = cells.Select(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable))
                    .FirstOrDefault(candidate => candidate != null && !candidate.PsychologicallyOutdoors);
                if (room == null) return false;
                HashSet<IntVec3> fixedCells = new HashSet<IntVec3>(cells);
                List<IntVec3> actualCells = room.Cells.ToList();
                if (actualCells.Count == 0 || actualCells.Any(cell => !fixedCells.Contains(cell))
                    || actualCells.Any(cell => !map.roofGrid.Roofed(cell))) return false;
                if (!actualCells.Any(cell => map.reachability.CanReach(entrance, cell, PathEndMode.OnCell,
                    TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))) return false;
            }
            List<IntVec3> hallCells = GetAreas(project, map, "CommunalHall");
            Room hall = hallCells.Select(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable))
                .FirstOrDefault(candidate => candidate != null && !candidate.PsychologicallyOutdoors);
            if (hall == null || !hall.Cells.Any(cell => map.reachability.CanReach(entrance, cell, PathEndMode.OnCell,
                TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))) return false;
            return true;
        }

        public static List<IntVec3> GetAreaCells(VillageConstructionProject project, Map map, string areaId)
        {
            VillageFunctionalAreaRecord area = project?.FunctionalAreas?.FirstOrDefault(item => item?.AreaId == areaId);
            if (area?.CellIndices == null || map == null) return new List<IntVec3>();
            return area.CellIndices.Where(index => index >= 0 && index < map.cellIndices.NumGridCells)
                .Select(map.cellIndices.IndexToCell).Where(cell => cell.InBounds(map)).Distinct().ToList();
        }

        public static List<IntVec3> GetAreas(VillageConstructionProject project, Map map, string areaType) =>
            (project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                .Where(item => item?.AreaType == areaType).SelectMany(item => GetAreaCells(project, map, item.AreaId))
                .Distinct().ToList();

        public static List<IntVec3> GetFunctionalAreaCells(string villageId, string areaId, Map map)
        {
            VillageConstructionProject project = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetBySettlementId(villageId)?.VillageProject;
            return GetAreaCells(project, map, areaId);
        }

        public static List<VillageFunctionalAreaRecord> GetFunctionalAreas(string villageId, string areaType)
        {
            VillageConstructionProject project = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetBySettlementId(villageId)?.VillageProject;
            return (project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                .Where(area => area?.AreaType == areaType).ToList();
        }

        public static bool IsCellInsideVillageArea(string villageId, Map map, IntVec3 cell, string areaType)
        {
            VillageConstructionProject project = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetBySettlementId(villageId)?.VillageProject;
            return IsCellInArea(project, map, cell, areaType);
        }

        public static bool TryGetResidentialRoom(VillageConstructionProject project, Map map,
            string areaId, out Room room)
        {
            room = null;
            List<IntVec3> cells = GetAreaCells(project, map, areaId);
            if (cells.Count == 0) return false;
            HashSet<IntVec3> fixedCells = new HashSet<IntVec3>(cells);
            room = cells.Select(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable))
                .FirstOrDefault(candidate => candidate != null && !candidate.PsychologicallyOutdoors
                    && candidate.Cells.All(fixedCells.Contains));
            return room != null;
        }

        public static List<Thing> GetFacilitiesInArea(VillageConstructionProject project, Map map, string areaId)
        {
            return GetAreaCells(project, map, areaId).SelectMany(cell => map.thingGrid.ThingsListAtFast(cell))
                .Where(thing => thing != null && thing.Spawned && !thing.Destroyed).Distinct().ToList();
        }

        public static bool IsCellInArea(VillageConstructionProject project, Map map, IntVec3 cell, string areaType) =>
            cell.InBounds(map) && GetAreas(project, map, areaType).Contains(cell);

        public static bool IsActivityCell(Map map, VillageConstructionProject project, IntVec3 cell)
        {
            if (map == null || project == null || !cell.InBounds(map)) return false;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            string markerId = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(project.BlueprintDefName)?.activityAreaMarkerId;
            if (markerId.NullOrEmpty()) markerId = "zw_village_activity_area";
            List<IntVec3> cells = layouts?.GetZoneCells(map, markerId);
            if (cells != null && cells.Count > 0) return cells.Contains(cell);
            if (warnedMissingActivityMarker.Add((int)map.Tile))
                Log.Warning("[RimHistory][VCS] Village activity Marker '" + markerId + "' is missing on tile "
                    + map.Tile + "; temporarily using zw_village_housing_area. No whole-map fallback is used.");
            cells = layouts?.GetZoneCells(map, "zw_village_housing_area");
            return cells?.Contains(cell) == true;
        }
    }
}
