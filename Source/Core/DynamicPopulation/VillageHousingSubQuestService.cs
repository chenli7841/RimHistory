using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimHistory.Core;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>
    /// Capacity-driven historical village housing. It uses the existing settlement, resident,
    /// bed-facility and map snapshot records so the subquest cannot create a parallel population.
    /// </summary>
    public static class VillageHousingSubQuestService
    {
        private sealed class SleepingSlot
        {
            public Building_Bed Bed;
            public int SlotIndex;
            public string FacilityId;
            public int CellIndex;
            public string ResidentialAreaId;
            public HistoricalHouseholdType HouseholdType;
        }

        private sealed class ArrivalUnit
        {
            public List<SleepingSlot> Slots = new List<SleepingSlot>();
            public bool MarriedCouple => Slots.Count == 2;
        }

        public static bool TryGetConfiguration(VillageConstructionProject project,
            out HistoricalVillageHousingSubQuestDef definition)
        {
            definition = null;
            if (project == null || string.IsNullOrWhiteSpace(project.VillageId)) return false;
            definition = DefDatabase<HistoricalVillageHousingSubQuestDef>.AllDefsListForReading
                .FirstOrDefault(item => item != null && item.villageId == project.VillageId);
            return definition != null;
        }

        public static VillageConstructionProject ProjectFor(HistoricalEventInstance instance)
        {
            if (instance == null || instance.targetTileId < 0) return null;
            return Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetByTile(instance.targetTileId)?.VillageProject;
        }

        public static HistoricalVillageHousingSubQuestDef ConfigurationFor(HistoricalEventInstance instance)
        {
            if (instance == null) return null;
            VillageConstructionProject project = ProjectFor(instance);
            return DefDatabase<HistoricalVillageHousingSubQuestDef>.AllDefsListForReading
                .FirstOrDefault(definition => definition != null && definition.parentEventId == instance.eventId
                    && (project == null || definition.villageId == project.VillageId));
        }

        public static void Scan(Map map, VillageConstructionProject project,
            HistoricalVillageHousingSubQuestDef definition, bool force = false)
        {
            if (map == null || project == null || definition == null || map.Disposed) return;
            HistoricalEventManager manager = HistoricalEventManager.Current;
            HistoricalEventInstance parent = manager?.GetEvent(definition.parentEventId);
            VillageHousingSubQuestRuntime task = project.HousingSubQuest;

            // Never resurrect an optional task for a parent event that was already completed
            // before this save first acquired the task record.
            if (task == null)
            {
                if (parent == null || parent.state == HistoricalEventState.Completed) return;
                if (parent.state != HistoricalEventState.Scheduled && parent.state != HistoricalEventState.Active) return;
                task = new VillageHousingSubQuestRuntime
                {
                    SubQuestId = definition.defName,
                    ParentEventId = definition.parentEventId,
                    TargetPopulation = definition.targetPopulation,
                    Status = VillageHousingSubQuestStatus.Preparing,
                    Activated = true,
                    ActivatedTick = Find.TickManager?.TicksGame ?? 0,
                    NextHousingScanTick = 0,
                    NextArrivalTick = 0
                };
                CivilianSettlementState knownSettlement = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                    ?.GetByTile((int)map.Tile);
                task.LastArrivalNoticeCount = Math.Min(task.TargetPopulation,
                    ResidentRecords(knownSettlement, project).Count(record => !record.Dead && !record.Departed
                        && (record.HasEverCompletedArrival || !record.ArrivalInProgress)));
                project.HousingSubQuest = task;
                Log.Message("[RimHistory][VillageHousing] Activated optional subquest " + definition.defName
                    + " for village " + project.VillageId + ".");
            }
            if (!task.Activated || task.Status == VillageHousingSubQuestStatus.ClosedIncomplete) return;
            if (!project.StandardBlueprintRegistered)
            {
                // Legacy free-built villages retain every resident and assignment, but this version
                // no longer recruits additional residents from arbitrary rooms.
                if (task.ArrivedVillagerCount > 0 || task.HousedVillagerCount > 0)
                    project.VillageState = HistoricalVillageConstructionState.LegacyVillage;
                task.Status = VillageHousingSubQuestStatus.Preparing;
                return;
            }
            task.TargetPopulation = Math.Max(1, definition.targetPopulation);

            long now = Find.TickManager?.TicksGame ?? 0;
            bool allowAfterEvent = definition.allowCompletionAfterParentEvent;
            if (parent != null && parent.state == HistoricalEventState.Completed && !allowAfterEvent)
            {
                CloseIncomplete(task, now);
                return;
            }

            // The accession scene gets an uninterrupted interval. Residents already present
            // continue their existing AI, while new arrivals wait until it has ended.
            bool ceremonyRunning = parent?.state == HistoricalEventState.Active
                && parent.accessionScene?.started == true && parent.accessionScene.resultApplied != true;

            if (force || now >= task.NextHousingScanTick)
            {
                List<SleepingSlot> slots = FindValidHousingSlots(map, project, definition,
                    out int validHouseCount, out IntVec3 entrance, out List<string> diagnosticNotes);
                task.ValidHouseCount = validHouseCount;
                task.TotalValidSleepingSlots = slots.Count;
                task.DiagnosticNotes = diagnosticNotes;
                project.CachedHomeCount = validHouseCount;
                project.CachedBedCount = slots.Count;
                project.CachedBedCellIndices = slots.Select(slot => slot.CellIndex).Distinct().ToList();
                project.CachedReachability = entrance.InBounds(map);

                CivilianSettlementState settlement = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                    ?.GetByTile((int)map.Tile);
                if (settlement != null) RebuildBedFacilities(settlement, project, slots);
                ReconcileResidentAssignments(settlement, project, slots);
                CapturePawnLoadIds(map, settlement, project);
                if (project.VillageState == HistoricalVillageConstructionState.Active && !ceremonyRunning)
                    ResumeGeneratedArrivals(map, settlement, project, entrance);
                RefreshCounts(task, settlement, project, slots);
                project.ResidentsCreated = ResidentRecords(settlement, project).Count;
                project.ResidentsArrived = task.ArrivedVillagerCount;
                project.ArrivalTargetPopulation = task.TargetPopulation;
                task.NextHousingScanTick = now + Math.Max(1, definition.housingScanIntervalTicks);
            }

            // A completed task remains completed forever, while the cached occupancy readout
            // can still reflect later damage or repair to the village.
            if (task.Completed) return;

            if (project.VillageState != HistoricalVillageConstructionState.Active)
            {
                task.Status = VillageHousingSubQuestStatus.Preparing;
                return;
            }

            if (task.ArrivedVillagerCount > task.LastArrivalNoticeCount)
            {
                int batch = task.ArrivedVillagerCount - task.LastArrivalNoticeCount;
                task.LastArrivalNoticeCount = task.ArrivedVillagerCount;
                Messages.Message(batch + "名村民已入住你为他们预备的住宅。当前入住进度："
                    + task.ArrivedVillagerCount + " / " + task.TargetPopulation + "。",
                    MessageTypeDefOf.PositiveEvent, false);
            }

            if (task.ArrivedVillagerCount >= task.TargetPopulation
                && task.HousedVillagerCount >= task.TargetPopulation && task.PendingArrivalCount == 0
                && !HasIncompleteHouseholdArrival(Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                    ?.GetByTile((int)map.Tile), project))
            {
                Complete(task, definition, now);
                return;
            }

            task.Status = task.PendingArrivalCount > 0
                ? VillageHousingSubQuestStatus.ReceivingVillagers : VillageHousingSubQuestStatus.Preparing;
            if (ceremonyRunning || now < task.NextArrivalTick) return;
            task.NextArrivalTick = now + Math.Max(1, definition.arrivalIntervalTicks);

            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetByTile((int)map.Tile);
            if (state == null) return;
            List<SleepingSlot> freeSlots = FindAvailableSlots(state, project, definition);
            // Historical identities, including a dead or missing family member, still occupy
            // their population claim. Furniture changes must never generate a replacement.
            int existing = ResidentRecords(state, project).Count;
            int capacityForNewArrivals = Math.Min(task.TargetPopulation - existing, freeSlots.Count);
            int batchSize = Math.Min(Math.Max(0, capacityForNewArrivals), Math.Max(1, definition.maximumArrivalBatchSize));
            if (batchSize <= 0) return;
            IntVec3 entry = FindEntrance(map, project, freeSlots);
            if (!entry.InBounds(map)) return;
            int arrivedBefore = task.ArrivedVillagerCount;
            int spawned = SpawnBatch(map, state, project, definition, freeSlots, entry, batchSize);
            if (spawned > 0)
            {
                task.Status = VillageHousingSubQuestStatus.ReceivingVillagers;
                RefreshCounts(task, state, project, freeSlots);
                project.ResidentsCreated = ResidentRecords(state, project).Count;
                project.ResidentsArrived = task.ArrivedVillagerCount;
                if (task.ArrivedVillagerCount > arrivedBefore)
                {
                    int completedBatch = task.ArrivedVillagerCount - arrivedBefore;
                    task.LastArrivalNoticeCount = task.ArrivedVillagerCount;
                    Messages.Message(completedBatch + "名村民已入住你为他们预备的住宅。当前入住进度："
                        + task.ArrivedVillagerCount + " / " + task.TargetPopulation + "。",
                        MessageTypeDefOf.PositiveEvent, false);
                }
            }
        }

        public static void NotifyResidentArrived(Pawn pawn)
        {
            if (pawn?.Map == null || !CivilianResidentIdentity.TryGetResidentSettlementId(pawn, out string settlementId)) return;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                ?.GetBySettlementId(settlementId);
            VillageConstructionProject project = state?.VillageProject;
            VillageHousingSubQuestRuntime task = project?.HousingSubQuest;
            if (task == null || task.Completed || !TryGetConfiguration(project, out _)) return;
            if (CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord arrivedRecord))
            {
                arrivedRecord.ArrivalState = HistoricalResidentArrivalState.Arrived;
                if (arrivedRecord.FirstArrivalGameTick <= 0) arrivedRecord.FirstArrivalGameTick = Find.TickManager?.TicksGame ?? 0;
                arrivedRecord.HousingState = string.IsNullOrEmpty(arrivedRecord.BedFacilityId)
                    ? HistoricalResidentHousingState.TemporarilyUnhoused : HistoricalResidentHousingState.Housed;
                HistoricalVillageHouseholdRecord household = state.Households?.FirstOrDefault(item => item?.HouseholdId == arrivedRecord.HouseholdId);
                if (household != null)
                {
                    List<CivilianResidentRecord> members = ResidentRecords(state, project)
                        .Where(record => record.HouseholdId == household.HouseholdId && !record.Dead && !record.Departed).ToList();
                    int required = household.HouseholdType == HistoricalHouseholdType.MarriedCouple ? 2 : 1;
                    bool allArrived = members.Count == required && members.All(record => record.HasEverCompletedArrival);
                    household.ArrivalState = allArrived ? HistoricalHouseholdArrivalState.Arrived
                        : members.Any(record => record.HasEverCompletedArrival)
                            ? HistoricalHouseholdArrivalState.PartiallyArrived : HistoricalHouseholdArrivalState.Entering;
                    if (allArrived)
                    {
                        household.ArrivalCompletedGameTick = Find.TickManager?.TicksGame ?? 0;
                        state.ArrivalReservations?.RemoveAll(item => item?.HouseholdId == household.HouseholdId);
                    }
                }
            }
            RefreshCounts(task, state, project, null);
            HistoricalAccessionDialogueService.OnHousingArrival(pawn, task);
        }

        public static bool IsManagedHousingArrival(Pawn pawn, CivilianResidentRecord resident)
        {
            if (pawn?.Map == null || resident == null || !TryGetConfiguration(
                VillageConstructionService.GetProject(pawn.Map), out HistoricalVillageHousingSubQuestDef definition)) return false;
            return resident.ResidentId != null
                && resident.ResidentId.StartsWith(definition.villageId + "_housing_", StringComparison.Ordinal);
        }

        public static bool TryGetArrivalTarget(Pawn pawn, CivilianResidentRecord resident, out IntVec3 target)
        {
            target = IntVec3.Invalid;
            if (pawn?.Map == null || string.IsNullOrEmpty(resident?.BedFacilityId)) return false;
            SettlementFacilityRecord facility = CivilianResidentGenerator.GetAssignedBed(pawn);
            if (facility == null || facility.CellIndex < 0 || facility.CellIndex >= pawn.Map.cellIndices.NumGridCells) return false;
            Building_Bed bed = pawn.Map.cellIndices.IndexToCell(facility.CellIndex).GetEdifice(pawn.Map) as Building_Bed;
            if (bed == null || bed.Destroyed || !bed.Spawned) return false;
            target = bed.InteractionCell;
            return target.InBounds(pawn.Map) && target.Standable(pawn.Map);
        }

        public static bool IsInsideAssignedHome(Pawn pawn, CivilianResidentRecord resident)
        {
            if (!TryGetArrivalTarget(pawn, resident, out _)) return false;
            SettlementFacilityRecord assignedBed = CivilianResidentGenerator.GetAssignedBed(pawn);
            Building_Bed bed = assignedBed == null ? null
                : pawn.Map.cellIndices.IndexToCell(assignedBed.CellIndex).GetEdifice(pawn.Map) as Building_Bed;
            if (bed == null || !pawn.Position.InBounds(pawn.Map)) return false;
            Room expected = RegionAndRoomQuery.RoomAt(bed.Position, pawn.Map, RegionType.Set_Passable);
            Room actual = RegionAndRoomQuery.RoomAt(pawn.Position, pawn.Map, RegionType.Set_Passable);
            return expected != null && actual == expected;
        }

        public static HistoricalVillageHouseholdRecord GetResidentHousehold(string residentId)
        {
            if (string.IsNullOrEmpty(residentId)) return null;
            foreach (CivilianSettlementState state in Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.Settlements
                ?? new List<CivilianSettlementState>())
            {
                CivilianResidentRecord resident = state?.Residents?.FirstOrDefault(item => item?.ResidentId == residentId);
                if (resident != null) return state.Households?.FirstOrDefault(item => item?.HouseholdId == resident.HouseholdId);
            }
            return null;
        }

        public static List<CivilianResidentRecord> GetHouseholdMembers(string householdId)
        {
            if (string.IsNullOrEmpty(householdId)) return new List<CivilianResidentRecord>();
            return (Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.Settlements ?? new List<CivilianSettlementState>())
                .Where(state => state != null).SelectMany(state => state.Residents ?? new List<CivilianResidentRecord>())
                .Where(record => record?.HouseholdId == householdId).ToList();
        }

        public static bool AreVillageResidentsMarried(string residentA, string residentB)
        {
            if (string.IsNullOrEmpty(residentA) || string.IsNullOrEmpty(residentB)) return false;
            CivilianResidentRecord a = FindResidentRecord(residentA);
            CivilianResidentRecord b = FindResidentRecord(residentB);
            return a != null && b != null && a.HouseholdType == "MarriedCouple" && b.HouseholdType == "MarriedCouple"
                && a.HouseholdId == b.HouseholdId && a.PartnerResidentId == residentB && b.PartnerResidentId == residentA;
        }

        public static bool TryGetResidentSpouse(Pawn pawn, out Pawn spouse)
        {
            spouse = null;
            if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || string.IsNullOrEmpty(resident.PartnerResidentId)) return false;
            foreach (Map map in Find.Maps ?? new List<Map>())
            {
                spouse = map?.mapPawns?.AllPawnsSpawned?.FirstOrDefault(candidate =>
                    CivilianResidentIdentity.TryGetResidentRecord(candidate, out CivilianResidentRecord record)
                    && record.ResidentId == resident.PartnerResidentId);
                if (spouse != null) return true;
            }
            spouse = null;
            return false;
        }

        public static bool AreResidentsSharingBed(string residentA, string residentB)
        {
            CivilianResidentRecord a = FindResidentRecord(residentA);
            CivilianResidentRecord b = FindResidentRecord(residentB);
            return a != null && b != null && !string.IsNullOrEmpty(a.BedFacilityId) && a.BedFacilityId == b.BedFacilityId
                && a.SleepingSlotIndex != b.SleepingSlotIndex;
        }

        public static bool AreResidentsSharingResidence(string residentA, string residentB)
        {
            CivilianResidentRecord a = FindResidentRecord(residentA);
            CivilianResidentRecord b = FindResidentRecord(residentB);
            return a != null && b != null && !string.IsNullOrEmpty(a.AssignedResidentialAreaId)
                && a.AssignedResidentialAreaId == b.AssignedResidentialAreaId;
        }

        public static SettlementFacilityRecord TryGetAssignedBed(string residentId)
        {
            CivilianSettlementState state = FindSettlementForResident(residentId);
            CivilianResidentRecord resident = state?.Residents?.FirstOrDefault(item => item?.ResidentId == residentId);
            return resident == null ? null : state.Facilities?.FirstOrDefault(item => item?.FacilityId == resident.BedFacilityId);
        }

        public static bool TryGetAssignedSleepingSlot(string residentId, out int slotIndex)
        {
            CivilianResidentRecord resident = FindResidentRecord(residentId);
            slotIndex = resident?.SleepingSlotIndex ?? -1;
            return slotIndex >= 0 && !string.IsNullOrEmpty(resident?.BedFacilityId);
        }

        public static bool TryGetAssignedResidentialArea(string residentId, out string areaId)
        {
            areaId = FindResidentRecord(residentId)?.AssignedResidentialAreaId;
            return !string.IsNullOrEmpty(areaId);
        }

        public static bool IsAssignedBedCurrentlyUsable(string residentId)
        {
            CivilianSettlementState state = FindSettlementForResident(residentId);
            SettlementFacilityRecord facility = TryGetAssignedBed(residentId);
            if (state == null || facility == null || facility.CellIndex < 0) return false;
            Map map = Find.Maps?.FirstOrDefault(item => item != null && item.Tile.Valid && (int)item.Tile == state.TileId);
            if (map == null || facility.CellIndex >= map.cellIndices.NumGridCells) return false;
            Building_Bed bed = map.cellIndices.IndexToCell(facility.CellIndex).GetEdifice(map) as Building_Bed;
            if (!IsValidHumanBed(bed, null)) return false;
            Pawn occupant = bed.GetCurOccupant(ParseSlotIndex(facility.FacilityId));
            return occupant == null || (CivilianResidentIdentity.TryGetResidentRecord(occupant, out CivilianResidentRecord occupantRecord)
                && occupantRecord.ResidentId == residentId);
        }

        public static List<IntVec3> GetResidentIndoorFallbackCells(string residentId)
        {
            CivilianSettlementState state = FindSettlementForResident(residentId);
            CivilianResidentRecord resident = state?.Residents?.FirstOrDefault(item => item?.ResidentId == residentId);
            VillageConstructionProject project = state?.VillageProject;
            Map map = state == null ? null : Find.Maps?.FirstOrDefault(item => item != null && item.Tile.Valid && (int)item.Tile == state.TileId);
            if (project == null || map == null) return new List<IntVec3>();
            string areaId = resident?.AssignedResidentialAreaId;
            IEnumerable<VillageFunctionalAreaRecord> areas = string.IsNullOrEmpty(areaId)
                ? project.FunctionalAreas?.Where(item => item?.AreaType == "ResidentialRoom")
                : project.FunctionalAreas?.Where(item => item?.AreaId == areaId);
            return (areas ?? Enumerable.Empty<VillageFunctionalAreaRecord>())
                .SelectMany(area => HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId))
                .Where(cell => cell.Standable(map) && map.roofGrid.Roofed(cell)).Distinct().ToList();
        }

        public static List<CivilianResidentRecord> GetVillageUnhousedResidents(string villageId) =>
            Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetBySettlementId(villageId)?.Residents
                ?.Where(record => record != null && record.SettlementId == villageId && !record.Dead && !record.Departed
                    && record.HasEverCompletedArrival && string.IsNullOrEmpty(record.BedFacilityId)).ToList()
                ?? new List<CivilianResidentRecord>();

        public static void RequestResidentRehousing(string residentId)
        {
            CivilianSettlementState state = FindSettlementForResident(residentId);
            CivilianResidentRecord record = state?.Residents?.FirstOrDefault(item => item?.ResidentId == residentId);
            if (record == null) return;
            record.BedFacilityId = null;
            record.SleepingSlotIndex = -1;
            record.AssignedResidentialAreaId = null;
            record.HousingState = HistoricalResidentHousingState.AwaitingReassignment;
            Map map = Find.Maps?.FirstOrDefault(item => item != null && item.Tile.Valid && (int)item.Tile == state.TileId);
            if (map != null && state.VillageProject != null && TryGetConfiguration(state.VillageProject, out HistoricalVillageHousingSubQuestDef def))
                Scan(map, state.VillageProject, def, true);
        }

        private static CivilianResidentRecord FindResidentRecord(string residentId) =>
            FindSettlementForResident(residentId)?.Residents?.FirstOrDefault(item => item?.ResidentId == residentId);

        private static CivilianSettlementState FindSettlementForResident(string residentId) =>
            (Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.Settlements ?? new List<CivilianSettlementState>())
                .FirstOrDefault(state => state?.Residents?.Any(item => item?.ResidentId == residentId) == true);

        private static void ResumeGeneratedArrivals(Map map, CivilianSettlementState state,
            VillageConstructionProject project, IntVec3 entrance)
        {
            if (map == null || state == null || project == null || !entrance.InBounds(map)) return;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToList())
            {
                if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    || !IsManagedHousingArrival(pawn, resident) || resident.HasEverCompletedArrival || resident.ArrivalInProgress
                    || string.IsNullOrEmpty(resident.BedFacilityId)) continue;
                resident.ArrivalInProgress = true;
                resident.ArrivalState = HistoricalResidentArrivalState.EnteringMap;
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, entrance), JobCondition.InterruptForced, null, false, true);
            }
        }

        private static void CapturePawnLoadIds(Map map, CivilianSettlementState state, VillageConstructionProject project)
        {
            if (map == null || state == null) return;
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord linked)
                    || linked == null || linked.SettlementId != project?.VillageId) continue;
                if (string.IsNullOrEmpty(linked.PawnLoadId)) linked.PawnLoadId = pawn.GetUniqueLoadID();
            }
        }

        public static string Describe(HistoricalEventInstance instance)
        {
            HistoricalVillageHousingSubQuestDef definition = ConfigurationFor(instance);
            VillageConstructionProject project = ProjectFor(instance);
            VillageHousingSubQuestRuntime task = project?.HousingSubQuest;
            if (definition == null || task == null || !task.Activated) return "村庄建设子任务尚未激活。";
            string status = task.Completed ? "已完成" : task.Status == VillageHousingSubQuestStatus.ClosedIncomplete
                ? "已结束：部分完成" : task.Status == VillageHousingSubQuestStatus.ReceivingVillagers
                    ? "村民正在入住" : "筹备中";
            string hint = task.ValidHouseCount <= 0 ? "请在住宅建设区内修建具有墙壁、门及屋顶的住宅。"
                : task.TotalValidSleepingSlots <= 0 ? "请在住宅内放置单人床、双人床或豪华双人床。"
                : task.UnhousedVillagerCount > 0 ? task.UnhousedVillagerCount + " 名村民目前没有有效住所。"
                : task.HousedVillagerCount >= task.TargetPopulation ? "所有计划入住的村民均已安顿下来。"
                : task.TotalValidSleepingSlots < task.TargetPopulation ? "还需要提供 "
                    + Math.Max(0, task.TargetPopulation - task.TotalValidSleepingSlots) + " 个有效睡眠位置。"
                : "住宅已经准备完毕，村民正在陆续入住。";
            CivilianSettlementState settlement = ProjectFor(instance) == null ? null
                : Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile(instance.targetTileId);
            List<HistoricalVillageHouseholdRecord> households = (settlement?.Households ?? new List<HistoricalVillageHouseholdRecord>())
                .Where(item => item?.VillageId == project.VillageId && item.ArrivalState == HistoricalHouseholdArrivalState.Arrived).ToList();
            int singles = households.Count(item => item.HouseholdType == HistoricalHouseholdType.SingleAdult);
            int couples = households.Count(item => item.HouseholdType == HistoricalHouseholdType.MarriedCouple);
            var beds = (settlement?.Facilities ?? new List<SettlementFacilityRecord>())
                .Where(item => item?.FacilityType == SettlementFacilityType.Bed && !string.IsNullOrEmpty(item.FacilityId))
                .GroupBy(item => item.ThingDefName ?? string.Empty).ToDictionary(group => group.Key,
                    group => group.Select(item => item.CellIndex).Distinct().Count());
            return status + "\n有效住宅：" + task.ValidHouseCount + " 间"
                + "\n有效睡眠位置：" + Math.Min(task.TotalValidSleepingSlots, task.TargetPopulation)
                + " / " + task.TargetPopulation
                + "\n尚可分配位置：" + task.AvailableSleepingSlots
                + "\n已入住村民：" + task.HousedVillagerCount + " / " + task.TargetPopulation
                + "\n已完成入住家庭：单身 " + singles + " 户；夫妻 " + couples + " 户"
                + "\n合法床铺：单人床 " + (beds.TryGetValue("Bed", out int singleBeds) ? singleBeds : 0)
                + " 张；双人床 " + (beds.TryGetValue("DoubleBed", out int doubleBeds) ? doubleBeds : 0)
                + " 张；豪华双人床 " + (beds.TryGetValue("RoyalBed", out int royalBeds) ? royalBeds : 0) + " 张"
                + "\n正在入住：" + task.PendingArrivalCount + " 人"
                + (task.UnhousedVillagerCount > 0 ? "\n无有效住所：" + task.UnhousedVillagerCount + " 人" : string.Empty)
                + "\n" + hint;
        }

        private static List<SleepingSlot> FindValidHousingSlots(Map map, VillageConstructionProject project,
            HistoricalVillageHousingSubQuestDef definition, out int validHouseCount, out IntVec3 entrance,
            out List<string> diagnosticNotes)
        {
            validHouseCount = 0;
            diagnosticNotes = new List<string>();
            var reasons = new Dictionary<string, int>();
            entrance = FindEntrance(map, project, null);
            List<VillageFunctionalAreaRecord> registeredHomes = project.StandardBlueprintRegistered
                ? project.FunctionalAreas?.Where(area => area?.AreaType == "ResidentialRoom").ToList()
                    ?? new List<VillageFunctionalAreaRecord>() : null;
            if (project.StandardBlueprintRegistered && (registeredHomes == null || registeredHomes.Count == 0))
            {
                diagnosticNotes.Add("标准蓝图没有注册住宅区域");
                return new List<SleepingSlot>();
            }
            List<IntVec3> housingCells = project.StandardBlueprintRegistered
                ? registeredHomes.SelectMany(area => HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId)).Distinct().ToList()
                : project.MapCells(map, project.ConstructionCells);
            var housing = new HashSet<IntVec3>(housingCells);
            IntVec3 roomEntrance = entrance;
            if (housing.Count == 0)
            {
                diagnosticNotes.Add("住宅建设区域内没有可检查的格子。");
                return new List<SleepingSlot>();
            }
            List<Room> validRooms = new List<Room>();
            IEnumerable<Room> candidateRooms = registeredHomes == null
                ? housing.Select(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable))
                : registeredHomes.SelectMany(area => HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId)
                    .Select(cell => RegionAndRoomQuery.RoomAt(cell, map, RegionType.Set_Passable)));
            foreach (Room room in candidateRooms.Where(room => room != null).Distinct())
            {
                // A map's entire outdoors is represented as one very large Room. Do not
                // materialize or walk that room while validating a small village footprint.
                // The previous order copied every outdoor cell, tested every roof, and then
                // searched every cell for a door, which could stall the first map tick.
                if (room.PsychologicallyOutdoors)
                {
                    AddReason(reasons, "房间未形成完整封闭的室内空间");
                    continue;
                }
                if (room.CellCount > housing.Count)
                {
                    AddReason(reasons, "房间有部分格子位于住宅建设区域之外");
                    continue;
                }
                List<IntVec3> roomCells = room.Cells.ToList();
                HashSet<IntVec3> roomCellSet = new HashSet<IntVec3>(roomCells);
                if (registeredHomes != null && !registeredHomes.Any(area =>
                    {
                        HashSet<IntVec3> fixedArea = new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId));
                        return roomCells.All(fixedArea.Contains);
                    }))
                { AddReason(reasons, "房间不属于标准蓝图住宅区域"); continue; }
                if (room.CellCount < definition.minimumRoomArea) AddReason(reasons, "室内面积小于 " + definition.minimumRoomArea + " 格");
                if (roomCells.Any(cell => !housing.Contains(cell))) AddReason(reasons, "房间有部分格子位于住宅建设区域之外");
                float roofCoverage = roomCells.Count(cell => map.roofGrid.Roofed(cell)) / (float)roomCells.Count;
                if (roofCoverage + 0.0001f < definition.requiredRoofCoverage)
                    AddReason(reasons, "屋顶覆盖率低于 " + Mathf.RoundToInt(definition.requiredRoofCoverage * 100f) + "%");
                if (definition.requireArtificialFloor && roomCells.Any(cell => !map.terrainGrid.TerrainAt(cell).IsFloor))
                    AddReason(reasons, "房间内仍有未铺设人工地板的格子");
                if (definition.requireTemperatureComfort && roomCells.Any(cell =>
                    map.mapTemperature.OutdoorTemp < -10f || map.mapTemperature.OutdoorTemp > 40f))
                    AddReason(reasons, "当前室外温度超出住宅任务要求范围");
                bool hasDoor = HasDoorToOutside(room, roomCellSet, map);
                bool roomReachable = !roomEntrance.InBounds(map) || roomCells.Any(cell => map.reachability.CanReach(roomEntrance, cell,
                    PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)));
                if (!hasDoor) AddReason(reasons, "房间缺少通向室外的门");
                if (!roomReachable) AddReason(reasons, "村民无法从入口抵达房间");
                bool roomValid = !room.PsychologicallyOutdoors && room.CellCount >= definition.minimumRoomArea
                    && !roomCells.Any(cell => !housing.Contains(cell))
                    && roofCoverage + 0.0001f >= definition.requiredRoofCoverage
                    && (!definition.requireArtificialFloor || !roomCells.Any(cell => !map.terrainGrid.TerrainAt(cell).IsFloor))
                    && (!definition.requireTemperatureComfort || !roomCells.Any(cell => map.mapTemperature.OutdoorTemp < -10f || map.mapTemperature.OutdoorTemp > 40f))
                    && hasDoor && roomReachable;
                if (!roomValid) continue;
                validRooms.Add(room);
            }
            validHouseCount = validRooms.Count;
            var slots = new List<SleepingSlot>();
            foreach (Room room in validRooms)
            {
                List<Building_Bed> beds = room.Cells.SelectMany(cell => map.thingGrid.ThingsListAtFast(cell))
                    .OfType<Building_Bed>().Distinct().OrderBy(item => map.cellIndices.CellToIndex(item.Position)).ToList();
                if (beds.Count == 0) AddReason(reasons, "有效住宅内没有床或睡眠点");
                foreach (Building_Bed bed in beds)
                {
                    string residentialAreaId = FindOwningResidentialArea(project, room, bed, registeredHomes, map);
                    if (!IsValidHumanBed(bed, definition) || residentialAreaId == null)
                    {
                        if (bed.Medical) AddReason(reasons, "医疗床不能作为村民睡眠位置");
                        if (bed.ForPrisoners) AddReason(reasons, "囚犯床不能作为村民睡眠位置");
                        if (bed.ForSlaves) AddReason(reasons, "奴隶床不能作为村民睡眠位置");
                        if (bed.HitPoints < bed.MaxHitPoints) AddReason(reasons, "受损床铺不能计入有效睡眠位置");
                        if (bed?.def != null && !IsWhitelistedBed(bed.def.defName))
                            AddReason(reasons, "仅单人床、双人床及豪华双人床可用于入住");
                        if (residentialAreaId == null) AddReason(reasons, "床铺占地未完全位于同一指定住宅区域");
                        continue;
                    }
                    if (entrance.InBounds(map) && !map.reachability.CanReach(entrance, bed.InteractionCell,
                        PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))
                    { AddReason(reasons, "村民无法从入口抵达床铺"); continue; }
                    int capacity = bed.SleepingSlotsCount;
                    for (int slotIndex = 0; slotIndex < capacity; slotIndex++)
                    {
                        Pawn occupant = bed.GetCurOccupant(slotIndex);
                        if (occupant != null && (!CivilianResidentIdentity.TryGetResidentSettlementId(occupant, out string id)
                            || id != project.VillageId)) { AddReason(reasons, "睡眠位置已被非本村村民占用"); continue; }
                        if (bed.OwnersForReading?.Any(owner =>
                            !CivilianResidentIdentity.TryGetResidentSettlementId(owner, out string ownerVillage)
                            || ownerVillage != project.VillageId) == true)
                        { AddReason(reasons, "床铺已分配给玩家或其他非本村 Pawn"); break; }
                        int cellIndex = map.cellIndices.CellToIndex(bed.Position);
                        slots.Add(new SleepingSlot
                        {
                            Bed = bed,
                            SlotIndex = slotIndex,
                            CellIndex = cellIndex,
                            FacilityId = SlotId(project.VillageId, cellIndex, slotIndex),
                            ResidentialAreaId = residentialAreaId,
                            HouseholdType = BedHouseholdType(bed)
                        });
                    }
                }
            }
            if (validRooms.Count > 0 && slots.Count == 0 && reasons.Count == 0)
                AddReason(reasons, "有效住宅中没有可分配的睡眠位置");
            diagnosticNotes = reasons.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key)
                .Take(5).Select(pair => pair.Key + (pair.Value > 1 ? "（" + pair.Value + "处）" : string.Empty)).ToList();
            if (!entrance.InBounds(map) && slots.Count > 0) entrance = FindEntrance(map, project, slots);
            return slots;
        }

        private static void AddReason(Dictionary<string, int> reasons, string text)
        {
            if (reasons == null || text.NullOrEmpty()) return;
            reasons[text] = reasons.TryGetValue(text, out int count) ? count + 1 : 1;
        }

        private static bool IsValidHumanBed(Building_Bed bed, HistoricalVillageHousingSubQuestDef definition)
        {
            if (bed == null || bed.Destroyed || !bed.Spawned || bed.Medical || bed.ForPrisoners
                || bed.ForSlaves) return false;
            if (!IsWhitelistedBed(bed.def?.defName)) return false;
            return BedHouseholdType(bed) == HistoricalHouseholdType.MarriedCouple
                ? bed.SleepingSlotsCount >= 2 : bed.SleepingSlotsCount == 1;
        }

        private static bool IsWhitelistedBed(string defName) => defName == "Bed" || defName == "DoubleBed" || defName == "RoyalBed";

        private static HistoricalHouseholdType BedHouseholdType(Building_Bed bed) =>
            bed?.def?.defName == "Bed" ? HistoricalHouseholdType.SingleAdult : HistoricalHouseholdType.MarriedCouple;

        private static string FindOwningResidentialArea(VillageConstructionProject project, Room room, Building_Bed bed,
            List<VillageFunctionalAreaRecord> registeredHomes, Map map)
        {
            if (room == null || bed == null || map == null) return null;
            IEnumerable<VillageFunctionalAreaRecord> areas = registeredHomes;
            if (areas == null)
                return room.Cells.Contains(bed.Position) ? "legacy-residential" : null;
            foreach (VillageFunctionalAreaRecord area in areas)
            {
                HashSet<IntVec3> cells = new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId));
                if (cells.Count == 0 || !room.Cells.All(cells.Contains)) continue;
                bool footprintInside = true;
                foreach (IntVec3 occupied in GenAdj.OccupiedRect(bed))
                    if (!occupied.InBounds(map) || !cells.Contains(occupied)) { footprintInside = false; break; }
                if (footprintInside) return area.AreaId;
            }
            return null;
        }

        private static bool HasDoorToOutside(Room room, HashSet<IntVec3> roomCellSet, Map map)
        {
            foreach (IntVec3 cell in room.Cells)
            foreach (IntVec3 adjacent in GenAdj.CardinalDirections.Select(direction => cell + direction))
            {
                if (!adjacent.InBounds(map) || roomCellSet.Contains(adjacent)) continue;
                Building_Door door = adjacent.GetEdifice(map) as Building_Door;
                if (door == null) continue;
                if (GenAdj.CardinalDirections.Any(direction =>
                {
                    IntVec3 side = door.Position + direction;
                    Room sideRoom = side.InBounds(map) ? RegionAndRoomQuery.RoomAt(side, map, RegionType.Set_Passable) : null;
                    return sideRoom != room && side.InBounds(map) && side.Standable(map)
                        && sideRoom?.PsychologicallyOutdoors != false;
                })) return true;
            }
            return false;
        }

        private static IntVec3 FindEntrance(Map map, VillageConstructionProject project, List<SleepingSlot> slots)
        {
            IntVec3 configured = project.MapCell(map, project.EntranceCell);
            if (IsSafeStandable(map, configured)) return configured;
            IEnumerable<IntVec3> candidates = project.MapCells(map, project.ConstructionCells)
                .Where(cell => IsSafeStandable(map, cell));
            if (slots != null && slots.Count > 0)
            {
                candidates = candidates.Where(cell => slots.Any(slot => map.reachability.CanReach(cell,
                    slot.Bed.InteractionCell, PathEndMode.OnCell,
                    TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))));
            }
            return candidates.OrderBy(cell => cell.DistanceToSquared(map.Center)).FirstOrDefault();
        }

        private static bool IsSafeStandable(Map map, IntVec3 cell) => cell.InBounds(map) && cell.Standable(map)
            && cell.GetEdifice(map) == null && !cell.GetThingList(map).Any(thing => thing.def == ThingDefOf.Fire);

        private static void RebuildBedFacilities(CivilianSettlementState state, VillageConstructionProject project,
            List<SleepingSlot> slots)
        {
            state.Facilities = state.Facilities ?? new List<SettlementFacilityRecord>();
            state.Facilities.RemoveAll(item => item?.FacilityType == SettlementFacilityType.Bed
                && item.FacilityId != null && (item.FacilityId.StartsWith(project.VillageId + "_bed_", StringComparison.Ordinal)
                    || item.FacilityId.StartsWith(project.VillageId + "_housing_slot_", StringComparison.Ordinal)));
            foreach (SleepingSlot slot in slots)
                state.Facilities.Add(new SettlementFacilityRecord
                {
                    FacilityId = slot.FacilityId,
                    SettlementId = state.SettlementId,
                    FacilityType = SettlementFacilityType.Bed,
                    CellIndex = slot.CellIndex,
                    InteractionCellIndex = slot.CellIndex,
                    Capacity = 1,
                    ThingDefName = slot.Bed.def.defName
                });
        }

        private static void ReconcileResidentAssignments(CivilianSettlementState state,
            VillageConstructionProject project, List<SleepingSlot> slots)
        {
            if (state == null) return;
            HashSet<string> validIds = new HashSet<string>(slots.Select(slot => slot.FacilityId), StringComparer.Ordinal);
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            List<CivilianResidentRecord> active = ResidentRecords(state, project)
                .Where(record => !record.Dead && !record.Departed)
                .OrderBy(record => record.HasEverCompletedArrival ? 0 : 1)
                .ThenBy(record => record.ResidentId, StringComparer.Ordinal).ToList();
            foreach (CivilianResidentRecord resident in active)
            {
                SleepingSlot currentSlot = slots.FirstOrDefault(slot => slot.FacilityId == resident.BedFacilityId);
                bool occupantMatches = currentSlot != null && (currentSlot.Bed.GetCurOccupant(currentSlot.SlotIndex) == null
                    || (CivilianResidentIdentity.TryGetResidentRecord(currentSlot.Bed.GetCurOccupant(currentSlot.SlotIndex),
                        out CivilianResidentRecord occupantRecord) && occupantRecord.ResidentId == resident.ResidentId));
                if (!string.IsNullOrEmpty(resident.BedFacilityId) && validIds.Contains(resident.BedFacilityId) && occupantMatches
                    && used.Add(resident.BedFacilityId))
                {
                    SleepingSlot retained = slots.First(slot => slot.FacilityId == resident.BedFacilityId);
                    resident.SleepingSlotIndex = retained.SlotIndex;
                    resident.AssignedResidentialAreaId = retained.ResidentialAreaId;
                    resident.HousingState = HistoricalResidentHousingState.Housed;
                }
                else
                {
                    resident.BedFacilityId = null;
                    resident.SleepingSlotIndex = -1;
                    resident.AssignedResidentialAreaId = null;
                    resident.HousingState = resident.HasEverCompletedArrival
                        ? HistoricalResidentHousingState.AwaitingReassignment
                        : HistoricalResidentHousingState.TemporarilyUnhoused;
                }
            }

            // Rehouse existing couples before assigning any new arrivals. First prefer a
            // shared double bed, then two separate free legal slots without breaking the marriage.
            foreach (IGrouping<string, CivilianResidentRecord> household in active
                .Where(record => record.HouseholdType == "MarriedCouple" && !string.IsNullOrEmpty(record.HouseholdId))
                .GroupBy(record => record.HouseholdId, StringComparer.Ordinal))
            {
                List<CivilianResidentRecord> members = household.OrderBy(record => record.ResidentId, StringComparer.Ordinal).ToList();
                if (members.Count != 2 || members.All(member => !string.IsNullOrEmpty(member.BedFacilityId))) continue;
                List<SleepingSlot> free = slots.Where(slot => !used.Contains(slot.FacilityId)
                    && slot.Bed.GetCurOccupant(slot.SlotIndex) == null).OrderBy(slot => slot.Bed.thingIDNumber)
                    .ThenBy(slot => slot.SlotIndex).ToList();
                List<SleepingSlot> shared = free.Where(slot => slot.HouseholdType == HistoricalHouseholdType.MarriedCouple)
                    .GroupBy(slot => slot.Bed).Where(group => group.Count() >= 2).SelectMany(group => group.Take(2)).Take(2).ToList();
                if (shared.Count == 2) Assign(members[0], shared[0], used);
                if (shared.Count == 2) Assign(members[1], shared[1], used);
                else if (free.Count >= 2)
                {
                    Assign(members[0], free[0], used);
                    Assign(members[1], free.First(slot => !used.Contains(slot.FacilityId)), used);
                    members.ForEach(member => member.HousingState = HistoricalResidentHousingState.TemporarilySeparated);
                }
            }
            foreach (CivilianResidentRecord resident in active.Where(record => string.IsNullOrEmpty(record.BedFacilityId)))
            {
                SleepingSlot slot = slots.FirstOrDefault(candidate => !used.Contains(candidate.FacilityId)
                    && candidate.Bed.GetCurOccupant(candidate.SlotIndex) == null
                    && CanAssignRehousingSlot(resident, candidate, active));
                if (slot != null)
                {
                    Assign(resident, slot, used);
                    if (resident.HouseholdType == "MarriedCouple"
                        && active.Any(other => other.HouseholdId == resident.HouseholdId && other.ResidentId != resident.ResidentId
                            && string.IsNullOrEmpty(other.BedFacilityId)))
                        resident.HousingState = HistoricalResidentHousingState.TemporarilySeparated;
                }
            }
            NormalizeHouseholdRecords(state, project, active);
        }

        private static void Assign(CivilianResidentRecord resident, SleepingSlot slot, HashSet<string> used)
        {
            resident.BedFacilityId = slot.FacilityId;
            resident.SleepingSlotIndex = slot.SlotIndex;
            resident.AssignedResidentialAreaId = slot.ResidentialAreaId;
            resident.HousingState = HistoricalResidentHousingState.Housed;
            used.Add(slot.FacilityId);
        }

        private static bool CanAssignRehousingSlot(CivilianResidentRecord resident, SleepingSlot slot,
            List<CivilianResidentRecord> active)
        {
            List<CivilianResidentRecord> sharingBed = active.Where(other => other.ResidentId != resident.ResidentId
                && other.BedFacilityId == slot.FacilityId).ToList();
            if (sharingBed.Count == 0) return true;
            return slot.HouseholdType == HistoricalHouseholdType.MarriedCouple
                && sharingBed.All(other => other.HouseholdId == resident.HouseholdId
                    && other.HouseholdType == "MarriedCouple" && other.PartnerResidentId == resident.ResidentId
                    && other.SleepingSlotIndex != slot.SlotIndex);
        }

        private static bool HasIncompleteHouseholdArrival(CivilianSettlementState state, VillageConstructionProject project)
        {
            foreach (HistoricalVillageHouseholdRecord household in state?.Households ?? new List<HistoricalVillageHouseholdRecord>())
            {
                if (household == null || household.VillageId != project.VillageId
                    || household.ArrivalState == HistoricalHouseholdArrivalState.Arrived
                    || household.ArrivalState == HistoricalHouseholdArrivalState.Cancelled) continue;
                List<CivilianResidentRecord> members = ResidentRecords(state, project)
                    .Where(record => household.MemberResidentIds.Contains(record.ResidentId) && !record.Dead && !record.Departed).ToList();
                if (members.Any(record => record.ArrivalInProgress || !record.HasEverCompletedArrival)) return true;
            }
            return false;
        }

        private static void NormalizeHouseholdRecords(CivilianSettlementState state, VillageConstructionProject project,
            List<CivilianResidentRecord> residents)
        {
            state.Households = state.Households ?? new List<HistoricalVillageHouseholdRecord>();
            // Existing pre-VCS-005 records with no active arrival job already live in the
            // village. Upgrade their status in place, preserving ResidentId and Pawn identity.
            foreach (CivilianResidentRecord resident in residents.Where(record => !record.ArrivalInProgress
                && !record.HasEverCompletedArrival))
            {
                resident.HasEverCompletedArrival = true;
                resident.ArrivalState = HistoricalResidentArrivalState.Arrived;
                if (resident.FirstArrivalGameTick <= 0) resident.FirstArrivalGameTick = Find.TickManager?.TicksGame ?? 0;
            }
            foreach (CivilianResidentRecord resident in residents.Where(record => string.IsNullOrEmpty(record.HouseholdId)))
            {
                CivilianResidentRecord partner = string.IsNullOrEmpty(resident.PartnerResidentId) ? null
                    : residents.FirstOrDefault(record => record.ResidentId == resident.PartnerResidentId
                        && record.PartnerResidentId == resident.ResidentId);
                if (partner != null)
                {
                    string sharedId = project.VillageId + "_legacy_household_" + new[] { resident.ResidentId, partner.ResidentId }
                        .OrderBy(id => id, StringComparer.Ordinal).First();
                    resident.HouseholdId = partner.HouseholdId = sharedId;
                    resident.HouseholdType = partner.HouseholdType = "MarriedCouple";
                }
                else
                {
                    resident.HouseholdId = project.VillageId + "_legacy_household_" + resident.ResidentId;
                    resident.HouseholdType = "Single";
                }
            }
            foreach (IGrouping<string, CivilianResidentRecord> group in residents.Where(record => !string.IsNullOrEmpty(record.HouseholdId))
                .GroupBy(record => record.HouseholdId, StringComparer.Ordinal))
            {
                HistoricalVillageHouseholdRecord household = state.Households.FirstOrDefault(item => item?.HouseholdId == group.Key);
                if (household == null)
                {
                    household = new HistoricalVillageHouseholdRecord
                    {
                        HouseholdId = group.Key,
                        VillageId = project.VillageId,
                        HouseholdType = group.Any(record => record.HouseholdType == "MarriedCouple")
                            ? HistoricalHouseholdType.MarriedCouple : HistoricalHouseholdType.SingleAdult,
                        CreatedGameTick = Find.TickManager?.TicksGame ?? 0
                    };
                    state.Households.Add(household);
                }
                household.MemberResidentIds = (household.MemberResidentIds ?? new List<string>())
                    .Concat(group.Select(record => record.ResidentId)).Where(id => !string.IsNullOrEmpty(id))
                    .Distinct(StringComparer.Ordinal).ToList();
                household.ArrivalState = household.ArrivalState == HistoricalHouseholdArrivalState.Arrived
                    || group.All(record => record.HasEverCompletedArrival)
                    ? HistoricalHouseholdArrivalState.Arrived : group.Any(record => record.HasEverCompletedArrival)
                        ? HistoricalHouseholdArrivalState.PartiallyArrived : HistoricalHouseholdArrivalState.Entering;
                SettlementFacilityRecord assigned = group.Select(record => record.BedFacilityId)
                    .Where(id => !string.IsNullOrEmpty(id)).Select(id => state.Facilities.FirstOrDefault(item => item?.FacilityId == id))
                    .FirstOrDefault(item => item != null);
                Building_Bed currentBed = assigned == null ? null : FindBed(state, assigned);
                if (currentBed != null) household.PreferredBedId = currentBed.thingIDNumber.ToString();
                if (!household.MemberResidentIds.Any(id => residents.Any(record => record.ResidentId == id && record.ArrivalInProgress)))
                    continue;
                state.ArrivalReservations = state.ArrivalReservations ?? new List<HistoricalVillageArrivalReservation>();
                if (state.ArrivalReservations.Any(item => item?.HouseholdId == household.HouseholdId)) continue;
                List<CivilianResidentRecord> entering = residents.Where(record => household.MemberResidentIds.Contains(record.ResidentId)
                    && record.ArrivalInProgress && !string.IsNullOrEmpty(record.BedFacilityId)).ToList();
                if (entering.Count == 0) continue;
                SettlementFacilityRecord assignedFacility = state.Facilities?.FirstOrDefault(item => item?.FacilityId == entering[0].BedFacilityId);
                Building_Bed assignedBed = assignedFacility == null ? null : FindBed(state, assignedFacility);
                string bedId = assignedBed?.thingIDNumber.ToString() ?? string.Empty;
                state.ArrivalReservations.Add(new HistoricalVillageArrivalReservation
                {
                    ReservationId = household.HouseholdId + "_arrival",
                    VillageId = project.VillageId,
                    HouseholdId = household.HouseholdId,
                    BedId = bedId,
                    ReservedSleepingSlotIndices = entering.Select(record => record.SleepingSlotIndex).ToList(),
                    ReservedPopulationCount = entering.Count,
                    CreatedGameTick = Find.TickManager?.TicksGame ?? 0,
                    ArrivalState = household.ArrivalState
                });
            }
        }

        private static List<SleepingSlot> FindAvailableSlots(CivilianSettlementState state,
            VillageConstructionProject project, HistoricalVillageHousingSubQuestDef definition)
        {
            var slots = (state?.Facilities ?? new List<SettlementFacilityRecord>())
                .Where(item => item?.FacilityType == SettlementFacilityType.Bed && item.FacilityId != null
                    && item.FacilityId.StartsWith(project.VillageId + "_housing_slot_", StringComparison.Ordinal))
                .Select(item => new { Facility = item, Bed = FindBed(state, item) })
                .Where(pair => pair.Bed != null && IsValidHumanBed(pair.Bed, definition))
                .Select(pair => new SleepingSlot
                {
                    Bed = pair.Bed, CellIndex = pair.Facility.CellIndex,
                    FacilityId = pair.Facility.FacilityId,
                    SlotIndex = ParseSlotIndex(pair.Facility.FacilityId),
                    ResidentialAreaId = FindAreaForBed(project, pair.Bed),
                    HouseholdType = BedHouseholdType(pair.Bed)
                }).ToList();
            HashSet<string> assigned = new HashSet<string>(ResidentRecords(state, project)
                .Where(record => !record.Dead && !record.Departed)
                .Select(record => record.BedFacilityId).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            HashSet<string> reserved = new HashSet<string>((state?.ArrivalReservations ?? new List<HistoricalVillageArrivalReservation>())
                .Where(item => item != null && item.VillageId == project.VillageId
                    && item.ArrivalState != HistoricalHouseholdArrivalState.Arrived
                    && item.ArrivalState != HistoricalHouseholdArrivalState.Cancelled)
                .SelectMany(item => item.ReservedSleepingSlotIndices.Select(index => item.BedId + "_" + index)), StringComparer.Ordinal);
            return slots.Where(slot => !assigned.Contains(slot.FacilityId)
                && !reserved.Contains(slot.Bed.thingIDNumber + "_" + slot.SlotIndex)
                && slot.Bed.GetCurOccupant(slot.SlotIndex) == null).ToList();
        }

        private static string FindAreaForBed(VillageConstructionProject project, Building_Bed bed)
        {
            if (project?.FunctionalAreas == null || bed?.Map == null) return null;
            foreach (VillageFunctionalAreaRecord area in project.FunctionalAreas.Where(item => item?.AreaType == "ResidentialRoom"))
            {
                HashSet<IntVec3> cells = new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreaCells(project, bed.Map, area.AreaId));
                if (cells.Count > 0 && GenAdj.OccupiedRect(bed).All(cells.Contains)) return area.AreaId;
            }
            return null;
        }

        private static Building_Bed FindBed(CivilianSettlementState state, SettlementFacilityRecord facility)
        {
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && candidate.Tile.Valid
                && (int)candidate.Tile == state.TileId);
            if (map == null || facility.CellIndex < 0 || facility.CellIndex >= map.cellIndices.NumGridCells) return null;
            return map.cellIndices.IndexToCell(facility.CellIndex).GetEdifice(map) as Building_Bed;
        }

        private static int ParseSlotIndex(string facilityId)
        {
            int separator = facilityId.LastIndexOf('_');
            return separator >= 0 && int.TryParse(facilityId.Substring(separator + 1), out int index) ? index : 0;
        }

        private static void RefreshCounts(VillageHousingSubQuestRuntime task, CivilianSettlementState state,
            VillageConstructionProject project, List<SleepingSlot> slots)
        {
            List<CivilianResidentRecord> residents = ResidentRecords(state, project);
            task.ArrivedVillagerCount = Math.Min(task.TargetPopulation,
                residents.Count(record => !record.Dead && !record.Departed
                    && (record.HasEverCompletedArrival || !record.ArrivalInProgress)));
            HashSet<string> validFacilityIds = new HashSet<string>((state?.Facilities ?? new List<SettlementFacilityRecord>())
                .Where(item => item?.FacilityType == SettlementFacilityType.Bed && item.FacilityId != null
                    && item.FacilityId.StartsWith(project.VillageId + "_housing_slot_", StringComparison.Ordinal))
                .Select(item => item.FacilityId), StringComparer.Ordinal);
            task.HousedVillagerCount = Math.Min(task.TargetPopulation, residents.Count(record =>
                !record.Dead && !record.Departed && (record.HasEverCompletedArrival || !record.ArrivalInProgress)
                && !string.IsNullOrEmpty(record.BedFacilityId) && validFacilityIds.Contains(record.BedFacilityId)));
            task.PendingArrivalCount = residents.Count(record => !record.Dead && !record.Departed && record.ArrivalInProgress);
            task.UnhousedVillagerCount = Math.Max(0, task.ArrivedVillagerCount - task.HousedVillagerCount);
            int assigned = residents.Count(record => !record.Dead && !record.Departed
                && !string.IsNullOrEmpty(record.BedFacilityId)
                && validFacilityIds.Contains(record.BedFacilityId));
            task.AvailableSleepingSlots = Math.Max(0, task.TotalValidSleepingSlots - assigned);
            project.CachedResidentCount = residents.Count;
            project.CachedAssignedResidentCount = task.HousedVillagerCount;
            project.CachedResidentsWithoutBeds = task.UnhousedVillagerCount;
        }

        private static List<CivilianResidentRecord> ResidentRecords(CivilianSettlementState state,
            VillageConstructionProject project) => (state?.Residents ?? new List<CivilianResidentRecord>())
            .Where(record => record != null && record.SettlementId == project.VillageId
                && !string.IsNullOrEmpty(record.ResidentId)).GroupBy(record => record.ResidentId, StringComparer.Ordinal)
            .Select(group => group.First()).ToList();

        private static int SpawnBatch(Map map, CivilianSettlementState state, VillageConstructionProject project,
            HistoricalVillageHousingSubQuestDef definition, List<SleepingSlot> slots, IntVec3 entrance, int count)
        {
            Faction faction = CivilianFactionService.GetCivilianFaction();
            CivilianDemographyDef demography = DefDatabase<CivilianDemographyDef>.GetNamedSilentFail("HRW_DefaultCivilianDemography");
            if (faction == null || demography?.Usable != true) return 0;
            List<IntVec3> edgeCells = SafeArrivalCells(map, faction, entrance);
            if (edgeCells.Count == 0) return 0;
            int serial = 0;
            HashSet<string> ids = new HashSet<string>(state.Residents.Select(record => record?.ResidentId)
                .Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            while (ids.Contains(project.VillageId + "_housing_" + serial)) serial++;
            int spawned = 0;
            foreach (ArrivalUnit unit in SelectArrivalUnits(slots, count))
            {
                if (edgeCells.Count < unit.Slots.Count || spawned + unit.Slots.Count > count) continue;
                string householdId = project.VillageId + "_household_" + serial;
                while ((state.Households ?? new List<HistoricalVillageHouseholdRecord>())
                    .Any(item => item?.HouseholdId == householdId))
                    householdId = project.VillageId + "_household_" + (++serial);
                string reservationId = householdId + "_arrival";
                var pawns = new List<Pawn>();
                var records = new List<CivilianResidentRecord>();
                bool committed = false;
                HistoricalVillageArrivalReservation reservation = new HistoricalVillageArrivalReservation
                {
                    ReservationId = reservationId,
                    VillageId = project.VillageId,
                    HouseholdId = householdId,
                    BedId = unit.Slots[0].Bed.thingIDNumber.ToString(),
                    ReservedSleepingSlotIndices = unit.Slots.Select(slot => slot.SlotIndex).ToList(),
                    ReservedPopulationCount = unit.Slots.Count,
                    CreatedGameTick = Find.TickManager?.TicksGame ?? 0,
                    ArrivalState = HistoricalHouseholdArrivalState.Entering
                };
                state.ArrivalReservations = state.ArrivalReservations ?? new List<HistoricalVillageArrivalReservation>();
                state.ArrivalReservations.Add(reservation);
                try
                {
                    int[] ages = MakeAges(unit.MarriedCouple, definition);
                    for (int member = 0; member < unit.Slots.Count; member++)
                    {
                        string residentId = project.VillageId + "_housing_" + serial++;
                        while (ids.Contains(residentId)) residentId = project.VillageId + "_housing_" + serial++;
                        int seed = SettlementSeedUtility.CreateSeed(Find.World, state.TileId,
                            "VHS:" + definition.defName + ":" + residentId, 1);
                        Gender gender = unit.MarriedCouple ? (member == 0 ? Gender.Male : Gender.Female)
                            : (Rand.Bool ? Gender.Male : Gender.Female);
                        Pawn pawn = GenerateResident(map, faction, demography, seed, gender, ages[member]);
                        if (pawn == null) throw new InvalidOperationException("Pawn generation returned null.");
                        string roleProfile = serial % 5 < 2 ? "Farmer" : serial % 5 == 2 ? "Craftsman" : "Civilian";
                        string roleName = DefDatabase<CivilianResidentRoleDef>.AllDefsListForReading
                            .FirstOrDefault(role => role.activityProfile == roleProfile)?.defName;
                        records.Add(new CivilianResidentRecord
                        {
                            SettlementId = state.SettlementId, ResidentId = residentId, Name = pawn.Name?.ToStringShort ?? "村民",
                            BiologicalAge = pawn.ageTracker?.AgeBiologicalYearsFloat ?? 18f, AppearanceSeed = seed,
                            Gender = pawn.gender, PawnKindDefName = demography.pawnKind.defName, RoleDefName = roleName,
                            BedFacilityId = unit.Slots[member].FacilityId, SleepingSlotIndex = unit.Slots[member].SlotIndex,
                            AssignedResidentialAreaId = unit.Slots[member].ResidentialAreaId,
                            SpawnCellIndex = map.cellIndices.CellToIndex(edgeCells[member]), HouseholdId = householdId,
                            HouseholdType = unit.MarriedCouple ? "MarriedCouple" : "Single",
                            PawnLoadId = pawn.GetUniqueLoadID(),
                            ArrivalState = HistoricalResidentArrivalState.EnteringMap,
                            HousingState = HistoricalResidentHousingState.Housed,
                            ArrivalInProgress = true, HasEverCompletedArrival = false
                        });
                        pawns.Add(pawn);
                    }
                    if (unit.MarriedCouple)
                    {
                        records[0].PartnerResidentId = records[1].ResidentId;
                        records[1].PartnerResidentId = records[0].ResidentId;
                        pawns[0].relations.AddDirectRelation(PawnRelationDefOf.Spouse, pawns[1]);
                        if (!pawns[0].relations.DirectRelationExists(PawnRelationDefOf.Spouse, pawns[1])
                            || !pawns[1].relations.DirectRelationExists(PawnRelationDefOf.Spouse, pawns[0]))
                            throw new InvalidOperationException("The game did not establish a reciprocal spouse relationship.");
                    }
                    for (int member = 0; member < pawns.Count; member++)
                    {
                        CivilianResidentIdentity.Register(pawns[member], records[member]);
                        GenSpawn.Spawn(pawns[member], edgeCells[member], map);
                        if (!pawns[member].Spawned) throw new InvalidOperationException("A household member could not spawn.");
                    }
                    state.Residents.AddRange(records);
                    state.Households = state.Households ?? new List<HistoricalVillageHouseholdRecord>();
                    state.Households.Add(new HistoricalVillageHouseholdRecord
                    {
                        HouseholdId = householdId,
                        VillageId = project.VillageId,
                        HouseholdType = unit.MarriedCouple ? HistoricalHouseholdType.MarriedCouple : HistoricalHouseholdType.SingleAdult,
                        MemberResidentIds = records.Select(record => record.ResidentId).ToList(),
                        PreferredResidentialAreaId = unit.Slots[0].ResidentialAreaId,
                        PreferredBedId = unit.Slots[0].Bed.thingIDNumber.ToString(),
                        ArrivalState = HistoricalHouseholdArrivalState.Entering,
                        CreatedGameTick = Find.TickManager?.TicksGame ?? 0
                    });
                    foreach (CivilianResidentRecord record in records) ids.Add(record.ResidentId);
                    foreach (Pawn pawn in pawns)
                        pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, entrance), JobCondition.InterruptForced, null, false, true);
                    edgeCells.RemoveRange(0, pawns.Count);
                    spawned += pawns.Count;
                    committed = true;
                }
                catch (Exception exception)
                {
                    Log.Warning("[RimHistory][VillageHousing] Household arrival paused for " + householdId + ": "
                        + exception.GetBaseException().Message);
                }
                finally
                {
                    if (!committed)
                    {
                        state.Residents.RemoveAll(record => records.Contains(record));
                        state.Households?.RemoveAll(item => item?.HouseholdId == householdId);
                        state.ArrivalReservations?.RemoveAll(item => item?.ReservationId == reservationId);
                        foreach (Pawn pawn in pawns)
                        {
                            CivilianResidentIdentity.Unregister(pawn);
                            if (pawn != null && !pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
                        }
                    }
                }
            }
            return spawned;
        }

        private static List<ArrivalUnit> SelectArrivalUnits(List<SleepingSlot> slots, int populationLimit)
        {
            var units = new List<ArrivalUnit>();
            if (slots == null || populationLimit <= 0) return units;
            foreach (IGrouping<Building_Bed, SleepingSlot> group in slots.Where(slot => slot?.Bed != null)
                .OrderBy(slot => slot.Bed.thingIDNumber).ThenBy(slot => slot.SlotIndex).GroupBy(slot => slot.Bed))
            {
                List<SleepingSlot> bedSlots = group.OrderBy(slot => slot.SlotIndex).ToList();
                if (bedSlots.First().HouseholdType == HistoricalHouseholdType.MarriedCouple
                    && group.Key.SleepingSlotsCount >= 2 && bedSlots.Any(slot => slot.SlotIndex == 0)
                    && bedSlots.Any(slot => slot.SlotIndex == 1))
                    units.Add(new ArrivalUnit { Slots = new List<SleepingSlot>
                        { bedSlots.First(slot => slot.SlotIndex == 0), bedSlots.First(slot => slot.SlotIndex == 1) } });
                else if (bedSlots.First().HouseholdType == HistoricalHouseholdType.SingleAdult
                    && group.Key.SleepingSlotsCount == 1 && bedSlots.Count > 0)
                    units.Add(new ArrivalUnit { Slots = new List<SleepingSlot> { bedSlots[0] } });
            }
            var selected = new List<ArrivalUnit>();
            int population = 0;
            foreach (ArrivalUnit unit in units)
            {
                if (population + unit.Slots.Count > populationLimit) continue;
                selected.Add(unit);
                population += unit.Slots.Count;
            }
            return selected;
        }

        private static int[] MakeAges(bool couple, HistoricalVillageHousingSubQuestDef definition)
        {
            int first = Rand.RangeInclusive(definition.minimumAdultAge, definition.maximumAdultAge);
            if (!couple) return new[] { first };
            int lower = Math.Max(definition.minimumAdultAge, first - definition.maximumCoupleAgeDifference);
            int upper = Math.Min(definition.maximumAdultAge, first + definition.maximumCoupleAgeDifference);
            return new[] { first, Rand.RangeInclusive(lower, Math.Max(lower, upper)) };
        }

        private static Pawn GenerateResident(Map map, Faction faction, CivilianDemographyDef demography, int seed, Gender gender, int age)
        {
            Rand.PushState(seed);
            try
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(demography.pawnKind, faction,
                    PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                    allowAddictions: false, allowPregnant: false, forceNoIdeo: true, forceNoBackstory: true,
                    forceNoGear: true, dontGiveWeapon: true, fixedBiologicalAge: age,
                    fixedChronologicalAge: age, fixedGender: gender));
                if (pawn == null) return null;
                string name = demography.surnames[Rand.Range(0, demography.surnames.Count)]
                    + demography.givenNames[Rand.Range(0, demography.givenNames.Count)];
                pawn.Name = new NameSingle(name, false);
                ThingDef clothing = pawn.DevelopmentalStage == DevelopmentalStage.Child
                    ? demography.childApparel : demography.adultApparel;
                if (clothing != null && pawn.apparel != null && ApparelUtility.HasPartsToWear(pawn, clothing))
                    pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(clothing,
                        clothing.MadeFromStuff ? GenStuff.DefaultStuffFor(clothing) : null), false);
                return pawn;
            }
            finally { Rand.PopState(); }
        }
        private static List<IntVec3> SafeArrivalCells(Map map, Faction faction, IntVec3 entrance)
        {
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
            List<IntVec3> fires = map.listerThings.ThingsOfDef(ThingDefOf.Fire).Select(thing => thing.Position).ToList();
            return perimeter.Distinct().Where(cell => cell.Standable(map) && cell.GetFirstPawn(map) == null
                    && cell.GetEdifice(map) == null && !fires.Any(fire => fire.DistanceToSquared(cell) < 100)
                    && map.reachability.CanReach(entrance, cell, PathEndMode.OnCell,
                        TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))
                    && !map.mapPawns.AllPawnsSpawned.Any(pawn => pawn.Faction?.HostileTo(faction) == true
                        && pawn.Position.DistanceToSquared(cell) < 400))
                .OrderBy(cell => cell.DistanceToSquared(entrance)).ToList();
        }

        private static string SlotId(string villageId, int cellIndex, int slotIndex) =>
            villageId + "_housing_slot_" + cellIndex + "_" + slotIndex;

        private static void Complete(VillageHousingSubQuestRuntime task,
            HistoricalVillageHousingSubQuestDef definition, long now)
        {
            if (task.Completed) return;
            task.Completed = true;
            task.Status = VillageHousingSubQuestStatus.Completed;
            task.CompletedTick = now;
            task.FinalHousedVillagerCount = task.HousedVillagerCount;
            if (HistoricalEventManager.Current?.GetEvent(definition.parentEventId) is HistoricalEventInstance parent
                && parent.finalReport != null && parent.finalReport.finalizedTick >= 0
                && now > parent.finalReport.finalizedTick)
                HistoricalReportUpdateService.Record(parent, "village-housing-completed", "village_housing",
                    "安居之所子任务完成", "全部 " + task.FinalHousedVillagerCount + " 名目标村民已入住。", (int)now);
            if (!task.CompletionNotificationSent)
            {
                task.CompletionNotificationSent = true;
                Messages.Message("安居之所：在你的帮助下，" + task.TargetPopulation
                    + "名村民已经入住新的住宅。他们将在这片土地上继续自己的生活。",
                    MessageTypeDefOf.PositiveEvent, false);
            }
            Log.Message("[RimHistory][VillageHousing] Completed optional subquest " + definition.defName
                + " with " + task.HousedVillagerCount + " housed residents.");
        }

        private static void CloseIncomplete(VillageHousingSubQuestRuntime task, long now)
        {
            task.Status = VillageHousingSubQuestStatus.ClosedIncomplete;
            task.NextArrivalTick = long.MaxValue;
            task.NextHousingScanTick = long.MaxValue;
            task.FinalHousedVillagerCount = task.HousedVillagerCount;
            Log.Message("[RimHistory][VillageHousing] Closed incomplete subquest " + task.SubQuestId
                + " with " + task.HousedVillagerCount + " housed residents.");
        }
    }
}
