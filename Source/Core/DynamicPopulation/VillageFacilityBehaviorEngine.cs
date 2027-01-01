using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageFacilityActivityType
    {
        Resting, BoardGame, GroupGame, PhysicalRecreation, Reading, ArtAppreciation,
        PlantAppreciation, ToyAppreciation, NatureObservation, OutdoorWalk, Stargazing,
        MusicPerformance, MusicListening, TelevisionWatching, FiresideRest, Sleeping, InteriorAppreciation
    }

    public enum VillageFacilityExecutionMode
    {
        ObserveNearby, SitAndRest, VanillaJoyJob, GroupSession, SpecializedAdapter, ObserveExistingActivity
    }

    public enum VillageFacilityAccessMode
    {
        Public, AssignedResidentsOnly, AssignedHouseholdOnly, AssignedBedOwnerOnly, ExplicitlyConfigured,
        PublicOrAssignedResidentsOnly
    }

    public enum VillageFacilityAvailabilityState
    {
        Available, MissingPower, MissingFuel, MissingRequiredItem, MissingLivePlant, MissingSeat,
        Occupied, Reserved, Unreachable, OutsideAllowedArea, Unsafe, IncompatibleWeather,
        IncompatibleSchedule, PrivateFacility, Disabled, Destroyed
    }

    public sealed class VillageFacilityBehaviorDef : Def
    {
        public bool enabled = true;
        public List<string> supportedThingDefNames = new List<string>();
        public List<string> requiredDlc = new List<string>();
        public VillageFacilityActivityType activityType;
        public VillageFacilityExecutionMode executionMode;
        public string adapterClass;
        public string vanillaJoyGiverDef;
        public string vanillaJobDef;
        public List<string> allowedFunctionalAreas = new List<string>();
        public List<string> allowedResidentIds = new List<string>();
        public List<VillageLifePhase> allowedSchedulePhases = new List<VillageLifePhase>();
        public VillageFacilityAccessMode accessMode = VillageFacilityAccessMode.Public;
        public bool allowIndoor = true;
        public bool allowOutdoor = true;
        public bool requiresRoof;
        public bool requiresPower;
        public bool requiresFuel;
        public bool requiresLivePlant;
        public bool requiresStoredItem;
        public bool requiresAssignedOwnership;
        public bool requiresSafeTemperature = true;
        public float minimumAgeYears;
        public float maximumAgeYears = 999f;
        public int minimumParticipants = 1;
        public int preferredParticipants = 1;
        public int maximumParticipants = 1;
        public int minimumDurationTicks = 180;
        public int maximumDurationTicks = 900;
        public int minimumMeaningfulUseTicks = 120;
        public float baseSelectionWeight = 1f;
        public int personalCooldownTicks = 3000;
        public int facilityCooldownTicks = 600;
        public int activityCategoryCooldownTicks = 1800;
        public int maximumApproachDistance = 30;
        public int observationDistance = 1;
        public bool allowDuringEveningGathering;
        public bool allowDuringBadWeather;
        public bool allowDuringNight;
        public bool recordFirstUse = true;
        public bool emitUsageEvents = true;
        public List<string> dialogueContextTags = new List<string>();

        public bool DlcAvailable => requiredDlc == null || requiredDlc.Count == 0
            || requiredDlc.All(id => LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(mod.PackageIdPlayerFacing, id, StringComparison.OrdinalIgnoreCase)));

        public bool Supports(Thing thing) => thing?.def != null && supportedThingDefNames != null
            && supportedThingDefNames.Contains(thing.def.defName);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (minimumParticipants < 1 || preferredParticipants < minimumParticipants
                || maximumParticipants < preferredParticipants)
                yield return "Village facility participant limits must be positive and ascending.";
            if (minimumDurationTicks < 60 || maximumDurationTicks < minimumDurationTicks
                || minimumMeaningfulUseTicks < 1 || minimumMeaningfulUseTicks > maximumDurationTicks)
                yield return "Village facility behavior duration values are invalid.";
            if (baseSelectionWeight < 0f || personalCooldownTicks < 0 || facilityCooldownTicks < 0
                || activityCategoryCooldownTicks < 0 || maximumApproachDistance < 1 || observationDistance < 1)
                yield return "Village facility weights, distances, and cooldowns must be non-negative.";
            if (minimumAgeYears < 0f || maximumAgeYears < minimumAgeYears)
                yield return "Village facility age limits are invalid.";
            if (accessMode == VillageFacilityAccessMode.ExplicitlyConfigured
                && (allowedResidentIds == null || allowedResidentIds.Count == 0))
                yield return "ExplicitlyConfigured access requires at least one allowedResidentIds entry.";
            if (executionMode == VillageFacilityExecutionMode.VanillaJoyJob && vanillaJoyGiverDef.NullOrEmpty())
                yield return "VanillaJoyJob requires vanillaJoyGiverDef.";
            if (executionMode == VillageFacilityExecutionMode.SpecializedAdapter && adapterClass.NullOrEmpty())
                yield return "SpecializedAdapter requires adapterClass.";
            if (supportedThingDefNames == null || supportedThingDefNames.Count == 0)
                yield return "At least one supportedThingDefNames entry is required.";
            if (DlcAvailable)
            {
                foreach (string thingDefName in supportedThingDefNames ?? new List<string>())
                    if (DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName) == null)
                        yield return "Unknown supported ThingDef " + thingDefName + ".";
                if (!vanillaJobDef.NullOrEmpty() && DefDatabase<JobDef>.GetNamedSilentFail(vanillaJobDef) == null)
                    yield return "Unknown vanilla JobDef " + vanillaJobDef + ".";
                if (!vanillaJoyGiverDef.NullOrEmpty() && DefDatabase<JoyGiverDef>.GetNamedSilentFail(vanillaJoyGiverDef) == null)
                    yield return "Unknown vanilla JoyGiverDef " + vanillaJoyGiverDef + ".";
            }
        }
    }

    public interface IVillageFacilityBehaviorAdapter
    {
        bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior);
        bool IsAvailable(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context,
            out VillageFacilityAvailabilityState state, out string reason);
        bool HasAccess(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context);
        bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job);
    }

    public sealed class VillageFacilityUsageEventArgs : EventArgs, IExposable
    {
        public string EventId;
        public string VillageId;
        public string ResidentId;
        public string HouseholdId;
        public int FacilityThingId;
        public string FacilityDefName;
        public string BehaviorDefName;
        public VillageFacilityActivityType ActivityType;
        public string SessionId;
        public List<string> ParticipantResidentIds = new List<string>();
        public string FunctionalAreaId;
        public int StartedTick;
        public int EventTick;
        public int ActualUseTicks;
        public int FacilityQuality;
        public string FacilityStuff;
        public bool IsFirstUseByResident;
        public bool IsFirstUseByVillage;
        public bool IsFirstUseOfBehaviorByResident;
        public bool IsFirstUseOfBehaviorByVillage;
        public bool IsGroupActivity;
        public bool IsSpouseActivity;
        public string EndReason;
        public List<string> ContextTags = new List<string>();
        public void ExposeData()
        {
            Scribe_Values.Look(ref EventId, "eventId"); Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref ResidentId, "residentId"); Scribe_Values.Look(ref HouseholdId, "householdId");
            Scribe_Values.Look(ref FacilityThingId, "facilityThingId", -1); Scribe_Values.Look(ref FacilityDefName, "facilityDefName");
            Scribe_Values.Look(ref BehaviorDefName, "behaviorDefName"); Scribe_Values.Look(ref ActivityType, "activityType", VillageFacilityActivityType.Resting);
            Scribe_Values.Look(ref SessionId, "sessionId"); Scribe_Collections.Look(ref ParticipantResidentIds, "participants", LookMode.Value);
            Scribe_Values.Look(ref FunctionalAreaId, "functionalAreaId"); Scribe_Values.Look(ref StartedTick, "startedTick", 0);
            Scribe_Values.Look(ref EventTick, "eventTick", 0); Scribe_Values.Look(ref ActualUseTicks, "actualUseTicks", 0);
            Scribe_Values.Look(ref FacilityQuality, "facilityQuality", -1); Scribe_Values.Look(ref FacilityStuff, "facilityStuff");
            Scribe_Values.Look(ref IsFirstUseByResident, "firstUseByResident", false);
            Scribe_Values.Look(ref IsFirstUseByVillage, "firstUseByVillage", false);
            Scribe_Values.Look(ref IsFirstUseOfBehaviorByResident, "firstBehaviorUseByResident", false);
            Scribe_Values.Look(ref IsFirstUseOfBehaviorByVillage, "firstBehaviorUseByVillage", false);
            Scribe_Values.Look(ref IsGroupActivity, "groupActivity", false); Scribe_Values.Look(ref IsSpouseActivity, "spouseActivity", false);
            Scribe_Values.Look(ref EndReason, "endReason"); Scribe_Collections.Look(ref ContextTags, "contextTags", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            { ParticipantResidentIds = ParticipantResidentIds ?? new List<string>(); ContextTags = ContextTags ?? new List<string>(); }
        }
    }

    public sealed class VillageFacilityFirstUseRecord : IExposable
    {
        public string ResidentId;
        public int FacilityThingId;
        public string FacilityDefName;
        public string BehaviorDefName;
        public int FirstUseTick;
        public void ExposeData()
        {
            Scribe_Values.Look(ref ResidentId, "residentId");
            Scribe_Values.Look(ref FacilityThingId, "facilityThingId", -1);
            Scribe_Values.Look(ref FacilityDefName, "facilityDefName");
            Scribe_Values.Look(ref BehaviorDefName, "behaviorDefName");
            Scribe_Values.Look(ref FirstUseTick, "firstUseTick", 0);
        }
    }

    public sealed class MapComponent_VillageFacilityBehaviorIndex : MapComponent
    {
        private const int DirtyRefreshDelayTicks = 300;
        private readonly Dictionary<int, VillageFacilityRuntimeRecord> facilities = new Dictionary<int, VillageFacilityRuntimeRecord>();
        private List<VillageFacilityFirstUseRecord> firstUses = new List<VillageFacilityFirstUseRecord>();
        private List<VillageFacilityUsageEventArgs> recentEvents = new List<VillageFacilityUsageEventArgs>();
        private List<VillageFacilityCooldownRecord> facilityCooldowns = new List<VillageFacilityCooldownRecord>();
        private int nextScanTick;
        private bool dirty = true;

        public MapComponent_VillageFacilityBehaviorIndex(Map map) : base(map) { }
        public IReadOnlyCollection<VillageFacilityRuntimeRecord> Facilities => facilities.Values;
        public IReadOnlyList<VillageFacilityUsageEventArgs> RecentEvents => recentEvents;
        public IReadOnlyList<VillageFacilityFirstUseRecord> FirstUses => firstUses;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref firstUses, "villageFacilityFirstUses", LookMode.Deep);
            Scribe_Collections.Look(ref recentEvents, "villageFacilityRecentUsageEvents", LookMode.Deep);
            Scribe_Collections.Look(ref facilityCooldowns, "villageFacilityCooldowns", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                firstUses = firstUses ?? new List<VillageFacilityFirstUseRecord>();
                recentEvents = recentEvents ?? new List<VillageFacilityUsageEventArgs>();
                facilityCooldowns = facilityCooldowns ?? new List<VillageFacilityCooldownRecord>();
                facilities.Clear();
                dirty = true;
                nextScanTick = 0;
            }
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            facilities.Clear();
            dirty = true;
            nextScanTick = 0;
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (map == null || map.Disposed || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            if (dirty && now >= nextScanTick) Rebuild(now);
        }

        public void MarkDirty()
        {
            if (!dirty)
            {
                int now = Find.TickManager?.TicksGame ?? 0;
                nextScanTick = Math.Min(nextScanTick, now + DirtyRefreshDelayTicks);
                dirty = true;
            }
        }

        public void EnsureFresh()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now >= nextScanTick) Rebuild(now);
        }

        private void Rebuild(int now)
        {
            facilities.Clear();
            dirty = false;
            // Facilities are added and removed through Thing.SpawnSetup/DeSpawn hooks.
            // A periodic full map walk is unnecessary and caused regular frame spikes.
            nextScanTick = int.MaxValue;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            MapComponent_ProtectedSettlement settlement = map.GetComponent<MapComponent_ProtectedSettlement>();
            string villageId = settlement?.SettlementState?.SettlementId;
            if (project == null || !project.Enabled || project.VillageId != villageId
                || settlement?.ProtectedArea == null) return;

            List<VillageFacilityBehaviorDef> defs = DefDatabase<VillageFacilityBehaviorDef>.AllDefsListForReading
                .Where(def => def?.enabled == true && def.DlcAvailable).ToList();
            if (defs.Count == 0) return;
            long rebuildStartedAt = VillagePerformanceDiagnostics.Begin();
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                if (!(thing is Building building) || !building.Spawned || building.Destroyed
                    || !settlement.ProtectedArea.Contains(building.Position)) continue;
                List<VillageFacilityBehaviorDef> supported = defs.Where(def => def.Supports(building)
                    && VillageFacilityBehaviorService.IsInsideAllowedArea(project, map, building, def, out _)).ToList();
                if (supported.Count == 0) continue;
                string area = VillageFacilityBehaviorService.FunctionalAreaIdFor(project, map, building);
                facilities[building.thingIDNumber] = new VillageFacilityRuntimeRecord
                {
                    VillageId = villageId,
                    Facility = building,
                    FacilityThingId = building.thingIDNumber,
                    FacilityDefName = building.def.defName,
                    FunctionalAreaId = area,
                    SupportedBehaviorDefs = supported,
                    Position = building.Position,
                    Rotation = building.Rotation,
                    IsSpawned = true,
                    IsOperational = HistoricalVillageSocialPolicyService.IsOperational(building),
                    LastValidationTick = now,
                    AvailabilityState = VillageFacilityAvailabilityState.Available
                };
            }
            VillagePerformanceDiagnostics.Report("VillageFacilityIndex.Rebuild", map, rebuildStartedAt,
                "indexed=" + facilities.Count);
        }

        public IEnumerable<VillageFacilityRuntimeRecord> ForVillage(string villageId)
        {
            EnsureFresh();
            return facilities.Values.Where(record => record.VillageId == villageId && record.Facility?.Spawned == true);
        }

        public bool IsFacilityCoolingDown(string villageId, int thingId, string behaviorDefName, int now) =>
            facilityCooldowns.Any(record => record != null && record.VillageId == villageId
                && record.FacilityThingId == thingId && record.BehaviorDefName == behaviorDefName
                && now < record.NextAvailableTick);

        public void SetFacilityCooldown(string villageId, int thingId, string behaviorDefName, int nextTick)
        {
            VillageFacilityCooldownRecord record = facilityCooldowns.FirstOrDefault(item => item != null
                && item.VillageId == villageId && item.FacilityThingId == thingId && item.BehaviorDefName == behaviorDefName);
            if (record == null)
            {
                record = new VillageFacilityCooldownRecord { VillageId = villageId, FacilityThingId = thingId,
                    BehaviorDefName = behaviorDefName };
                facilityCooldowns.Add(record);
            }
            record.NextAvailableTick = nextTick;
        }

        public bool HasFirstUse(string residentId, int thingId, string behaviorDefName) => firstUses.Any(record =>
            record != null && record.ResidentId == residentId && record.FacilityThingId == thingId
            && record.BehaviorDefName == behaviorDefName);

        public void RecordUse(Pawn pawn, CivilianResidentRecord resident, Thing facility,
            VillageFacilityBehaviorDef behavior, int startedTick, int actualTicks, string endReason,
            IEnumerable<Pawn> participants = null)
        {
            if (pawn == null || resident == null || facility == null || behavior == null || actualTicks < behavior.minimumMeaningfulUseTicks) return;
            bool residentFacility = !HasFirstUse(resident.ResidentId, facility.thingIDNumber, behavior.defName);
            bool villageFacility = !firstUses.Any(record => record != null && record.FacilityThingId == facility.thingIDNumber
                && record.BehaviorDefName == behavior.defName);
            bool residentBehavior = !firstUses.Any(record => record != null && record.ResidentId == resident.ResidentId
                && record.BehaviorDefName == behavior.defName);
            bool villageBehavior = !firstUses.Any(record => record != null && record.BehaviorDefName == behavior.defName);
            int now = Find.TickManager?.TicksGame ?? 0;
            if (residentFacility && behavior.recordFirstUse)
                firstUses.Add(new VillageFacilityFirstUseRecord { ResidentId = resident.ResidentId,
                    FacilityThingId = facility.thingIDNumber, FacilityDefName = facility.def.defName,
                    BehaviorDefName = behavior.defName, FirstUseTick = now });
            if (firstUses.Count > 4096) firstUses.RemoveRange(0, firstUses.Count - 4096);
            if (!behavior.emitUsageEvents) return;
            List<Pawn> participantPawns = (participants ?? new[] { pawn }).Where(item => item != null).Distinct().ToList();
            bool spouseActivity = participantPawns.Count > 1 && participantPawns.Any(first => participantPawns.Any(second =>
                first != second && first.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, second) == true));
            var args = new VillageFacilityUsageEventArgs
            {
                EventId = Guid.NewGuid().ToString("N"), VillageId = resident.SettlementId,
                ResidentId = resident.ResidentId, HouseholdId = resident.HouseholdId,
                FacilityThingId = facility.thingIDNumber, FacilityDefName = facility.def.defName,
                BehaviorDefName = behavior.defName, ActivityType = behavior.activityType,
                SessionId = resident.ResidentId + ":" + facility.thingIDNumber + ":" + startedTick,
                ParticipantResidentIds = participantPawns.Select(item =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(item, out CivilianResidentRecord participantRecord)
                        ? participantRecord.ResidentId : null).Where(id => !id.NullOrEmpty()).Distinct().ToList(),
                FunctionalAreaId = VillageFacilityBehaviorService.FunctionalAreaIdFor(
                    VillageConstructionService.GetProject(map), map, facility),
                StartedTick = startedTick, EventTick = now, ActualUseTicks = actualTicks,
                FacilityQuality = facility.TryGetComp<CompQuality>() == null ? -1 : (int)facility.TryGetComp<CompQuality>().Quality,
                FacilityStuff = facility.Stuff?.defName, IsFirstUseByResident = residentFacility,
                IsFirstUseByVillage = villageFacility, IsFirstUseOfBehaviorByResident = residentBehavior,
                IsFirstUseOfBehaviorByVillage = villageBehavior, IsGroupActivity = participantPawns.Count > 1,
                IsSpouseActivity = spouseActivity, EndReason = endReason,
                ContextTags = BuildUsageContextTags(pawn, behavior)
            };
            recentEvents.Add(args);
            if (recentEvents.Count > 128) recentEvents.RemoveAt(0);
            VillageFacilityBehaviorService.PublishUsage(map, args);
        }

        private static List<string> BuildUsageContextTags(Pawn pawn, VillageFacilityBehaviorDef behavior)
        {
            var tags = new List<string>(behavior?.dialogueContextTags ?? new List<string>());
            if (behavior?.activityType == VillageFacilityActivityType.Sleeping)
            {
                float rest = pawn?.needs?.rest?.CurLevelPercentage ?? 0f;
                if (rest >= 0.65f) tags.Add("sleep-rested");
                else if (rest < 0.35f) tags.Add("sleep-poor");
            }
            return tags;
        }
    }

    public sealed class VillageFacilityRuntimeRecord
    {
        public string VillageId;
        public Building Facility;
        public int FacilityThingId;
        public string FacilityDefName;
        public string FunctionalAreaId;
        public List<VillageFacilityBehaviorDef> SupportedBehaviorDefs = new List<VillageFacilityBehaviorDef>();
        public IntVec3 Position;
        public Rot4 Rotation;
        public bool IsSpawned;
        public bool IsOperational;
        public int LastValidationTick;
        public VillageFacilityAvailabilityState AvailabilityState;
        public string AvailabilityReason;
    }

    public sealed class VillageFacilityCooldownRecord : IExposable
    {
        public string VillageId;
        public int FacilityThingId = -1;
        public string BehaviorDefName;
        public int NextAvailableTick;
        public void ExposeData()
        {
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref FacilityThingId, "facilityThingId", -1);
            Scribe_Values.Look(ref BehaviorDefName, "behaviorDefName");
            Scribe_Values.Look(ref NextAvailableTick, "nextAvailableTick", 0);
        }
    }

    public static class VillageFacilityBehaviorService
    {
        private static readonly Dictionary<string, IVillageFacilityBehaviorAdapter> adapters = new Dictionary<string, IVillageFacilityBehaviorAdapter>();
        private static readonly ConditionalWeakTable<Job, VillageFacilityJobBinding> jobBindings =
            new ConditionalWeakTable<Job, VillageFacilityJobBinding>();
        private static readonly Dictionary<string, int> failureUntil = new Dictionary<string, int>();
        private static int nextPruneTick;
        public static event EventHandler<VillageFacilityUsageEventArgs> UsageEvent;

        static VillageFacilityBehaviorService()
        {
            RegisterAdapter(new VillageObserveFacilityAdapter());
            RegisterAdapter(new VillageSeatRestAdapter());
            RegisterAdapter(new VillageVanillaJoyAdapter());
            RegisterAdapter(new VillageReadingAdapter());
            RegisterAdapter(new VillageExistingActivityObserver());
        }

        public static void RegisterAdapter(IVillageFacilityBehaviorAdapter adapter)
        {
            if (adapter != null) adapters[adapter.GetType().FullName] = adapter;
        }

        internal static IVillageFacilityBehaviorAdapter AdapterFor(VillageFacilityBehaviorDef def)
        {
            if (def == null) return null;
            if (!def.adapterClass.NullOrEmpty() && adapters.TryGetValue(def.adapterClass, out IVillageFacilityBehaviorAdapter specific)) return specific;
            switch (def.executionMode)
            {
                case VillageFacilityExecutionMode.ObserveNearby: return adapters[typeof(VillageObserveFacilityAdapter).FullName];
                case VillageFacilityExecutionMode.SitAndRest: return adapters[typeof(VillageSeatRestAdapter).FullName];
                case VillageFacilityExecutionMode.VanillaJoyJob: return adapters[typeof(VillageVanillaJoyAdapter).FullName];
                case VillageFacilityExecutionMode.SpecializedAdapter:
                    return !def.adapterClass.NullOrEmpty() && adapters.TryGetValue(def.adapterClass, out IVillageFacilityBehaviorAdapter configuredAdapter)
                        ? configuredAdapter : null;
                case VillageFacilityExecutionMode.ObserveExistingActivity: return adapters[typeof(VillageExistingActivityObserver).FullName];
                default: return null;
            }
        }

        public static bool IsInsideAllowedArea(VillageConstructionProject project, Map map, Thing facility,
            VillageFacilityBehaviorDef behavior, out string areaId)
        {
            areaId = null;
            if (project == null || map == null || facility == null || !facility.Position.InBounds(map)) return false;
            if (behavior?.allowedFunctionalAreas == null || behavior.allowedFunctionalAreas.Count == 0)
            {
                areaId = FunctionalAreaAt(project, map, facility.Position);
                return areaId != null;
            }
            foreach (string id in behavior.allowedFunctionalAreas)
            {
                if (id == "VillageActivityArea" && HistoricalVillageBlueprintService.IsActivityCell(map, project, facility.Position))
                { areaId = id; return true; }
                VillageFunctionalAreaRecord namedArea = project.FunctionalAreas?.FirstOrDefault(area =>
                    area != null && (area.AreaId == id || area.AreaType == id)
                    && HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(facility.Position));
                if (namedArea != null) { areaId = namedArea.AreaId; return true; }
            }
            return false;
        }

        public static string FunctionalAreaIdFor(VillageConstructionProject project, Map map, Thing facility) =>
            facility == null ? null : FunctionalAreaAt(project, map, facility.Position);

        private static string FunctionalAreaAt(VillageConstructionProject project, Map map, IntVec3 cell)
        {
            foreach (VillageFunctionalAreaRecord area in project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                if (area != null && HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(cell)) return area.AreaId;
            if (HistoricalVillageBlueprintService.IsActivityCell(map, project, cell)) return "VillageActivityArea";
            return null;
        }

        internal static bool TryCreateJob(VillageLifeContext context, out Job job)
        {
            job = null;
            Pawn pawn = context?.Pawn;
            CivilianResidentRecord resident = context?.Resident;
            if (pawn?.Spawned != true || resident == null || context.IsHistoricalEventControlled
                || context.Weather == VillageLifeWeatherState.SeekIndoorShelter || context.Weather == VillageLifeWeatherState.Emergency
                || context.FoodLevel < 0.38f || context.RestLevel < 0.25f || HistoricalCinematicManager.IsControlled(pawn)
                || HistoricalCeremonySeatingService.IsControlled(pawn) || HealthAIUtility.ShouldSeekMedicalRest(pawn)) return false;
            if ((context.Phase == VillageLifePhase.NightSleep && !DefDatabase<VillageFacilityBehaviorDef>.AllDefsListForReading
                    .Any(def => def.allowDuringNight && def.enabled)) || context.Phase == VillageLifePhase.ReturnHome
                || (context.Phase == VillageLifePhase.EveningGathering && !DefDatabase<VillageFacilityBehaviorDef>.AllDefsListForReading
                    .Any(def => def.allowDuringEveningGathering && def.enabled))) return false;
            int now = context.GameTick;
            if (now < resident.NextVillageFacilityEvaluationTick || now < resident.VillageFacilityFailureUntilTick) return false;
            resident.NextVillageFacilityEvaluationTick = now + 300 + (int)((uint)resident.AppearanceSeed % 121u);
            var index = pawn.Map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
            if (index == null) return false;
            index.EnsureFresh();
            if (now >= nextPruneTick)
            {
                nextPruneTick = now + 60000;
                PruneCooldowns(now);
            }

            List<FacilityCandidate> candidates = new List<FacilityCandidate>();
            foreach (VillageFacilityRuntimeRecord record in index.ForVillage(resident.SettlementId))
            {
                if (record.Facility == null || !record.Facility.Spawned || record.Position.DistanceTo(pawn.Position) > 30) continue;
                foreach (VillageFacilityBehaviorDef behavior in record.SupportedBehaviorDefs)
                {
                    if (!behavior.enabled || !behavior.DlcAvailable || !PhaseAllowed(behavior, context)
                        || !WeatherAllowed(behavior, context) || !AreaAndBuildingAllowed(behavior, record.Facility, context, out string area)) continue;
                    string failKey = resident.ResidentId + ":" + resident.SettlementId + ":" + record.FacilityThingId + ":" + behavior.defName;
                    string previousBehaviorDefName = resident.LastVillageFacilityBehaviorDef;
                    VillageFacilityBehaviorDef previousBehavior = previousBehaviorDefName.NullOrEmpty() ? null
                        : DefDatabase<VillageFacilityBehaviorDef>.GetNamedSilentFail(previousBehaviorDefName);
                    bool sameRecentCategory = previousBehavior?.activityType == behavior.activityType
                        && now - resident.LastVillageFacilityUseTick < behavior.activityCategoryCooldownTicks;
                    bool sameRecentFacility = resident.LastVillageFacilityId == record.FacilityThingId
                        && resident.LastVillageFacilityBehaviorDef == behavior.defName
                        && now - resident.LastVillageFacilityUseTick < behavior.personalCooldownTicks;
                    if (index.IsFacilityCoolingDown(resident.SettlementId, record.FacilityThingId, behavior.defName, now)
                        || sameRecentFacility || sameRecentCategory
                        || failureUntil.TryGetValue(failKey, out int failAt) && now < failAt) continue;
                    IVillageFacilityBehaviorAdapter adapter = AdapterFor(behavior);
                    VillageFacilityAvailabilityState state = VillageFacilityAvailabilityState.Disabled;
                    string reason = adapter == null ? "No adapter is registered." : null;
                    if (adapter == null || !adapter.CanHandle(record.Facility, behavior)
                        || !adapter.HasAccess(record.Facility, behavior, context)
                        || !adapter.IsAvailable(record.Facility, behavior, context, out state, out reason))
                    {
                        record.AvailabilityState = adapter == null ? VillageFacilityAvailabilityState.Disabled
                            : state;
                        record.AvailabilityReason = adapter == null ? "No adapter is registered." : reason;
                        continue;
                    }
                    record.AvailabilityState = VillageFacilityAvailabilityState.Available;
                    record.AvailabilityReason = null;
                    float distance = Math.Max(0.2f, 1f - (float)record.Position.DistanceTo(pawn.Position) / 42f);
                    float variety = resident.LastVillageFacilityBehaviorDef == behavior.defName ? 0.35f : 1f;
                    if (resident.LastVillageFacilityId == record.FacilityThingId) variety *= 0.5f;
                    bool newDiscovery = now - resident.FirstArrivalGameTick < 2500;
                    // Lifestyle preferences may only reweight candidates that already passed every
                    // access, schedule, weather, power, capacity and reservation check above.
                    float weight = behavior.baseSelectionWeight * distance * variety * (newDiscovery ? 1.2f : 1f)
                        * VillageLifestylePreferenceService.FacilityMultiplier(resident, behavior)
                        * VillageLifestylePreferenceService.HouseholdOpportunityMultiplier(pawn, resident, record.Facility, behavior);
                    if (VillageLifestylePreferenceService.HasPreference(resident, "HRW_Lifestyle_Curious")
                        && !index.HasFirstUse(resident.ResidentId, record.FacilityThingId, behavior.defName)) weight *= 1.5f;
                    if (weight > 0f) candidates.Add(new FacilityCandidate(record, behavior, adapter, area, weight));
                }
            }
            if (candidates.Count == 0) return false;
            FacilityCandidate selected = WeightedPick(candidates);
            if (selected == null || !selected.Adapter.TryCreateJob(selected.Record.Facility, selected.Behavior, context, out job) || job == null)
            {
                resident.VillageFacilityFailureUntilTick = now + 300 + (int)((uint)resident.AppearanceSeed % 300u);
                if (selected != null) failureUntil[resident.ResidentId + ":" + resident.SettlementId + ":"
                    + selected.Record.FacilityThingId + ":" + selected.Behavior.defName] = resident.VillageFacilityFailureUntilTick;
                job = null;
                return false;
            }
            resident.LastVillageFacilityBehaviorDef = selected.Behavior.defName;
            resident.LastVillageFacilityId = selected.Record.FacilityThingId;
            resident.LastVillageFacilityUseTick = now;
            resident.NextVillageFacilityEvaluationTick = now + Math.Max(300, selected.Behavior.minimumDurationTicks / 2);
            index.SetFacilityCooldown(resident.SettlementId, selected.Record.FacilityThingId, selected.Behavior.defName,
                now + selected.Behavior.facilityCooldownTicks);
            return true;
        }

        private static bool PhaseAllowed(VillageFacilityBehaviorDef behavior, VillageLifeContext context)
        {
            if (context.Phase == VillageLifePhase.EveningGathering && !behavior.allowDuringEveningGathering) return false;
            if (context.Phase == VillageLifePhase.NightSleep && !behavior.allowDuringNight) return false;
            if (behavior.allowedSchedulePhases != null && behavior.allowedSchedulePhases.Count > 0
                && !behavior.allowedSchedulePhases.Contains(context.Phase)) return false;
            return true;
        }

        private static bool WeatherAllowed(VillageFacilityBehaviorDef behavior, VillageLifeContext context) =>
            behavior.allowDuringBadWeather || context.Weather == VillageLifeWeatherState.Clear
                || context.Weather == VillageLifeWeatherState.ReduceOutdoorActivity;

        private static bool AreaAndBuildingAllowed(VillageFacilityBehaviorDef behavior, Building facility,
            VillageLifeContext context, out string areaId)
        {
            areaId = null;
            if (facility == null || !facility.Spawned || facility.Destroyed || facility.Map != context.CurrentMap) return false;
            float age = context.Pawn?.ageTracker?.AgeBiologicalYearsFloat ?? 0f;
            if (age < behavior.minimumAgeYears || age > behavior.maximumAgeYears) return false;
            if (!IsInsideAllowedArea(context.Project, context.CurrentMap, facility, behavior, out areaId)) return false;
            if (!behavior.allowIndoor && facility.Map.roofGrid.Roofed(facility.Position)) return false;
            if (!behavior.allowOutdoor && !facility.Map.roofGrid.Roofed(facility.Position)) return false;
            if (behavior.requiresRoof && !facility.Map.roofGrid.Roofed(facility.Position)) return false;
            return true;
        }

        private static FacilityCandidate WeightedPick(List<FacilityCandidate> candidates)
        {
            float total = candidates.Sum(candidate => candidate.Weight);
            if (total <= 0f) return null;
            float roll = Rand.Value * total;
            foreach (FacilityCandidate candidate in candidates)
            {
                roll -= candidate.Weight;
                if (roll <= 0f) return candidate;
            }
            return candidates[candidates.Count - 1];
        }

        private static void PruneCooldowns(int now)
        {
            foreach (string key in failureUntil.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray()) failureUntil.Remove(key);
        }

        internal static void PublishUsage(Map map, VillageFacilityUsageEventArgs args)
        {
            try { UsageEvent?.Invoke(null, args); }
            catch (Exception exception) { Log.ErrorOnce("[RimHistory][VLS] Facility usage listener failed: " + exception, 0xF006); }
            VillageAmbientDialogueService.OnFacilityUsed(map, args);
        }

        internal static void RecordEndedActivity(Pawn pawn, Job job, JobCondition condition)
        {
            if (pawn?.Spawned != true || job == null
                || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident)) return;
            jobBindings.TryGetValue(job, out VillageFacilityJobBinding binding);
            Thing target = binding?.Facility ?? job.targetA.Thing;
            if (target == null) return;
            MapComponent_VillageFacilityBehaviorIndex index = pawn.Map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
            index?.EnsureFresh();
            if (index == null || !index.Facilities.Any(record => record.FacilityThingId == target.thingIDNumber)) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            VillageFacilityRuntimeRecord facility = index.Facilities.FirstOrDefault(record => record.FacilityThingId == target.thingIDNumber);
            VillageFacilityBehaviorDef behavior = binding?.Behavior ?? facility?.SupportedBehaviorDefs.FirstOrDefault(def => JobMatches(def, job));
            if (behavior == null) return;
            int actual = job.startTick < 0 ? 0 : Math.Max(0, now - job.startTick);
            if (actual < behavior.minimumMeaningfulUseTicks)
            {
                resident.VillageFacilityFailureUntilTick = now + 600 + (int)((uint)resident.AppearanceSeed % 601u);
                return;
            }
            VillageLifeContext context = new VillageLifeContext { Pawn = pawn, Resident = resident,
                Project = VillageConstructionService.GetProject(pawn.Map), GameTick = now };
            IVillageFacilityBehaviorAdapter adapter = AdapterFor(behavior);
            if (adapter == null || !adapter.HasAccess(target, behavior, context)) return;
            if (behavior.executionMode == VillageFacilityExecutionMode.ObserveExistingActivity)
            {
                SettlementFacilityRecord assignedBed = CivilianResidentGenerator.GetAssignedBed(pawn);
                if (assignedBed == null || assignedBed.CellIndex < 0
                    || pawn.Map.cellIndices.IndexToCell(assignedBed.CellIndex) != target.Position) return;
            }
            List<Pawn> activeParticipants = pawn.Map.mapPawns.AllPawnsSpawned.Where(other => other != null && other != pawn
                && other.CurJob?.targetA.Thing == target && other.CurJob?.def == job.def
                && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(other, out CivilianResidentRecord _)).ToList();
            activeParticipants.Add(pawn);
            index.RecordUse(pawn, resident, target, behavior, job.startTick, actual,
                condition == JobCondition.Succeeded ? "Completed" : "Interrupted", activeParticipants);
        }

        internal static void BindJobToFacility(Job job, Building facility, VillageFacilityBehaviorDef behavior)
        {
            if (job == null || facility == null || behavior == null) return;
            jobBindings.Remove(job);
            jobBindings.Add(job, new VillageFacilityJobBinding { Facility = facility, Behavior = behavior });
        }

        private static bool JobMatches(VillageFacilityBehaviorDef def, Job job)
        {
            if (def == null || job?.def == null) return false;
            if (!def.vanillaJobDef.NullOrEmpty() && job.def.defName == def.vanillaJobDef) return true;
            if (def.executionMode == VillageFacilityExecutionMode.ObserveExistingActivity
                && job.def.defName == "LayDown") return true;
            return job.def.defName == "HRW_VillageFacilityObserve" || job.def.defName == "HRW_VillageFacilitySit";
        }

        internal static string DescribeDef(VillageFacilityBehaviorDef def) => def?.defName + " [" + def?.activityType
            + "/" + def?.executionMode + "] ThingDefs=" + string.Join(",", def?.supportedThingDefNames ?? new List<string>())
            + " DLC=" + (def?.DlcAvailable == true) + " adapter=" + (AdapterFor(def)?.GetType().Name ?? "missing");

        internal static bool IsActiveFacilityJobValid(Pawn pawn, Thing facility, VillageFacilityExecutionMode mode)
        {
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident)
                || facility?.Spawned != true || HistoricalCinematicManager.IsControlled(pawn)
                || HistoricalCeremonySeatingService.IsControlled(pawn) || CivilianLife.DangerAt(pawn.Map, pawn.Position) != CivilianDanger.Safe
                || HealthAIUtility.ShouldSeekMedicalRest(pawn)) return false;
            MapComponent_VillageFacilityBehaviorIndex index = pawn.Map?.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
            index?.EnsureFresh();
            VillageFacilityRuntimeRecord record = index?.Facilities.FirstOrDefault(item => item.FacilityThingId == facility.thingIDNumber);
            if (record == null) return false;
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            var context = new VillageLifeContext { Pawn = pawn, Resident = resident, Project = project,
                GameTick = Find.TickManager?.TicksGame ?? 0, Phase = CivilianLife.CurrentPhase(pawn, resident),
                Weather = CivilianLife.ShouldSeekIndoorShelter(pawn) ? VillageLifeWeatherState.SeekIndoorShelter : VillageLifeWeatherState.Clear };
            return record.SupportedBehaviorDefs.Any(def => def.executionMode == mode && PhaseAllowed(def, context)
                && AreaAndBuildingAllowed(def, facility as Building, context, out _)
                && AdapterFor(def) is IVillageFacilityBehaviorAdapter adapter
                && adapter.HasAccess(facility, def, context)
                && adapter.IsAvailable(facility, def, context, out _, out _));
        }

        private sealed class FacilityCandidate
        {
            public readonly VillageFacilityRuntimeRecord Record;
            public readonly VillageFacilityBehaviorDef Behavior;
            public readonly IVillageFacilityBehaviorAdapter Adapter;
            public readonly string AreaId;
            public readonly float Weight;
            public FacilityCandidate(VillageFacilityRuntimeRecord record, VillageFacilityBehaviorDef behavior,
                IVillageFacilityBehaviorAdapter adapter, string areaId, float weight)
            { Record = record; Behavior = behavior; Adapter = adapter; AreaId = areaId; Weight = weight; }
        }

        private sealed class VillageFacilityJobBinding
        {
            public Building Facility;
            public VillageFacilityBehaviorDef Behavior;
        }
    }

    internal abstract class VillageFacilityBehaviorAdapterBase : IVillageFacilityBehaviorAdapter
    {
        public virtual bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => facility is Building && behavior.Supports(facility);
        public virtual bool HasAccess(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context)
        {
            if (behavior.accessMode == VillageFacilityAccessMode.Public) return true;
            string facilityArea = VillageFacilityBehaviorService.FunctionalAreaIdFor(context.Project, context.CurrentMap, facility);
            string assigned = context.AssignedResidentialAreaId;
            if (behavior.accessMode == VillageFacilityAccessMode.ExplicitlyConfigured)
                return !context.ResidentId.NullOrEmpty() && behavior.allowedResidentIds != null
                    && behavior.allowedResidentIds.Contains(context.ResidentId);
            if (behavior.accessMode == VillageFacilityAccessMode.PublicOrAssignedResidentsOnly)
            {
                bool residential = context.Project?.FunctionalAreas?.Any(area => area != null
                    && area.AreaId == facilityArea && area.AreaType == "ResidentialRoom") == true;
                return !residential || (!facilityArea.NullOrEmpty() && facilityArea == assigned);
            }
            if (behavior.accessMode == VillageFacilityAccessMode.AssignedBedOwnerOnly)
            {
                SettlementFacilityRecord assignedBed = CivilianResidentGenerator.GetAssignedBed(context.Pawn);
                return assignedBed != null && assignedBed.CellIndex >= 0
                    && context.CurrentMap.cellIndices.IndexToCell(assignedBed.CellIndex) == facility.Position;
            }
            if (behavior.accessMode == VillageFacilityAccessMode.AssignedResidentsOnly
                || behavior.accessMode == VillageFacilityAccessMode.AssignedHouseholdOnly)
                return !facilityArea.NullOrEmpty() && facilityArea == assigned;
            return !facilityArea.NullOrEmpty() && facilityArea == assigned;
        }
        public virtual bool IsAvailable(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context,
            out VillageFacilityAvailabilityState state, out string reason)
        {
            state = VillageFacilityAvailabilityState.Available;
            reason = null;
            if (facility?.Spawned != true || facility.Destroyed)
            { state = VillageFacilityAvailabilityState.Destroyed; reason = "Facility is not spawned."; return false; }
            if (behavior.requiresPower && facility.TryGetComp<CompPowerTrader>()?.PowerOn != true)
            { state = VillageFacilityAvailabilityState.MissingPower; reason = "No power."; return false; }
            CompRefuelable fuel = facility.TryGetComp<CompRefuelable>();
            if (behavior.requiresFuel && (fuel == null || !fuel.HasFuel))
            { state = VillageFacilityAvailabilityState.MissingFuel; reason = "No fuel."; return false; }
            if (behavior.requiresLivePlant && (!(facility is Building_PlantGrower grower)
                || !grower.PlantsOnMe.Any(plant => plant != null && plant.Spawned && !plant.Destroyed)))
            { state = VillageFacilityAvailabilityState.MissingLivePlant; reason = "No live plant is growing in the pot."; return false; }
            if (behavior.requiresStoredItem && !HasNearbyBook(facility))
            { state = VillageFacilityAvailabilityState.MissingRequiredItem; reason = "No supported stored item is nearby."; return false; }
            if (behavior.requiresSafeTemperature && (!CivilianLife.SafeToUse(context.Pawn, facility.Position)
                || !CivilianLife.IsTemperatureSafe(context.Pawn, facility.Position)))
            { state = VillageFacilityAvailabilityState.Unsafe; reason = "Unsafe temperature or local conditions."; return false; }
            if (facility.Position.DistanceTo(context.Pawn.Position) > behavior.maximumApproachDistance
                || !context.Pawn.CanReserveAndReach(facility, PathEndMode.Touch, Danger.Some))
            { state = VillageFacilityAvailabilityState.Unreachable; reason = "Facility cannot be reached or reserved."; return false; }
            if (behavior.requiresAssignedOwnership && !HasAccess(facility, behavior, context))
            { state = VillageFacilityAvailabilityState.PrivateFacility; reason = "Facility is assigned to another household."; return false; }
            return true;
        }

        protected static bool HasNearbyBook(Thing facility)
        {
            if (facility?.Map == null) return false;
            if (facility is Building_Bookcase bookcase
                && bookcase.HeldBooks?.Any(book => book != null && !book.Destroyed) == true) return true;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(facility.Position, 3f, true))
            {
                if (!cell.InBounds(facility.Map)) continue;
                if (facility.Map.thingGrid.ThingsListAtFast(cell).Any(thing => thing != null
                    && thing.def?.thingClass?.Name == "Book" && !thing.Destroyed)) return true;
            }
            return false;
        }
        public abstract bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job);
    }

    internal sealed class VillageObserveFacilityAdapter : VillageFacilityBehaviorAdapterBase
    {
        public override bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => base.CanHandle(facility, behavior)
            && behavior.executionMode == VillageFacilityExecutionMode.ObserveNearby;
        public override bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job)
        {
            job = null;
            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageFacilityObserve");
            if (jobDef == null || facility == null || !context.Pawn.CanReserveAndReach(facility, PathEndMode.Touch, Danger.Some)) return false;
            int duration = Rand.RangeInclusive(Math.Max(60, behavior.minimumDurationTicks), Math.Max(60, behavior.maximumDurationTicks));
            job = JobMaker.MakeJob(jobDef, facility);
            job.count = duration;
            job.expiryInterval = duration + 180;
            return true;
        }
    }

    internal sealed class VillageFacilityBehaviorProvider : IVillageLifeBehaviorProvider
    {
        public int Priority => 5;
        public bool TryCreateJob(VillageLifeContext context, out Job job) =>
            VillageFacilityBehaviorService.TryCreateJob(context, out job);
    }

    internal sealed class VillageSeatRestAdapter : VillageFacilityBehaviorAdapterBase
    {
        public override bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => base.CanHandle(facility, behavior)
            && behavior.executionMode == VillageFacilityExecutionMode.SitAndRest;
        public override bool IsAvailable(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context,
            out VillageFacilityAvailabilityState state, out string reason)
        {
            if (!base.IsAvailable(facility, behavior, context, out state, out reason)) return false;
            if (facility is Building_Bed || facility.def.building == null || facility.def.building.isSittable != true)
            { state = VillageFacilityAvailabilityState.MissingSeat; reason = "Thing is not a sit-able seat."; return false; }
            if (facility.Map.reservationManager.ReservedBy(facility, context.Pawn))
            { state = VillageFacilityAvailabilityState.Reserved; reason = "Seat is reserved by another pawn."; return false; }
            return true;
        }
        public override bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job)
        {
            job = null;
            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageFacilitySit");
            if (jobDef == null || !context.Pawn.CanReserveAndReach(facility, PathEndMode.Touch, Danger.Some)) return false;
            int duration = Rand.RangeInclusive(Math.Max(60, behavior.minimumDurationTicks), Math.Max(60, behavior.maximumDurationTicks));
            job = JobMaker.MakeJob(jobDef, facility);
            job.count = duration;
            job.expiryInterval = duration + 180;
            return true;
        }
    }

    internal sealed class VillageVanillaJoyAdapter : VillageFacilityBehaviorAdapterBase
    {
        public override bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => base.CanHandle(facility, behavior)
            && behavior.executionMode == VillageFacilityExecutionMode.VanillaJoyJob;
        public override bool IsAvailable(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context,
            out VillageFacilityAvailabilityState state, out string reason)
        {
            if (!base.IsAvailable(facility, behavior, context, out state, out reason)) return false;
            if (behavior.requiresPower && facility.TryGetComp<CompPowerTrader>()?.PowerOn != true) return false;
            return true;
        }
        public override bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job)
        {
            job = null;
            if (behavior.vanillaJoyGiverDef.NullOrEmpty()) return false;
            JoyGiverDef giverDef = DefDatabase<JoyGiverDef>.GetNamedSilentFail(behavior.vanillaJoyGiverDef);
            if (giverDef?.Worker == null) return false;
            Job candidate = giverDef.Worker.TryGiveJob(context.Pawn);
            if (candidate == null || candidate.def == null) return false;
            Thing targetFacility = candidate.targetA.Thing;
            if (targetFacility == null || !behavior.Supports(targetFacility)
                || targetFacility.Map != context.CurrentMap
                || !VillageFacilityBehaviorService.IsInsideAllowedArea(context.Project, context.CurrentMap, targetFacility, behavior, out _)
                || !HasAccess(targetFacility, behavior, context)) return false;
            if (!candidate.targetA.IsValid || !context.Pawn.CanReserveAndReach(candidate.targetA, PathEndMode.Touch, Danger.Some)) return false;
            if (!behavior.vanillaJobDef.NullOrEmpty() && candidate.def.defName != behavior.vanillaJobDef) return false;
            job = candidate;
            return true;
        }
    }

    internal sealed class VillageReadingAdapter : VillageFacilityBehaviorAdapterBase
    {
        public override bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => base.CanHandle(facility, behavior)
            && behavior.executionMode == VillageFacilityExecutionMode.SpecializedAdapter
            && behavior.adapterClass == typeof(VillageReadingAdapter).FullName;

        public override bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job)
        {
            job = null;
            if (behavior.vanillaJoyGiverDef.NullOrEmpty()) return false;
            JoyGiverDef giver = DefDatabase<JoyGiverDef>.GetNamedSilentFail(behavior.vanillaJoyGiverDef);
            Job candidate = giver?.Worker?.TryGiveJob(context.Pawn);
            Thing book = candidate?.targetA.Thing;
            if (candidate?.def?.defName != behavior.vanillaJobDef || book?.def?.thingClass?.Name != "Book"
                || !((facility as Building_Bookcase)?.HeldBooks?.Contains(book as Book) == true
                    || book.Map == context.CurrentMap && book.Position.DistanceTo(facility.Position) <= 3
                        && VillageFacilityBehaviorService.IsInsideAllowedArea(context.Project, context.CurrentMap, book, behavior, out _))) return false;
            VillageFacilityBehaviorService.BindJobToFacility(candidate, facility as Building, behavior);
            job = candidate;
            return true;
        }
    }

    internal sealed class VillageExistingActivityObserver : VillageFacilityBehaviorAdapterBase
    {
        public override bool CanHandle(Thing facility, VillageFacilityBehaviorDef behavior) => base.CanHandle(facility, behavior)
            && behavior.executionMode == VillageFacilityExecutionMode.ObserveExistingActivity;
        public override bool TryCreateJob(Thing facility, VillageFacilityBehaviorDef behavior, VillageLifeContext context, out Job job)
        { job = null; return false; }
    }

    [HarmonyPatch]
    internal static class VillageFacilitySpawnIndexPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Thing), "SpawnSetup", new[] { typeof(Map), typeof(bool) });
        private static void Postfix(Thing __instance, Map map)
        {
            if (!AffectsVillageFacilityIndex(__instance, map)) return;
            map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>()?.MarkDirty();
        }

        internal static bool AffectsVillageFacilityIndex(Thing thing, Map map)
        {
            if (!(thing is Building) || map == null || map.Disposed) return false;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (project?.Enabled != true) return false;
            MapComponent_ProtectedSettlement settlement = map.GetComponent<MapComponent_ProtectedSettlement>();
            return settlement?.ProtectedArea?.Contains(thing.Position) == true;
        }
    }

    [HarmonyPatch]
    internal static class VillageFacilityDespawnIndexPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Thing), "DeSpawn", new[] { typeof(DestroyMode) });
        private static void Prefix(Thing __instance)
        {
            Map map = __instance?.Map;
            if (!VillageFacilitySpawnIndexPatch.AffectsVillageFacilityIndex(__instance, map)) return;
            map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>()?.MarkDirty();
        }
    }

    public sealed class JobDriver_VillageFacilityObserve : JobDriver
    {
        private Building Facility => job?.targetA.Thing as Building;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => Facility != null && pawn.Reserve(Facility, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Facility == null || !VillageFacilityBehaviorService.IsActiveFacilityJobValid(pawn, Facility,
                VillageFacilityExecutionMode.ObserveNearby));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil observe = Toils_General.Wait(Math.Max(60, job.count), TargetIndex.A);
            observe.tickAction = () =>
            {
                if (Facility != null) pawn.rotationTracker.FaceTarget(Facility);
            };
            yield return observe;
        }
    }

    public sealed class JobDriver_VillageFacilitySit : JobDriver
    {
        private Building Seat => job?.targetA.Thing as Building;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => Seat != null && pawn.Reserve(Seat, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Seat == null || !VillageFacilityBehaviorService.IsActiveFacilityJobValid(pawn, Seat,
                VillageFacilityExecutionMode.SitAndRest));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil sit = Toils_General.Wait(Math.Max(60, job.count), TargetIndex.A);
            sit.tickAction = () =>
            {
                if (Seat == null || pawn.Position.DistanceTo(Seat.Position) > 1) return;
                pawn.rotationTracker.FaceTarget(Seat);
            };
            yield return sit;
        }
    }

    [HarmonyPatch]
    internal static class VillageFacilityUsagePatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob),
            new[] { typeof(JobCondition), typeof(bool), typeof(bool) });
        private static void Prefix(Pawn_JobTracker __instance, out Job __state) =>
            __state = AccessTools.Field(typeof(Pawn_JobTracker), "curJob")?.GetValue(__instance) as Job;
        private static void Postfix(Pawn_JobTracker __instance, JobCondition __0, Job __state)
        {
            Pawn pawn = AccessTools.Field(typeof(Pawn_JobTracker), "pawn")?.GetValue(__instance) as Pawn;
            VillageFacilityBehaviorService.RecordEndedActivity(pawn, __state, __0);
        }
    }

    public static class VillageFacilityBehaviorDebugActions
    {
        [DebugAction("VLS", "Inspect village facility index", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectFacilities()
        {
            Map map = Find.CurrentMap;
            if (map == null) return;
            MapComponent_VillageFacilityBehaviorIndex index = map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
            index?.EnsureFresh();
            Log.Message("[RimHistory][VLS-006] Facility index on tile " + map.Tile + ": " + (index?.Facilities.Count ?? 0) + " facility records.");
            foreach (VillageFacilityRuntimeRecord record in index?.Facilities ?? new List<VillageFacilityRuntimeRecord>())
                Log.Message("[RimHistory][VLS-006] " + record.FacilityDefName + " #" + record.FacilityThingId
                    + " area=" + (record.FunctionalAreaId ?? "<none>") + " state=" + record.AvailabilityState
                    + " behaviors=" + string.Join(",", record.SupportedBehaviorDefs.Select(def => def.defName)));
        }

        [DebugAction("VLS", "Validate facility behavior definitions")]
        public static void ValidateDefinitions()
        {
            int errors = 0;
            foreach (VillageFacilityBehaviorDef def in DefDatabase<VillageFacilityBehaviorDef>.AllDefsListForReading)
            {
                Log.Message("[RimHistory][VLS-006] " + VillageFacilityBehaviorService.DescribeDef(def));
                foreach (string error in def.ConfigErrors())
                { errors++; Log.Error("[RimHistory][VLS-006] " + def.defName + ": " + error); }
            }
            Log.Message("[RimHistory][VLS-006] Definition validation finished. Errors=" + errors);
        }

        [DebugAction("VLS", "Inspect selected resident facility candidates", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectResidentCandidates()
        {
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident))
            { Log.Message("[RimHistory][VLS-006] Select a registered village resident."); return; }
            MapComponent_VillageFacilityBehaviorIndex index = pawn.Map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
            index?.EnsureFresh();
            Log.Message("[RimHistory][VLS-006] resident=" + resident.ResidentId + " village=" + resident.SettlementId
                + " phase=" + CivilianLife.CurrentPhase(pawn, resident) + " facilityCount="
                + (index?.ForVillage(resident.SettlementId).Count() ?? 0) + " last=" + resident.LastVillageFacilityBehaviorDef);
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            var context = new VillageLifeContext { Pawn = pawn, Resident = resident, Project = project,
                GameTick = Find.TickManager?.TicksGame ?? 0, Phase = CivilianLife.CurrentPhase(pawn, resident),
                Weather = CivilianLife.ShouldSeekIndoorShelter(pawn) ? VillageLifeWeatherState.SeekIndoorShelter : VillageLifeWeatherState.Clear };
            foreach (VillageFacilityRuntimeRecord facility in index?.ForVillage(resident.SettlementId) ?? Enumerable.Empty<VillageFacilityRuntimeRecord>())
                foreach (VillageFacilityBehaviorDef behavior in facility.SupportedBehaviorDefs)
                {
                    IVillageFacilityBehaviorAdapter adapter = VillageFacilityBehaviorService.AdapterFor(behavior);
                    bool access = adapter?.HasAccess(facility.Facility, behavior, context) == true;
                    bool available = adapter != null && adapter.IsAvailable(facility.Facility, behavior, context,
                        out VillageFacilityAvailabilityState state, out string reason);
                    Log.Message("[RimHistory][VLS-006] candidate=" + facility.FacilityDefName + "#" + facility.FacilityThingId
                        + "/" + behavior.defName + " distance=" + facility.Position.DistanceTo(pawn.Position)
                        + " access=" + access + " available=" + available
                        + (available ? string.Empty : " state=" + facility.AvailabilityState + " reason=" + (facility.AvailabilityReason ?? "not evaluated")));
                }
        }

        [DebugAction("VLS", "Inspect selected facility session or discovery", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectSelectedFacility()
        {
            Thing selected = Find.Selector?.SingleSelectedThing;
            if (selected is Pawn pawn)
            {
                Job job = pawn.CurJob;
                int elapsed = job == null || job.startTick < 0 ? 0 : Math.Max(0, (Find.TickManager?.TicksGame ?? 0) - job.startTick);
                Log.Message("[RimHistory][VLS-006] session pawn=" + pawn.LabelShort + " job=" + (job?.def?.defName ?? "<none>")
                    + " facility=" + (job?.targetA.Thing?.Label ?? "<none>") + " elapsedTicks=" + elapsed);
                return;
            }
            if (selected is Building building)
            {
                MapComponent_VillageFacilityBehaviorIndex index = building.Map?.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
                index?.EnsureFresh();
                VillageFacilityRuntimeRecord record = index?.Facilities.FirstOrDefault(item => item.FacilityThingId == building.thingIDNumber);
                Log.Message("[RimHistory][VLS-006] discovery facility=" + building.Label + "#" + building.thingIDNumber
                    + " registered=" + (record != null) + " area=" + (record?.FunctionalAreaId ?? "<none>")
                    + " behaviors=" + string.Join(",", record?.SupportedBehaviorDefs.Select(def => def.defName) ?? Enumerable.Empty<string>())
                    + " firstUses=" + (index?.FirstUses.Count(item => item.FacilityThingId == building.thingIDNumber) ?? 0)
                    + " recentUsageEvents=" + (index?.RecentEvents.Count(item => item.FacilityThingId == building.thingIDNumber) ?? 0));
                return;
            }
            Log.Message("[RimHistory][VLS-006] Select a village resident or a facility building.");
        }
    }
}
