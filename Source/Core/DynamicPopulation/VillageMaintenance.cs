using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageMaintenanceEventKind
    {
        VillageResidentNeedsBasicCare, VillageResidentStartedNursing, VillageResidentCompletedNursing,
        VillageResidentReceivedBasicTend, VillageResidentRescued, VillageResidentVisitedPatient,
        VillageResidentRecovered, VillageResidentReturnedToNormalLife, VillageResidentStartedCleaning,
        VillageResidentCompletedCleaning, VillageResidentCleanedOwnHome, VillageResidentCleanedCommunalHall,
        VillageResidentCleanedDiningArea, VillageResidentCleanedVillagePath, VillageResidentStartedRepair,
        VillageResidentCompletedRepair, VillageResidentRepairedOwnHome, VillageResidentRepairedCommunalHall,
        VillageResidentRepairedBed, VillageResidentRepairedFurniture, VillageFireDetected,
        VillageResidentStartedFirefighting, VillageResidentExtinguishedFire, VillageResidentRetreatedFromFire,
        VillageFireEmergencyEnded, VillageResidentStartedPostFireCleanup
    }

    public sealed class VillageMaintenanceEventArgs : EventArgs
    {
        public VillageMaintenanceEventKind Kind { get; internal set; }
        public string VillageId { get; internal set; }
        public string ResidentId { get; internal set; }
        public string CaregiverResidentId { get; internal set; }
        public string PatientResidentId { get; internal set; }
        public string HouseholdId { get; internal set; }
        public bool IsSpouseCare { get; internal set; }
        public string CareType { get; internal set; }
        public List<string> ActualTendedHediffs { get; internal set; } = new List<string>();
        public float ActualTendQuality { get; internal set; }
        public bool UsedRealMedicine { get; internal set; }
        public bool IsPlayerMedicalIntervention { get; internal set; }
        public string FunctionalAreaId { get; internal set; }
        public string ActualFilthDef { get; internal set; }
        public int CleanedFilthCount { get; internal set; }
        public bool IsOwnResidentialRoom { get; internal set; }
        public bool IsAfterMeal { get; internal set; }
        public int FacilityThingId { get; internal set; }
        public string FacilityDefName { get; internal set; }
        public int HitPointsBefore { get; internal set; }
        public int HitPointsAfter { get; internal set; }
        public int ActualHitPointsRestored { get; internal set; }
        public float FireSize { get; internal set; }
        public int EventTick { get; internal set; }
    }

    /// <summary>One shared boundary and exclusion service for all routine village maintenance.</summary>
    public static class VillageMaintenanceScopeService
    {
        private static readonly string[] AreaTypes =
        {
            "ResidentialRoom", "CommunalHall", "DiningArea", "RecreationArea", "FoodStorageArea", "CorridorArea"
        };

        public static bool IsVillageMap(Map map, string villageId, out VillageConstructionProject project,
            out HistoricalVillageMaintenancePolicyDef policy)
        {
            project = map == null || map.Disposed ? null : VillageConstructionService.GetProject(map);
            policy = VillageMaintenanceService.PolicyFor(villageId);
            return project != null && policy != null && policy.villageId == villageId && project.VillageId == villageId
                && project.Enabled && (project.HasEverActivated || project.VillageState == HistoricalVillageConstructionState.Active);
        }

        public static HashSet<IntVec3> GetCells(Map map, VillageConstructionProject project,
            HistoricalVillageMaintenancePolicyDef policy, bool allowOutdoor, IEnumerable<string> markerExclusions = null)
        {
            var allowed = new HashSet<IntVec3>();
            if (map == null || project == null || policy == null) return allowed;
            foreach (string type in AreaTypes)
                allowed.UnionWith(HistoricalVillageBlueprintService.GetAreas(project, map, type));
            if (project.StandardBlueprintRegistered)
            {
                HistoricalBuildingPlanDef plan = project.BlueprintDefName.NullOrEmpty()
                    ? null : DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(project.BlueprintDefName);
                string markerId = plan?.activityAreaMarkerId;
                if (markerId.NullOrEmpty()) markerId = "zw_village_activity_area";
                EasternZhouLocalTerrainLayoutWorldComponent layout = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                foreach (IntVec3 cell in layout?.GetZoneCells(map, markerId) ?? new List<IntVec3>())
                    if (cell.InBounds(map)) allowed.Add(cell);
            }
            EasternZhouLocalTerrainLayoutWorldComponent markers = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            HashSet<IntVec3> excluded = HistoricalBanquetService.ReservedFoodAreaCells(map);
            IEnumerable<string> excludedMarkerIds = markerExclusions ?? policy.excludedMarkerIds
                ?? new List<string> { "zw_accession_event_area", "zw_accession_feast_area" };
            foreach (string markerId in excludedMarkerIds.Where(id => !id.NullOrEmpty()).Distinct())
                foreach (IntVec3 cell in markers?.GetZoneCells(map, markerId) ?? new List<IntVec3>())
                    if (cell.InBounds(map)) excluded.Add(cell);
            return new HashSet<IntVec3>(allowed.Where(cell => cell.InBounds(map)
                && (allowOutdoor || map.roofGrid.Roofed(cell))
                && !excluded.Contains(cell)));
        }

        public static bool IsHistoricalEventExcludedArea(Map map, IntVec3 cell,
            HistoricalVillageMaintenancePolicyDef policy = null, EasternZhouLocalTerrainLayoutWorldComponent markers = null,
            IEnumerable<string> markerExclusions = null)
        {
            if (map == null || !cell.InBounds(map)) return true;
            if (HistoricalBanquetService.IsReservedBanquetFoodArea(map, cell)) return true;
            markers = markers ?? Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            IEnumerable<string> ids = markerExclusions ?? policy?.excludedMarkerIds ?? new List<string> { "zw_accession_event_area", "zw_accession_feast_area" };
            foreach (string id in ids)
            {
                EasternZhouBattleMarker marker = markers?.GetMarkerById(map, id);
                if (marker?.Shape == "Zone" && markers.IsCellInMarkerZone(map, id, cell)) return true;
            }
            return false;
        }

        public static string FunctionalAreaAt(VillageConstructionProject project, Map map, IntVec3 cell)
        {
            foreach (VillageFunctionalAreaRecord area in project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                if (area != null && HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(cell))
                    return area.AreaId;
            return "VillageActivityArea";
        }

        public static bool IsValidCell(Map map, VillageConstructionProject project,
            HistoricalVillageMaintenancePolicyDef policy, IntVec3 cell, bool allowOutdoor)
        {
            if (!cell.InBounds(map) || IsHistoricalEventExcludedArea(map, cell, policy)) return false;
            return GetCells(map, project, policy, allowOutdoor).Contains(cell);
        }
    }

    internal sealed class MapComponent_VillageMaintenance : MapComponent
    {
        private readonly List<Filth> filth = new List<Filth>();
        private readonly List<Building> buildings = new List<Building>();
        private readonly List<Fire> fires = new List<Fire>();
        private readonly HashSet<int> knownFireIds = new HashSet<int>();
        private HashSet<IntVec3> fireScopeCells = new HashSet<IntVec3>();
        private int nextFireScopeRefreshTick;
        private int nextCleaningScanTick;
        private int nextRepairScanTick;
        private int nextFireScanTick;
        private int nextBudgetTick;

        public MapComponent_VillageMaintenance(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            filth.Clear(); buildings.Clear(); fires.Clear(); knownFireIds.Clear(); fireScopeCells.Clear();
            nextFireScopeRefreshTick = 0;
            nextCleaningScanTick = nextRepairScanTick = nextFireScanTick = nextBudgetTick = 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                filth.Clear(); buildings.Clear(); fires.Clear(); knownFireIds.Clear(); fireScopeCells.Clear();
                nextFireScopeRefreshTick = 0;
                nextCleaningScanTick = nextRepairScanTick = nextFireScanTick = nextBudgetTick = 0;
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (map == null || map.Disposed || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            HistoricalVillageMaintenancePolicyDef policy = VillageMaintenanceService.PolicyForMap(map);
            if (policy == null)
            {
                filth.Clear(); buildings.Clear(); fires.Clear(); knownFireIds.Clear(); fireScopeCells.Clear();
                nextFireScopeRefreshTick = 0;
                return;
            }
            if (now >= nextCleaningScanTick)
            {
                nextCleaningScanTick = now + policy.cleaningScanIntervalTicks;
                RebuildFilth(policy);
            }
            if (now >= nextRepairScanTick)
            {
                nextRepairScanTick = now + policy.repairScanIntervalTicks;
                RebuildBuildings(policy);
            }
            if (now >= nextFireScanTick)
            {
                nextFireScanTick = now + 120;
                RebuildFires(policy);
            }
            if (now >= nextBudgetTick)
            {
                nextBudgetTick = now + 60;
                UpdateMaintenanceBudgets(policy, now);
                AbortUnsafeFireJobs(policy);
            }
        }

        internal IEnumerable<Filth> FilthTargets(string villageId) => filth.Where(item => item?.Spawned == true && item.Map == map);
        internal IEnumerable<Building> RepairTargets(string villageId) => buildings.Where(item => item?.Spawned == true && item.Map == map);
        internal IEnumerable<Fire> FireTargets(string villageId) => fires.Where(item => item?.Spawned == true
            && item.Map == map && VillageMaintenanceService.IsSafeFireTarget(item, villageId, fireScopeCells));
        internal bool ContainsFilthTarget(Filth target, string villageId) => map != null && target?.Map == map
            && filth.Contains(target) && VillageMaintenanceScopeService.IsVillageMap(map, villageId, out _, out _);
        internal bool ContainsRepairTarget(Building target, string villageId) => map != null && target?.Map == map
            && buildings.Contains(target) && VillageMaintenanceScopeService.IsVillageMap(map, villageId, out _, out _);

        private void RebuildFilth(HistoricalVillageMaintenancePolicyDef policy)
        {
            long scanStartedAt = VillagePerformanceDiagnostics.Begin();
            filth.Clear();
            if (!VillageMaintenanceScopeService.IsVillageMap(map, policy.villageId, out VillageConstructionProject project, out _)) return;
            HashSet<IntVec3> cells = VillageMaintenanceScopeService.GetCells(map, project, policy, policy.allowOutdoorCleaning);
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Filth))
                if (thing is Filth dirt && dirt.Spawned && cells.Contains(dirt.Position)
                    && !VillageMaintenanceScopeService.IsHistoricalEventExcludedArea(map, dirt.Position, policy)) filth.Add(dirt);
            VillagePerformanceDiagnostics.Report("VillageMaintenance.RebuildFilth", map, scanStartedAt,
                "scopeCells=" + cells.Count + ", targets=" + filth.Count);
        }

        private void RebuildBuildings(HistoricalVillageMaintenancePolicyDef policy)
        {
            long scanStartedAt = VillagePerformanceDiagnostics.Begin();
            buildings.Clear();
            if (!VillageMaintenanceScopeService.IsVillageMap(map, policy.villageId, out VillageConstructionProject project, out _)) return;
            HashSet<IntVec3> cells = VillageMaintenanceScopeService.GetCells(map, project, policy, policy.allowOutdoorRepair);
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
                if (thing is Building building && building.Spawned && cells.Contains(building.Position)
                    && VillageMaintenanceService.IsAllowedRepairDef(building.def.defName, policy)) buildings.Add(building);
            VillagePerformanceDiagnostics.Report("VillageMaintenance.RebuildBuildings", map, scanStartedAt,
                "scopeCells=" + cells.Count + ", targets=" + buildings.Count);
        }

        private void RebuildFires(HistoricalVillageMaintenancePolicyDef policy)
        {
            long scanStartedAt = VillagePerformanceDiagnostics.Begin();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now >= nextFireScopeRefreshTick)
            {
                fireScopeCells = VillageMaintenanceScopeService.IsVillageMap(map, policy.villageId,
                    out VillageConstructionProject project, out _)
                    ? VillageMaintenanceScopeService.GetCells(map, project, policy, true)
                    : new HashSet<IntVec3>();
                nextFireScopeRefreshTick = now + 1250;
            }
            fires.Clear();
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Fire))
            {
                if (!(thing is Fire fire) || !fire.Spawned || !fireScopeCells.Contains(fire.Position)) continue;
                fires.Add(fire);
                if (knownFireIds.Add(fire.thingIDNumber))
                    VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                    {
                        Kind = VillageMaintenanceEventKind.VillageFireDetected, VillageId = policy.villageId,
                        FacilityThingId = fire.thingIDNumber, FacilityDefName = fire.def.defName,
                        FireSize = fire.fireSize, EventTick = Find.TickManager?.TicksGame ?? 0
                    });
            }
            knownFireIds.RemoveWhere(id => fires.All(fire => fire.thingIDNumber != id));
            VillagePerformanceDiagnostics.Report("VillageMaintenance.RebuildFires", map, scanStartedAt,
                "scopeCells=" + fireScopeCells.Count + ", targets=" + fires.Count);
        }

        private void UpdateMaintenanceBudgets(HistoricalVillageMaintenancePolicyDef policy, int now)
        {
            int day = VillageFuelMaintenanceService.CurrentLocalDay(map);
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    || resident.SettlementId != policy.villageId) continue;
                if (resident.VillageMaintenanceBudgetDay != day)
                {
                    resident.VillageMaintenanceBudgetDay = day;
                    resident.VillageMaintenanceTicksToday = 0;
                    resident.VillageMaintenanceWorkLastTick = now;
                }
                if (IsBudgetedJob(pawn.CurJob, resident))
                    resident.VillageMaintenanceTicksToday += Math.Max(1, Math.Min(60, now - resident.VillageMaintenanceWorkLastTick));
                resident.VillageMaintenanceWorkLastTick = now;
            }
        }

        private static bool IsBudgetedJob(Job job, CivilianResidentRecord resident) => job != null
            && (job.def == JobDefOf.Clean || job.def == JobDefOf.Repair
                || job.def == DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageBasicTend"))
            && !string.Equals(resident.CurrentMaintenanceType, "Firefighting", StringComparison.Ordinal);

        private void AbortUnsafeFireJobs(HistoricalVillageMaintenancePolicyDef policy)
        {
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn?.CurJob == null || pawn.CurJob.def != JobDefOf.BeatFire
                    || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    || resident.SettlementId != policy.villageId) continue;
                Fire target = pawn.CurJob.targetA.Thing as Fire;
                if (!VillageMaintenanceService.IsSafeFirefighter(pawn, target, policy))
                {
                    VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                    {
                        Kind = VillageMaintenanceEventKind.VillageResidentRetreatedFromFire,
                        VillageId = resident.SettlementId, ResidentId = resident.ResidentId,
                        FacilityThingId = target?.thingIDNumber ?? -1, FacilityDefName = target?.def?.defName,
                        FireSize = target?.fireSize ?? 0f, EventTick = Find.TickManager?.TicksGame ?? 0
                    });
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }
    }

    public static class VillageMaintenanceService
    {
        public static event EventHandler<VillageMaintenanceEventArgs> EventRaised;
        private static readonly HashSet<string> defaultRepairDefs = new HashSet<string>(new[]
        {
            "Wall", "Door", "Column", "Bed", "DoubleBed", "Bedroll", "BedrollDouble",
            "EndTable", "Dresser", "Table1x2c", "DiningChair", "Stool", "Armchair", "Shelf",
            "TorchLamp", "TorchWallLamp", "Brazier", "ChessTable", "PokerTable", "BilliardsTable",
            "PlantPot", "SculptureSmall", "SculptureLarge", "SculptureGrand"
        }, StringComparer.Ordinal);

        public static HistoricalVillageMaintenancePolicyDef PolicyFor(string villageId) =>
            DefDatabase<HistoricalVillageMaintenancePolicyDef>.AllDefsListForReading.FirstOrDefault(item => item?.villageId == villageId);

        internal static HistoricalVillageMaintenancePolicyDef PolicyForMap(Map map)
        {
            VillageConstructionProject project = map == null || map.Disposed ? null : VillageConstructionService.GetProject(map);
            return project == null ? null : PolicyFor(project.VillageId);
        }

        public static bool IsAllowedRepairDef(string defName, HistoricalVillageMaintenancePolicyDef policy) =>
            !string.IsNullOrEmpty(defName) && (policy?.supportedRepairFacilityDefs?.Contains(defName) == true
                || (policy?.supportedRepairFacilityDefs == null || policy.supportedRepairFacilityDefs.Count == 0)
                    && defaultRepairDefs.Contains(defName))
                && policy?.excludedRepairFacilityDefs?.Contains(defName) != true;

        public static bool IsValidFilthTarget(Filth item, string villageId)
        {
            if (item == null || !item.Spawned || item.Destroyed || item.Map == null
                || !VillageMaintenanceScopeService.IsVillageMap(item.Map, villageId, out VillageConstructionProject project,
                    out HistoricalVillageMaintenancePolicyDef policy)) return false;
            if (VillageMaintenanceScopeService.IsHistoricalEventExcludedArea(item.Map, item.Position, policy)) return false;
            return VillageMaintenanceScopeService.GetCells(item.Map, project, policy, policy.allowOutdoorCleaning).Contains(item.Position);
        }

        public static bool IsValidRepairTarget(Building building, string villageId)
        {
            if (building == null || !building.Spawned || building.Destroyed || building is Frame
                || building.MaxHitPoints <= 0 || building.HitPoints >= building.MaxHitPoints
                || !IsAllowedRepairDef(building.def?.defName, PolicyFor(villageId))
                || building.GetComp<CompBreakdownable>()?.BrokenDown == true
                || !VillageMaintenanceScopeService.IsVillageMap(building.Map, villageId, out VillageConstructionProject project,
                    out HistoricalVillageMaintenancePolicyDef policy)
                || VillageMaintenanceScopeService.IsHistoricalEventExcludedArea(building.Map, building.Position, policy)) return false;
            return VillageMaintenanceScopeService.GetCells(building.Map, project, policy, policy.allowOutdoorRepair).Contains(building.Position);
        }

        public static bool IsSafeFireTarget(Fire fire, string villageId, HashSet<IntVec3> cachedAreaCells = null)
        {
            if (fire == null || !fire.Spawned || fire.Destroyed || fire.Map == null
                || !VillageMaintenanceScopeService.IsVillageMap(fire.Map, villageId, out VillageConstructionProject project,
                    out HistoricalVillageMaintenancePolicyDef policy)
                || fire.fireSize > policy.maximumSafeFireSize) return false;
            HashSet<IntVec3> cells = cachedAreaCells ?? VillageMaintenanceScopeService.GetCells(fire.Map, project, policy, true);
            if (!cells.Contains(fire.Position)) return false;
            Room room = fire.Position.GetRoom(fire.Map);
            bool inFunctionalArea = project.FunctionalAreas?.Any(area => area != null
                && HistoricalVillageBlueprintService.GetAreaCells(project, fire.Map, area.AreaId).Contains(fire.Position)) == true;
            if ((room == null || room.PsychologicallyOutdoors) && !inFunctionalArea) return false;
            if (room != null && room.Temperature > policy.maximumSafeRoomTemperature) return false;
            int nearby = fire.Map.listerThings.ThingsInGroup(ThingRequestGroup.Fire).OfType<Fire>()
                .Count(other => other != fire && other.Position.DistanceToSquared(fire.Position) <= 36f);
            if (nearby + 1 > policy.maximumNearbyFires) return false;
            return !HasHostileNear(fire.Map, fire.Position, 20);
        }

        internal static bool IsSafeFirefighter(Pawn pawn, Fire fire, HistoricalVillageMaintenancePolicyDef policy)
        {
            if (pawn?.Spawned != true || pawn.Downed || pawn.Dead || fire?.Spawned != true || fire.Map != pawn.Map
                || fire.fireSize > policy.maximumSafeFireSize
                || HealthAIUtility.ShouldSeekMedicalRest(pawn) || HistoricalCinematicManager.IsControlled(pawn)
                || HistoricalCeremonySeatingService.IsControlled(pawn)) return false;
            if (fire.Position.GetRoom(pawn.Map) is Room room && room.Temperature > policy.maximumSafeRoomTemperature) return false;
            bool otherNearbyFire = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.Fire).OfType<Fire>()
                .Any(other => other != fire && other.Position.DistanceToSquared(pawn.Position) <= 36f);
            return !otherNearbyFire && !HasHostileNear(pawn.Map, pawn.Position, 20) && !HasHostileNear(pawn.Map, fire.Position, 20);
        }

        private static bool HasHostileNear(Map map, IntVec3 cell, int radius) => map.mapPawns.AllPawnsSpawned.Any(other =>
            other != null && !other.Dead && !other.Downed && (other.Faction?.HostileTo(Faction.OfPlayer) == true
                || other.MentalStateDef == MentalStateDefOf.Manhunter || other.MentalStateDef == MentalStateDefOf.ManhunterPermanent)
            && other.Position.DistanceToSquared(cell) <= radius * radius);

        public static void Publish(VillageMaintenanceEventArgs args)
        {
            if (args == null) return;
            try { EventRaised?.Invoke(null, args); }
            catch (Exception exception) { Log.Warning("[RimHistory][VLS] Maintenance-event listener failed: " + exception.GetBaseException().Message); }
        }

        internal static bool IsCaregiverEligible(Pawn pawn, CivilianResidentRecord resident, VillageLifeContext context,
            HistoricalVillageMaintenancePolicyDef policy) =>
            CivilianFuelCompat.IsEligible(pawn, resident, context, policy);

        internal static bool IsPatient(Pawn patient, string villageId, out CivilianResidentRecord resident)
        {
            resident = null;
            return patient != null && patient.Spawned && !patient.Dead && patient.Map != null
                && CivilianResidentIdentity.TryGetResidentRecord(patient, out resident)
                && resident.SettlementId == villageId && resident.HasEverCompletedArrival && !resident.Departed
                && !resident.Dead && !resident.ArrivalInProgress
                && !HistoricalCinematicManager.IsControlled(patient) && !HistoricalCeremonySeatingService.IsControlled(patient);
        }

        internal static bool HasNursingNeed(Pawn patient) => patient?.health?.hediffSet?.GetHediffsTendable()?.Any() == true
            && HealthAIUtility.ShouldBeTendedNowByPlayer(patient);

        internal static bool HasBudget(Pawn pawn, CivilianResidentRecord resident, HistoricalVillageMaintenancePolicyDef policy)
        {
            int day = VillageFuelMaintenanceService.CurrentLocalDay(pawn.Map);
            if (resident.VillageMaintenanceBudgetDay != day)
            {
                resident.VillageMaintenanceBudgetDay = day;
                resident.VillageMaintenanceTicksToday = 0;
            }
            // RimWorld's 16-hour waking period is 40,000 ticks. Reserve 75% for ordinary life.
            return resident.VillageMaintenanceTicksToday < 40000f * policy.normalMaintenanceTimeBudgetRatio;
        }

        internal static bool IsInRestOrMealWindow(VillageLifeContext context, CivilianResidentRecord resident)
        {
            if (context == null) return true;
            float hour = context.LocalHour;
            return context.CurrentActivity == VillageResidentActivityState.Sleeping
                || context.Phase == VillageLifePhase.MiddayRest || context.Phase == VillageLifePhase.EveningGathering
                || context.Phase == VillageLifePhase.ReturnHome || context.Phase == VillageLifePhase.NightSleep
                || hour < 8f || (hour >= 12f && hour < 13f) || (hour >= 17f && hour < 18f)
                || (hour >= 18f && hour < 22f) || hour >= 22f;
        }

        internal static int EligibleAdults(Map map, string villageId) => CivilianResidentGenerator.GetSpawnedResidents(map, villageId)
            .Count(pawn => pawn != null && !pawn.Dead && !pawn.Downed && pawn.DevelopmentalStage == DevelopmentalStage.Adult
                && !HealthAIUtility.ShouldSeekMedicalRest(pawn));

        internal static bool WithinBudgetRatio(int active, int adults, float ratio) => active < Math.Max(1, (int)Math.Floor(adults * ratio));

        internal static void BeginSession(CivilianResidentRecord resident, Pawn pawn, string type, Thing target, Pawn patient = null)
        {
            resident.CurrentMaintenanceSessionId = (resident.ResidentId ?? "resident") + ":" + type + ":"
                + (Find.TickManager?.TicksGame ?? 0) + ":" + (target?.thingIDNumber ?? -1);
            resident.CurrentMaintenanceType = type;
            resident.CurrentMaintenanceTargetThingId = target?.thingIDNumber ?? -1;
            resident.CurrentMaintenanceTargetResidentThingId = patient?.thingIDNumber ?? -1;
            resident.CurrentMaintenanceStartedTick = Find.TickManager?.TicksGame ?? 0;
            resident.CurrentMaintenanceHitPointsBefore = (target as Building)?.HitPoints ?? 0;
            resident.VillageMaintenanceFailureUntilTick = 0;
        }

        internal static void ClearSession(CivilianResidentRecord resident, int now, int cooldown)
        {
            resident.CurrentMaintenanceSessionId = null;
            resident.CurrentMaintenanceType = null;
            resident.CurrentMaintenanceTargetThingId = -1;
            resident.CurrentMaintenanceTargetResidentThingId = -1;
            resident.CurrentMaintenanceStartedTick = 0;
            resident.CurrentMaintenanceHitPointsBefore = 0;
            resident.VillageMaintenanceFailureUntilTick = now + cooldown;
        }

        internal static string Describe(Map map, string villageId)
        {
            HistoricalVillageMaintenancePolicyDef policy = PolicyFor(villageId);
            if (map == null || policy == null) return "日常生活维护：当前村庄未启用。";
            MapComponent_VillageMaintenance index = map.GetComponent<MapComponent_VillageMaintenance>();
            List<Pawn> residents = CivilianResidentGenerator.GetSpawnedResidents(map, villageId).ToList();
            int needCare = residents.Count(HasNursingNeed);
            int beingTended = residents.Count(patient => patient.CurJob?.def == JobDefOf.TendPatient
                || patient.CurJob?.def == DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageBasicTend"));
            int cleaning = residents.Count(pawn => pawn.CurJob?.def == JobDefOf.Clean);
            int repair = residents.Count(pawn => pawn.CurJob?.def == JobDefOf.Repair);
            int fireJobs = residents.Count(pawn => pawn.CurJob?.def == JobDefOf.BeatFire);
            int filthCount = index?.FilthTargets(villageId).Count() ?? 0;
            int repairCount = index?.RepairTargets(villageId).Count() ?? 0;
            int fireCount = index?.FireTargets(villageId).Count() ?? 0;
            int resting = residents.Count(pawn => HealthAIUtility.ShouldSeekMedicalRest(pawn));
            return "日常生活维护：居民自主护理、清洁与普通维修。"
                + "\n基础护理：需要护理 " + needCare + " 人 · 正在接受护理 " + beingTended + " 人 · 卧床休息 " + resting + " 人"
                + "\n环境清洁：合法待清理污物 " + filthCount + " 处 · 正在清洁 " + cleaning + " 人"
                + "\n建筑维修：待维修设施 " + repairCount + " 处 · 正在维修 " + repair + " 人"
                + "\n火灾状态：" + (fireCount == 0 ? "安全" : "村庄内可安全处理的火情 " + fireCount + " 处 · 正在灭火 " + fireJobs + " 人")
                + "\n被摧毁的建筑仍需玩家重建。";
        }
    }

    /// <summary>Adapter keeps VLS-003 eligibility authoritative and shared.</summary>
    internal static class CivilianFuelCompat
    {
        internal static bool IsEligible(Pawn pawn, CivilianResidentRecord resident, VillageLifeContext context,
            HistoricalVillageMaintenancePolicyDef policy)
        {
            if (pawn == null || resident == null || context?.Project == null || policy == null
                || resident.SettlementId != policy.villageId) return false;
            HistoricalVillageFuelPolicyDef fuel = VillageFuelMaintenanceService.PolicyFor(resident.SettlementId);
            return fuel != null && VillageFuelMaintenanceService.IsEligibleResident(pawn, resident, context.Project);
        }
    }

    internal sealed class VillageMaintenanceBehaviorProvider : IVillageLifeBehaviorProvider
    {
        public int Priority => 55;

        public bool TryCreateJob(VillageLifeContext context, out Job job)
        {
            job = null;
            Pawn pawn = context?.Pawn;
            CivilianResidentRecord resident = context?.Resident;
            HistoricalVillageMaintenancePolicyDef policy = resident == null ? null : VillageMaintenanceService.PolicyFor(resident.SettlementId);
            if (!CivilianFuelCompat.IsEligible(pawn, resident, context, policy)) return false;
            int now = context.GameTick;
            if (now < resident.NextVillageMaintenanceEvaluationTick || now < resident.VillageMaintenanceFailureUntilTick) return false;
            resident.NextVillageMaintenanceEvaluationTick = now + policy.nursingScanIntervalTicks
                + (int)((uint)resident.AppearanceSeed % 121u);
            MapComponent_VillageMaintenance index = pawn.Map.GetComponent<MapComponent_VillageMaintenance>();
            if (index == null) return false;

            if (policy.enableFireResponse && TryFireJob(context, policy, index, out job)) return true;
            if (policy.enablePatientRescue && TryRescueJob(context, policy, out job)) return true;
            if (policy.enableBasicNursing && TryCareJob(context, policy, index, true, out job)) return true;
            if (!VillageMaintenanceService.HasBudget(pawn, resident, policy)) return false;
            if (policy.enableBasicNursing && TryCareJob(context, policy, index, false, out job)) return true;
            if (policy.enablePatientVisits && !VillageMaintenanceService.IsInRestOrMealWindow(context, resident)
                && TryVisitJob(context, policy, out job)) return true;
            if (VillageMaintenanceService.IsInRestOrMealWindow(context, resident)) return false;
            if (policy.enableRepair && TryRepairJob(context, policy, index, out job)) return true;
            if (policy.enableCleaning && TryCleaningJob(context, policy, index, out job)) return true;
            return false;
        }

        private static bool TryFireJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy,
            MapComponent_VillageMaintenance index, out Job job)
        {
            job = null;
            Pawn pawn = context.Pawn;
            int adults = VillageMaintenanceService.EligibleAdults(pawn.Map, context.VillageId);
            int active = CivilianResidentGenerator.GetSpawnedResidents(pawn.Map, context.VillageId)
                .Count(item => item.CurJob?.def == JobDefOf.BeatFire);
            if (!VillageMaintenanceService.WithinBudgetRatio(active, adults, policy.maximumConcurrentFirefighters / (float)Math.Max(1, adults))) return false;
            Fire fire = index.FireTargets(context.VillageId)
                .Where(item => pawn.CanReserveAndReach(item, PathEndMode.Touch, Danger.Some)
                    && VillageMaintenanceService.IsSafeFirefighter(pawn, item, policy))
                .OrderBy(item => item.fireSize).ThenBy(item => item.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
            if (fire == null) return false;
            if (!pawn.CanReserve(fire)) return false;
            job = JobMaker.MakeJob(JobDefOf.BeatFire, fire);
            VillageMaintenanceService.BeginSession(context.Resident, pawn, "Firefighting", fire);
            VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
            {
                Kind = VillageMaintenanceEventKind.VillageResidentStartedFirefighting,
                VillageId = context.VillageId, ResidentId = context.ResidentId,
                FacilityThingId = fire.thingIDNumber, FacilityDefName = fire.def.defName,
                FireSize = fire.fireSize, EventTick = context.GameTick
            });
            return true;
        }

        private static bool TryCareJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy,
            MapComponent_VillageMaintenance index, bool urgentOnly, out Job job)
        {
            job = null;
            Pawn caregiver = context.Pawn;
            if (context.FoodLevel < 0.35f || context.RestLevel < 0.2f || !caregiver.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)) return false;
            bool emergencyOnly = VillageMaintenanceService.IsInRestOrMealWindow(context, context.Resident);
            List<(Pawn Patient, CivilianResidentRecord Record, int Urgency, int Family)> candidates =
                CivilianResidentGenerator.GetSpawnedResidents(caregiver.Map, context.VillageId)
                .Where(patient => patient != caregiver && VillageMaintenanceService.IsPatient(patient, context.VillageId,
                        out CivilianResidentRecord patientRecord) && patientRecord != null
                        && VillageMaintenanceService.HasNursingNeed(patient)
                        && (!urgentOnly || HealthAIUtility.ShouldBeTendedNowByPlayerUrgent(patient))
                        && (!emergencyOnly || HealthAIUtility.ShouldBeTendedNowByPlayerUrgent(patient))
                        && caregiver.CanReserveAndReach(patient, PathEndMode.Touch, Danger.Some)
                        && !HistoricalCinematicManager.IsControlled(patient)
                        && !HistoricalCeremonySeatingService.IsControlled(patient))
                    .Select(patient =>
                    {
                        CivilianResidentIdentity.TryGetResidentRecord(patient, out CivilianResidentRecord patientRecord);
                        bool spouse = caregiver.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, patient) == true;
                        bool sameHousehold = !string.IsNullOrEmpty(context.Resident.HouseholdId)
                            && context.Resident.HouseholdId == patientRecord?.HouseholdId;
                        int urgency = (HealthAIUtility.ShouldBeTendedNowByPlayerUrgent(patient) ? 10000 : 0)
                            + (int)Math.Min(999f, patient.health.hediffSet.GetHediffsTendable()
                                .Sum(hediff => Math.Max(0f, hediff.Severity) * 10f));
                        int family = spouse ? 2 : sameHousehold ? 1 : 0;
                        return (patient, patientRecord, urgency, family);
                    })
                    .OrderByDescending(item => item.urgency).ThenByDescending(item => item.family)
                    .ThenBy(item => item.patient.thingIDNumber).ToList();
            foreach (var candidate in candidates)
            {
                WorkGiver_Tend tendWorkGiver = new WorkGiver_Tend();
                if (!tendWorkGiver.HasJobOnThing(caregiver, candidate.Patient, true)) continue;
                JobDef customDef = DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageBasicTend");
                if (customDef == null) return false;
                job = JobMaker.MakeJob(customDef, candidate.Patient);
                VillageMaintenanceService.BeginSession(context.Resident, caregiver, "BasicNursing", candidate.Patient, candidate.Patient);
                return true;
            }
            return false;
        }

        private static bool TryRescueJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy, out Job job)
        {
            job = null;
            Pawn rescuer = context.Pawn;
            foreach (Pawn patient in CivilianResidentGenerator.GetSpawnedResidents(rescuer.Map, context.VillageId))
            {
                if (patient == rescuer || !patient.Downed || !VillageMaintenanceService.IsPatient(patient, context.VillageId,
                    out CivilianResidentRecord patientRecord) || !patient.Position.InBounds(rescuer.Map)
                    || VillageMaintenanceScopeService.IsHistoricalEventExcludedArea(rescuer.Map, patient.Position, policy)
                    || !HealthAIUtility.CanRescueNow(rescuer, patient, true)) continue;
                SettlementFacilityRecord bedRecord = CivilianResidentGenerator.GetAssignedBed(patient);
                SettlementFacilityRecord bedFacility = bedRecord == null ? null : SettlementFacilityRegistry.TryGetFacility(rescuer.Map, bedRecord.FacilityId);
                Thing bedThing = bedFacility == null || bedFacility.CellIndex < 0 ? null
                    : rescuer.Map.thingGrid.ThingsListAtFast(rescuer.Map.cellIndices.IndexToCell(bedFacility.CellIndex))
                        .FirstOrDefault(thing => thing.def?.defName == bedFacility.ThingDefName && thing.Faction?.IsPlayer != true);
                if (!(bedThing is Building_Bed bed) || !bed.Spawned || bed.Destroyed
                    || bedRecord.SettlementId != context.VillageId || bedRecord.CellIndex < 0
                    || !VillageMaintenanceScopeService.IsValidCell(rescuer.Map, context.Project, policy,
                        rescuer.Map.cellIndices.IndexToCell(bedRecord.CellIndex), false)
                    || bed.GetCurOccupant(Math.Max(0, patientRecord.SleepingSlotIndex)) != null
                    || !rescuer.CanReserveAndReach(patient, PathEndMode.Touch, Danger.Some)
                    || !rescuer.CanReserveAndReach(bed, PathEndMode.InteractionCell, Danger.Some)) continue;
                job = JobMaker.MakeJob(JobDefOf.Rescue, patient, bed);
                VillageMaintenanceService.BeginSession(context.Resident, rescuer, "PatientRescue", patient, patient);
                return true;
            }
            return false;
        }

        private static bool TryVisitJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy, out Job job)
        {
            job = null;
            Pawn visitor = context.Pawn;
            int activeVisitors = CivilianResidentGenerator.GetSpawnedResidents(visitor.Map, context.VillageId)
                .Count(target => target.CurJob?.def == JobDefOf.VisitSickPawn);
            if (activeVisitors >= policy.maximumConcurrentPatientVisitors
                || context.Resident.LastVillagePatientVisitTick > 0
                    && context.Resident.LastVillagePatientVisitTick + policy.patientVisitCooldownTicks > context.GameTick
                || context.FoodLevel < 0.50f || context.RestLevel < 0.35f) return false;
            Pawn patient = CivilianResidentGenerator.GetSpawnedResidents(visitor.Map, context.VillageId)
                .Where(target => target != visitor && VillageMaintenanceService.IsPatient(target, context.VillageId,
                    out CivilianResidentRecord patientRecord) && HealthAIUtility.ShouldSeekMedicalRest(target)
                    && !target.InBed() && visitor.CanReserveAndReach(target, PathEndMode.Touch, Danger.Some)
                    && !HistoricalCinematicManager.IsControlled(target) && !HistoricalCeremonySeatingService.IsControlled(target))
                .OrderByDescending(target => visitor.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, target) == true)
                .ThenBy(target => target.thingIDNumber).FirstOrDefault();
            if (patient == null || !visitor.CanReserve(patient)) return false;
            job = JobMaker.MakeJob(JobDefOf.VisitSickPawn, patient);
            context.Resident.LastVillagePatientVisitTick = context.GameTick;
            VillageMaintenanceService.BeginSession(context.Resident, visitor, "PatientVisit", patient, patient);
            return true;
        }

        private static bool TryRepairJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy,
            MapComponent_VillageMaintenance index, out Job job)
        {
            job = null;
            int adults = VillageMaintenanceService.EligibleAdults(context.Pawn.Map, context.VillageId);
            int active = CivilianResidentGenerator.GetSpawnedResidents(context.Pawn.Map, context.VillageId)
                .Count(item => item.CurJob?.def == JobDefOf.Repair);
            if (!VillageMaintenanceService.WithinBudgetRatio(active, adults, policy.maxConcurrentRepairRatio)) return false;
            WorkGiver_Repair repair = new WorkGiver_Repair();
            Building target = index.RepairTargets(context.VillageId)
                .Where(building => building.HitPoints / (float)building.MaxHitPoints < policy.normalRepairThreshold
                    && context.Pawn.CanReserveAndReach(building, PathEndMode.Touch, Danger.Some)
                    && VillageMaintenanceService.IsValidRepairTarget(building, context.VillageId)
                    && repair.HasJobOnThing(context.Pawn, building, true))
                .OrderByDescending(building => building.HitPoints / (float)building.MaxHitPoints <= policy.urgentRepairThreshold)
                .ThenByDescending(building => RepairImportance(context, building))
                .ThenBy(building => building.HitPoints / (float)building.MaxHitPoints)
                .ThenBy(building => building.Position.DistanceToSquared(context.Pawn.Position)).FirstOrDefault();
            if (target == null) return false;
            job = repair.JobOnThing(context.Pawn, target, true);
            if (job == null) return false;
            VillageMaintenanceService.BeginSession(context.Resident, context.Pawn, "Repair", target);
            VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
            {
                Kind = VillageMaintenanceEventKind.VillageResidentStartedRepair,
                VillageId = context.VillageId, ResidentId = context.ResidentId,
                FacilityThingId = target.thingIDNumber, FacilityDefName = target.def.defName,
                FunctionalAreaId = VillageMaintenanceScopeService.FunctionalAreaAt(context.Project, context.Pawn.Map, target.Position),
                HitPointsBefore = target.HitPoints, EventTick = context.GameTick
            });
            return true;
        }

        private static int RepairImportance(VillageLifeContext context, Building building)
        {
            string area = VillageMaintenanceScopeService.FunctionalAreaAt(context.Project, context.Pawn.Map, building.Position);
            switch (building.def?.defName)
            {
                case "Door": return 100;
                case "Wall": case "Column": return 90;
                case "Bed": case "DoubleBed": case "Bedroll": return 80;
                case "TorchLamp": case "TorchWallLamp": case "Brazier": return 75;
                case "Table1x2c": case "DiningChair": case "Stool": case "Armchair": return area == "CommunalHall" || area == "DiningArea" ? 70 : 55;
                case "ChessTable": case "PokerTable": case "BilliardsTable": return 40;
                case "PlantPot": case "SculptureSmall": case "SculptureLarge": case "SculptureGrand": return 20;
                default: return 50;
            }
        }

        private static bool TryCleaningJob(VillageLifeContext context, HistoricalVillageMaintenancePolicyDef policy,
            MapComponent_VillageMaintenance index, out Job job)
        {
            job = null;
            int adults = VillageMaintenanceService.EligibleAdults(context.Pawn.Map, context.VillageId);
            int active = CivilianResidentGenerator.GetSpawnedResidents(context.Pawn.Map, context.VillageId)
                .Count(item => item.CurJob?.def == JobDefOf.Clean);
            if (!VillageMaintenanceService.WithinBudgetRatio(active, adults, policy.maxConcurrentCleaningRatio)) return false;
            WorkGiver_CleanFilth cleaner = new WorkGiver_CleanFilth();
            Filth target = index.FilthTargets(context.VillageId)
                .Where(item => context.Pawn.CanReserveAndReach(item, PathEndMode.OnCell, Danger.Some)
                    && cleaner.HasJobOnThing(context.Pawn, item, true))
                .OrderByDescending(item => CleaningPriority(context, item))
                .ThenBy(item => item.Position.DistanceToSquared(context.Pawn.Position)).FirstOrDefault();
            if (target == null) return false;
            job = cleaner.JobOnThing(context.Pawn, target, true);
            if (job == null) return false;
            VillageMaintenanceService.BeginSession(context.Resident, context.Pawn, "Cleaning", target);
            VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
            {
                Kind = VillageMaintenanceEventKind.VillageResidentStartedCleaning,
                VillageId = context.VillageId, ResidentId = context.ResidentId,
                FacilityThingId = target.thingIDNumber, FacilityDefName = target.def.defName,
                FunctionalAreaId = VillageMaintenanceScopeService.FunctionalAreaAt(context.Project, context.Pawn.Map, target.Position),
                ActualFilthDef = target.def.defName, EventTick = context.GameTick
            });
            return true;
        }

        private static int CleaningPriority(VillageLifeContext context, Filth item)
        {
            VillageConstructionProject project = context.Project;
            if (HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "DiningArea")
                || HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "CommunalHall")) return 100;
            if (HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "ResidentialRoom"))
                return item.def.defName.IndexOf("Blood", StringComparison.OrdinalIgnoreCase) >= 0
                    || item.def.defName.IndexOf("Vomit", StringComparison.OrdinalIgnoreCase) >= 0 ? 90 : 70;
            if (HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "CorridorArea")) return 60;
            if (HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "RecreationArea")
                || HistoricalVillageBlueprintService.IsCellInArea(project, context.Pawn.Map, item.Position, "FoodStorageArea")) return 40;
            return 10;
        }
    }

    public sealed class JobDriver_VillageBasicTend : JobDriver
    {
        private int workStarted = -1;
        private const int WorkDuration = 300;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, false);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !(job.targetA.Thing is Pawn patient)
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord caregiver)
                || !VillageMaintenanceService.IsPatient(patient, caregiver.SettlementId, out _)
                || !VillageMaintenanceService.HasNursingNeed(patient)
                || HistoricalCinematicManager.IsControlled(patient) || HistoricalCeremonySeatingService.IsControlled(patient));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil work = Toils_General.Wait(WorkDuration);
            work.AddPreInitAction(() =>
            {
                workStarted = Find.TickManager?.TicksGame ?? 0;
                if (!(job.targetA.Thing is Pawn patient)
                    || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord caregiver)
                    || !CivilianResidentIdentity.TryGetResidentRecord(patient, out CivilianResidentRecord patientRecord)) return;
                bool spouse = pawn.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, patient) == true;
                VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                {
                    Kind = VillageMaintenanceEventKind.VillageResidentStartedNursing,
                    VillageId = caregiver.SettlementId, CaregiverResidentId = caregiver.ResidentId,
                    PatientResidentId = patientRecord.ResidentId, HouseholdId = patientRecord.HouseholdId,
                    IsSpouseCare = spouse, CareType = "BasicTend", EventTick = workStarted
                });
            });
            work.tickAction = () => { if (job.targetA.Thing != null) pawn.rotationTracker.FaceTarget(job.targetA.Thing); };
            work.AddFinishAction(() =>
            {
                if (workStarted < 0 || (Find.TickManager?.TicksGame ?? 0) - workStarted < WorkDuration
                    || !(job.targetA.Thing is Pawn patient)
                    || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord caregiver)
                    || !CivilianResidentIdentity.TryGetResidentRecord(patient, out CivilianResidentRecord patientRecord)
                    || !VillageMaintenanceService.HasNursingNeed(patient)
                    || !pawn.CanReach(patient, PathEndMode.Touch, Danger.Some)) return;
                List<Hediff> before = patient.health.hediffSet.GetHediffsTendable().ToList();
                var tendedBefore = before.ToDictionary(hediff => hediff,
                    hediff => (hediff as HediffWithComps)?.comps?.OfType<HediffComp_TendDuration>().Any(comp => comp.IsTended) == true);
                TendUtility.DoTend(pawn, patient, null);
                List<string> tended = patient.health.hediffSet.hediffs.Where(hediff => tendedBefore.ContainsKey(hediff)
                        && !tendedBefore[hediff] && (hediff as HediffWithComps)?.comps?.OfType<HediffComp_TendDuration>().Any(comp => comp.IsTended) == true)
                    .Select(hediff => hediff.def?.defName).Where(name => !string.IsNullOrEmpty(name)).Distinct().ToList();
                if (tended.Count == 0) return;
                float quality = patient.health.hediffSet.hediffs.Where(hediff => tendedBefore.ContainsKey(hediff))
                    .Select(HediffTendQuality).DefaultIfEmpty(0f).Max();
                bool spouse = pawn.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, patient) == true;
                VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                {
                    Kind = VillageMaintenanceEventKind.VillageResidentCompletedNursing,
                    VillageId = caregiver.SettlementId, CaregiverResidentId = caregiver.ResidentId,
                    PatientResidentId = patientRecord.ResidentId, HouseholdId = patientRecord.HouseholdId,
                    IsSpouseCare = spouse, CareType = "BasicTend", ActualTendedHediffs = tended,
                    ActualTendQuality = quality, UsedRealMedicine = false, IsPlayerMedicalIntervention = false,
                    EventTick = Find.TickManager?.TicksGame ?? 0
                });
                VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                {
                    Kind = VillageMaintenanceEventKind.VillageResidentReceivedBasicTend,
                    VillageId = caregiver.SettlementId, CaregiverResidentId = caregiver.ResidentId,
                    PatientResidentId = patientRecord.ResidentId, HouseholdId = patientRecord.HouseholdId,
                    IsSpouseCare = spouse, CareType = "BasicTend", ActualTendedHediffs = tended,
                    ActualTendQuality = quality, UsedRealMedicine = false, EventTick = Find.TickManager?.TicksGame ?? 0
                });
                if (!patient.health.hediffSet.HasTendableHediff(false) && !HealthAIUtility.ShouldSeekMedicalRest(patient))
                    VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                    {
                        Kind = VillageMaintenanceEventKind.VillageResidentRecovered,
                        VillageId = caregiver.SettlementId, PatientResidentId = patientRecord.ResidentId,
                        HouseholdId = patientRecord.HouseholdId, IsSpouseCare = spouse,
                        EventTick = Find.TickManager?.TicksGame ?? 0
                    });
            });
            yield return work;
        }

        private static float HediffTendQuality(Hediff hediff) => (hediff as HediffWithComps)?.comps
            ?.OfType<HediffComp_TendDuration>().Select(comp => comp.tendQuality).DefaultIfEmpty(0f).Max() ?? 0f;
    }

    [HarmonyPatch(typeof(JobDriver), nameof(JobDriver.Cleanup), new Type[] { typeof(JobCondition) })]
    internal static class VillageMaintenanceJobCompletionPatch
    {
        private static void Postfix(JobDriver __instance, JobCondition condition)
        {
            Pawn pawn = __instance?.pawn;
            if (pawn == null || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || string.IsNullOrEmpty(resident.CurrentMaintenanceSessionId)) return;
            Job job = __instance.job;
            Thing target = job?.targetA.Thing;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (condition == JobCondition.Succeeded && target != null
                && target.thingIDNumber == resident.CurrentMaintenanceTargetThingId)
            {
                VillageMaintenanceEventArgs args = new VillageMaintenanceEventArgs
                {
                    VillageId = resident.SettlementId, ResidentId = resident.ResidentId,
                    FacilityThingId = target.thingIDNumber, FacilityDefName = target.def?.defName,
                    FunctionalAreaId = VillageMaintenanceScopeService.FunctionalAreaAt(
                        VillageConstructionService.GetProject(pawn.Map), pawn.Map, target.Position),
                    EventTick = now
                };
                if (resident.CurrentMaintenanceType == "Cleaning" && target.Destroyed)
                {
                    args.Kind = VillageMaintenanceEventKind.VillageResidentCompletedCleaning;
                    args.ActualFilthDef = target.def?.defName;
                    args.CleanedFilthCount = 1;
                    args.IsOwnResidentialRoom = resident.AssignedResidentialAreaId == args.FunctionalAreaId;
                    args.IsAfterMeal = resident.LastCompletedEveningMealDay == VillageFuelMaintenanceService.CurrentLocalDay(pawn.Map);
                    VillageMaintenanceService.Publish(args);
                    args.Kind = args.IsOwnResidentialRoom ? VillageMaintenanceEventKind.VillageResidentCleanedOwnHome
                        : HistoricalVillageBlueprintService.IsCellInArea(VillageConstructionService.GetProject(pawn.Map), pawn.Map,
                            target.Position, "DiningArea") ? VillageMaintenanceEventKind.VillageResidentCleanedDiningArea
                        : HistoricalVillageBlueprintService.IsCellInArea(VillageConstructionService.GetProject(pawn.Map), pawn.Map,
                            target.Position, "CommunalHall") ? VillageMaintenanceEventKind.VillageResidentCleanedCommunalHall
                        : VillageMaintenanceEventKind.VillageResidentCleanedVillagePath;
                    VillageMaintenanceService.Publish(args);
                }
                else if (resident.CurrentMaintenanceType == "Repair" && target is Building building)
                {
                    int before = resident.CurrentMaintenanceHitPointsBefore;
                    int restored = Math.Max(0, building.HitPoints - before);
                    if (restored > 0)
                    {
                        args.Kind = VillageMaintenanceEventKind.VillageResidentCompletedRepair;
                        args.HitPointsBefore = before; args.HitPointsAfter = building.HitPoints;
                        args.ActualHitPointsRestored = restored;
                        args.IsOwnResidentialRoom = resident.AssignedResidentialAreaId == args.FunctionalAreaId;
                        VillageMaintenanceService.Publish(args);
                        args.Kind = args.IsOwnResidentialRoom ? VillageMaintenanceEventKind.VillageResidentRepairedOwnHome
                            : building is Building_Bed ? VillageMaintenanceEventKind.VillageResidentRepairedBed
                            : args.FunctionalAreaId == "CommunalHall" ? VillageMaintenanceEventKind.VillageResidentRepairedCommunalHall
                            : VillageMaintenanceEventKind.VillageResidentRepairedFurniture;
                        VillageMaintenanceService.Publish(args);
                    }
                }
                else if (resident.CurrentMaintenanceType == "Firefighting" && target is Fire fire && fire.Destroyed)
                {
                    args.Kind = VillageMaintenanceEventKind.VillageResidentExtinguishedFire;
                    VillageMaintenanceService.Publish(args);
                    args.Kind = VillageMaintenanceEventKind.VillageFireEmergencyEnded;
                    VillageMaintenanceService.Publish(args);
                }
                else if (resident.CurrentMaintenanceType == "PatientRescue" && target is Pawn rescued
                    && rescued.Position.GetThingList(pawn.Map).OfType<Building_Bed>().Any())
                {
                    args.Kind = VillageMaintenanceEventKind.VillageResidentRescued;
                    args.PatientResidentId = CivilianResidentIdentity.TryGetResidentRecord(rescued, out CivilianResidentRecord patientRecord)
                        ? patientRecord.ResidentId : null;
                    VillageMaintenanceService.Publish(args);
                }
                else if (resident.CurrentMaintenanceType == "PatientVisit")
                {
                    args.Kind = VillageMaintenanceEventKind.VillageResidentVisitedPatient;
                    args.PatientResidentId = CivilianResidentIdentity.TryGetResidentRecord(target as Pawn, out CivilianResidentRecord patientRecord)
                        ? patientRecord.ResidentId : null;
                    VillageMaintenanceService.Publish(args);
                }
            }
            else if (resident.CurrentMaintenanceType == "Firefighting" && condition != JobCondition.Succeeded)
            {
                VillageMaintenanceService.Publish(new VillageMaintenanceEventArgs
                {
                    Kind = VillageMaintenanceEventKind.VillageResidentRetreatedFromFire,
                    VillageId = resident.SettlementId, ResidentId = resident.ResidentId,
                    FacilityThingId = target?.thingIDNumber ?? -1, FacilityDefName = target?.def?.defName,
                    EventTick = now
                });
            }
            int cooldown = VillageMaintenanceService.PolicyFor(resident.SettlementId)?.failedTargetCooldownTicks ?? 1250;
            VillageMaintenanceService.ClearSession(resident, now,
                condition == JobCondition.Succeeded ? Math.Min(6000, cooldown * 2) : cooldown);
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.JobTrackerTick))]
    internal static class VillageFireDangerExclusionPatch
    {
        private static bool Prefix(Pawn_JobTracker __instance, Pawn ___pawn)
        {
            Pawn pawn = ___pawn;
            Job job = pawn?.CurJob;
            if (job?.def != JobDefOf.BeatFire || !CivilianResidentIdentity.TryGetResidentRecord(pawn,
                out CivilianResidentRecord resident) || resident.CurrentMaintenanceType != "Firefighting") return true;
            HistoricalVillageMaintenancePolicyDef policy = VillageMaintenanceService.PolicyFor(resident.SettlementId);
            Fire fire = job.targetA.Thing as Fire;
            if (policy != null && VillageMaintenanceService.IsSafeFirefighter(pawn, fire, policy)) return true;
            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            return false;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_CleanFilth), nameof(WorkGiver_CleanFilth.HasJobOnThing),
        new Type[] { typeof(Pawn), typeof(Thing), typeof(bool) })]
    internal static class VillageMaintenanceSuppressColonistCleaningPatch
    {
        private static bool Prefix(Pawn pawn, Thing t, bool forced, ref bool __result)
        {
            if (forced || !(t is Filth filth) || !CivilianResidentIdentity.IsCivilianResident(pawn)
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return true;
            HistoricalVillageMaintenancePolicyDef policy = VillageMaintenanceService.PolicyFor(resident.SettlementId);
            if (policy?.suppressRoutineColonistMaintenance != true || !policy.enableCleaning
                || !(pawn.Map?.GetComponent<MapComponent_VillageMaintenance>()?.ContainsFilthTarget(filth, resident.SettlementId) == true)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_Repair), nameof(WorkGiver_Repair.HasJobOnThing),
        new Type[] { typeof(Pawn), typeof(Thing), typeof(bool) })]
    internal static class VillageMaintenanceSuppressColonistRepairPatch
    {
        private static bool Prefix(Pawn pawn, Thing t, bool forced, ref bool __result)
        {
            if (forced || !(t is Building building) || !CivilianResidentIdentity.IsCivilianResident(pawn)
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return true;
            HistoricalVillageMaintenancePolicyDef policy = VillageMaintenanceService.PolicyFor(resident.SettlementId);
            if (policy?.suppressRoutineColonistMaintenance != true || !policy.enableRepair
                || !(pawn.Map?.GetComponent<MapComponent_VillageMaintenance>()?.ContainsRepairTarget(building, resident.SettlementId) == true)) return true;
            __result = false;
            return false;
        }
    }
}
