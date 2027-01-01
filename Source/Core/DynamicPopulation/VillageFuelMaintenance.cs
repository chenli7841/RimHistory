using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageFuelFacilityCategory
    {
        ResidentialLighting, CorridorLighting, CommunalHallLighting, CommunalHallHeating,
        RecreationLighting, OutdoorLighting, OtherSupportedLighting
    }

    public enum VillageFuelEventKind
    {
        VillageResidentStartedRefueling, VillageResidentCompletedRefueling,
        VillageFacilityRestoredFromExtinguished, VillageCommunalHallLightingPrepared
    }

    public sealed class VillageFuelEventArgs : EventArgs
    {
        public VillageFuelEventKind Kind { get; internal set; }
        public string VillageId { get; internal set; }
        public string ResidentId { get; internal set; }
        public int FacilityThingId { get; internal set; }
        public string FacilityDefName { get; internal set; }
        public string FunctionalAreaId { get; internal set; }
        public VillageFuelFacilityCategory FacilityCategory { get; internal set; }
        public float FuelBefore { get; internal set; }
        public float FuelAfter { get; internal set; }
        public float FuelAdded { get; internal set; }
        public bool WasExtinguished { get; internal set; }
        public bool IsEveningPreparation { get; internal set; }
        public bool IsIndoor { get; internal set; }
        public float CurrentLocalHour { get; internal set; }
        public float CurrentRoomTemperature { get; internal set; }
        public VillageLifeWeatherState CurrentWeather { get; internal set; }
        public int NearbyResidentCount { get; internal set; }
        public int EventTick { get; internal set; }
    }

    internal sealed class VillageFuelFacilityEntry
    {
        public Building Facility;
        public CompRefuelable Refuelable;
        public string FunctionalAreaId;
        public VillageFuelFacilityCategory Category;
        public int FailedUntilTick;
        public int LastCheckedTick;
    }

    /// <summary>
    /// A low-frequency, map-local index. Facility fuel remains exclusively owned by CompRefuelable.
    /// No WoodLog or temporary fuel Thing is created by this system.
    /// </summary>
    public sealed class MapComponent_VillageFuelMaintenance : MapComponent
    {
        private readonly Dictionary<int, VillageFuelFacilityEntry> facilities = new Dictionary<int, VillageFuelFacilityEntry>();
        private int nextScanTick;
        private int lastPreparedDay = -1;

        public MapComponent_VillageFuelMaintenance(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            facilities.Clear();
            nextScanTick = 0;
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (map == null || map.Disposed || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            HistoricalVillageFuelPolicyDef policy = VillageFuelMaintenanceService.PolicyForMap(map);
            if (policy == null || !policy.enabled)
            {
                if (facilities.Count > 0) facilities.Clear();
                return;
            }
            bool rescanned = now >= nextScanTick;
            if (rescanned)
            {
                nextScanTick = now + policy.facilityScanIntervalTicks;
                RebuildIndex(policy);
            }
            if (rescanned) TryPublishCommunalLightingPrepared(policy);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref lastPreparedDay, "villageFuelLastPreparedDay", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                facilities.Clear();
                nextScanTick = 0;
            }
        }

        internal IEnumerable<VillageFuelFacilityEntry> EntriesFor(string villageId) =>
            facilities.Values.Where(entry => entry?.Facility?.Spawned == true
                && entry.Facility.Map == map && VillageFuelMaintenanceService.IsVillageMap(map, villageId));

        internal bool TryGet(int thingId, out VillageFuelFacilityEntry entry) => facilities.TryGetValue(thingId, out entry);

        internal void MarkFailed(int thingId, int failedUntil)
        {
            if (facilities.TryGetValue(thingId, out VillageFuelFacilityEntry entry)) entry.FailedUntilTick = failedUntil;
        }

        private void RebuildIndex(HistoricalVillageFuelPolicyDef policy)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (!VillageFuelMaintenanceService.IsActiveProject(project, policy))
            {
                facilities.Clear();
                return;
            }

            long rebuildStartedAt = VillagePerformanceDiagnostics.Begin();
            HashSet<IntVec3> allowedCells = VillageFuelMaintenanceService.BuildMaintenanceCells(map, project, policy);
            HashSet<string> supported = new HashSet<string>(policy.supportedFacilityDefs ?? new List<string>(), StringComparer.Ordinal);
            HashSet<int> seen = new HashSet<int>();
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                if (!(thing is Building building) || !building.Spawned || building.Destroyed
                    || !supported.Contains(building.def?.defName) || !allowedCells.Contains(building.Position)) continue;
                CompRefuelable refuelable = building.GetComp<CompRefuelable>();
                if (refuelable == null || !VillageFuelMaintenanceService.UsesOnlyAllowedFuel(refuelable, policy)) continue;
                string areaId = VillageFuelMaintenanceService.FunctionalAreaAt(project, map, building.Position, out string areaType);
                VillageFuelFacilityEntry entry = facilities.TryGetValue(building.thingIDNumber, out VillageFuelFacilityEntry prior)
                    ? prior : new VillageFuelFacilityEntry();
                entry.Facility = building;
                entry.Refuelable = refuelable;
                entry.FunctionalAreaId = areaId;
                entry.Category = VillageFuelMaintenanceService.CategoryFor(areaType, building.Position, map, project);
                entry.LastCheckedTick = Find.TickManager?.TicksGame ?? 0;
                facilities[building.thingIDNumber] = entry;
                seen.Add(building.thingIDNumber);
            }
            foreach (int staleId in facilities.Keys.Where(id => !seen.Contains(id)).ToList()) facilities.Remove(staleId);
            VillagePerformanceDiagnostics.Report("VillageFuelMaintenance.RebuildIndex", map, rebuildStartedAt,
                "indexed=" + facilities.Count + ", scopeCells=" + allowedCells.Count);
        }

        private void TryPublishCommunalLightingPrepared(HistoricalVillageFuelPolicyDef policy)
        {
            float hour = GenLocalDate.HourFloat(map);
            if (hour < 17f || hour >= 18f) return;
            int day = GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map);
            if (lastPreparedDay == day) return;
            List<VillageFuelFacilityEntry> hall = EntriesFor(policy.villageId)
                .Where(entry => entry.Category == VillageFuelFacilityCategory.CommunalHallLighting
                    || entry.Category == VillageFuelFacilityCategory.CommunalHallHeating).ToList();
            if (hall.Count == 0) return;
            bool allReady = hall.All(entry => VillageFuelMaintenanceService.IsOperational(entry.Facility, entry.Refuelable)
                && entry.Refuelable.FuelPercentOfMax >= policy.eveningRefuelThreshold
                && entry.Refuelable.HasFuel);
            if (!allReady) return;
            lastPreparedDay = day;
            VillageFuelMaintenanceService.Publish(new VillageFuelEventArgs
            {
                Kind = VillageFuelEventKind.VillageCommunalHallLightingPrepared,
                VillageId = policy.villageId,
                IsEveningPreparation = true,
                CurrentLocalHour = hour,
                EventTick = Find.TickManager?.TicksGame ?? 0,
                NearbyResidentCount = CivilianResidentGenerator.GetSpawnedResidents(map, policy.villageId).Count()
            });
        }
    }

    internal sealed class VillageRefuelBehaviorProvider : IVillageLifeBehaviorProvider
    {
        public int Priority => 40;

        public bool TryCreateJob(VillageLifeContext context, out Job job)
        {
            job = null;
            Pawn pawn = context?.Pawn;
            CivilianResidentRecord resident = context?.Resident;
            if (!VillageFuelMaintenanceService.IsEligibleResident(pawn, resident, context?.Project)) return false;
            HistoricalVillageFuelPolicyDef policy = VillageFuelMaintenanceService.PolicyFor(resident.SettlementId);
            if (policy == null || !policy.enabled) return false;
            int now = context.GameTick;
            if (now < resident.NextVillageFuelEvaluationTick || now < resident.VillageFuelFailureUntilTick) return false;
            resident.NextVillageFuelEvaluationTick = now + policy.residentEvaluationIntervalTicks
                + (int)((uint)resident.AppearanceSeed % 181u);

            // Basic eating and rest remain higher priorities than fuel maintenance.
            float foodLevel = pawn.needs?.food?.CurLevelPercentage ?? 1f;
            if (foodLevel < 0.35f || pawn.needs?.rest?.CurLevelPercentage < 0.18f) return false;
            float hour = context.LocalHour;
            bool eveningPreparation = hour >= 17f && hour < 18f;
            bool nighttime = hour >= 22f || hour < 6f;
            if (nighttime)
            {
                if (!policy.enableNightEmergencyRefuel || context.CurrentActivity == VillageResidentActivityState.Sleeping
                    || pawn.needs?.rest?.CurLevelPercentage < 0.30f) return false;
            }
            if (context.Phase == VillageLifePhase.EveningGathering
                && resident.LastCompletedEveningMealDay != VillageFuelMaintenanceService.CurrentLocalDay(pawn.Map)) return false;

            MapComponent_VillageFuelMaintenance index = pawn.Map.GetComponent<MapComponent_VillageFuelMaintenance>();
            if (index == null) return false;
            List<VillageFuelFacilityEntry> candidates = index.EntriesFor(resident.SettlementId)
                .Where(entry => VillageFuelMaintenanceService.ShouldMaintain(pawn, resident, entry, policy,
                    context, eveningPreparation, nighttime))
                .OrderByDescending(entry => VillageFuelMaintenanceService.Priority(entry, policy, eveningPreparation))
                .ThenBy(entry => entry.Facility.Position.DistanceToSquared(pawn.Position))
                .ToList();

            foreach (VillageFuelFacilityEntry entry in candidates)
            {
                if (!pawn.CanReserveAndReach(entry.Facility, PathEndMode.Touch, Danger.Some)) continue;
                resident.CurrentRefuelSessionId = (resident.ResidentId ?? "resident") + ":refuel:" + now
                    + ":" + entry.Facility.thingIDNumber;
                resident.CurrentRefuelFacilityThingId = entry.Facility.thingIDNumber;
                resident.CurrentRefuelFuelApplied = false;
                resident.VillageFuelFailureUntilTick = 0;
                JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageRefuelFacility");
                if (jobDef == null) return false;
                job = JobMaker.MakeJob(jobDef, entry.Facility);
                job.count = policy.refuelDurationTicks;
                job.expiryInterval = policy.refuelDurationTicks + 1800;
                return true;
            }
            return false;
        }
    }

    public static class VillageFuelMaintenanceService
    {
        public static event EventHandler<VillageFuelEventArgs> FuelEventRaised;
        internal static VillageLifeWeatherState WeatherState(Pawn pawn)
        {
            if (pawn?.Map == null) return VillageLifeWeatherState.Clear;
            CivilianScheduleDef schedule = DefDatabase<CivilianScheduleDef>.GetNamedSilentFail("HRW_CivilianDailySchedule");
            if (schedule == null || RimHistoryMod.CurrentSettings?.EnableCivilianWeatherBehavior == false)
                return VillageLifeWeatherState.Clear;
            float minimum = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
            float maximum = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
            bool uncomfortable = pawn.AmbientTemperature < minimum + schedule.temperatureMargin
                || pawn.AmbientTemperature > maximum - schedule.temperatureMargin;
            float rain = pawn.Map.weatherManager?.RainRate ?? 0f;
            float snow = pawn.Map.weatherManager?.SnowRate ?? 0f;
            if (uncomfortable || snow >= schedule.snowShelterThreshold || rain >= schedule.heavyRainThreshold)
                return VillageLifeWeatherState.SeekIndoorShelter;
            return rain >= schedule.rainShelterThreshold
                ? VillageLifeWeatherState.ReduceOutdoorActivity : VillageLifeWeatherState.Clear;
        }

        public static HistoricalVillageFuelPolicyDef PolicyFor(string villageId) =>
            DefDatabase<HistoricalVillageFuelPolicyDef>.AllDefsListForReading.FirstOrDefault(policy =>
                policy != null && policy.villageId == villageId);

        internal static HistoricalVillageFuelPolicyDef PolicyForMap(Map map)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            return project == null ? null : PolicyFor(project.VillageId);
        }

        internal static bool IsVillageMap(Map map, string villageId) => map != null && !map.Disposed
            && IsActiveProject(VillageConstructionService.GetProject(map), PolicyFor(villageId));

        internal static bool IsActiveProject(VillageConstructionProject project, HistoricalVillageFuelPolicyDef policy) =>
            project != null && policy != null && project.Enabled && project.VillageId == policy.villageId
            && (project.HasEverActivated || project.VillageState == HistoricalVillageConstructionState.Active);

        internal static bool IsEligibleResident(Pawn pawn, CivilianResidentRecord resident, VillageConstructionProject project) =>
            pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.CarriedBy == null
            && pawn.RaceProps?.Humanlike == true && pawn.DevelopmentalStage == DevelopmentalStage.Adult
            && resident != null && resident.HasEverCompletedArrival && !resident.ArrivalInProgress
            && !string.IsNullOrWhiteSpace(resident.ResidentId) && !string.IsNullOrWhiteSpace(resident.SettlementId)
            && project != null && project.VillageId == resident.SettlementId && project.Enabled
            && (project.HasEverActivated || project.VillageState == HistoricalVillageConstructionState.Active)
            && !HistoricalCinematicManager.IsControlled(pawn)
            && !HistoricalCeremonySeatingService.IsControlled(pawn)
            && !HealthAIUtility.ShouldSeekMedicalRest(pawn) && resident.CivilianDiseaseDefName == null
            && CivilianLife.DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Safe;

        internal static HashSet<IntVec3> BuildMaintenanceCells(Map map, VillageConstructionProject project,
            HistoricalVillageFuelPolicyDef policy)
        {
            HistoricalVillageMaintenancePolicyDef sharedPolicy = VillageMaintenanceService.PolicyFor(policy?.villageId);
            if (sharedPolicy != null)
                return VillageMaintenanceScopeService.GetCells(map, project, sharedPolicy,
                    policy.allowOutdoorFacilities, policy.excludedMarkerIds);
            var allowed = new HashSet<IntVec3>();
            foreach (string areaType in new[] { "ResidentialRoom", "CommunalHall", "DiningArea", "RecreationArea", "CorridorArea", "FoodStorageArea" })
                allowed.UnionWith(HistoricalVillageBlueprintService.GetAreas(project, map, areaType));

            if (project.StandardBlueprintRegistered)
            {
                HistoricalBuildingPlanDef plan = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(project.BlueprintDefName);
                string activityMarker = plan?.activityAreaMarkerId;
                if (activityMarker.NullOrEmpty()) activityMarker = "zw_village_activity_area";
                EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
                foreach (IntVec3 cell in layouts?.GetZoneCells(map, activityMarker) ?? new List<IntVec3>())
                    if (cell.InBounds(map)) allowed.Add(cell);
            }

            EasternZhouLocalTerrainLayoutWorldComponent layout = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            return new HashSet<IntVec3>(allowed.Where(cell => cell.InBounds(map)
                && (policy.allowOutdoorFacilities || map.roofGrid.Roofed(cell))
                && !IsExcludedCell(map, cell, policy, layout)));
        }

        private static bool IsExcludedCell(Map map, IntVec3 cell, HistoricalVillageFuelPolicyDef policy,
            EasternZhouLocalTerrainLayoutWorldComponent layout)
        {
            if (HistoricalBanquetService.IsReservedBanquetFoodArea(map, cell)) return true;
            foreach (string markerId in policy.excludedMarkerIds ?? new List<string>())
            {
                EasternZhouBattleMarker marker = layout?.GetMarkerById(map, markerId);
                if (marker?.Shape == "Zone" && layout.IsCellInMarkerZone(map, markerId, cell)) return true;
            }
            return false;
        }

        internal static bool UsesOnlyAllowedFuel(CompRefuelable refuelable, HistoricalVillageFuelPolicyDef policy)
        {
            if (refuelable?.Props?.fuelFilter == null || policy?.supportedFuelDefs == null) return false;
            return policy.supportedFuelDefs.Any(defName =>
            {
                ThingDef fuel = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                return fuel != null && refuelable.Props.fuelFilter.Allows(fuel);
            });
        }

        internal static bool IsAutoRefuelAllowed(CompRefuelable refuelable) =>
            refuelable != null && refuelable.ShouldAutoRefuelNowIgnoringFuelPct;

        internal static bool IsOperational(Building building, CompRefuelable refuelable) =>
            building != null && building.Spawned && !building.Destroyed && building.HitPoints > 0
            && refuelable != null && refuelable.Props.fuelCapacity > 0f;

        internal static string FunctionalAreaAt(VillageConstructionProject project, Map map, IntVec3 cell, out string areaType)
        {
            foreach (VillageFunctionalAreaRecord area in project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
            {
                if (area == null || !HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(cell)) continue;
                areaType = area.AreaType;
                return area.AreaId;
            }
            areaType = "Outdoor";
            return "VillageActivityArea";
        }

        internal static VillageFuelFacilityCategory CategoryFor(string areaType, IntVec3 cell, Map map,
            VillageConstructionProject project)
        {
            if (areaType == "ResidentialRoom") return VillageFuelFacilityCategory.ResidentialLighting;
            if (areaType == "CommunalHall")
                return cell.GetRoom(map)?.UsesOutdoorTemperature == false
                    ? VillageFuelFacilityCategory.CommunalHallHeating : VillageFuelFacilityCategory.CommunalHallLighting;
            if (areaType == "CorridorArea") return VillageFuelFacilityCategory.CorridorLighting;
            if (areaType == "RecreationArea") return VillageFuelFacilityCategory.RecreationLighting;
            if (areaType == "DiningArea") return VillageFuelFacilityCategory.CommunalHallLighting;
            return VillageFuelFacilityCategory.OutdoorLighting;
        }

        internal static bool ShouldMaintain(Pawn pawn, CivilianResidentRecord resident, VillageFuelFacilityEntry entry,
            HistoricalVillageFuelPolicyDef policy, VillageLifeContext context, bool eveningPreparation, bool nighttime)
        {
            Building building = entry?.Facility;
            CompRefuelable refuelable = entry?.Refuelable;
            if (!IsOperational(building, refuelable) || !IsAutoRefuelAllowed(refuelable)
                || entry.FailedUntilTick > context.GameTick || !pawn.CanReserveAndReach(building, PathEndMode.Touch, Danger.Some)
                || CivilianLife.DangerAt(pawn.Map, building.Position) != CivilianDanger.Safe
                || building.Map.thingGrid.ThingsListAtFast(building.Position).Any(thing => thing.def == ThingDefOf.Fire)) return false;
            if (!pawn.Map.roofGrid.Roofed(building.Position)
                && (context.Weather == VillageLifeWeatherState.SeekIndoorShelter
                    || context.Weather == VillageLifeWeatherState.Emergency)) return false;

            float threshold = policy.normalRefuelThreshold;
            bool communal = entry.Category == VillageFuelFacilityCategory.CommunalHallHeating
                || entry.Category == VillageFuelFacilityCategory.CommunalHallLighting;
            if (eveningPreparation && communal) threshold = policy.eveningRefuelThreshold;
            if (nighttime)
            {
                if (refuelable.FuelPercentOfMax > policy.nighttimeRefuelThreshold) return false;
                bool localNeed = entry.Category == VillageFuelFacilityCategory.ResidentialLighting
                    || entry.Category == VillageFuelFacilityCategory.CorridorLighting
                    || communal;
                if (!localNeed || !IsNearResidentHomeOrCorridor(pawn, resident, entry, context.Project)) return false;
                if (context.CurrentActivity == VillageResidentActivityState.Sleeping) return false;
                threshold = policy.nighttimeRefuelThreshold;
            }
            else if (context.Phase == VillageLifePhase.EveningGathering)
            {
                // During dinner/recreation, only restore an extinguished hall light after this resident ate.
                if (!communal || refuelable.Fuel > 0f || resident.LastCompletedEveningMealDay != CurrentLocalDay(pawn.Map)) return false;
            }
            else if (context.LocalHour >= 18f && context.LocalHour < 21f)
            {
                if (!communal || refuelable.Fuel > 0f) return false;
            }
            else if (communal && eveningPreparation) threshold = policy.eveningRefuelThreshold;

            if (entry.Category == VillageFuelFacilityCategory.CommunalHallHeating && building.GetRoom()?.Temperature > pawn.GetStatValue(StatDefOf.ComfyTemperatureMax))
                return false;
            return refuelable.FuelPercentOfMax < threshold;
        }

        private static bool IsNearResidentHomeOrCorridor(Pawn pawn, CivilianResidentRecord resident,
            VillageFuelFacilityEntry entry, VillageConstructionProject project)
        {
            if (entry.Category == VillageFuelFacilityCategory.CorridorLighting) return true;
            return entry.Category == VillageFuelFacilityCategory.ResidentialLighting
                && project.FunctionalAreas?.Any(area => area?.AreaType == "ResidentialRoom"
                    && area.AreaId == resident.AssignedResidentialAreaId
                    && HistoricalVillageBlueprintService.GetAreaCells(project, pawn.Map, area.AreaId).Contains(entry.Facility.Position)) == true;
        }

        internal static float Priority(VillageFuelFacilityEntry entry, HistoricalVillageFuelPolicyDef policy, bool eveningPreparation)
        {
            float score = 1f - (entry.Refuelable?.FuelPercentOfMax ?? 1f);
            if (entry.Refuelable?.HasFuel != true) score += 10f;
            if (eveningPreparation && (entry.Category == VillageFuelFacilityCategory.CommunalHallHeating
                || entry.Category == VillageFuelFacilityCategory.CommunalHallLighting)) score += 5f;
            return score;
        }

        public static bool IsRegisteredFacility(Thing thing, out string villageId)
        {
            villageId = null;
            if (!(thing is Building building) || building.Map == null) return false;
            MapComponent_VillageFuelMaintenance index = building.Map.GetComponent<MapComponent_VillageFuelMaintenance>();
            HistoricalVillageFuelPolicyDef policy = PolicyForMap(building.Map);
            if (index == null || policy?.enabled != true || !index.TryGet(building.thingIDNumber, out VillageFuelFacilityEntry entry)
                || entry.Facility != building || !IsActiveProject(VillageConstructionService.GetProject(building.Map), policy)) return false;
            villageId = policy.villageId;
            return true;
        }

        internal static bool IsTargetStillValid(Pawn pawn, CivilianResidentRecord resident, Building building)
        {
            if (pawn?.Map == null || resident == null || building == null || !building.Spawned || building.Map != pawn.Map
                || !IsEligibleResident(pawn, resident, VillageConstructionService.GetProject(pawn.Map))) return false;
            if (!IsRegisteredFacility(building, out string villageId) || villageId != resident.SettlementId) return false;
            HistoricalVillageFuelPolicyDef policy = PolicyFor(villageId);
            CompRefuelable refuelable = building.GetComp<CompRefuelable>();
            return policy != null && IsOperational(building, refuelable) && IsAutoRefuelAllowed(refuelable)
                && CivilianLife.DangerAt(pawn.Map, building.Position) == CivilianDanger.Safe
                && (pawn.Map.roofGrid.Roofed(building.Position)
                    || (WeatherState(pawn) != VillageLifeWeatherState.SeekIndoorShelter
                        && WeatherState(pawn) != VillageLifeWeatherState.Emergency))
                && !pawn.Map.thingGrid.ThingsListAtFast(building.Position).Any(thing => thing.def == ThingDefOf.Fire);
        }

        internal static void ApplyRefuel(Pawn pawn, CivilianResidentRecord resident, Building building, bool eveningPreparation)
        {
            if (!IsTargetStillValid(pawn, resident, building) || resident.CurrentRefuelFuelApplied
                || resident.CurrentRefuelFacilityThingId != building.thingIDNumber) return;
            CompRefuelable comp = building.GetComp<CompRefuelable>();
            HistoricalVillageFuelPolicyDef policy = PolicyFor(resident.SettlementId);
            float before = comp.Fuel;
            float capacity = comp.Props.fuelCapacity;
            float target = Math.Min(capacity * policy.targetFuelPercentage, comp.TargetFuelLevel);
            float missing = Math.Max(0f, target - before);
            if (missing <= 0.0001f) return;
            bool wasExtinguished = !comp.HasFuel;
            resident.CurrentRefuelFuelApplied = true;
            comp.Refuel(missing);
            float after = comp.Fuel;
            float added = Math.Max(0f, after - before);
            resident.VillageFuelFailureUntilTick = (Find.TickManager?.TicksGame ?? 0) + policy.failedTargetCooldownTicks;
            if (added <= 0.0001f) return;
            float hour = GenLocalDate.HourFloat(pawn.Map);
            Publish(new VillageFuelEventArgs
            {
                Kind = VillageFuelEventKind.VillageResidentCompletedRefueling,
                VillageId = resident.SettlementId,
                ResidentId = resident.ResidentId,
                FacilityThingId = building.thingIDNumber,
                FacilityDefName = building.def.defName,
                FunctionalAreaId = FunctionalAreaAt(VillageConstructionService.GetProject(pawn.Map), pawn.Map,
                    building.Position, out string areaType),
                FacilityCategory = CategoryFor(areaType, building.Position, pawn.Map,
                    VillageConstructionService.GetProject(pawn.Map)),
                FuelBefore = before,
                FuelAfter = after,
                FuelAdded = added,
                WasExtinguished = wasExtinguished,
                IsEveningPreparation = eveningPreparation,
                IsIndoor = pawn.Map.roofGrid.Roofed(building.Position),
                CurrentLocalHour = hour,
                CurrentRoomTemperature = building.GetRoom()?.Temperature ?? pawn.Position.GetTemperature(pawn.Map),
                CurrentWeather = WeatherState(pawn),
                NearbyResidentCount = CivilianResidentGenerator.GetSpawnedResidents(pawn.Map, resident.SettlementId)
                    .Count(other => other.Position.DistanceToSquared(building.Position) <= 100),
                EventTick = Find.TickManager?.TicksGame ?? 0
            });
            if (wasExtinguished && comp.HasFuel)
                Publish(new VillageFuelEventArgs
                {
                    Kind = VillageFuelEventKind.VillageFacilityRestoredFromExtinguished,
                    VillageId = resident.SettlementId,
                    ResidentId = resident.ResidentId,
                    FacilityThingId = building.thingIDNumber,
                    FacilityDefName = building.def.defName,
                    FuelBefore = before,
                    FuelAfter = after,
                    FuelAdded = added,
                    WasExtinguished = true,
                    IsEveningPreparation = eveningPreparation,
                    IsIndoor = pawn.Map.roofGrid.Roofed(building.Position),
                    CurrentLocalHour = hour,
                    FunctionalAreaId = FunctionalAreaAt(VillageConstructionService.GetProject(pawn.Map), pawn.Map,
                        building.Position, out string restoredAreaType),
                    FacilityCategory = CategoryFor(restoredAreaType, building.Position, pawn.Map,
                        VillageConstructionService.GetProject(pawn.Map)),
                    CurrentRoomTemperature = building.GetRoom()?.Temperature ?? pawn.Position.GetTemperature(pawn.Map),
                    CurrentWeather = WeatherState(pawn),
                    NearbyResidentCount = CivilianResidentGenerator.GetSpawnedResidents(pawn.Map, resident.SettlementId)
                        .Count(other => other.Position.DistanceToSquared(building.Position) <= 100),
                    EventTick = Find.TickManager?.TicksGame ?? 0
                });
        }

        internal static void Publish(VillageFuelEventArgs args)
        {
            try { FuelEventRaised?.Invoke(null, args); }
            catch (Exception exception) { Log.Warning("[RimHistory][VLS] Fuel-event listener failed: " + exception.GetBaseException().Message); }
        }

        internal static int CurrentLocalDay(Map map) => map == null ? (Find.TickManager?.TicksGame ?? 0) / 60000
            : GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map);

        internal static string Describe(Map map, string villageId)
        {
            HistoricalVillageFuelPolicyDef policy = PolicyFor(villageId);
            if (map == null || policy?.enabled != true) return "灯火与燃料：当前村庄未启用自主维护。";
            MapComponent_VillageFuelMaintenance index = map.GetComponent<MapComponent_VillageFuelMaintenance>();
            List<VillageFuelFacilityEntry> entries = index?.EntriesFor(villageId).ToList() ?? new List<VillageFuelFacilityEntry>();
            int outOfFuel = entries.Count(entry => entry.Refuelable?.HasFuel != true);
            int low = entries.Count(entry => entry.Refuelable != null && entry.Refuelable.HasFuel
                && entry.Refuelable.FuelPercentOfMax < policy.normalRefuelThreshold);
            int refueling = CivilianResidentGenerator.GetSpawnedResidents(map, villageId)
                .Count(pawn => pawn.CurJob?.def == DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageRefuelFacility"));
            int communal = entries.Count(entry => entry.Category == VillageFuelFacilityCategory.CommunalHallHeating
                || entry.Category == VillageFuelFacilityCategory.CommunalHallLighting);
            int communalReady = entries.Count(entry => (entry.Category == VillageFuelFacilityCategory.CommunalHallHeating
                    || entry.Category == VillageFuelFacilityCategory.CommunalHallLighting)
                && entry.Refuelable?.HasFuel == true && entry.Refuelable.FuelPercentOfMax >= policy.eveningRefuelThreshold);
            return "灯火与燃料：基础燃料由居民自给，无需供应木材。"
                + "\n维护设施：" + entries.Count + " · 正常运行：" + (entries.Count - outOfFuel)
                + " · 燃料不足：" + low + " · 已熄灭：" + outOfFuel + " · 正在维护：" + refueling
                + "\n公共大厅灯火：" + (communal == 0 ? "没有已注册设施" : communalReady + "/" + communal + " 达到傍晚准备标准");
        }
    }

    public sealed class JobDriver_VillageRefuelFacility : JobDriver
    {
        private float fuelBefore;
        private bool wasExtinguished;
        private bool eveningPreparation;
        private int workStartTick = -1;
        private int workDuration;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, false);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !(job.targetA.Thing is Building building)
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || resident.CurrentRefuelFacilityThingId != building.thingIDNumber
                || !VillageFuelMaintenanceService.IsTargetStillValid(pawn, resident, building));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            workDuration = Math.Max(60, job.count);
            Toil work = Toils_General.Wait(workDuration);
            work.AddPreInitAction(() =>
            {
                workStartTick = Find.TickManager?.TicksGame ?? 0;
                if (!(job.targetA.Thing is Building building)
                    || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return;
                CompRefuelable comp = building.GetComp<CompRefuelable>();
                if (comp == null) { pawn.jobs.EndCurrentJob(JobCondition.Incompletable); return; }
                fuelBefore = comp.Fuel;
                wasExtinguished = !comp.HasFuel;
                float hour = GenLocalDate.HourFloat(pawn.Map);
                eveningPreparation = hour >= 17f && hour < 18f;
                VillageFuelMaintenanceService.Publish(new VillageFuelEventArgs
                {
                    Kind = VillageFuelEventKind.VillageResidentStartedRefueling,
                    VillageId = resident.SettlementId,
                    ResidentId = resident.ResidentId,
                    FacilityThingId = building.thingIDNumber,
                    FacilityDefName = building.def.defName,
                    FuelBefore = fuelBefore,
                    WasExtinguished = wasExtinguished,
                    IsEveningPreparation = eveningPreparation,
                    IsIndoor = pawn.Map.roofGrid.Roofed(building.Position),
                    CurrentLocalHour = GenLocalDate.HourFloat(pawn.Map),
                    CurrentWeather = VillageFuelMaintenanceService.WeatherState(pawn),
                    EventTick = Find.TickManager?.TicksGame ?? 0
                });
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "添柴中", UnityEngine.Color.white);
            });
            work.tickAction = () =>
            {
                if (job.targetA.Thing != null) pawn.rotationTracker.FaceTarget(job.targetA.Thing);
            };
            work.AddFinishAction(() =>
            {
                if (workStartTick < 0 || (Find.TickManager?.TicksGame ?? 0) - workStartTick < workDuration) return;
                if (job.targetA.Thing is Building building
                    && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident))
                    VillageFuelMaintenanceService.ApplyRefuel(pawn, resident, building, eveningPreparation);
            });
            yield return work;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_Refuel), nameof(WorkGiver_Refuel.HasJobOnThing),
        new Type[] { typeof(Pawn), typeof(Thing), typeof(bool) })]
    internal static class VillageFuelSuppressVanillaAutoRefuelPatch
    {
        private static bool Prefix(WorkGiver_Refuel __instance, Pawn pawn, Thing t, bool forced, ref bool __result)
        {
            if (forced || !VillageFuelMaintenanceService.IsRegisteredFacility(t, out string villageId)
                || VillageFuelMaintenanceService.PolicyFor(villageId)?.suppressVanillaAutoRefuel != true) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver), "Cleanup", new Type[] { typeof(JobCondition) })]
    internal static class VillageRefuelJobCleanupPatch
    {
        private static void Prefix(JobDriver __instance, JobCondition condition)
        {
            if (!(__instance is JobDriver_VillageRefuelFacility) || __instance.pawn == null
                || !CivilianResidentIdentity.TryGetResidentRecord(__instance.pawn, out CivilianResidentRecord resident)
                || string.IsNullOrEmpty(resident.CurrentRefuelSessionId)) return;
            if (condition != JobCondition.Succeeded && __instance.job?.targetA.Thing is Thing target)
            {
                HistoricalVillageFuelPolicyDef policy = VillageFuelMaintenanceService.PolicyFor(resident.SettlementId);
                resident.VillageFuelFailureUntilTick = (Find.TickManager?.TicksGame ?? 0)
                    + (policy?.failedTargetCooldownTicks ?? 1250);
                __instance.pawn.Map?.GetComponent<MapComponent_VillageFuelMaintenance>()?.MarkFailed(target.thingIDNumber,
                    resident.VillageFuelFailureUntilTick);
            }
            resident.CurrentRefuelSessionId = null;
            resident.CurrentRefuelFacilityThingId = -1;
            resident.CurrentRefuelFuelApplied = false;
        }
    }
}
