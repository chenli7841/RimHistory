using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalCeremonySeatingDef : Def
    {
        public string eventId;
        public string eventAreaMarkerId = "zw_accession_event_area";
        public string seatingAreaMarkerId = "zw_accession_seating_area";
        public string officialPositionsMarkerId = "zw_accession_official_positions";
        public string crowdAreaMarkerId = "zw_accession_crowd_area";
        public string mainPositionMarkerId = "zw_accession_main_position";
        public string hostPositionMarkerId = "zw_accession_host_position";
        public string guardPositionsMarkerId = "zw_accession_guard_positions";
        public string entrancePositionMarkerId = "zw_accession_entrance_position";
        public string exitPositionMarkerId = "zw_accession_exit_position";
        public string assemblyPositionMarkerId = "zw_accession_assembly_position";
        public List<string> allowedSeatDefs = new List<string> { "Stool", "DiningChair", "Armchair" };
        public bool allowGenericSittableBuildings = true;
        public int seatingEvaluationGraceTicks = 600;
        public int maxSeatReassignmentAttempts = 2;
        public float bronzeThreshold = 0.50f;
        public float silverThreshold = 0.80f;
        public float goldThreshold = 1.00f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (string.IsNullOrWhiteSpace(eventAreaMarkerId)) yield return "eventAreaMarkerId is required.";
            if (string.IsNullOrWhiteSpace(officialPositionsMarkerId) && string.IsNullOrWhiteSpace(crowdAreaMarkerId))
                yield return "At least one fallback audience area Marker is required.";
            if (seatingEvaluationGraceTicks < 0) yield return "seatingEvaluationGraceTicks cannot be negative.";
            if (maxSeatReassignmentAttempts < 0) yield return "maxSeatReassignmentAttempts cannot be negative.";
            if (bronzeThreshold < 0f || bronzeThreshold > silverThreshold || silverThreshold > goldThreshold || goldThreshold > 1f)
                yield return "Seating thresholds must ascend from 0 to 1.";
        }
    }

    public sealed class HistoricalCeremonySeatAssignment : IExposable
    {
        public Pawn pawn;
        public Building seat;
        public string audienceArea;
        public IntVec3 standingCell = IntVec3.Invalid;
        public int reassignmentAttempts;
        public bool everAssigned;
        public bool temporarilyStanding;
        public IntVec3 temporaryStandingCell = IntVec3.Invalid;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref seat, "seat");
            Scribe_Values.Look(ref audienceArea, "audienceArea");
            Scribe_Values.Look(ref standingCell, "standingCell", IntVec3.Invalid);
            Scribe_Values.Look(ref reassignmentAttempts, "reassignmentAttempts", 0);
            Scribe_Values.Look(ref everAssigned, "everAssigned", false);
            Scribe_Values.Look(ref temporarilyStanding, "temporarilyStanding", false);
            Scribe_Values.Look(ref temporaryStandingCell, "temporaryStandingCell", IntVec3.Invalid);
        }
    }

    public sealed class HistoricalCeremonySeatingSnapshot : IExposable
    {
        public bool evaluationAvailable;
        public string unavailableReason;
        public int capturedTick = -1;
        public int eligibleAudienceCount;
        public int totalSeatBuildingCount;
        public int validSeatCount;
        public int assignedSeatCount;
        public int actualSeatedPawnCount;
        public int unassignedAudienceCount;
        public int assignedButNotSeatedCount;
        public int standingAudienceCount;
        public int unusedValidSeatCount;
        public float actualSeatingRatio;
        public HistoricalAchievementTier tier = HistoricalAchievementTier.NotEvaluated;
        public int evaluationVersion = 1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref evaluationAvailable, "evaluationAvailable", false);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Values.Look(ref capturedTick, "capturedTick", -1);
            Scribe_Values.Look(ref eligibleAudienceCount, "eligibleAudienceCount", 0);
            Scribe_Values.Look(ref totalSeatBuildingCount, "totalSeatBuildingCount", 0);
            Scribe_Values.Look(ref validSeatCount, "validSeatCount", 0);
            Scribe_Values.Look(ref assignedSeatCount, "assignedSeatCount", 0);
            Scribe_Values.Look(ref actualSeatedPawnCount, "actualSeatedPawnCount", 0);
            Scribe_Values.Look(ref unassignedAudienceCount, "unassignedAudienceCount", 0);
            Scribe_Values.Look(ref assignedButNotSeatedCount, "assignedButNotSeatedCount", 0);
            Scribe_Values.Look(ref standingAudienceCount, "standingAudienceCount", 0);
            Scribe_Values.Look(ref unusedValidSeatCount, "unusedValidSeatCount", 0);
            Scribe_Values.Look(ref actualSeatingRatio, "actualSeatingRatio", 0f);
            Scribe_Values.Look(ref tier, "tier", HistoricalAchievementTier.NotEvaluated);
            Scribe_Values.Look(ref evaluationVersion, "evaluationVersion", 1);
        }
    }

    public sealed class HistoricalCeremonySeatingRuntime : IExposable
    {
        public bool audienceInitialized;
        public bool audienceControlActive;
        public bool snapshotCaptured;
        public bool finalized;
        public bool unavailableWarningLogged;
        public string unavailableReason;
        public int mapUniqueId = -1;
        public int lastPreviewTick = -1;
        public int expectedAudienceCount = -1;
        public int totalSeatBuildingCount;
        public int currentValidSeatCount;
        public int currentActualSeatedCount = -1;
        public int formalValidSeatCount;
        public int lastReconcileTick = -1;
        public List<IntVec3> seatingAreaCells = new List<IntVec3>();
        public List<IntVec3> audienceAreaCells = new List<IntVec3>();
        public List<IntVec3> excludedCells = new List<IntVec3>();
        public List<Pawn> eligibleAudience = new List<Pawn>();
        public List<HistoricalCeremonySeatAssignment> assignments = new List<HistoricalCeremonySeatAssignment>();
        public HistoricalCeremonySeatingSnapshot snapshot;

        public void ExposeData()
        {
            Scribe_Values.Look(ref audienceInitialized, "audienceInitialized", false);
            Scribe_Values.Look(ref audienceControlActive, "audienceControlActive", false);
            Scribe_Values.Look(ref snapshotCaptured, "snapshotCaptured", false);
            Scribe_Values.Look(ref finalized, "finalized", false);
            Scribe_Values.Look(ref unavailableWarningLogged, "unavailableWarningLogged", false);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref lastPreviewTick, "lastPreviewTick", -1);
            Scribe_Values.Look(ref expectedAudienceCount, "expectedAudienceCount", -1);
            Scribe_Values.Look(ref totalSeatBuildingCount, "totalSeatBuildingCount", 0);
            Scribe_Values.Look(ref currentValidSeatCount, "currentValidSeatCount", 0);
            Scribe_Values.Look(ref currentActualSeatedCount, "currentActualSeatedCount", -1);
            Scribe_Values.Look(ref formalValidSeatCount, "formalValidSeatCount", 0);
            Scribe_Values.Look(ref lastReconcileTick, "lastReconcileTick", -1);
            Scribe_Collections.Look(ref seatingAreaCells, "seatingAreaCells", LookMode.Value);
            Scribe_Collections.Look(ref audienceAreaCells, "audienceAreaCells", LookMode.Value);
            Scribe_Collections.Look(ref excludedCells, "excludedCells", LookMode.Value);
            Scribe_Collections.Look(ref eligibleAudience, "eligibleAudience", LookMode.Reference);
            Scribe_Collections.Look(ref assignments, "assignments", LookMode.Deep);
            Scribe_Deep.Look(ref snapshot, "snapshot");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                seatingAreaCells = seatingAreaCells ?? new List<IntVec3>();
                audienceAreaCells = audienceAreaCells ?? new List<IntVec3>();
                excludedCells = excludedCells ?? new List<IntVec3>();
                eligibleAudience = (eligibleAudience ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                assignments = (assignments ?? new List<HistoricalCeremonySeatAssignment>())
                    .Where(item => item != null && item.pawn != null).ToList();
            }
        }
    }

    public static class HistoricalSeatEvaluator
    {
        public static bool IsSeat(Building building, HistoricalCeremonySeatingDef definition)
        {
            if (building == null || building.Destroyed || !building.Spawned || building.def?.building == null) return false;
            if (building.def.defName.IndexOf("Throne", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return definition.allowedSeatDefs?.Contains(building.def.defName, StringComparer.Ordinal) == true
                || definition.allowGenericSittableBuildings && building.def.building.isSittable;
        }

        public static bool FootprintInside(Building building, HashSet<int> allowedCells, Map map)
        {
            if (building == null || allowedCells == null || map == null) return false;
            foreach (IntVec3 cell in building.OccupiedRect().Cells)
                if (!cell.InBounds(map) || !allowedCells.Contains(map.cellIndices.CellToIndex(cell))) return false;
            return true;
        }

        public static bool OccupiedByPawn(Building building, Pawn except = null)
        {
            if (building?.Map?.mapPawns?.AllPawnsSpawned == null) return false;
            var footprint = new HashSet<IntVec3>(building.OccupiedRect().Cells);
            return building.Map.mapPawns.AllPawnsSpawned.Any(pawn => pawn != null && pawn != except
                && !pawn.Dead && footprint.Contains(pawn.Position));
        }

        public static bool ReachableAndReservable(Pawn pawn, Building seat) => pawn != null && seat != null
            && pawn.Spawned && !pawn.Downed && !pawn.Dead && seat.Spawned && seat.Map == pawn.Map
            && !seat.IsForbidden(pawn) && pawn.CanReserveAndReach(seat, PathEndMode.OnCell, Danger.Some);
    }

    public static class HistoricalCeremonySeatingService
    {
        public const string EventId = "HE_ZhengWuGongAccession";
        public const string JobDefName = "HR_HistoricalCeremonySit";
        private static int lastPreviewScanTick = -1;
        private static readonly Dictionary<int, IntVec3> mainPositionByMapId = new Dictionary<int, IntVec3>();

        public static HistoricalCeremonySeatingDef ConfigurationFor(HistoricalEventInstance instance) =>
            instance == null ? null : DefDatabase<HistoricalCeremonySeatingDef>.AllDefsListForReading
                .FirstOrDefault(definition => definition?.eventId == instance.eventId);

        public static int EvaluationGraceTicks(HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingDef definition = ConfigurationFor(instance);
            return Math.Max(0, definition?.seatingEvaluationGraceTicks ?? 600);
        }

        public static void TickPreview(HistoricalEventManager manager)
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (lastPreviewScanTick > now) lastPreviewScanTick = -1;
            if (manager == null || lastPreviewScanTick >= 0 && now - lastPreviewScanTick < 60) return;
            lastPreviewScanTick = now;
            foreach (HistoricalEventInstance completed in manager.AllInstances.Where(item => item?.eventId == EventId
                && item.state == HistoricalEventState.Completed && item.accessionScene?.seating == null))
            {
                HistoricalCeremonySeatingRuntime legacy = EnsureRuntime(completed);
                legacy.finalized = true;
                legacy.snapshotCaptured = true;
                legacy.unavailableReason = "此存档中的郑武公即位事件在座位系统加入前已经完成，无法追溯实际就座情况。";
                legacy.snapshot = new HistoricalCeremonySeatingSnapshot { unavailableReason = legacy.unavailableReason };
            }
            foreach (HistoricalEventInstance instance in manager.AllInstances.Where(item => item?.eventId == EventId
                && item.state != HistoricalEventState.Completed))
            {
                HistoricalCeremonySeatingRuntime runtime = EnsureRuntime(instance);
                if (runtime.snapshotCaptured || runtime.finalized) continue;
                Map map = FindEventMap(instance);
                if (map == null || map.Disposed) continue;
                if (runtime.lastPreviewTick >= 0 && now - runtime.lastPreviewTick < 600) continue;
                if (!TryBuildAreas(instance, map, out HistoricalCeremonySeatingDef definition,
                    out List<IntVec3> seatsArea, out List<IntVec3> audienceArea, out List<IntVec3> excluded)) continue;
                runtime.mapUniqueId = map.uniqueID;
                runtime.seatingAreaCells = seatsArea;
                runtime.audienceAreaCells = audienceArea;
                runtime.excludedCells = excluded;
                runtime.unavailableReason = null;
                runtime.expectedAudienceCount = ExpectedAudienceCount(instance, map, definition, audienceArea);
                UpdateSeatCounts(map, runtime, definition, audienceArea, excluded);
                runtime.currentActualSeatedCount = runtime.audienceInitialized
                    ? runtime.assignments.Count(item => IsActuallySeated(item, map)) : -1;
                runtime.lastPreviewTick = now;
            }
        }

        public static bool InitializeAudienceAndAssign(HistoricalEventInstance instance, Map map,
            HistoricalAccessionSceneDef scene, HistoricalAccessionSceneRuntime sceneRuntime)
        {
            if (instance == null || map == null || scene == null || sceneRuntime == null) return false;
            HistoricalCeremonySeatingRuntime runtime = sceneRuntime.seating ?? (sceneRuntime.seating = new HistoricalCeremonySeatingRuntime());
            if (runtime.snapshotCaptured || runtime.finalized) return runtime.audienceInitialized;
            if (runtime.audienceInitialized && runtime.mapUniqueId == map.uniqueID)
            {
                runtime.audienceControlActive = true;
                ReconcileAssignments(instance, map, scene, sceneRuntime, runtime);
                return true;
            }
            if (!TryBuildAreas(instance, map, out HistoricalCeremonySeatingDef definition,
                out List<IntVec3> seatsArea, out List<IntVec3> audienceArea, out List<IntVec3> excluded)) return false;

            runtime.mapUniqueId = map.uniqueID;
            runtime.seatingAreaCells = seatsArea;
            runtime.audienceAreaCells = audienceArea;
            runtime.excludedCells = excluded;
            runtime.unavailableReason = null;
            List<IntVec3> mainPosition = ResolveMarkerCells(map, definition.mainPositionMarkerId);
            mainPositionByMapId[map.uniqueID] = mainPosition.Count > 0 ? mainPosition[0] : IntVec3.Invalid;
            runtime.eligibleAudience = sceneRuntime.officials.Concat(sceneRuntime.crowd)
                .Where(IsLiveOnMap).Distinct().ToList();

            HashSet<IntVec3> crowdCells = new HashSet<IntVec3>(GetZoneCells(map, definition.crowdAreaMarkerId)
                .Intersect(GetZoneCells(map, definition.eventAreaMarkerId)));
            foreach (Pawn resident in map.mapPawns.AllPawnsSpawned.Where(pawn => pawn != null
                && CivilianResidentIdentity.IsCivilianResident(pawn) && crowdCells.Contains(pawn.Position)))
                if (!runtime.eligibleAudience.Contains(resident)) runtime.eligibleAudience.Add(resident);
            HashSet<IntVec3> eventCells = new HashSet<IntVec3>(GetZoneCells(map, definition.eventAreaMarkerId));
            foreach (Pawn resident in sceneRuntime.residents.Where(pawn => IsLiveOnMap(pawn) && eventCells.Contains(pawn.Position)))
                if (!runtime.eligibleAudience.Contains(resident)) runtime.eligibleAudience.Add(resident);
            runtime.assignments = runtime.eligibleAudience.Select(pawn => new HistoricalCeremonySeatAssignment
            {
                pawn = pawn,
                audienceArea = sceneRuntime.officials.Contains(pawn) ? "official"
                    : sceneRuntime.royalClanMembers.Contains(pawn) ? "royal-clan"
                    : sceneRuntime.residents.Contains(pawn) ? "resident" : "guest",
                standingCell = pawn.Position
            }).ToList();
            runtime.audienceInitialized = true;
            runtime.audienceControlActive = true;
            runtime.expectedAudienceCount = runtime.eligibleAudience.Count;
            runtime.formalValidSeatCount = FindSeats(map, seatsArea, excluded, definition)
                .Count(seat => !HistoricalSeatEvaluator.OccupiedByPawn(seat)
                    && runtime.eligibleAudience.Any(pawn => HistoricalSeatEvaluator.ReachableAndReservable(pawn, seat)));
            AssignAvailableSeats(instance, map, scene, sceneRuntime, runtime, definition);
            UpdateSeatCounts(map, runtime, definition, audienceArea, excluded);
            Log.Message("[RimHistory] Prepared Zheng accession seating on Tile " + instance.targetTileId
                + ": audience=" + runtime.eligibleAudience.Count + ", built seats=" + runtime.totalSeatBuildingCount
                + ", assignments=" + runtime.assignments.Count(item => item.seat != null) + ".");
            return true;
        }

        public static void ReconcileBeforeFormalStart(HistoricalEventInstance instance, Map map,
            HistoricalAccessionSceneDef scene, HistoricalAccessionSceneRuntime sceneRuntime)
        {
            HistoricalCeremonySeatingRuntime runtime = sceneRuntime?.seating;
            if (runtime == null || !runtime.audienceInitialized || runtime.snapshotCaptured || sceneRuntime.phase >= 3) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (runtime.lastReconcileTick >= 0 && now - runtime.lastReconcileTick < 60) return;
            runtime.lastReconcileTick = now;
            ReconcileAssignments(instance, map, scene, sceneRuntime, runtime);
        }

        public static bool CaptureSnapshot(HistoricalEventInstance instance, Map map)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            if (runtime == null || runtime.snapshotCaptured || runtime.finalized) return runtime?.snapshotCaptured == true;
            if (map == null || map.Disposed || runtime.mapUniqueId != map.uniqueID || !runtime.audienceInitialized)
            {
                runtime.unavailableReason = "正式观礼名单或仪式地图不可用，无法评价实际就座。";
                runtime.snapshotCaptured = true;
                runtime.snapshot = new HistoricalCeremonySeatingSnapshot { unavailableReason = runtime.unavailableReason };
                return false;
            }
            if (runtime.eligibleAudience == null || runtime.eligibleAudience.Count == 0)
            {
                runtime.unavailableReason = "正式观礼名单中没有需要普通座位的参与者。";
                runtime.snapshotCaptured = true;
                runtime.snapshot = new HistoricalCeremonySeatingSnapshot { unavailableReason = runtime.unavailableReason };
                return false;
            }

            HistoricalCeremonySeatingDef definition = ConfigurationFor(instance);
            List<Building> allSeats = FindSeats(map, runtime.seatingAreaCells, runtime.excludedCells, definition);
            int assigned = runtime.assignments.Count(item => item.everAssigned);
            int seated = runtime.assignments.Count(item => IsActuallySeated(item, map));
            int standing = runtime.assignments.Count(item => item.pawn != null && item.pawn.Spawned && item.pawn.Map == map
                && !item.pawn.Downed && !IsActuallySeated(item, map)
                && runtime.audienceAreaCells.Contains(item.pawn.Position));
            float ratio = runtime.eligibleAudience.Count == 0 ? 0f : (float)seated / runtime.eligibleAudience.Count;
            runtime.snapshot = new HistoricalCeremonySeatingSnapshot
            {
                evaluationAvailable = true,
                capturedTick = Find.TickManager?.TicksGame ?? 0,
                eligibleAudienceCount = runtime.eligibleAudience.Count,
                totalSeatBuildingCount = allSeats.Count,
                validSeatCount = runtime.formalValidSeatCount,
                assignedSeatCount = assigned,
                actualSeatedPawnCount = seated,
                unassignedAudienceCount = Math.Max(0, runtime.eligibleAudience.Count - assigned),
                assignedButNotSeatedCount = Math.Max(0, assigned - seated),
                standingAudienceCount = standing,
                unusedValidSeatCount = Math.Max(0, runtime.formalValidSeatCount - seated),
                actualSeatingRatio = ratio,
                tier = HistoricalCeremonyPreparationService.TierForRatio(ratio,
                    definition.bronzeThreshold, definition.silverThreshold, definition.goldThreshold)
            };
            runtime.snapshotCaptured = true;
            runtime.audienceControlActive = true;
            return true;
        }

        public static string Finalize(HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            if (runtime == null) return "\n\n宾至如归：无法评价（本次历史演出没有座位运行记录）。";
            if (!runtime.snapshotCaptured)
            {
                runtime.unavailableReason = instance.accessionScene?.started == true
                    ? "历史演出已结束，但没有正式就座快照。" : "本次没有现场观礼人员，无法评价实际就座。";
                runtime.snapshot = new HistoricalCeremonySeatingSnapshot { unavailableReason = runtime.unavailableReason };
                runtime.snapshotCaptured = true;
            }
            runtime.finalized = true;
            ReleaseAssignments(instance);
            return CompletionSummary(runtime);
        }

        public static void ReleaseAssignments(HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            if (runtime == null) return;
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.assignments ?? new List<HistoricalCeremonySeatAssignment>())
            {
                Pawn pawn = assignment?.pawn;
                if (pawn?.Spawned == true && pawn.CurJob?.GetCachedDriver(pawn) is JobDriver_HistoricalCeremonySit)
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            runtime.audienceControlActive = false;
        }

        public static void StandAudience(HistoricalEventInstance instance, Map map)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            if (runtime == null || map == null || map.Disposed) return;
            runtime.audienceControlActive = true;
            HashSet<IntVec3> reserved = new HashSet<IntVec3>();
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.assignments ?? new List<HistoricalCeremonySeatAssignment>())
            {
                Pawn pawn = assignment?.pawn;
                Building seat = assignment?.seat;
                if (!IsActuallySeated(assignment, map) || pawn.InMentalState || pawn.Downed || pawn.Dead
                    || CivilianLife.DangerAt(map, pawn.Position) != CivilianDanger.Safe
                    || HealthAIUtility.ShouldSeekMedicalRest(pawn)) continue;
                IntVec3 cell = GenAdj.CellsAdjacent8Way(seat).Where(candidate => candidate.InBounds(map) && candidate.Standable(map)
                        && !reserved.Contains(candidate) && !OccupiedByPawnAt(candidate, map, pawn)
                        && pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some))
                    .OrderBy(candidate => candidate.DistanceToSquared(pawn.Position)).FirstOrDefault();
                if (!cell.IsValid) continue;
                assignment.temporarilyStanding = true;
                assignment.temporaryStandingCell = cell;
                reserved.Add(cell);
                pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced);
                JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HistoricalCeremonySpatialAssignmentService.HoldJobDefName);
                if (holdDef == null) continue;
                Job hold = JobMaker.MakeJob(holdDef, cell);
                hold.playerForced = true;
                pawn.jobs?.TryTakeOrderedJob(hold, JobTag.Misc);
            }
        }

        public static void RestoreAudience(HistoricalEventInstance instance, Map map)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            JobDef sitDef = DefDatabase<JobDef>.GetNamedSilentFail(JobDefName);
            if (runtime == null || map == null || map.Disposed || sitDef == null) return;
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.assignments ?? new List<HistoricalCeremonySeatAssignment>())
            {
                Pawn pawn = assignment?.pawn;
                Building seat = assignment?.seat;
                if (!assignment.temporarilyStanding || pawn?.Spawned != true || pawn.Map != map || pawn.Dead || pawn.Downed
                    || pawn.InMentalState || seat?.Spawned != true || seat.Map != map
                    || !HistoricalSeatEvaluator.ReachableAndReservable(pawn, seat)) continue;
                Job job = JobMaker.MakeJob(sitDef, seat, seat);
                job.playerForced = true;
                if (pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc) == true)
                {
                    assignment.temporarilyStanding = false;
                    assignment.temporaryStandingCell = IntVec3.Invalid;
                }
            }
        }

        private static bool OccupiedByPawnAt(IntVec3 cell, Map map, Pawn except) =>
            map.mapPawns?.AllPawnsSpawned?.Any(pawn => pawn != null && pawn != except && !pawn.Dead && pawn.Position == cell) == true;

        public static bool IsControlled(Pawn pawn)
        {
            if (pawn == null) return false;
            return HistoricalEventManager.Current?.AllInstances?.Any(instance => instance?.eventId == EventId
                && instance.state == HistoricalEventState.Active
                && instance.accessionScene?.seating?.audienceControlActive == true
                && instance.accessionScene.seating.eligibleAudience?.Contains(pawn) == true) == true;
        }

        public static bool IsActuallySeated(HistoricalCeremonySeatAssignment assignment, Map map)
        {
            Pawn pawn = assignment?.pawn;
            Building seat = assignment?.seat;
            return pawn != null && seat != null && seat.Spawned && seat.Map == map
                && pawn.Spawned && pawn.Map == map && !pawn.Dead && !pawn.Downed
                && pawn.jobs?.curDriver is JobDriver_HistoricalCeremonySit
                && pawn.jobs.curDriver.CurToilIndex >= 1
                && pawn.CurJob?.targetB.Thing == seat
                && seat.OccupiedRect().Cells.Contains(pawn.Position);
        }

        public static IntVec3 FacingCellFor(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null) return IntVec3.Invalid;
            if (mainPositionByMapId.TryGetValue(map.uniqueID, out IntVec3 cached)) return cached;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances
                ?.FirstOrDefault(item => item?.eventId == EventId && item.accessionScene?.seating?.eligibleAudience?.Contains(pawn) == true);
            HistoricalCeremonySeatingDef definition = ConfigurationFor(instance);
            List<IntVec3> cells = definition == null ? new List<IntVec3>()
                : ResolveMarkerCells(map, definition.mainPositionMarkerId);
            IntVec3 cell = cells.Count > 0 ? cells[0] : IntVec3.Invalid;
            mainPositionByMapId[map.uniqueID] = cell;
            return cell;
        }

        public static string CompletionSummary(HistoricalCeremonySeatingRuntime runtime)
        {
            HistoricalCeremonySeatingSnapshot result = runtime?.snapshot;
            if (result?.evaluationAvailable != true)
                return "\n\n宾至如归：无法评价。" + (result?.unavailableReason ?? runtime?.unavailableReason ?? "缺少正式就座数据。");
            return "\n\n仪式座位评价\n宾至如归：" + HistoricalCeremonyPreparationService.TierLabel(result.tier)
                + "（实际就座 " + result.actualSeatedPawnCount + " / " + result.eligibleAudienceCount + " 人，"
                + (result.actualSeatingRatio * 100f).ToString("0.0") + "%）"
                + "\n已建座位 " + result.totalSeatBuildingCount + "，有效座位 " + result.validSeatCount
                + "，获得座位 " + result.assignedSeatCount + "，未获座位 " + result.unassignedAudienceCount
                + "，获座未就座 " + result.assignedButNotSeatedCount
                + "，站立观礼 " + result.standingAudienceCount + "。";
        }

        public static string PreviewText(HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            if (runtime == null || runtime.lastPreviewTick < 0)
                return "载入郑邑地图后，将统计观礼人数与可用座位。";
            if (!runtime.unavailableReason.NullOrEmpty()) return "无法评价：" + runtime.unavailableReason;
            if (runtime.expectedAudienceCount <= 0)
                return "已建座位：" + runtime.totalSeatBuildingCount + "座；当前可用座位：" + runtime.currentValidSeatCount
                    + "座；预计观礼人数将在入场时确定。";
            float coverage = Mathf.Clamp01((float)Math.Min(runtime.expectedAudienceCount, runtime.currentValidSeatCount)
                / runtime.expectedAudienceCount);
            HistoricalCeremonySeatingDef definition = ConfigurationFor(instance);
            HistoricalAchievementTier tier = HistoricalCeremonyPreparationService.TierForRatio(coverage,
                definition.bronzeThreshold, definition.silverThreshold, definition.goldThreshold);
            return "预计观礼人数：" + runtime.expectedAudienceCount + "人；已建座位：" + runtime.totalSeatBuildingCount
                + "座；当前可用座位：" + runtime.currentValidSeatCount + "座；预计座位覆盖率："
                + (coverage * 100f).ToString("0.0") + "%；预计最高评价："
                + HistoricalCeremonyPreparationService.TierLabel(tier)
                + (runtime.currentValidSeatCount < runtime.expectedAudienceCount
                    ? "；预计座位缺口：" + (runtime.expectedAudienceCount - runtime.currentValidSeatCount) + "座" : "");
        }

        public static void ShowAudienceArea(Map map, HistoricalEventInstance instance)
        {
            HistoricalCeremonySeatingRuntime runtime = instance?.accessionScene?.seating;
            map?.GetComponent<MapComponent_HistoricalCeremonyPreparationOverlay>()?.Show(runtime?.audienceAreaCells);
        }

        private static HistoricalCeremonySeatingRuntime EnsureRuntime(HistoricalEventInstance instance)
        {
            if (instance.accessionScene == null) instance.accessionScene = new HistoricalAccessionSceneRuntime();
            return instance.accessionScene.seating ?? (instance.accessionScene.seating = new HistoricalCeremonySeatingRuntime());
        }

        private static Map FindEventMap(HistoricalEventInstance instance) => Find.Maps?.FirstOrDefault(map => map != null
            && !map.IsPocketMap && !map.Disposed && map.Tile.Valid && (int)map.Tile == instance.targetTileId);

        private static int ExpectedAudienceCount(HistoricalEventInstance instance, Map map,
            HistoricalCeremonySeatingDef definition, List<IntVec3> audienceArea)
        {
            HistoricalAccessionSceneDef scene = instance?.Definition?.milestoneSceneDefName.NullOrEmpty() == false
                ? DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(instance.Definition.milestoneSceneDefName) : null;
            if (scene == null) return -1;
            var crowd = new HashSet<IntVec3>(GetZoneCells(map, definition.crowdAreaMarkerId));
            int residents = map.mapPawns.AllPawnsSpawned.Count(pawn => pawn != null
                && CivilianResidentIdentity.IsCivilianResident(pawn) && crowd.Contains(pawn.Position));
            return Math.Max(0, scene.officialCount + scene.crowdCount + residents);
        }

        private static bool TryBuildAreas(HistoricalEventInstance instance, Map map,
            out HistoricalCeremonySeatingDef definition, out List<IntVec3> seatingArea,
            out List<IntVec3> audienceArea, out List<IntVec3> excluded)
        {
            definition = ConfigurationFor(instance);
            seatingArea = new List<IntVec3>();
            audienceArea = new List<IntVec3>();
            excluded = new List<IntVec3>();
            if (definition == null || map == null) return false;
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (layouts == null)
            {
                SetUnavailable(instance, "地图 Marker 数据未加载，无法识别观礼及座位区域。");
                return false;
            }
            List<IntVec3> eventArea = GetZoneCells(map, definition.eventAreaMarkerId);
            List<IntVec3> officials = GetZoneCells(map, definition.officialPositionsMarkerId);
            List<IntVec3> crowd = GetZoneCells(map, definition.crowdAreaMarkerId);
            if (eventArea.Count == 0 || officials.Count + crowd.Count == 0)
            {
                SetUnavailable(instance, "缺少仪式场地或臣属 / 群众观礼区域 Marker。座位系统不会扫描整张地图。");
                if (instance.accessionScene?.seating?.unavailableWarningLogged != true)
                {
                    EnsureRuntime(instance).unavailableWarningLogged = true;
                    Log.Warning("[RimHistory] Zheng accession seating unavailable on Tile " + instance.targetTileId
                        + ": eventArea, officialPositions and crowdArea Zone Markers are required.");
                }
                return false;
            }
            var eventSet = new HashSet<IntVec3>(eventArea);
            audienceArea = officials.Concat(crowd).Where(eventSet.Contains).Distinct().ToList();
            EasternZhouBattleMarker dedicated = layouts.GetMarkerById(map, definition.seatingAreaMarkerId);
            if (dedicated?.Shape == "Zone")
                seatingArea = layouts.GetZoneCells(map, definition.seatingAreaMarkerId)
                    .Where(eventSet.Contains).Distinct().ToList();
            if (seatingArea.Count == 0) seatingArea = audienceArea.ToList();
            excluded = ResolveMarkerCells(map, definition.mainPositionMarkerId)
                .Concat(ResolveMarkerCells(map, definition.hostPositionMarkerId))
                .Concat(GetZoneCells(map, definition.guardPositionsMarkerId))
                .Concat(ResolveMarkerCells(map, definition.entrancePositionMarkerId))
                .Concat(ResolveMarkerCells(map, definition.exitPositionMarkerId))
                .Concat(ResolveMarkerCells(map, definition.assemblyPositionMarkerId))
                .Concat(instance.accessionScene?.layout?.protectedRouteCells ?? new List<IntVec3>())
                .Distinct().ToList();
            seatingArea.RemoveAll(excluded.Contains);
            if (seatingArea.Count == 0)
            {
                SetUnavailable(instance, "观礼区域没有可用于普通座位的地格。正式仪式仍会按原流程继续。");
                return false;
            }
            return true;
        }

        private static void SetUnavailable(HistoricalEventInstance instance, string reason)
        {
            HistoricalCeremonySeatingRuntime runtime = EnsureRuntime(instance);
            runtime.unavailableReason = reason;
        }

        private static List<IntVec3> GetZoneCells(Map map, string markerId)
        {
            if (map == null || markerId.NullOrEmpty()) return new List<IntVec3>();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
            return marker?.Shape == "Zone" ? layouts.GetZoneCells(map, markerId)
                .Where(cell => cell.InBounds(map)).Distinct().ToList() : new List<IntVec3>();
        }

        private static List<IntVec3> ResolveMarkerCells(Map map, string markerId)
        {
            if (map == null || markerId.NullOrEmpty()) return new List<IntVec3>();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
            if (marker?.Shape == "Zone") return GetZoneCells(map, markerId);
            if (marker?.Shape == "Point" && layouts.TryGetPointCell(map, markerId, out IntVec3 point)
                && point.InBounds(map)) return new List<IntVec3> { point };
            return new List<IntVec3>();
        }

        private static List<Building> FindSeats(Map map, IEnumerable<IntVec3> areaCells,
            IEnumerable<IntVec3> excludedCells, HistoricalCeremonySeatingDef definition)
        {
            var area = new HashSet<int>((areaCells ?? Enumerable.Empty<IntVec3>()).Where(cell => cell.InBounds(map))
                .Select(map.cellIndices.CellToIndex));
            var excluded = new HashSet<int>((excludedCells ?? Enumerable.Empty<IntVec3>()).Where(cell => cell.InBounds(map))
                .Select(map.cellIndices.CellToIndex));
            var seats = new Dictionary<int, Building>();
            foreach (IntVec3 cell in areaCells ?? Enumerable.Empty<IntVec3>())
            foreach (Thing thing in map.thingGrid.ThingsListAtFast(cell))
            {
                if (!(thing is Building building) || !HistoricalSeatEvaluator.IsSeat(building, definition)
                    || !HistoricalSeatEvaluator.FootprintInside(building, area, map)
                    || building.OccupiedRect().Cells.Any(occupied => excluded.Contains(map.cellIndices.CellToIndex(occupied)))) continue;
                seats[building.thingIDNumber] = building;
            }
            return seats.Values.OrderBy(seat => seat.Position.z).ThenBy(seat => seat.Position.x)
                .ThenBy(seat => seat.thingIDNumber).ToList();
        }

        private static void UpdateSeatCounts(Map map, HistoricalCeremonySeatingRuntime runtime,
            HistoricalCeremonySeatingDef definition, IEnumerable<IntVec3> audienceArea, IEnumerable<IntVec3> excluded)
        {
            List<Building> seats = FindSeats(map, runtime.seatingAreaCells, excluded, definition);
            runtime.totalSeatBuildingCount = seats.Count;
            runtime.currentValidSeatCount = seats.Count(seat => !HistoricalSeatEvaluator.OccupiedByPawn(seat)
                && runtime.eligibleAudience.Any(pawn => pawn != null && pawn.Spawned && pawn.Map == map
                    && HistoricalSeatEvaluator.ReachableAndReservable(pawn, seat)));
            // With no formal list yet, count currently unoccupied seats as the preview supply.
            if (!runtime.audienceInitialized)
                runtime.currentValidSeatCount = seats.Count(seat => !HistoricalSeatEvaluator.OccupiedByPawn(seat));
        }

        private static void AssignAvailableSeats(HistoricalEventInstance instance, Map map, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime sceneRuntime, HistoricalCeremonySeatingRuntime runtime,
            HistoricalCeremonySeatingDef definition)
        {
            List<Building> seats = FindSeats(map, runtime.seatingAreaCells, runtime.excludedCells, definition);
            var assigned = new HashSet<int>();
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.assignments
                .OrderBy(item => item.audienceArea == "royal-clan" ? 0 : item.audienceArea == "official" ? 1
                    : item.audienceArea == "guest" ? 2 : 3)
                .ThenBy(item => item.standingCell.z).ThenBy(item => item.standingCell.x).ThenBy(item => item.pawn?.thingIDNumber ?? int.MaxValue))
            {
                Pawn pawn = assignment.pawn;
                if (!IsLiveOnMap(pawn)) continue;
                if (assignment.seat != null && assignment.seat.Spawned && assignment.seat.Map == map)
                {
                    assigned.Add(assignment.seat.thingIDNumber);
                    continue;
                }
                IEnumerable<Building> candidates = seats.Where(seat => !assigned.Contains(seat.thingIDNumber)
                    && !HistoricalSeatEvaluator.OccupiedByPawn(seat, pawn))
                    .OrderBy(seat => IsInPreferredArea(seat, assignment.audienceArea, map, runtime) ? 0 : 1)
                    .ThenBy(seat => seat.Position.DistanceToSquared(assignment.standingCell))
                    .ThenBy(seat => seat.Position.z).ThenBy(seat => seat.Position.x).ThenBy(seat => seat.thingIDNumber);
                int attempts = 0;
                foreach (Building seat in candidates)
                {
                    if (attempts++ > definition.maxSeatReassignmentAttempts) break;
                    if (!HistoricalSeatEvaluator.ReachableAndReservable(pawn, seat)) continue;
                    JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(JobDefName);
                    if (jobDef == null) break;
                    Job job = JobMaker.MakeJob(jobDef, seat, seat);
                    job.playerForced = true;
                    if (!pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc)) continue;
                    assignment.seat = seat;
                    assignment.everAssigned = true;
                    assigned.Add(seat.thingIDNumber);
                    break;
                }
            }
            runtime.audienceControlActive = true;
        }

        private static bool IsInPreferredArea(Building seat, string audienceArea, Map map, HistoricalCeremonySeatingRuntime runtime)
        {
            if (seat == null || map == null) return false;
            List<IntVec3> preferred = audienceArea == "official"
                ? GetZoneCells(map, ConfigurationFor(HistoricalEventManager.Current?.AllInstances?.FirstOrDefault(i => i?.accessionScene?.seating == runtime))?.officialPositionsMarkerId)
                : GetZoneCells(map, ConfigurationFor(HistoricalEventManager.Current?.AllInstances?.FirstOrDefault(i => i?.accessionScene?.seating == runtime))?.crowdAreaMarkerId);
            return preferred.Contains(seat.Position);
        }

        private static void ReconcileAssignments(HistoricalEventInstance instance, Map map,
            HistoricalAccessionSceneDef scene, HistoricalAccessionSceneRuntime sceneRuntime,
            HistoricalCeremonySeatingRuntime runtime)
        {
            if (map == null || map.Disposed || sceneRuntime.phase >= 3 || runtime.snapshotCaptured) return;
            HistoricalCeremonySeatingDef definition = ConfigurationFor(instance);
            if (definition == null) return;
            bool needsRetry = false;
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.assignments)
            {
                if (assignment.pawn == null || !IsLiveOnMap(assignment.pawn)) continue;
                if (assignment.seat != null && assignment.seat.Spawned && assignment.seat.Map == map)
                {
                    if (IsActuallySeated(assignment, map)) continue;
                    if (assignment.pawn?.CurJob?.GetCachedDriver(assignment.pawn) is JobDriver_HistoricalCeremonySit) continue;
                }
                if (assignment.reassignmentAttempts >= definition.maxSeatReassignmentAttempts)
                {
                    assignment.seat = null;
                    ReturnToStanding(assignment, map);
                    continue;
                }
                if (assignment.seat != null) assignment.reassignmentAttempts++;
                assignment.seat = null;
                needsRetry = true;
            }
            if (needsRetry) AssignAvailableSeats(instance, map, scene, sceneRuntime, runtime, definition);
        }

        private static void ReturnToStanding(HistoricalCeremonySeatAssignment assignment, Map map)
        {
            Pawn pawn = assignment?.pawn;
            IntVec3 destination = assignment?.standingCell ?? IntVec3.Invalid;
            if (pawn == null || !pawn.Spawned || pawn.Map != map || !destination.InBounds(map)
                || !destination.Standable(map) || pawn.Position == destination) return;
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, destination), JobTag.Misc);
        }

        private static bool IsLiveOnMap(Pawn pawn) => pawn != null && pawn.Spawned && !pawn.Destroyed
            && !pawn.Dead && pawn.Map != null;

    }

    /// <summary>Uses RimWorld's own sit-facing-building driver and sit rendering.</summary>
    public sealed class JobDriver_HistoricalCeremonySit : JobDriver_SitFacingBuilding
    {
        protected override void ModifyPlayToil(Toil toil)
        {
            base.ModifyPlayToil(toil);
            toil.defaultCompleteMode = ToilCompleteMode.Never;
            toil.defaultDuration = int.MaxValue;
            toil.handlingFacing = false;
            toil.tickAction += () =>
            {
                IntVec3 target = HistoricalCeremonySeatingService.FacingCellFor(pawn);
                if (target.IsValid && pawn.Spawned)
                    pawn.Rotation = Rot4.FromAngleFlat((target.ToVector3Shifted() - pawn.DrawPos).AngleFlat());
            };
        }
    }
}
