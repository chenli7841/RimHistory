using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public sealed class CivilianScheduleDef : Def
    {
        public int wakeHour = 6;
        public int morningActivityStartHour = 8;
        public int middayRestStartHour = 12;
        public int afternoonActivityStartHour = 13;
        public int eveningGatheringStartHour = 18;
        public int eveningGatheringEndHour = 21;
        public int returnHomeEndHour = 22;
        public int sleepStartHour = 22;
        public int maximumPersonalOffsetMinutes = 30;
        public int workDuration = 2500;
        public int activityCheckInterval = 300;
        public int weatherCheckInterval = 300;
        public int shelterMinimumDurationTicks = 1250;
        public int weatherRecoveryDelayTicks = 3750;
        public float rainShelterThreshold = 0.10f;
        public float heavyRainThreshold = 0.45f;
        public float snowShelterThreshold = 0.05f;
        public float temperatureMargin = 3f;
        public int combatAlertRadius = 35;
        public int combatEmergencyRadius = 20;
        public int fireAlertRadius = 12;
        public int fireEmergencyRadius = 6;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (wakeHour < 0 || sleepStartHour > 24 || wakeHour >= morningActivityStartHour
                || morningActivityStartHour >= middayRestStartHour || middayRestStartHour >= afternoonActivityStartHour
                || afternoonActivityStartHour >= eveningGatheringStartHour
                || eveningGatheringStartHour >= eveningGatheringEndHour
                || eveningGatheringEndHour > returnHomeEndHour || returnHomeEndHour > sleepStartHour
                || workDuration < 60 || maximumPersonalOffsetMinutes < 0)
                yield return "Village schedule hours must be ascending within 0–24 and workDuration must be at least 60 ticks.";
            if (combatEmergencyRadius < 1 || fireEmergencyRadius < 1
                || combatAlertRadius < combatEmergencyRadius || fireAlertRadius < fireEmergencyRadius)
                yield return "Alert radii must be greater than or equal to positive emergency radii.";
            if (activityCheckInterval < 60 || weatherCheckInterval < 60 || shelterMinimumDurationTicks < 0
                || weatherRecoveryDelayTicks < shelterMinimumDurationTicks
                || rainShelterThreshold < 0f || rainShelterThreshold > 1f
                || heavyRainThreshold < rainShelterThreshold || heavyRainThreshold > 1f
                || snowShelterThreshold < 0f || snowShelterThreshold > 1f || temperatureMargin < 0f)
                yield return "Weather thresholds and village activity intervals are invalid.";
        }
    }

    internal enum CivilianActivity
    {
        Resting, Sleeping, Eating, Farming, Crafting, Cooking, DrawingWater,
        Walking, Socializing, Playing, SickRest, Sheltering, ReturningHome
    }

    internal enum CivilianDanger { Safe, Alert, Emergency }

    public enum VillageLifePhase { Morning, MorningActivity, MiddayRest, AfternoonActivity, EveningGathering, ReturnHome, NightSleep }
    public enum VillageLifeWeatherState { Clear, ReduceOutdoorActivity, SeekIndoorShelter, Emergency }
    public enum VillageResidentActivityState { Arriving, Idle, WalkingOutdoors, RestingIndoors, Gathering, ReturningHome, Sleeping, SeekingShelter, AwaitingRehousing, ReceivingMedicalCare, HistoricalEventControlled, EmergencyResponse }

    public sealed class VillageLifeContext
    {
        public Pawn Pawn { get; internal set; }
        public CivilianResidentRecord Resident { get; internal set; }
        public VillageConstructionProject Project { get; internal set; }
        public string ResidentId => Resident?.ResidentId;
        public string VillageId => Resident?.SettlementId;
        public Map CurrentMap => Pawn?.Map;
        public Job CurrentJob => Pawn?.CurJob;
        public VillageLifePhase Phase { get; internal set; }
        public VillageLifeWeatherState Weather { get; internal set; }
        public VillageResidentActivityState CurrentActivity { get; internal set; }
        public int GameTick { get; internal set; }
        public float LocalHour { get; internal set; }
        public float RestLevel => Pawn?.needs?.rest?.CurLevelPercentage ?? 1f;
        public float FoodLevel => Pawn?.needs?.food?.CurLevelPercentage ?? 1f;
        public bool IsInsideActivityArea { get; internal set; }
        public bool IsInsideRoofedArea { get; internal set; }
        public bool IsHistoricalEventControlled { get; internal set; }
        public string AssignedResidentialAreaId => Resident?.AssignedResidentialAreaId;
        public string AssignedBedFacilityId => Resident?.BedFacilityId;
        public string BoundaryExceptionReason { get; private set; }
        public bool MayLeaveActivityArea => !string.IsNullOrWhiteSpace(BoundaryExceptionReason);
        public void RequestBoundaryException(string reason)
        {
            if (!string.IsNullOrWhiteSpace(reason)) BoundaryExceptionReason = reason;
        }
    }

    /// <summary>Extension point for later VLS modules. Providers should only return a job when they own this behavior.</summary>
    public interface IVillageLifeBehaviorProvider
    {
        int Priority { get; }
        bool TryCreateJob(VillageLifeContext context, out Job job);
    }

    public enum VillageLifeEventKind { ActivityStarted, ActivityCompleted, EnteredCommunalHall, StartedSleeping, WeatherShelterEntered }
    public sealed class VillageLifeEventArgs : EventArgs
    {
        public Pawn Pawn { get; internal set; }
        public CivilianResidentRecord Resident { get; internal set; }
        public VillageLifeEventKind Kind { get; internal set; }
        public VillageLifePhase Phase { get; internal set; }
        public int Tick { get; internal set; }
        public string ActivityType { get; internal set; }
    }

    public static class VillageLifeBehaviorRegistry
    {
        private static readonly List<IVillageLifeBehaviorProvider> providers = new List<IVillageLifeBehaviorProvider>();
        public static event EventHandler<VillageLifeEventArgs> EventRaised;
        public static void Register(IVillageLifeBehaviorProvider provider)
        {
            if (provider != null && !providers.Contains(provider)) providers.Add(provider);
            providers.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        }
        public static void Unregister(IVillageLifeBehaviorProvider provider) => providers.Remove(provider);
        public static void Publish(Pawn pawn, VillageLifeEventKind kind)
        {
            if (CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident))
                Raise(pawn, resident, kind, CivilianLife.CurrentPhase(pawn, resident));
        }
        internal static bool TryCreateJob(VillageLifeContext context, out Job job)
        {
            foreach (IVillageLifeBehaviorProvider provider in providers.ToArray())
            {
                // Optional facility recreation is considered later, after essential needs and scheduled work.
                if (provider is VillageFacilityBehaviorProvider) continue;
                try
                {
                    if (!provider.TryCreateJob(context, out job) || job == null) continue;
                }
                catch (Exception exception)
                {
                    string providerName = provider.GetType().FullName ?? provider.GetType().Name;
                    Log.ErrorOnce("[RimHistory][VLS] Behavior provider " + providerName + " failed: " + exception,
                        providerName.GetHashCode());
                    job = null;
                    continue;
                }
                if (context.MayLeaveActivityArea || CivilianLife.IsInsideActivityArea(context.Pawn,
                    context.Project, job.targetA.Cell)) return true;
                job = null;
            }
            job = null;
            return false;
        }
        internal static bool TryCreateFacilityJob(VillageLifeContext context, out Job job)
        {
            job = null;
            VillageFacilityBehaviorProvider provider = providers.OfType<VillageFacilityBehaviorProvider>().FirstOrDefault();
            if (provider == null) return false;
            try
            {
                if (!provider.TryCreateJob(context, out job) || job == null) return false;
                if (context.MayLeaveActivityArea || CivilianLife.IsInsideActivityArea(context.Pawn, context.Project, job.targetA.Cell))
                    return true;
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("[RimHistory][VLS] Facility behavior provider failed: " + exception, 0xF006);
            }
            job = null;
            return false;
        }
        public static List<Pawn> GetCurrentGatheringParticipants(Map map, string villageId)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (map == null || project == null || project.VillageId != villageId) return new List<Pawn>();
            HashSet<IntVec3> hall = new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreas(project, map, "CommunalHall"));
            return CivilianResidentGenerator.GetSpawnedResidents(map, villageId).Where(pawn => pawn != null
                && pawn.Spawned && !pawn.Downed && !pawn.Dead && pawn.CarriedBy == null && hall.Contains(pawn.Position)
                && !HistoricalCinematicManager.IsControlled(pawn) && !HistoricalCeremonySeatingService.IsControlled(pawn)
                && !HealthAIUtility.ShouldSeekMedicalRest(pawn)
                && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                && resident.HasEverCompletedArrival && resident.CivilianDiseaseDefName == null
                && CivilianLife.CurrentPhase(pawn, resident) == VillageLifePhase.EveningGathering).ToList();
        }
        internal static void Raise(Pawn pawn, CivilianResidentRecord resident, VillageLifeEventKind kind, VillageLifePhase phase,
            string activityType = null)
        {
            try
            {
                EventRaised?.Invoke(null, new VillageLifeEventArgs { Pawn = pawn, Resident = resident, Kind = kind,
                    Phase = phase, Tick = Find.TickManager?.TicksGame ?? 0, ActivityType = activityType });
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("[RimHistory][VLS] A life-event listener failed: " + exception,
                    Gen.HashCombineInt((int)kind, 0x51A7));
            }
        }
    }

    internal static class CivilianLife
    {
        static CivilianLife()
        {
            VillageLifeBehaviorRegistry.Register(new VillageRefuelBehaviorProvider());
            VillageLifeBehaviorRegistry.Register(new VillageMaintenanceBehaviorProvider());
            VillageLifeBehaviorRegistry.Register(new VillageFacilityBehaviorProvider());
        }

        private static readonly ConditionalWeakTable<Map, DangerCache> cache = new ConditionalWeakTable<Map, DangerCache>();
        private static readonly ConditionalWeakTable<Map, ActivityBoundaryCache> boundaryCaches = new ConditionalWeakTable<Map, ActivityBoundaryCache>();
        private static CivilianScheduleDef Schedule =>
            DefDatabase<CivilianScheduleDef>.GetNamedSilentFail("HRW_CivilianDailySchedule");
        private static readonly string[] ActivityLabels =
        {
            "休息", "睡眠", "进食", "务农", "做工", "做饭", "取水",
            "散步", "交谈", "玩耍", "养病", "避险", "回村"
        };

        private sealed class DangerCache
        {
            public int RefreshAt;
            public readonly List<IntVec3> Enemies = new List<IntVec3>();
            public readonly List<IntVec3> Fires = new List<IntVec3>();
        }

        private sealed class ActivityBoundaryCache
        {
            public int RefreshAt;
            public string VillageId;
            public bool Initialized;
            public readonly HashSet<IntVec3> Cells = new HashSet<IntVec3>();
        }

        internal static string Describe(Pawn pawn)
        {
            Job job = pawn.CurJob;
            string disease = CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record)
                && record.CivilianDiseaseDefName != null
                    ? "\n健康状态：" + (DefDatabase<HediffDef>.GetNamedSilentFail(record.CivilianDiseaseDefName)?.label ?? "身体不适") : "";
            string meal = record != null && record.CurrentMealState != VillageMealActivityState.None
                ? "\n用餐状态：" + (record.CurrentMealSource == VillageMealSource.PlayerProvidedRealFood ? "领取村庄供应食物" : "自备简餐")
                    + " · " + record.CurrentMealState
                : string.Empty;
            return disease + meal + (job?.GetCachedDriver(pawn) is JobDriver_CivilianActivity
                && job.count >= 0 && job.count < ActivityLabels.Length
                ? "\n当前活动：" + ActivityLabels[job.count] : "");
        }

        internal static CivilianDanger DangerAt(Map map, IntVec3 cell)
        {
            var settings = RimHistoryMod.CurrentSettings;
            if (map == null || settings?.EnableCivilianDangerResponse == false) return CivilianDanger.Safe;
            var sources = cache.GetOrCreateValue(map);
            int now = Find.TickManager.TicksGame;
            if (now >= sources.RefreshAt)
            {
                sources.RefreshAt = now + 120;
                sources.Enemies.Clear();
                sources.Fires.Clear();
                Faction player = Faction.OfPlayer;
                foreach (Pawn enemy in map.mapPawns.AllPawnsSpawned)
                {
                    if (enemy.Dead || enemy.Downed || enemy.TryGetComp<CompCanBeDormant>()?.Awake == false) continue;
                    if ((player != null && enemy.Faction?.HostileTo(player) == true)
                        || enemy.MentalStateDef == MentalStateDefOf.Manhunter
                        || enemy.MentalStateDef == MentalStateDefOf.ManhunterPermanent)
                        sources.Enemies.Add(enemy.Position);
                }
                foreach (Thing fire in map.listerThings.ThingsOfDef(ThingDefOf.Fire))
                    sources.Fires.Add(fire.Position);
            }

            CivilianDanger danger = CivilianDanger.Safe;
            var config = Schedule;
            foreach (IntVec3 enemy in sources.Enemies)
            {
                if (Within(cell, enemy, config?.combatEmergencyRadius ?? 20)) return CivilianDanger.Emergency;
                if (Within(cell, enemy, config?.combatAlertRadius ?? 35)) danger = CivilianDanger.Alert;
            }
            foreach (IntVec3 fire in sources.Fires)
            {
                if (Within(cell, fire, config?.fireEmergencyRadius ?? 6)) return CivilianDanger.Emergency;
                if (Within(cell, fire, config?.fireAlertRadius ?? 12)) danger = CivilianDanger.Alert;
            }
            return danger;
        }

        private static bool Within(IntVec3 cell, IntVec3 source, int radius) =>
            cell.DistanceToSquared(source) <= (float)radius * radius;

        internal static void MarkEmergency(Pawn pawn)
        {
            if (CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record))
                record.DangerRecoveryUntil = Find.TickManager.TicksGame + 1250
                    + (int)((uint)record.AppearanceSeed % 300);
        }

        internal static void ApplyNeedSafety(Pawn pawn, Need need)
        {
            if (!CivilianResidentIdentity.IsCivilianResident(pawn)) return;
            var settings = RimHistoryMod.CurrentSettings;
            if (settings?.EnableCivilianNeedSafety != true || need == null) return;
            float floor = need is Need_Rest ? 0.10f : 0f;
            if (floor > 0f && need.CurLevelPercentage < floor) need.CurLevelPercentage = floor;
        }

        internal static Job Choose(Pawn pawn, CivilianResidentRecord resident)
        {
            Map map = pawn.Map;
            int now = Find.TickManager.TicksGame;
            if (resident.WeatherShelterUntilTick > now + 5000) resident.WeatherShelterUntilTick = 0;
            if (resident.NextVillageBoundaryCheckTick > now + 5000) resident.NextVillageBoundaryCheckTick = 0;
            if (resident.NextVillageActivityTick > now + 5000) resident.NextVillageActivityTick = 0;
            var settings = RimHistoryMod.CurrentSettings;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            CivilianDanger danger = DangerAt(map, pawn.Position);
            if (danger == CivilianDanger.Emergency) MarkEmergency(pawn);
            if (danger == CivilianDanger.Emergency)
            {
                // A threat near the pawn should not keep them standing beside a bed
                // all night when their assigned sleeping slot is itself safe.
                if (Schedule != null)
                {
                    EnsureScheduleOffsets(resident, Schedule);
                    if (GetPhase(GenLocalDate.HourFloat(map), resident, Schedule) == VillageLifePhase.NightSleep)
                    {
                        Job safeBedSleep = AtSafeAssignedBed(pawn, resident);
                        if (safeBedSleep != null) return safeBedSleep;
                    }
                }
                return Shelter(pawn, resident);
            }
            if (settings?.EnableCivilianDangerResponse != false && now < resident.DangerRecoveryUntil)
            {
                CivilianScheduleDef recoverySchedule = Schedule;
                if (recoverySchedule != null)
                {
                    EnsureScheduleOffsets(resident, recoverySchedule);
                    if (GetPhase(GenLocalDate.HourFloat(map), resident, recoverySchedule) == VillageLifePhase.NightSleep)
                    {
                        // Keep the short post-threat recovery behavior during the day, but
                        // do not strand safe residents standing beside their beds overnight.
                        Job bedSleep = AtSafeAssignedBed(pawn, resident);
                        if (bedSleep != null) return bedSleep;
                    }
                }
                return Shelter(pawn, resident);
            }

            if (HealthAIUtility.ShouldSeekMedicalRest(pawn)) return AtBed(pawn, CivilianActivity.SickRest, 1200);
            if (resident.CivilianDiseaseDefName != null) return AtBed(pawn, CivilianActivity.SickRest, 1200);
            if (!resident.HasEverCompletedArrival) return Make(CivilianActivity.Resting, pawn.Position, 300);
            if (project != null && !project.Enabled) return Make(CivilianActivity.Resting, pawn.Position, 300);
            if (settings?.EnableCivilianDailyLife == false)
                return pawn.needs?.rest?.CurLevelPercentage < 0.18f
                    ? AtBed(pawn, CivilianActivity.Sleeping, 1500)
                    : Make(CivilianActivity.Resting, pawn.Position, 300);

            var schedule = Schedule;
            if (schedule == null) return Make(CivilianActivity.Resting, pawn.Position, 300);
            EnsureScheduleOffsets(resident, schedule);
            float hour = GenLocalDate.HourFloat(map);
            VillageLifePhase phase = GetPhase(hour, resident, schedule);
            VillageLifeWeatherState weather = GetWeatherState(pawn, schedule);
            if (weather == VillageLifeWeatherState.SeekIndoorShelter || weather == VillageLifeWeatherState.Emergency)
            {
                // Nighttime shelter should use the resident's assigned bed when it is
                // available. Otherwise the weather branch repeatedly assigns a standing
                // shelter cell beside the bed and prevents the normal night-sleep branch.
                if (phase == VillageLifePhase.NightSleep)
                {
                    Job bedSleep = AtSafeAssignedBed(pawn, resident);
                    if (bedSleep != null) return bedSleep;
                }
                Job shelter = AtSafeIndoorCell(pawn, resident, CivilianActivity.Sheltering, 360);
                if (shelter != null)
                {
                    resident.WeatherShelterUntilTick = now + Math.Max(schedule.shelterMinimumDurationTicks,
                        schedule.weatherRecoveryDelayTicks);
                    return shelter;
                }
                Job safest = FindActivityCellJob(pawn, resident, CivilianActivity.Sheltering, 180);
                return safest ?? Make(CivilianActivity.Sheltering, pawn.Position, 180);
            }
            else if (now < resident.WeatherShelterUntilTick)
            {
                // Hysteresis after rain or temperature extremes prevents residents from repeatedly crossing doors.
                Job indoor = AtSafeIndoorCell(pawn, resident, CivilianActivity.Resting, 300);
                if (indoor != null) return indoor;
            }

            if (!IsInsideActivityArea(pawn, project, pawn.Position))
            {
                Job returnJob = FindActivityCellJob(pawn, resident, CivilianActivity.ReturningHome, 240);
                return returnJob ?? Make(CivilianActivity.ReturningHome, pawn.Position, 240);
            }

            var context = new VillageLifeContext { Pawn = pawn, Resident = resident, Project = project,
                Phase = phase, Weather = weather, GameTick = now, LocalHour = hour,
                IsInsideActivityArea = IsInsideActivityArea(pawn, project, pawn.Position),
                IsInsideRoofedArea = pawn.Map.roofGrid.Roofed(pawn.Position),
                IsHistoricalEventControlled = HistoricalCinematicManager.IsControlled(pawn)
                    || HistoricalCeremonySeatingService.IsControlled(pawn),
                CurrentActivity = CurrentActivityState(pawn, resident) };
            if (VillageLifeBehaviorRegistry.TryCreateJob(context, out Job providerJob)) return providerJob;

            Job mealJob = VillageMealService.TryCreateJob(context);
            if (mealJob != null && IsInsideActivityArea(pawn, project, mealJob.targetA.Cell)) return mealJob;

            if (pawn.needs?.rest?.CurLevelPercentage < 0.18f)
                return AtBed(pawn, CivilianActivity.Sleeping, 1500);

            if (phase == VillageLifePhase.NightSleep)
            {
                SettlementFacilityRecord assignedBed = CivilianResidentGenerator.GetAssignedBed(pawn);
                Job sleep = assignedBed == null ? null : UseFacility(pawn, assignedBed, CivilianActivity.Sleeping, 1500);
                return sleep ?? AtSafeIndoorCell(pawn, resident, CivilianActivity.Resting, 900)
                    ?? Make(CivilianActivity.Resting, pawn.Position, 300);
            }
            if (phase == VillageLifePhase.ReturnHome)
            {
                Job home = AtSafeIndoorCell(pawn, resident, CivilianActivity.Resting, 600);
                return home ?? FindActivityCellJob(pawn, resident, CivilianActivity.ReturningHome, 240)
                    ?? Make(CivilianActivity.Resting, pawn.Position, 300);
            }
            if (phase == VillageLifePhase.EveningGathering)
            {
                Job gathering = VillageActivityCoordinator.TryCreateCommunalGatheringJob(pawn, resident, 600);
                if (gathering == null && VillageLifeBehaviorRegistry.TryCreateFacilityJob(context, out Job eveningFacilityJob))
                    return eveningFacilityJob;
                return gathering ?? AtSafeIndoorCell(pawn, resident, CivilianActivity.Socializing, 420)
                    ?? FindActivityCellJob(pawn, resident, CivilianActivity.Socializing, 360)
                    ?? Make(CivilianActivity.Resting, pawn.Position, 300);
            }
            if (phase == VillageLifePhase.Morning || phase == VillageLifePhase.MiddayRest)
            {
                if (VillageLifeBehaviorRegistry.TryCreateFacilityJob(context, out Job restFacilityJob)) return restFacilityJob;
                return AtSafeIndoorCell(pawn, resident, CivilianActivity.Resting, 420)
                    ?? FindActivityCellJob(pawn, resident, CivilianActivity.Resting, 360)
                    ?? Make(CivilianActivity.Resting, pawn.Position, 300);
            }

            string role = CivilianResidentGenerator.GetResidentRole(pawn)?.activityProfile;
            if (resident.NextVillageActivityTick <= 0)
                resident.NextVillageActivityTick = now + (int)((uint)resident.AppearanceSeed % 1100);
            if (now < resident.NextVillageActivityTick)
                return FindActivityCellJob(pawn, resident, CivilianActivity.Resting, 360)
                    ?? Make(CivilianActivity.Resting, pawn.Position, 300);
            if ((role == "Child" || role == "Elder")
                && VillageLifeBehaviorRegistry.TryCreateFacilityJob(context, out Job residentFacilityJob)) return residentFacilityJob;
            if (role == "Child") return AtVillageActivity(pawn, resident, "Public", CivilianActivity.Playing, 540)
                ?? AtFacility(pawn, CivilianActivity.Playing, SettlementFacilityType.RecreationSpot, 540)
                ?? FindActivityCellJob(pawn, resident, CivilianActivity.Playing, 420);
            if (role == "Elder")
                return AtFacility(pawn, CivilianActivity.Resting, SettlementFacilityType.RestSpot, 800)
                    ?? AtSafeIndoorCell(pawn, resident, CivilianActivity.Resting, 600);
            if (phase == VillageLifePhase.MorningActivity || phase == VillageLifePhase.AfternoonActivity)
            {
                Job work = null;
                if (role == "Farmer") work = AtVillageActivity(pawn, resident, "Farm", CivilianActivity.Farming, schedule.workDuration)
                    ?? AtFacility(pawn, CivilianActivity.Farming, SettlementFacilityType.FarmingSpot, schedule.workDuration);
                if (role == "Craftsman") work = AtVillageActivity(pawn, resident, "Workshop", CivilianActivity.Crafting, schedule.workDuration)
                    ?? AtFacility(pawn, CivilianActivity.Crafting, SettlementFacilityType.WorkshopSpot, schedule.workDuration);
                if (role == "Household")
                    work = (now / 2500 + resident.AppearanceSeed) % 2 == 0
                        ? AtFacility(pawn, CivilianActivity.Cooking, SettlementFacilityType.CookingSpot, schedule.workDuration)
                        : AtFacility(pawn, CivilianActivity.DrawingWater, SettlementFacilityType.WellSpot, 540);
                if (work != null)
                {
                    resident.NextVillageActivityTick = now + Rand.RangeInclusive(700, 2200)
                        + (int)((uint)resident.AppearanceSeed % 500);
                    return work;
                }
            }

            if (VillageLifeBehaviorRegistry.TryCreateFacilityJob(context, out Job facilityJob)) return facilityJob;

            float outdoorWalkChance = weather == VillageLifeWeatherState.ReduceOutdoorActivity ? 0.15f : 0.35f;
            outdoorWalkChance *= VillageLifestylePreferenceService.ActivityMultiplier(resident, VillageFacilityActivityType.OutdoorWalk);
            if (Rand.Chance(Math.Min(0.65f, outdoorWalkChance)))
            {
                Job publicActivity = AtVillageActivity(pawn, resident, "Public", CivilianActivity.Walking, 360);
                if (publicActivity != null)
                {
                    resident.NextVillageActivityTick = now + Rand.RangeInclusive(800, 2600)
                        + (int)((uint)resident.AppearanceSeed % 700);
                    return publicActivity;
                }
            }

            if (settings?.EnableCivilianSocialActivities != false
                && CivilianResidentGenerator.GetSpawnedResidents(map, resident.SettlementId)
                    .Any(other => other != pawn && !other.Downed && other.Position.DistanceToSquared(pawn.Position) < 64
                        && other.CurJob?.GetCachedDriver(other) is JobDriver_CivilianActivity
                        && (other.CurJob.count == (int)CivilianActivity.Resting || other.CurJob.count == (int)CivilianActivity.Walking)))
                return AtFacility(pawn, CivilianActivity.Socializing, SettlementFacilityType.SocialSpot, 600)
                    ?? FindActivityCellJob(pawn, resident, CivilianActivity.Walking, 420);
            resident.NextVillageActivityTick = now + Rand.RangeInclusive(650, 1800)
                + (int)((uint)resident.AppearanceSeed % 500);
            return FindActivityCellJob(pawn, resident, CivilianActivity.Walking, 420)
                ?? Make(CivilianActivity.Resting, pawn.Position, 300);
        }

        private static void EnsureScheduleOffsets(CivilianResidentRecord resident, CivilianScheduleDef schedule)
        {
            if (resident.VillageScheduleOffsetsInitialized) return;
            int range = Math.Max(0, schedule.maximumPersonalOffsetMinutes);
            int seed = resident.AppearanceSeed;
            resident.MorningOffsetMinutes = PositiveOffset(seed, range, 0x13579);
            resident.ActivityOffsetMinutes = Offset(seed, Math.Min(15, range), 0x2468A);
            resident.GatheringOffsetMinutes = PositiveOffset(seed, range, 0x3579B);
            resident.SleepOffsetMinutes = 0;
            resident.VillageScheduleOffsetsInitialized = true;
        }

        private static int Offset(int seed, int range, int salt) => range <= 0 ? 0
            : (int)((uint)(seed ^ salt) % (uint)(range * 2 + 1)) - range;
        private static int PositiveOffset(int seed, int range, int salt) => range <= 0 ? 0
            : (int)((uint)(seed ^ salt) % (uint)(range + 1));

        private static VillageLifePhase GetPhase(float hour, CivilianResidentRecord resident, CivilianScheduleDef schedule)
        {
            float morningStart = (schedule.wakeHour + resident.MorningOffsetMinutes / 60f + 24f) % 24f;
            float morningEnd = (schedule.morningActivityStartHour + resident.MorningOffsetMinutes / 60f + 24f) % 24f;
            float midday = (schedule.middayRestStartHour + resident.ActivityOffsetMinutes / 60f + 24f) % 24f;
            float afternoon = (schedule.afternoonActivityStartHour + resident.ActivityOffsetMinutes / 60f + 24f) % 24f;
            float gathering = (schedule.eveningGatheringStartHour + resident.GatheringOffsetMinutes / 60f + 24f) % 24f;
            float gatheringEnd = (schedule.eveningGatheringEndHour + resident.GatheringOffsetMinutes / 60f + 24f) % 24f;
            float sleep = (schedule.sleepStartHour + resident.SleepOffsetMinutes / 60f + 24f) % 24f;
            if (hour < morningStart || hour >= sleep) return VillageLifePhase.NightSleep;
            if (hour < morningEnd) return VillageLifePhase.Morning;
            if (hour < midday) return VillageLifePhase.MorningActivity;
            if (hour < afternoon) return VillageLifePhase.MiddayRest;
            if (hour < gathering) return VillageLifePhase.AfternoonActivity;
            if (hour < gatheringEnd) return VillageLifePhase.EveningGathering;
            if (hour < sleep) return VillageLifePhase.ReturnHome;
            return VillageLifePhase.NightSleep;
        }

        internal static VillageLifePhase CurrentPhase(Pawn pawn, CivilianResidentRecord resident)
        {
            CivilianScheduleDef schedule = Schedule;
            if (pawn?.Map == null || resident == null || schedule == null) return VillageLifePhase.MorningActivity;
            EnsureScheduleOffsets(resident, schedule);
            return GetPhase(GenLocalDate.HourFloat(pawn.Map), resident, schedule);
        }

        internal static bool ShouldSeekIndoorShelter(Pawn pawn)
        {
            if (Schedule == null) return false;
            VillageLifeWeatherState state = GetWeatherState(pawn, Schedule);
            return state == VillageLifeWeatherState.SeekIndoorShelter || state == VillageLifeWeatherState.Emergency;
        }

        internal static string BedScanDiagnostic(Pawn pawn, CivilianResidentRecord resident)
        {
            if (pawn?.Map == null || resident == null) return "decision=<unavailable>";
            int now = Find.TickManager?.TicksGame ?? 0;
            CivilianScheduleDef schedule = Schedule;
            string phase = schedule == null ? "<no-schedule>"
                : GetPhase(GenLocalDate.HourFloat(pawn.Map), resident, schedule).ToString();
            string weather = schedule == null ? "<no-schedule>" : GetWeatherState(pawn, schedule).ToString();
            SettlementFacilityRecord facility = CivilianResidentGenerator.GetAssignedBed(pawn);
            string bedDanger = "<no-bed>";
            if (facility != null && facility.CellIndex >= 0 && facility.CellIndex < pawn.Map.cellIndices.NumGridCells)
            {
                IntVec3 origin = pawn.Map.cellIndices.IndexToCell(facility.CellIndex);
                Building_Bed bed = origin.GetEdifice(pawn.Map) as Building_Bed;
                int slot = bed == null || bed.SleepingSlotsCount <= 0 ? -1
                    : Math.Max(0, Math.Min(resident.SleepingSlotIndex, bed.SleepingSlotsCount - 1));
                if (bed != null && slot >= 0)
                {
                    IntVec3 cell = bed.GetSleepingSlotPos(slot);
                    bedDanger = DangerAt(pawn.Map, cell).ToString()
                        + (cell.InBounds(pawn.Map) && pawn.Map.roofGrid.Roofed(cell) ? ",roofed" : ",unroofed");
                }
            }
            return "localHour=" + GenLocalDate.HourFloat(pawn.Map).ToString("0.00")
                + ",phase=" + phase + ",dangerAtPawn=" + DangerAt(pawn.Map, pawn.Position)
                + ",dangerAtBed=" + bedDanger + ",weather=" + weather
                + ",dangerRecoveryRemaining=" + Math.Max(0, resident.DangerRecoveryUntil - now)
                + ",weatherShelterRemaining=" + Math.Max(0, resident.WeatherShelterUntilTick - now);
        }

        private static VillageResidentActivityState CurrentActivityState(Pawn pawn, CivilianResidentRecord resident)
        {
            if (resident?.ArrivalInProgress == true) return VillageResidentActivityState.Arriving;
            if (resident?.HousingState == HistoricalResidentHousingState.AwaitingReassignment)
                return VillageResidentActivityState.AwaitingRehousing;
            if (pawn?.Downed == true || DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Emergency)
                return VillageResidentActivityState.EmergencyResponse;
            if (HistoricalCinematicManager.IsControlled(pawn) || HistoricalCeremonySeatingService.IsControlled(pawn))
                return VillageResidentActivityState.HistoricalEventControlled;
            if (HealthAIUtility.ShouldSeekMedicalRest(pawn) || resident?.CivilianDiseaseDefName != null)
                return VillageResidentActivityState.ReceivingMedicalCare;
            if (pawn?.CurJob?.GetCachedDriver(pawn) is JobDriver_CivilianActivity)
            {
                switch ((CivilianActivity)pawn.CurJob.count)
                {
                    case CivilianActivity.Sleeping: return VillageResidentActivityState.Sleeping;
                    case CivilianActivity.Sheltering: return VillageResidentActivityState.SeekingShelter;
                    case CivilianActivity.ReturningHome: return VillageResidentActivityState.ReturningHome;
                    case CivilianActivity.Socializing:
                        VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
                        return project != null && HistoricalVillageBlueprintService.IsCellInArea(project, pawn.Map,
                            pawn.CurJob.targetA.Cell, "CommunalHall")
                            ? VillageResidentActivityState.Gathering : VillageResidentActivityState.RestingIndoors;
                    case CivilianActivity.Walking: return VillageResidentActivityState.WalkingOutdoors;
                    default: return pawn.Map.roofGrid.Roofed(pawn.Position)
                        ? VillageResidentActivityState.RestingIndoors : VillageResidentActivityState.Idle;
                }
            }
            return VillageResidentActivityState.Idle;
        }

        internal static VillageLifeWeatherState GetWeatherState(Pawn pawn, CivilianScheduleDef schedule)
        {
            if (RimHistoryMod.CurrentSettings?.EnableCivilianWeatherBehavior == false || pawn?.Map == null)
                return VillageLifeWeatherState.Clear;
            float temperature = pawn.AmbientTemperature;
            float minimum = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
            float maximum = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
            bool uncomfortable = temperature < minimum + schedule.temperatureMargin || temperature > maximum - schedule.temperatureMargin;
            float rain = pawn.Map.weatherManager?.RainRate ?? 0f;
            float snow = pawn.Map.weatherManager?.SnowRate ?? 0f;
            if (uncomfortable || snow >= schedule.snowShelterThreshold || rain >= schedule.heavyRainThreshold)
                return VillageLifeWeatherState.SeekIndoorShelter;
            if (rain >= schedule.rainShelterThreshold) return VillageLifeWeatherState.ReduceOutdoorActivity;
            return VillageLifeWeatherState.Clear;
        }

        internal static bool IsInsideActivityArea(Pawn pawn, VillageConstructionProject project, IntVec3 cell) =>
            project?.StandardBlueprintRegistered == true
                ? GetActivityCells(pawn.Map, project).Contains(cell)
                : CivilianResidentIdentity.IsInsideOwnSettlement(pawn, cell);

        private static HashSet<IntVec3> GetActivityCells(Map map, VillageConstructionProject project)
        {
            ActivityBoundaryCache boundary = boundaryCaches.GetOrCreateValue(map);
            int now = Find.TickManager?.TicksGame ?? 0;
            if (boundary.Initialized && boundary.VillageId == project.VillageId && now < boundary.RefreshAt)
                return boundary.Cells;
            boundary.VillageId = project.VillageId;
            boundary.RefreshAt = now + 600;
            boundary.Initialized = true;
            boundary.Cells.Clear();
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            string markerId = DefDatabase<HistoricalBuildingPlanDef>.GetNamedSilentFail(project.BlueprintDefName)?.activityAreaMarkerId;
            if (markerId.NullOrEmpty()) markerId = "zw_village_activity_area";
            List<IntVec3> source = layouts?.GetZoneCells(map, markerId);
            if (source == null || source.Count == 0) source = layouts?.GetZoneCells(map, "zw_village_housing_area");
            if (source != null) boundary.Cells.UnionWith(source.Where(cell => cell.InBounds(map)));
            return boundary.Cells;
        }

        private static Job FindActivityCellJob(Pawn pawn, CivilianResidentRecord resident, CivilianActivity activity, int duration)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            List<IntVec3> cells = new List<IntVec3>();
            if (project?.StandardBlueprintRegistered == true)
            {
                cells = GetActivityCells(pawn.Map, project).ToList();
            }
            else
            {
                MapComponent_ProtectedSettlement component = pawn.Map.GetComponent<MapComponent_ProtectedSettlement>();
                cells = component?.ProtectedArea?.Bounds.Cells.ToList() ?? cells;
            }
            IEnumerable<IntVec3> candidates = cells.Where(cell => cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                    && IsInsideActivityArea(pawn, project, cell) && IsTemperatureSafe(pawn, cell)
                    && DangerAt(pawn.Map, cell) != CivilianDanger.Emergency && pawn.CanReserve(cell))
                .OrderBy(cell => cell.DistanceToSquared(pawn.Position));
            foreach (IntVec3 candidate in candidates)
                if (pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some)) return Make(activity, candidate, duration);
            return null;
        }

        private static Job AtSafeIndoorCell(Pawn pawn, CivilianResidentRecord resident, CivilianActivity activity, int duration)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            HashSet<IntVec3> home = new HashSet<IntVec3>(VillageHousingSubQuestService.GetResidentIndoorFallbackCells(resident.ResidentId));
            HashSet<IntVec3> otherHomes = project == null ? new HashSet<IntVec3>()
                : new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreas(project, pawn.Map, "ResidentialRoom"));
            HashSet<IntVec3> hall = project == null ? new HashSet<IntVec3>()
                : new HashSet<IntVec3>(HistoricalVillageBlueprintService.GetAreas(project, pawn.Map, "CommunalHall"));
            VillageLifePhase phase = CurrentPhase(pawn, resident);
            IEnumerable<IntVec3> candidates = home.Concat(otherHomes).Concat(hall).Distinct()
                .Where(cell => IsSafeIndoorCell(pawn, project, cell) && pawn.CanReserve(cell))
                .OrderBy(cell => phase == VillageLifePhase.EveningGathering ? (hall.Contains(cell) ? 0 : 1)
                    : (home.Contains(cell) ? 0 : otherHomes.Contains(cell) ? 1 : 2))
                .ThenBy(cell => cell.DistanceToSquared(pawn.Position));
            foreach (IntVec3 candidate in candidates)
                if (pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some)) return Make(activity, candidate, duration);
            return null;
        }

        private static bool IsSafeIndoorCell(Pawn pawn, VillageConstructionProject project, IntVec3 cell)
        {
            if (pawn?.Map == null || !cell.InBounds(pawn.Map) || !cell.Standable(pawn.Map)
                || !pawn.Map.roofGrid.Roofed(cell) || !IsInsideActivityArea(pawn, project, cell)
                || !IsTemperatureSafe(pawn, cell) || DangerAt(pawn.Map, cell) == CivilianDanger.Emergency
                || pawn.Map.thingGrid.ThingsListAtFast(cell).Any(thing => thing.def == ThingDefOf.Fire)) return false;
            Room room = RegionAndRoomQuery.RoomAt(cell, pawn.Map, RegionType.Set_Passable);
            return room != null && !room.PsychologicallyOutdoors && !IsDoorApproach(pawn.Map, cell);
        }

        private static bool IsDoorApproach(Map map, IntVec3 cell)
        {
            if (cell.GetEdifice(map) is Building_Door) return true;
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
            {
                IntVec3 adjacent = cell + direction;
                if (adjacent.InBounds(map) && adjacent.GetEdifice(map) is Building_Door) return true;
            }
            return false;
        }

        internal static bool IsTemperatureSafe(Pawn pawn, IntVec3 cell)
        {
            CivilianScheduleDef schedule = Schedule;
            if (pawn?.Map == null || schedule == null) return true;
            float temperature = GenTemperature.GetTemperatureForCell(cell, pawn.Map);
            return temperature >= pawn.GetStatValue(StatDefOf.ComfyTemperatureMin) - schedule.temperatureMargin
                && temperature <= pawn.GetStatValue(StatDefOf.ComfyTemperatureMax) + schedule.temperatureMargin;
        }

        private static Job TryCreatePublicChessJob(Pawn pawn, CivilianResidentRecord resident)
        {
            if (pawn?.Spawned != true || pawn.needs?.joy == null || resident == null) return null;
            JobDef playChess = DefDatabase<JobDef>.GetNamedSilentFail("Play_Chess");
            ThingDef chessTableDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChessTable");
            ThingDef chairDef = DefDatabase<ThingDef>.GetNamedSilentFail("DiningChair");
            if (playChess == null || chessTableDef == null || chairDef == null) return null;
            foreach (Building table in pawn.Map.listerThings.ThingsOfDef(chessTableDef).OfType<Building>()
                .Where(item => !item.Destroyed && item.Spawned)
                .OrderBy(item => item.Position.DistanceToSquared(pawn.Position)).Take(12))
            {
                if (!SettlementRegionService.IsProtectedCell(pawn.Map, table.Position)
                    || !pawn.CanReserveAndReach(table, PathEndMode.Touch, Danger.Some)) continue;
                foreach (IntVec3 direction in GenAdj.CardinalDirections)
                {
                    IntVec3 seatCell = table.Position + direction;
                    if (!seatCell.InBounds(pawn.Map) || !SettlementRegionService.IsProtectedCell(pawn.Map, seatCell)) continue;
                    Building seat = pawn.Map.thingGrid.ThingsListAtFast(seatCell).OfType<Building>()
                        .FirstOrDefault(item => item.def == chairDef && !item.Destroyed && item.Spawned);
                    if (seat == null || !pawn.CanReserveAndReach(seat, PathEndMode.InteractionCell, Danger.Some)) continue;
                    Job job = JobMaker.MakeJob(playChess, table, seat);
                    job.playerForced = false;
                    return job;
                }
            }
            return null;
        }

        private static Job AtVillageActivity(Pawn pawn, CivilianResidentRecord resident, string type,
            CivilianActivity activity, int duration)
        {
            Job job = VillageActivityCoordinator.TryCreateJob(pawn, type, activity, duration);
            if (job != null) resident.NextVillageActivityTick = Find.TickManager.TicksGame
                + Rand.RangeInclusive(700, 2200) + (int)((uint)resident.AppearanceSeed % 700);
            return job;
        }

        private static Job AtBed(Pawn pawn, CivilianActivity activity, int duration)
        {
            var bed = CivilianResidentGenerator.GetAssignedBed(pawn);
            return (bed == null ? null : UseFacility(pawn, bed, activity, duration))
                ?? (CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    ? AtSafeIndoorCell(pawn, resident, activity == CivilianActivity.Sleeping ? CivilianActivity.Resting : activity, duration)
                    : null)
                ?? Make(activity == CivilianActivity.Sleeping ? CivilianActivity.Resting : activity, pawn.Position, duration);
        }

        private static Job AtSafeAssignedBed(Pawn pawn, CivilianResidentRecord resident)
        {
            if (pawn?.Map == null || resident == null) return null;
            SettlementFacilityRecord facility = CivilianResidentGenerator.GetAssignedBed(pawn);
            if (facility == null || facility.CellIndex < 0 || facility.CellIndex >= pawn.Map.cellIndices.NumGridCells)
                return null;
            IntVec3 origin = pawn.Map.cellIndices.IndexToCell(facility.CellIndex);
            Building_Bed bed = origin.GetEdifice(pawn.Map) as Building_Bed;
            if (bed == null || bed.Destroyed || !bed.Spawned || bed.Map != pawn.Map
                || !bed.OwnersForReading.Contains(pawn)) return null;
            int slot = Math.Max(0, Math.Min(resident.SleepingSlotIndex, bed.SleepingSlotsCount - 1));
            if (bed.SleepingSlotsCount <= 0 || slot >= bed.SleepingSlotsCount) return null;
            IntVec3 sleepingCell = bed.GetSleepingSlotPos(slot);
            if (!sleepingCell.InBounds(pawn.Map) || !pawn.Map.roofGrid.Roofed(sleepingCell)
                || DangerAt(pawn.Map, sleepingCell) == CivilianDanger.Emergency
                || pawn.Map.thingGrid.ThingsListAtFast(sleepingCell).Any(thing => thing.def == ThingDefOf.Fire))
                return null;
            return JobMaker.MakeJob(JobDefOf.LayDown, bed);
        }

        private static Job AtFacility(Pawn pawn, CivilianActivity activity, SettlementFacilityType type, int duration)
        {
            foreach (var facility in SettlementFacilityRegistry.GetFacilities(pawn.Map, type)
                .OrderBy(f => pawn.Map.cellIndices.IndexToCell(f.InteractionCellIndex).DistanceToSquared(pawn.Position)))
            {
                Job job = UseFacility(pawn, facility, activity, duration);
                if (job != null) return job;
            }
            return null;
        }

        private static Job UseFacility(Pawn pawn, SettlementFacilityRecord facility, CivilianActivity activity, int duration)
        {
            Map map = pawn.Map;
            if (facility.InteractionCellIndex < 0 || facility.InteractionCellIndex >= map.cellIndices.NumGridCells) return null;
            IntVec3 cell = map.cellIndices.IndexToCell(facility.InteractionCellIndex);
            Thing thing = null;
            if (!string.IsNullOrEmpty(facility.ThingDefName))
            {
                IntVec3 origin = map.cellIndices.IndexToCell(facility.CellIndex);
                thing = map.thingGrid.ThingsListAtFast(origin).FirstOrDefault(t => t.def.defName == facility.ThingDefName
                    && (t.Faction?.IsPlayer != true || facility.FacilityType == SettlementFacilityType.Bed
                        && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                        && resident.BedFacilityId == facility.FacilityId));
                if (thing == null) return null;
            }
            if (thing is Building_Bed assignedBed
                && (activity == CivilianActivity.Sleeping || activity == CivilianActivity.SickRest))
            {
                if (assignedBed.Destroyed || !assignedBed.Spawned || assignedBed.Map != map) return null;

                // Use RimWorld's own LayDown driver for bed sleep. The custom civilian
                // activity toil teleported the pawn onto a sleeping cell and only changed
                // posture, which skipped the vanilla bed-slot selection and lying animation.
                // Let the vanilla driver evaluate reachability and choose the correct slot.
                return JobMaker.MakeJob(JobDefOf.LayDown, assignedBed);
            }
            if (thing is Building_Bed bed && (activity == CivilianActivity.Sleeping || activity == CivilianActivity.SickRest))
            {
                int slotIndex = CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    ? Math.Max(0, Math.Min(resident.SleepingSlotIndex, bed.SleepingSlotsCount - 1)) : 0;
                cell = bed.GetSleepingSlotPos(slotIndex);
                if (activity == CivilianActivity.Sleeping && !map.roofGrid.Roofed(cell)) return null;
            }
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (!IsInsideActivityArea(pawn, project, cell)
                || !SafeToUse(pawn, cell) || !pawn.CanReserve(cell)) return null;
            return Make(activity, cell, duration, thing);
        }

        private static Job Shelter(Pawn pawn, CivilianResidentRecord resident)
        {
            Job indoor = AtSafeIndoorCell(pawn, resident, CivilianActivity.Sheltering, 300);
            if (indoor != null && DangerAt(pawn.Map, indoor.targetA.Cell) == CivilianDanger.Safe) return indoor;
            Job safeCell = FindActivityCellJob(pawn, resident, CivilianActivity.Sheltering, 180);
            if (safeCell != null && DangerAt(pawn.Map, safeCell.targetA.Cell) == CivilianDanger.Safe) return safeCell;
            if (DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Safe) return Make(CivilianActivity.Sheltering, pawn.Position, 180);
            return Make(CivilianActivity.Sheltering, pawn.Position, 180);
        }

        internal static bool SafeToUse(Pawn pawn, IntVec3 cell) =>
            cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
            && DangerAt(pawn.Map, cell) != CivilianDanger.Emergency
            && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Some);

        private static Job Make(CivilianActivity activity, IntVec3 cell, int duration, Thing facility = null)
        {
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HRW_CivilianActivity"), cell);
            if (facility != null) job.targetB = facility;
            job.count = (int)activity;
            job.expiryInterval = duration + 1800;
            job.countQueue = new List<int> { Math.Max(60, duration) };
            return job;
        }
    }

    public sealed class JobDriver_CivilianActivity : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return (job.targetA.Cell == pawn.Position && !job.targetB.HasThing)
                // Residents often pick low-stakes rest/walk cells in the same
                // tick. A late reservation loss is expected contention, so let
                // RimWorld fail and retry the job quietly instead of logging an
                // error every time another resident won the cell first.
                || pawn.Reserve(job.targetA, job, 1, -1, null, false);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.Downed || (job.targetB.HasThing
                && (!job.targetB.Thing.Spawned || job.targetB.Thing.Faction?.IsPlayer == true
                    && !IsAssignedVillageBed(pawn, job.targetB.Thing))));
            // Keep the toil list shape stable across saves. A conditional yield makes a
            // saved wait toil become out of range when the pawn is already at its target
            // during map restoration (the same job then only has one generated toil).
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            int duration = job.countQueue?.FirstOrDefault() ?? 300;
            var activity = (CivilianActivity)job.count;
            Toil wait = Toils_General.Wait(duration);
            if (activity == CivilianActivity.Sleeping || activity == CivilianActivity.SickRest)
            {
                wait.AddPreInitAction(() =>
                {
                    pawn.jobs.posture = job.targetB.Thing is Building_Bed
                        ? PawnPosture.LayingInBed : PawnPosture.LayingOnGroundNormal;
                    asleep = true;
                });
                wait.AddFinishAction(() =>
                {
                    asleep = false;
                    pawn.jobs.posture = PawnPosture.Standing;
                });
            }
            wait.AddPreInitAction(() =>
            {
                if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return;
                VillageLifePhase phase = CivilianLife.CurrentPhase(pawn, resident);
                VillageLifeBehaviorRegistry.Raise(pawn, resident, VillageLifeEventKind.ActivityStarted, phase, activity.ToString());
                if (activity == CivilianActivity.Sleeping)
                    VillageLifeBehaviorRegistry.Raise(pawn, resident, VillageLifeEventKind.StartedSleeping, phase);
                if (activity == CivilianActivity.Sheltering)
                    VillageLifeBehaviorRegistry.Raise(pawn, resident, VillageLifeEventKind.WeatherShelterEntered, phase);
                VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
                if (project != null && activity == CivilianActivity.Socializing
                    && HistoricalVillageBlueprintService.IsCellInArea(project, pawn.Map, job.targetA.Cell, "CommunalHall"))
                    VillageLifeBehaviorRegistry.Raise(pawn, resident, VillageLifeEventKind.EnteredCommunalHall, phase);
            });
            wait.AddFinishAction(() =>
            {
                if (CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident))
                    VillageLifeBehaviorRegistry.Raise(pawn, resident, VillageLifeEventKind.ActivityCompleted,
                        CivilianLife.CurrentPhase(pawn, resident), activity.ToString());
            });
            wait.tickAction = () =>
            {
                if (job.targetB.HasThing) pawn.rotationTracker.FaceTarget(job.targetB);
                Need_Rest rest = pawn.needs?.rest;
                if (rest == null) return;
                if (activity == CivilianActivity.Sleeping || activity == CivilianActivity.SickRest)
                    rest.CurLevel += 0.00032f;
                else if (activity == CivilianActivity.Resting) rest.CurLevel += 0.00014f;
            };
            yield return wait;
        }

        private static bool IsAssignedVillageBed(Pawn pawn, Thing thing)
        {
            if (!(thing is Building_Bed bed) || pawn?.Map == null || bed.Map != pawn.Map
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return false;
            SettlementFacilityRecord assigned = CivilianResidentGenerator.GetAssignedBed(pawn);
            return assigned != null && assigned.FacilityType == SettlementFacilityType.Bed
                && assigned.CellIndex == pawn.Map.cellIndices.CellToIndex(bed.Position)
                && string.Equals(assigned.FacilityId, resident.BedFacilityId, StringComparison.Ordinal);
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), "DetermineNextJob")]
    internal static class CivilianLifeJobPatch
    {
        private static bool Prefix(Pawn ___pawn, ref ThinkTreeDef __0, ref ThinkResult __result)
        {
            if (!CivilianResidentIdentity.TryGetResidentRecord(___pawn, out CivilianResidentRecord record)
                || !___pawn.Spawned || ___pawn.Downed || ___pawn.Dead || ___pawn.InMentalState) return true;
            if (HistoricalCeremonySpatialAssignmentService.TryGetControlJob(___pawn, out Job ceremonyJob))
            {
                __0 = null;
                __result = new ThinkResult(ceremonyJob, null);
                return false;
            }
            if (HistoricalCeremonyPerformanceService.TryGetControlJob(___pawn, out Job performanceJob))
            {
                __0 = null;
                __result = new ThinkResult(performanceJob, null);
                return false;
            }
            if (HistoricalCeremonyReceptionService.TryGetControlJob(___pawn, out Job receptionJob))
            {
                __0 = null;
                __result = new ThinkResult(receptionJob, null);
                return false;
            }
            VillageFoodSupplyService.ClearStaleClaim(___pawn, record);
            VillageMealService.ClearStaleSession(___pawn, record);
            if (HistoricalCinematicManager.IsControlled(___pawn)
                || HistoricalCeremonySeatingService.IsControlled(___pawn)
                || HistoricalCeremonyPerformanceService.IsControlled(___pawn)
                || HistoricalCeremonyReceptionService.IsControlled(___pawn)) return true;
            if (record.ArrivalInProgress && VillageHousingSubQuestService.IsManagedHousingArrival(___pawn, record))
            {
                if (VillageHousingSubQuestService.IsInsideAssignedHome(___pawn, record))
                {
                    record.ArrivalInProgress = false;
                    record.HasEverCompletedArrival = true;
                    VillageHousingSubQuestService.NotifyResidentArrived(___pawn);
                }
                else if (VillageHousingSubQuestService.TryGetArrivalTarget(___pawn, record, out IntVec3 home))
                {
                    IntVec3 destination = home;
                    if (!SettlementRegionService.IsProtectedCell(___pawn.Map, ___pawn.Position))
                    {
                        VillageConstructionProject project = VillageConstructionService.GetProject(___pawn.Map);
                        IntVec3 entrance = project?.MapCell(___pawn.Map, project.EntranceCell) ?? IntVec3.Invalid;
                        if (entrance.InBounds(___pawn.Map) && entrance.Standable(___pawn.Map)
                            && ___pawn.CanReach(entrance, PathEndMode.OnCell, Danger.Deadly)) destination = entrance;
                    }
                    __0 = null;
                    __result = new ThinkResult(JobMaker.MakeJob(JobDefOf.Goto, destination), null);
                    return false;
                }
                else
                {
                    record.ArrivalInProgress = false;
                    record.ArrivalState = HistoricalResidentArrivalState.Generated;
                    record.HousingState = HistoricalResidentHousingState.AwaitingReassignment;
                }
            }
            else if (record.ArrivalInProgress && SettlementRegionService.IsProtectedCell(___pawn.Map, ___pawn.Position))
            {
                record.ArrivalInProgress = false;
                record.HasEverCompletedArrival = true;
                VillageHousingSubQuestService.NotifyResidentArrived(___pawn);
            }
            if (record.ArrivalInProgress) return true;
            __0 = null;
            long choiceStartedAt = VillagePerformanceDiagnostics.Begin();
            Job selectedJob = CivilianLife.Choose(___pawn, record);
            VillagePerformanceDiagnostics.Report("CivilianLife.Choose", ___pawn.Map, choiceStartedAt,
                "pawn=" + ___pawn.LabelShort + ", job=" + (selectedJob?.def?.defName ?? "<none>"));
            __result = new ThinkResult(selectedJob, null);
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.JobTrackerTickInterval))]
    internal static class CivilianDangerJobPatch
    {
        private static void Postfix(Pawn_JobTracker __instance, Pawn ___pawn, int __0)
        {
            if (!___pawn.Spawned || ___pawn.Downed || ___pawn.CurJob == null
                || !CivilianResidentIdentity.TryGetResidentRecord(___pawn, out CivilianResidentRecord resident)) return;
            VillageFoodSupplyService.SuspendForHistoricalControl(___pawn, resident);
            if (HistoricalCeremonySeatingService.IsControlled(___pawn) || HistoricalCinematicManager.IsControlled(___pawn)) return;
            Job currentJob = ___pawn.CurJob;
            if (currentJob.GetCachedDriver(___pawn) is JobDriver_CivilianActivity
                && (currentJob.count == (int)CivilianActivity.Sleeping
                    || currentJob.count == (int)CivilianActivity.SickRest)
                && CivilianResidentGenerator.GetAssignedBed(___pawn) is SettlementFacilityRecord assignedBed
                && assignedBed.CellIndex >= 0 && assignedBed.CellIndex < ___pawn.Map.cellIndices.NumGridCells
                && ___pawn.Map.cellIndices.IndexToCell(assignedBed.CellIndex).GetEdifice(___pawn.Map) is Building_Bed currentBed
                && currentBed.Spawned && !currentBed.Destroyed && currentBed.Map == ___pawn.Map)
            {
                // Upgrade any saved or fallback custom bed-rest job to the vanilla LayDown
                // driver. Some old civilian sleep jobs target an indoor cell and have no
                // targetB bed, so requiring targetB here leaves them in the old animation.
                __instance.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            if (___pawn.CurJob?.GetCachedDriver(___pawn) is JobDriver_CivilianActivity
                && ___pawn.CurJob.count == (int)CivilianActivity.Eating)
            {
                __instance.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            VillageFoodSupplyService.ClearStaleClaim(___pawn, resident);
            if (___pawn.CurJob.GetCachedDriver(___pawn) is JobDriver_CivilianActivity && resident.HasEverCompletedArrival)
            {
                int now = Find.TickManager.TicksGame;
                if (resident.NextVillageBoundaryCheckTick > now + 5000) resident.NextVillageBoundaryCheckTick = 0;
                if (now >= resident.NextVillageBoundaryCheckTick)
                {
                    CivilianScheduleDef schedule = DefDatabase<CivilianScheduleDef>.GetNamedSilentFail("HRW_CivilianDailySchedule");
                    int interval = Math.Max(120, Math.Min(schedule?.activityCheckInterval ?? 300,
                        schedule?.weatherCheckInterval ?? 300));
                    resident.NextVillageBoundaryCheckTick = now + interval + (int)((uint)resident.AppearanceSeed % 121);
                    VillageConstructionProject boundaryProject = VillageConstructionService.GetProject(___pawn.Map);
                    IntVec3 target = ___pawn.CurJob.targetA.Cell;
                    bool targetInside = CivilianLife.IsInsideActivityArea(___pawn, boundaryProject, target);
                    bool seekIndoor = CivilianLife.ShouldSeekIndoorShelter(___pawn);
                    bool targetRoofed = target.InBounds(___pawn.Map) && ___pawn.Map.roofGrid.Roofed(target);
                    if (!targetInside || seekIndoor && !targetRoofed && ___pawn.CurJob.count != (int)CivilianActivity.Sheltering)
                    {
                        __instance.EndCurrentJob(JobCondition.InterruptForced);
                        return;
                    }
                }
            }
            if (___pawn.CurJob.GetCachedDriver(___pawn) is JobDriver_CivilianActivity
                && ___pawn.CurJob.countQueue?.Count > 1)
            {
                VillageConstructionProject project = VillageConstructionService.GetProject(___pawn.Map);
                IntVec3 activityCell = ___pawn.CurJob.targetA.Cell;
                bool fire = ___pawn.Map.thingGrid.ThingsListAtFast(activityCell).Any(thing => thing.def == ThingDefOf.Fire);
                if (project == null || !VillageActivityCoordinator.IsAreaTargetActive(___pawn.Map, project,
                    ___pawn.CurJob.countQueue[1], activityCell) || !activityCell.Standable(___pawn.Map) || fire)
                {
                    __instance.EndCurrentJob(JobCondition.InterruptForced);
                    return;
                }
            }
            if (___pawn.CurJob.count == (int)CivilianActivity.Sheltering) return;
            int tick = Find.TickManager.TicksGame + ___pawn.thingIDNumber;
            if (tick % 120 >= Math.Max(1, __0)) return;
            if (!(___pawn.CurJob.GetCachedDriver(___pawn) is JobDriver_CivilianActivity)) return;
            if (CivilianLife.DangerAt(___pawn.Map, ___pawn.Position) != CivilianDanger.Emergency
                && CivilianLife.DangerAt(___pawn.Map, ___pawn.CurJob.targetA.Cell) != CivilianDanger.Emergency) return;
            CivilianLife.MarkEmergency(___pawn);
            __instance.EndCurrentJob(JobCondition.InterruptForced);
        }
    }

    [HarmonyPatch(typeof(Pawn), "TickInterval")]
    internal static class CivilianHealthTickPatch
    {
        private static void Postfix(Pawn __instance, int __0)
        {
            if (!CivilianResidentIdentity.TryGetResidentRecord(__instance, out CivilianResidentRecord record)
                || __instance.Dead) return;
            if (!record.StarvationProtectionInitialized)
            {
                record.StarvationProtectionInitialized = true;
                foreach (Hediff malnutrition in __instance.health.hediffSet.hediffs
                    .Where(hediff => hediff.def == HediffDefOf.Malnutrition).ToList())
                    __instance.health.RemoveHediff(malnutrition);
            }
            int now = Find.TickManager.TicksGame;
            if (record.CivilianDiseaseDefName != null && now >= record.DiseaseRecoveryTick)
            {
                Hediff disease = __instance.health.hediffSet.hediffs.FirstOrDefault(h =>
                    h.def.defName == record.CivilianDiseaseDefName);
                if (disease != null) __instance.health.RemoveHediff(disease);
                record.CivilianDiseaseDefName = null;
                record.DiseaseRecoveryTick = 0;
            }
            if (RimHistoryMod.CurrentSettings?.EnableCivilianOrdinaryDiseases != true
                || record.CivilianDiseaseDefName != null || now < record.NextDiseaseCheckTick) return;

            int seed = unchecked(record.AppearanceSeed ^ now ^ __instance.thingIDNumber);
            var random = new System.Random(seed);
            int baseDays = random.Next(20, 61);
            float ageMultiplier = record.BiologicalAge < 13 ? 1.25f : record.BiologicalAge >= 55 ? 1.5f
                : record.BiologicalAge < 35 ? 0.8f : 1f;
            float frequency = RimHistoryMod.CurrentSettings.CivilianDiseaseFrequencyMultiplier;
            record.NextDiseaseCheckTick = now + (int)(baseDays * GenDate.TicksPerDay / Math.Max(0.1f, frequency * ageMultiplier));
            double chance = Math.Min(1d, baseDays * (2d / 60d) * frequency * ageMultiplier);
            if (random.NextDouble() >= chance) return;

            string[] diseaseDefs = { "HRW_CivilianCold", "HRW_CivilianFever",
                "HRW_CivilianDigestiveIllness", "HRW_CivilianWeakness" };
            string defName = diseaseDefs[random.Next(diseaseDefs.Length)];
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
            if (def == null) return;
            __instance.health.AddHediff(HediffMaker.MakeHediff(def, __instance));
            record.CivilianDiseaseDefName = defName;
            record.DiseaseRecoveryTick = now + random.Next(1, 6) * GenDate.TicksPerDay;
        }
    }

    [HarmonyPatch(typeof(Need_Food), "NeedInterval")]
    internal static class CivilianFoodNeedSafetyPatch
    {
        private static void Postfix(Need_Food __instance, Pawn ___pawn) =>
            CivilianLife.ApplyNeedSafety(___pawn, __instance);
    }

    [HarmonyPatch(typeof(Pawn_NeedsTracker), "ShouldHaveNeed")]
    internal static class CivilianFoodNeedRestorationPatch
    {
        private static bool Prefix(Pawn ___pawn, NeedDef __0, ref bool __result)
        {
            if (__0 != NeedDefOf.Food || !CivilianResidentIdentity.IsCivilianResident(___pawn)
                || ___pawn.RaceProps?.Humanlike != true) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new Type[] { typeof(HediffDef), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class CivilianMalnutritionDefProtectionPatch
    {
        private static bool Prefix(Pawn_HealthTracker __instance, Pawn ___pawn, HediffDef def, ref Hediff __result)
        {
            if (def != HediffDefOf.Malnutrition || !CivilianResidentIdentity.IsCivilianResident(___pawn)) return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new Type[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class CivilianMalnutritionHediffProtectionPatch
    {
        private static bool Prefix(Pawn_HealthTracker __instance, Pawn ___pawn, Hediff hediff) =>
            hediff?.def != HediffDefOf.Malnutrition || !CivilianResidentIdentity.IsCivilianResident(___pawn);
    }

    [HarmonyPatch(typeof(ThoughtWorker_NeedFood), "CurrentStateInternal")]
    internal static class CivilianHungryThoughtProtectionPatch
    {
        private static bool Prefix(Pawn p, ref ThoughtState __result)
        {
            if (!CivilianResidentIdentity.IsCivilianResident(p)) return true;
            __result = ThoughtState.Inactive;
            return false;
        }
    }

    [HarmonyPatch(typeof(Need_Rest), "NeedInterval")]
    internal static class CivilianRestNeedSafetyPatch
    {
        private static void Postfix(Need_Rest __instance, Pawn ___pawn) =>
            CivilianLife.ApplyNeedSafety(___pawn, __instance);
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), "AgeTickInterval")]
    internal static class CivilianBiologicalAgingPatch
    {
        private static bool Prefix(Pawn_AgeTracker __instance, Pawn ___pawn) =>
            RimHistoryMod.CurrentSettings?.EnableCivilianBiologicalAging != false
            || !CivilianResidentIdentity.IsCivilianResident(___pawn);
    }
}
