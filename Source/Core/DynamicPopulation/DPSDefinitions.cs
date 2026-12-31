using System;
using System.Collections.Generic;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum SettlementLifecycleState
    {
        Undetermined,
        Eligible,
        Reserved,
        Generated
    }

    /// <summary>Map residency is independent from the one-time settlement generation decision.</summary>
    public enum SettlementRuntimeState
    {
        NeverGenerated,
        ActiveMap,
        Dormant,
        Restoring
    }

    public enum SettlementBuildingState
    {
        Intact,
        Damaged,
        Removed,
        Blocked
    }

    public enum SettlementGenerationDecision
    {
        Undetermined,
        NoSettlement,
        HasSettlement
    }

    public enum SettlementRegionShape
    {
        Rectangle,
        CustomMask
    }

    public enum SettlementActorType
    {
        External,
        SettlementResident
    }

    public enum HistoricalHouseholdType { SingleAdult, MarriedCouple }
    public enum HistoricalResidentArrivalState { Pending, Generated, EnteringMap, WalkingToResidence, Arrived, Cancelled }
    public enum HistoricalHouseholdArrivalState { Pending, Entering, PartiallyArrived, Arrived, Cancelled }
    public enum HistoricalResidentHousingState { Housed, TemporarilyUnhoused, AwaitingReassignment, TemporarilySeparated }

    public sealed class CivilianSettlementDef : Def
    {
        public float targetAreaRatio;
        public float generationWeight;
        public IntRange residentCountRange;
        public float minAspectRatio = 0.5f;
        public float maxAspectRatio = 2f;
        public string layoutProfile;
        public bool allowCornerPlacement = true;
        public bool allowEdgePlacement = true;
        public bool allowInteriorPlacement = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(targetAreaRatio) || float.IsInfinity(targetAreaRatio)
                || targetAreaRatio <= 0f || targetAreaRatio >= 1f)
                yield return "targetAreaRatio must be greater than 0 and less than 1.";
            if (float.IsNaN(generationWeight) || float.IsInfinity(generationWeight) || generationWeight < 0f)
                yield return "generationWeight must be non-negative.";
            if (residentCountRange.min < 0 || residentCountRange.max < residentCountRange.min)
                yield return "residentCountRange must be a valid non-negative range.";
            if (float.IsNaN(minAspectRatio) || float.IsInfinity(minAspectRatio) || minAspectRatio <= 0f)
                yield return "minAspectRatio must be greater than zero.";
            if (float.IsNaN(maxAspectRatio) || float.IsInfinity(maxAspectRatio)
                || maxAspectRatio <= 0f || maxAspectRatio < minAspectRatio)
                yield return "maxAspectRatio must be positive and greater than or equal to minAspectRatio.";
            if (string.IsNullOrWhiteSpace(layoutProfile)) yield return "layoutProfile is required.";
            if (!allowCornerPlacement && !allowEdgePlacement && !allowInteriorPlacement)
                yield return "At least one placement type must be allowed.";
        }
    }

    public sealed class CivilianResidentRoleDef : Def
    {
        public string activityProfile;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(activityProfile))
                yield return "activityProfile is required.";
        }
    }

    /// <summary>Configuration for an optional, capacity-driven housing subquest on a village tile.</summary>
    public sealed class HistoricalVillageHousingSubQuestDef : Def
    {
        public string parentEventId;
        public string detailTemplateId;
        public string villageId;
        public int targetPopulation = 16;
        public int minimumRoomArea = 6;
        public float requiredRoofCoverage = 1f;
        public int housingScanIntervalTicks = 2500;
        public int arrivalIntervalTicks = 600;
        public int maximumArrivalBatchSize = 4;
        public int minimumAdultAge = 18;
        public int maximumAdultAge = 55;
        public int maximumCoupleAgeDifference = 12;
        public bool requireArtificialFloor;
        public bool requireTemperatureComfort;
        public bool requireRoomBeauty;
        public bool allowCompletionAfterParentEvent = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(parentEventId)) yield return "parentEventId is required.";
            else if (DefDatabase<HistoricalEventDef>.GetNamedSilentFail(parentEventId) == null)
                yield return "parentEventId references unknown HistoricalEventDef '" + parentEventId + "'.";
            if (string.IsNullOrWhiteSpace(villageId)) yield return "villageId is required.";
            if (targetPopulation < 1) yield return "targetPopulation must be positive.";
            if (minimumRoomArea < 1) yield return "minimumRoomArea must be positive.";
            if (float.IsNaN(requiredRoofCoverage) || float.IsInfinity(requiredRoofCoverage)
                || requiredRoofCoverage < 0f || requiredRoofCoverage > 1f)
                yield return "requiredRoofCoverage must be between zero and one.";
            if (housingScanIntervalTicks < 1 || arrivalIntervalTicks < 1 || maximumArrivalBatchSize < 1)
                yield return "scan and arrival intervals and batch size must be positive.";
            if (minimumAdultAge < 18 || maximumAdultAge < minimumAdultAge)
                yield return "Adult age range must be valid and begin at age 18 or older.";
            if (maximumCoupleAgeDifference < 0) yield return "maximumCoupleAgeDifference must be non-negative.";
        }
    }

    /// <summary>Authorizes food access for one existing village and its configured tile-map marker zones.</summary>
    public sealed class VillageFoodSupplyDef : Def
    {
        public string villageId;
        public List<string> foodSupplyMarkerIds = new List<string>();
        public List<string> allowedFoodDefs = new List<string>();
        public List<string> allowedFoodCategories = new List<string>();
        public List<string> disallowedFoodDefs = new List<string>();
        public List<string> disallowedFoodCategories = new List<string>();
        public int foodSearchThresholdPercent = 30;
        public int failedSearchCooldownTicks = 600;
        public int searchCooldownJitterTicks = 300;
        public int cacheRefreshIntervalTicks = 600;
        public int daytimeVirtualMealThresholdPercent = 30;
        public int nighttimeVirtualMealThresholdPercent = 15;
        public int eveningRealFoodThresholdPercent = 85;
        public float smallEveningMealNutritionFraction = 0.15f;
        public int virtualMealDurationTicks = 1200;
        public int mealSearchCooldownTicks = 600;
        public bool allowRawPlantFood = true;
        public bool allowRawMeat;
        public bool allowCorpseFood;
        public bool allowAnimalFeed;
        public bool respectForbiddenFood = true;
        public bool trackFoodConsumption = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(villageId)) yield return "villageId is required.";
            if (foodSupplyMarkerIds == null || foodSupplyMarkerIds.Count == 0
                || foodSupplyMarkerIds.Any(string.IsNullOrWhiteSpace))
                yield return "At least one foodSupplyMarkerId is required.";
            if (foodSearchThresholdPercent < 0 || foodSearchThresholdPercent > 100)
                yield return "foodSearchThresholdPercent must be between 0 and 100.";
            if (daytimeVirtualMealThresholdPercent < 0 || daytimeVirtualMealThresholdPercent > 100
                || nighttimeVirtualMealThresholdPercent < 0 || nighttimeVirtualMealThresholdPercent > daytimeVirtualMealThresholdPercent
                || eveningRealFoodThresholdPercent < 0 || eveningRealFoodThresholdPercent > 100
                || smallEveningMealNutritionFraction < 0f || smallEveningMealNutritionFraction > 1f
                || virtualMealDurationTicks < 60 || mealSearchCooldownTicks < 60)
                yield return "Village meal thresholds, nutrition fraction, or intervals are invalid.";
            if (failedSearchCooldownTicks < 1 || searchCooldownJitterTicks < 0 || cacheRefreshIntervalTicks < 60)
                yield return "Food search cooldowns must be non-negative and cache refresh must be at least 60 ticks.";
        }
    }

    /// <summary>Strictly limits abstract resident refuelling to village lighting facilities.</summary>
    public sealed class HistoricalVillageFuelPolicyDef : Def
    {
        public bool enabled = true;
        public string villageId;
        public List<string> supportedFacilityDefs = new List<string>();
        public List<string> supportedFuelDefs = new List<string> { "WoodLog" };
        public List<string> excludedMarkerIds = new List<string>();
        public float normalRefuelThreshold = 0.25f;
        public float eveningRefuelThreshold = 0.50f;
        public float nighttimeRefuelThreshold = 0.05f;
        public float targetFuelPercentage = 1f;
        public int facilityScanIntervalTicks = 1250;
        public int residentEvaluationIntervalTicks = 300;
        public int refuelDurationTicks = 250;
        public int failedTargetCooldownTicks = 1250;
        public bool enableNightEmergencyRefuel = true;
        public bool allowOutdoorFacilities = true;
        public bool suppressVanillaAutoRefuel = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(villageId)) yield return "villageId is required.";
            if (supportedFacilityDefs == null || supportedFacilityDefs.Count == 0)
                yield return "At least one supportedFacilityDef is required.";
            if (normalRefuelThreshold < 0f || normalRefuelThreshold > 1f
                || eveningRefuelThreshold < normalRefuelThreshold || eveningRefuelThreshold > 1f
                || nighttimeRefuelThreshold < 0f || nighttimeRefuelThreshold > normalRefuelThreshold
                || targetFuelPercentage <= 0f || targetFuelPercentage > 1f
                || facilityScanIntervalTicks < 60 || residentEvaluationIntervalTicks < 60
                || refuelDurationTicks < 60 || failedTargetCooldownTicks < 60)
                yield return "Village fuel policy percentages and intervals are invalid.";
        }
    }

    public sealed class HistoricalVillageMaintenancePolicyDef : Def
    {
        public bool enableBasicNursing = true;
        public bool enablePatientRescue = true;
        public bool enablePatientVisits = true;
        public bool enableBasicPatientFeeding;
        public bool enableCleaning = true;
        public bool enableRepair = true;
        public bool enableFireResponse = true;
        public string villageId;
        public List<string> excludedMarkerIds = new List<string>();
        public List<string> supportedRepairFacilityDefs = new List<string>();
        public List<string> excludedRepairFacilityDefs = new List<string>();
        public float normalRepairThreshold = 0.80f;
        public float urgentRepairThreshold = 0.40f;
        public float targetRepairPercentage = 1f;
        public int cleaningScanIntervalTicks = 1250;
        public int repairScanIntervalTicks = 1250;
        public int nursingScanIntervalTicks = 300;
        public int failedTargetCooldownTicks = 1250;
        public float maxConcurrentCleaningRatio = 0.25f;
        public float maxConcurrentRepairRatio = 0.125f;
        public float normalMaintenanceTimeBudgetRatio = 0.25f;
        public bool allowOutdoorCleaning = true;
        public bool allowOutdoorRepair = true;
        public bool suppressRoutineColonistMaintenance = true;
        public float maximumSafeFireSize = 0.65f;
        public float maximumSafeRoomTemperature = 45f;
        public int maximumNearbyFires = 2;
        public int maximumConcurrentFirefighters = 2;
        public int maximumConcurrentPatientVisitors = 2;
        public int patientVisitCooldownTicks = 60000;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(villageId)) yield return "villageId is required.";
            if (urgentRepairThreshold < 0f || normalRepairThreshold > 1f
                || urgentRepairThreshold > normalRepairThreshold || targetRepairPercentage < normalRepairThreshold
                || targetRepairPercentage > 1f || cleaningScanIntervalTicks < 60
                || repairScanIntervalTicks < 60 || nursingScanIntervalTicks < 60
                || failedTargetCooldownTicks < 60 || maxConcurrentCleaningRatio <= 0f
                || maxConcurrentCleaningRatio > 1f || maxConcurrentRepairRatio <= 0f
                || maxConcurrentRepairRatio > 1f || normalMaintenanceTimeBudgetRatio <= 0f
                || normalMaintenanceTimeBudgetRatio > 1f || maximumSafeFireSize <= 0f
                || maximumNearbyFires < 1 || maximumConcurrentFirefighters < 1 || maximumConcurrentPatientVisitors < 1)
                yield return "Village maintenance thresholds, ratios, or intervals are invalid.";
        }
    }

    /// <summary>Controls ordinary social boundaries for registered residents of one village.</summary>
    public sealed class HistoricalVillageSocialPolicyDef : Def
    {
        public bool enabled = true;
        public string villageId;
        public bool isolateColonistSocialInteractions = true;
        public bool isolateColonistSocialMemories = true;
        public bool isolateColonistRelationshipGeneration = true;
        public bool isolateColonistRecreationInvitations = true;
        public bool isolateColonistGroupActivities = true;
        public bool allowPlayerMedicalAssistance = true;
        public bool allowPlayerRescue = true;
        public bool allowPlayerFacilityUsage = true;
        public bool allowPlayerProvidedFood = true;
        public bool allowScriptedHistoricalInteractions = true;
        public bool allowCrossVillageSocialInteractions;
        public bool allowOtherHistoricalPawnInteractions;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(villageId)) yield return "villageId is required.";
        }
    }

    public sealed class VillageFoodConsumedDefCount : IExposable
    {
        public string DefName;
        public int Units;

        public void ExposeData()
        {
            Scribe_Values.Look(ref DefName, "defName");
            Scribe_Values.Look(ref Units, "units", 0);
        }
    }

    /// <summary>Compact village-level aggregate. Per-meal detail is deliberately not kept in saves.</summary>
    public sealed class VillageFoodConsumptionStats : IExposable
    {
        public long TotalFoodConsumptionEvents;
        public float TotalNutritionConsumed;
        public int LastFoodConsumptionTick;
        public List<VillageFoodConsumedDefCount> ConsumedFoodUnitsByDef = new List<VillageFoodConsumedDefCount>();
        public List<string> UniqueVillagersFed = new List<string>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref TotalFoodConsumptionEvents, "totalFoodConsumptionEvents", 0L);
            Scribe_Values.Look(ref TotalNutritionConsumed, "totalNutritionConsumed", 0f);
            Scribe_Values.Look(ref LastFoodConsumptionTick, "lastFoodConsumptionTick", 0);
            Scribe_Collections.Look(ref ConsumedFoodUnitsByDef, "consumedFoodUnitsByDef", LookMode.Deep);
            Scribe_Collections.Look(ref UniqueVillagersFed, "uniqueVillagersFed", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ConsumedFoodUnitsByDef = ConsumedFoodUnitsByDef ?? new List<VillageFoodConsumedDefCount>();
                UniqueVillagersFed = UniqueVillagersFed ?? new List<string>();
            }
        }
    }

    /// <summary>Authoritative, sparse world-level record for one tile's settlement decision.</summary>
    public sealed class CivilianSettlementState : IExposable
    {
        public string SettlementId;
        public int TileId = -1;
        public string SettlementDefName;
        public int GenerationSeed;
        public int GenerationVersion = 1;
        public int DistributionVersion = 1;
        public SettlementLifecycleState LifecycleState = SettlementLifecycleState.Undetermined;
        public SettlementRuntimeState RuntimeState = SettlementRuntimeState.NeverGenerated;
        public SettlementGenerationDecision GenerationDecision = SettlementGenerationDecision.Undetermined;
        // -1 means the historical founding year has not been assigned.
        public int FoundedYear = -1;
        public int ResidentCount;
        public string HabitatDefName;
        public float HabitabilityScore;
        public float SettlementThreshold;
        public float TargetAreaRatio;
        public bool ExistedBeforeGameStart;
        public float ElapsedYearsAtFounding;
        public string LayoutProfileDefName;
        public int LayoutSeed;
        public int LayoutGenerationVersion;
        public int ArchitectureGenerationVersion;
        public int ArchitectureSeed;
        public string RegionalProfileDefName;
        public string LayoutStyleDefName;
        public string MaterialProfileDefName;
        public string HousingTemplateDefName;
        public SettlementPerimeterStyle PerimeterStyle = SettlementPerimeterStyle.FullEnclosure;
        public string WallStuffDefName;
        public string DoorStuffDefName;
        public int ActualArea;
        public string PlacementType;
        public SettlementRegionRecord Region;
        public int ResidentGenerationVersion;
        // VCS-001 projects share the existing resident identity, population and persistence model.
        public VillageConstructionProject VillageProject;
        public List<CivilianResidentRecord> Residents = new List<CivilianResidentRecord>();
        public List<HistoricalVillageHouseholdRecord> Households = new List<HistoricalVillageHouseholdRecord>();
        public List<HistoricalVillageArrivalReservation> ArrivalReservations = new List<HistoricalVillageArrivalReservation>();
        public List<SettlementFacilityRecord> Facilities = new List<SettlementFacilityRecord>();
        public VillageFoodConsumptionStats FoodConsumption = new VillageFoodConsumptionStats();
        public List<SettlementBuildingRecord> OriginalBuildings = new List<SettlementBuildingRecord>();
        public List<SettlementTerrainRecord> OriginalTerrainChanges = new List<SettlementTerrainRecord>();
        public SettlementMapSnapshot LastSnapshot;
        public int LastSnapshotTick;

        public bool HasSettlement => GenerationDecision != SettlementGenerationDecision.NoSettlement
            && (GenerationDecision == SettlementGenerationDecision.HasSettlement
                || !string.IsNullOrWhiteSpace(SettlementId));

        public void ExposeData()
        {
            Scribe_Values.Look(ref SettlementId, "settlementId");
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref SettlementDefName, "settlementDefName");
            Scribe_Values.Look(ref GenerationSeed, "generationSeed", 0);
            Scribe_Values.Look(ref GenerationVersion, "generationVersion", 1);
            Scribe_Values.Look(ref DistributionVersion, "distributionVersion", 1);
            Scribe_Values.Look(ref LifecycleState, "lifecycleState", SettlementLifecycleState.Undetermined);
            Scribe_Values.Look(ref RuntimeState, "runtimeState", SettlementRuntimeState.NeverGenerated);
            Scribe_Values.Look(ref GenerationDecision, "generationDecision", SettlementGenerationDecision.Undetermined);
            Scribe_Values.Look(ref FoundedYear, "foundedYear", -1);
            Scribe_Values.Look(ref ResidentCount, "residentCount", 0);
            Scribe_Values.Look(ref HabitatDefName, "habitatDefName");
            Scribe_Values.Look(ref HabitabilityScore, "habitabilityScore", 0f);
            Scribe_Values.Look(ref SettlementThreshold, "settlementThreshold", 0f);
            Scribe_Values.Look(ref TargetAreaRatio, "targetAreaRatio", 0f);
            Scribe_Values.Look(ref ExistedBeforeGameStart, "existedBeforeGameStart", false);
            Scribe_Values.Look(ref ElapsedYearsAtFounding, "elapsedYearsAtFounding", 0f);
            Scribe_Values.Look(ref LayoutProfileDefName, "layoutProfileDefName");
            Scribe_Values.Look(ref LayoutSeed, "layoutSeed", 0);
            Scribe_Values.Look(ref LayoutGenerationVersion, "layoutGenerationVersion", 0);
            Scribe_Values.Look(ref ArchitectureGenerationVersion, "architectureGenerationVersion", 0);
            Scribe_Values.Look(ref ArchitectureSeed, "architectureSeed", 0);
            Scribe_Values.Look(ref RegionalProfileDefName, "regionalProfileDefName");
            Scribe_Values.Look(ref LayoutStyleDefName, "layoutStyleDefName");
            Scribe_Values.Look(ref MaterialProfileDefName, "materialProfileDefName");
            Scribe_Values.Look(ref HousingTemplateDefName, "housingTemplateDefName");
            Scribe_Values.Look(ref PerimeterStyle, "perimeterStyle", SettlementPerimeterStyle.FullEnclosure);
            Scribe_Values.Look(ref WallStuffDefName, "wallStuffDefName");
            Scribe_Values.Look(ref DoorStuffDefName, "doorStuffDefName");
            Scribe_Values.Look(ref ActualArea, "actualArea", 0);
            Scribe_Values.Look(ref PlacementType, "placementType");
            Scribe_Deep.Look(ref Region, "region");
            Scribe_Values.Look(ref ResidentGenerationVersion, "residentGenerationVersion");
            Scribe_Deep.Look(ref VillageProject, "villageConstructionProject");
            Scribe_Collections.Look(ref Residents, "residents", LookMode.Deep);
            Scribe_Collections.Look(ref Households, "villageHouseholds", LookMode.Deep);
            Scribe_Collections.Look(ref ArrivalReservations, "villageArrivalReservations", LookMode.Deep);
            Scribe_Collections.Look(ref Facilities, "facilities", LookMode.Deep);
            Scribe_Deep.Look(ref FoodConsumption, "foodConsumption");
            Scribe_Collections.Look(ref OriginalBuildings, "originalBuildings", LookMode.Deep);
            Scribe_Collections.Look(ref OriginalTerrainChanges, "originalTerrainChanges", LookMode.Deep);
            Scribe_Deep.Look(ref LastSnapshot, "lastSnapshot");
            Scribe_Values.Look(ref LastSnapshotTick, "lastSnapshotTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Residents = Residents ?? new List<CivilianResidentRecord>();
                Households = Households ?? new List<HistoricalVillageHouseholdRecord>();
                ArrivalReservations = ArrivalReservations ?? new List<HistoricalVillageArrivalReservation>();
                Facilities = Facilities ?? new List<SettlementFacilityRecord>();
                FoodConsumption = FoodConsumption ?? new VillageFoodConsumptionStats();
                OriginalBuildings = OriginalBuildings ?? new List<SettlementBuildingRecord>();
                OriginalTerrainChanges = OriginalTerrainChanges ?? new List<SettlementTerrainRecord>();
            }
        }
    }

    public sealed class HistoricalVillageHouseholdRecord : IExposable
    {
        public string HouseholdId;
        public string VillageId;
        public HistoricalHouseholdType HouseholdType;
        public List<string> MemberResidentIds = new List<string>();
        public string PreferredResidentialAreaId;
        public string PreferredBedId;
        public HistoricalHouseholdArrivalState ArrivalState;
        public int CreatedGameTick;
        public int ArrivalCompletedGameTick;
        public int EstablishedHistoricalDate;
        public int SharedMealCount;
        public int SharedWalkCount;
        public int SharedRecreationCount;
        public int SharedRestCount;
        public int ReturningHomeTogetherCount;
        public int SpouseVisitCount;
        public int SpouseCareCount;
        public int LastSharedActivityTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref HouseholdId, "householdId");
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref HouseholdType, "householdType", HistoricalHouseholdType.SingleAdult);
            Scribe_Collections.Look(ref MemberResidentIds, "memberResidentIds", LookMode.Value);
            Scribe_Values.Look(ref PreferredResidentialAreaId, "preferredResidentialAreaId");
            Scribe_Values.Look(ref PreferredBedId, "preferredBedId");
            Scribe_Values.Look(ref ArrivalState, "arrivalState", HistoricalHouseholdArrivalState.Pending);
            Scribe_Values.Look(ref CreatedGameTick, "createdGameTick", 0);
            Scribe_Values.Look(ref ArrivalCompletedGameTick, "arrivalCompletedGameTick", 0);
            Scribe_Values.Look(ref EstablishedHistoricalDate, "establishedHistoricalDate", 0);
            Scribe_Values.Look(ref SharedMealCount, "vls10SharedMealCount", 0);
            Scribe_Values.Look(ref SharedWalkCount, "vls10SharedWalkCount", 0);
            Scribe_Values.Look(ref SharedRecreationCount, "vls10SharedRecreationCount", 0);
            Scribe_Values.Look(ref SharedRestCount, "vls10SharedRestCount", 0);
            Scribe_Values.Look(ref ReturningHomeTogetherCount, "vls10ReturningHomeTogetherCount", 0);
            Scribe_Values.Look(ref SpouseVisitCount, "vls10SpouseVisitCount", 0);
            Scribe_Values.Look(ref SpouseCareCount, "vls10SpouseCareCount", 0);
            Scribe_Values.Look(ref LastSharedActivityTick, "vls10LastSharedActivityTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                MemberResidentIds = MemberResidentIds ?? new List<string>();
        }
    }

    public sealed class HistoricalVillageArrivalReservation : IExposable
    {
        public string ReservationId;
        public string VillageId;
        public string HouseholdId;
        public string BedId;
        public List<int> ReservedSleepingSlotIndices = new List<int>();
        public int ReservedPopulationCount;
        public int CreatedGameTick;
        public HistoricalHouseholdArrivalState ArrivalState;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ReservationId, "reservationId");
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref HouseholdId, "householdId");
            Scribe_Values.Look(ref BedId, "bedId");
            Scribe_Collections.Look(ref ReservedSleepingSlotIndices, "reservedSleepingSlotIndices", LookMode.Value);
            Scribe_Values.Look(ref ReservedPopulationCount, "reservedPopulationCount", 0);
            Scribe_Values.Look(ref CreatedGameTick, "createdGameTick", 0);
            Scribe_Values.Look(ref ArrivalState, "arrivalState", HistoricalHouseholdArrivalState.Pending);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                ReservedSleepingSlotIndices = ReservedSleepingSlotIndices ?? new List<int>();
        }
    }

    public sealed class SettlementBuildingRecord : IExposable
    {
        public string BuildingId;
        public string ThingDefName;
        public string StuffDefName;
        public int CellIndex = -1;
        public Rot4 Rotation = Rot4.North;
        public int HitPoints;
        public int MaxHitPointsAtCapture;
        public SettlementBuildingState State = SettlementBuildingState.Intact;

        public void ExposeData()
        {
            Scribe_Values.Look(ref BuildingId, "buildingId");
            Scribe_Values.Look(ref ThingDefName, "thingDefName");
            Scribe_Values.Look(ref StuffDefName, "stuffDefName");
            Scribe_Values.Look(ref CellIndex, "cellIndex", -1);
            Scribe_Values.Look(ref Rotation, "rotation", Rot4.North);
            Scribe_Values.Look(ref HitPoints, "hitPoints", 0);
            Scribe_Values.Look(ref MaxHitPointsAtCapture, "maxHitPointsAtCapture", 0);
            Scribe_Values.Look(ref State, "state", SettlementBuildingState.Intact);
        }
    }

    public sealed class SettlementTerrainRecord : IExposable
    {
        public int CellIndex = -1;
        public string OriginalTerrainDefName;
        public string CurrentTerrainDefName;
        public string OriginalRoofDefName;
        public string CurrentRoofDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref CellIndex, "cellIndex", -1);
            Scribe_Values.Look(ref OriginalTerrainDefName, "originalTerrainDefName");
            Scribe_Values.Look(ref CurrentTerrainDefName, "currentTerrainDefName");
            Scribe_Values.Look(ref OriginalRoofDefName, "originalRoofDefName");
            Scribe_Values.Look(ref CurrentRoofDefName, "currentRoofDefName");
        }
    }

    public sealed class SettlementMapSnapshot : IExposable
    {
        public int Version = 1;
        public int CapturedAtTick;
        public int MapWidth;
        public int MapHeight;
        public List<SettlementBuildingRecord> Buildings = new List<SettlementBuildingRecord>();
        public List<SettlementTerrainRecord> TerrainRecords = new List<SettlementTerrainRecord>();
        public List<SettlementResidentSnapshot> Residents = new List<SettlementResidentSnapshot>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref Version, "version", 1);
            Scribe_Values.Look(ref CapturedAtTick, "capturedAtTick", 0);
            Scribe_Values.Look(ref MapWidth, "mapWidth", 0);
            Scribe_Values.Look(ref MapHeight, "mapHeight", 0);
            Scribe_Collections.Look(ref Buildings, "buildings", LookMode.Deep);
            Scribe_Collections.Look(ref TerrainRecords, "terrainRecords", LookMode.Deep);
            Scribe_Collections.Look(ref Residents, "residents", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Buildings = Buildings ?? new List<SettlementBuildingRecord>();
                TerrainRecords = TerrainRecords ?? new List<SettlementTerrainRecord>();
                Residents = Residents ?? new List<SettlementResidentSnapshot>();
            }
        }
    }

    public sealed class SettlementResidentSnapshot : IExposable
    {
        public string ResidentId;
        public int CellIndex = -1;
        public bool Dead;
        public bool Absent;
        public Pawn Pawn;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ResidentId, "residentId");
            Scribe_Values.Look(ref CellIndex, "cellIndex", -1);
            Scribe_Values.Look(ref Dead, "dead", false);
            Scribe_Values.Look(ref Absent, "absent", false);
            Scribe_References.Look(ref Pawn, "pawn");
        }
    }

    public sealed class SettlementRegionRecord : IExposable
    {
        public int MapWidth;
        public int MapHeight;
        public int MinX;
        public int MinZ;
        public int Width;
        public int Height;
        public SettlementRegionShape Shape;
        public List<int> CustomCellIndices = new List<int>();

        public int CellCount
        {
            get
            {
                if (Shape == SettlementRegionShape.Rectangle) return Math.Max(0, Width) * Math.Max(0, Height);
                return CustomCellIndices?.Count ?? 0;
            }
        }

        public bool IsValidForMap(int mapWidth, int mapHeight)
        {
            if (MapWidth != mapWidth || MapHeight != mapHeight || mapWidth <= 0 || mapHeight <= 0
                || MinX < 0 || MinZ < 0 || Width <= 0 || Height <= 0
                || MinX + Width > MapWidth || MinZ + Height > MapHeight) return false;
            if (Shape == SettlementRegionShape.Rectangle) return true;
            if (Shape != SettlementRegionShape.CustomMask || CustomCellIndices == null
                || CustomCellIndices.Count == 0) return false;
            HashSet<int> seen = new HashSet<int>();
            foreach (int index in CustomCellIndices)
            {
                if (index < 0 || index >= MapWidth * MapHeight || !seen.Add(index)) return false;
                int x = index % MapWidth;
                int z = index / MapWidth;
                if (x < MinX || x >= MinX + Width || z < MinZ || z >= MinZ + Height) return false;
            }
            return true;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref MapWidth, "mapWidth", 0);
            Scribe_Values.Look(ref MapHeight, "mapHeight", 0);
            Scribe_Values.Look(ref MinX, "minX", 0);
            Scribe_Values.Look(ref MinZ, "minZ", 0);
            Scribe_Values.Look(ref Width, "width", 0);
            Scribe_Values.Look(ref Height, "height", 0);
            Scribe_Values.Look(ref Shape, "shape", SettlementRegionShape.Rectangle);
            Scribe_Collections.Look(ref CustomCellIndices, "customCellIndices", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                CustomCellIndices = CustomCellIndices ?? new List<int>();
        }
    }

    public sealed class CivilianResidentRecord : IExposable
    {
        public string ResidentId;
        public string SettlementId;
        public string Name;
        public string PawnKindDefName;
        public string RoleDefName;
        public int AppearanceSeed;
        public float BiologicalAge;
        public Gender Gender;
        public string BedFacilityId;
        public int SleepingSlotIndex = -1;
        public string HouseholdId;
        public string HouseholdType;
        public string PartnerResidentId;
        public int NextAllowedFoodSearchTick;
        public int LastFoodConsumptionTick;
        public int AuthorizedFoodThingId = -1;
        public string AuthorizedFoodAreaId;
        public int SpawnCellIndex = -1;
        public int DangerRecoveryUntil;
        public int NextDiseaseCheckTick;
        public int DiseaseRecoveryTick;
        public string CivilianDiseaseDefName;
        public bool Dead;
        public bool Departed;
        public bool ArrivalInProgress;
        public bool HasEverCompletedArrival;
        public string PawnLoadId;
        public string AssignedResidentialAreaId;
        public HistoricalResidentArrivalState ArrivalState;
        public HistoricalResidentHousingState HousingState;
        public int FirstArrivalGameTick;
        public int FirstArrivalHistoricalDate;
        public bool StarvationProtectionInitialized;
        public int NextVillageActivityTick;
        // VLS schedule offsets are saved per resident so reloads do not reshuffle their routine.
        public int MorningOffsetMinutes;
        public int ActivityOffsetMinutes;
        public int GatheringOffsetMinutes;
        public int SleepOffsetMinutes;
        public bool VillageScheduleOffsetsInitialized;
        public int WeatherShelterUntilTick;
        public int NextVillageBoundaryCheckTick;
        // VLS-002 meal session and daily dinner state. A meal has no spawned Thing.
        public int LastCompletedEveningMealDay = -1;
        public string CurrentMealSessionId;
        public VillageMealActivityState CurrentMealState;
        public VillageMealSource CurrentMealSource;
        public VillageMealContext CurrentMealContext;
        public bool CurrentMealNutritionApplied;
        public int CurrentMealDiningCellIndex = -1;
        public string CurrentRefuelSessionId;
        public int CurrentRefuelFacilityThingId = -1;
        public bool CurrentRefuelFuelApplied;
        public int NextVillageFuelEvaluationTick;
        public int VillageFuelFailureUntilTick;
        public int NextVillageMaintenanceEvaluationTick;
        public int VillageMaintenanceFailureUntilTick;
        public int VillageMaintenanceBudgetDay = -1;
        public int VillageMaintenanceTicksToday;
        public int VillageMaintenanceWorkLastTick;
        public string CurrentMaintenanceSessionId;
        public string CurrentMaintenanceType;
        public int CurrentMaintenanceTargetThingId = -1;
        public int CurrentMaintenanceTargetResidentThingId = -1;
        public int CurrentMaintenanceStartedTick;
        public int CurrentMaintenanceHitPointsBefore;
        public int LastVillagePatientVisitTick = -60000;
        // VLS-006 keeps only compact cooldown and variety state on each resident.
        public int NextVillageFacilityEvaluationTick;
        public int VillageFacilityFailureUntilTick;
        public int LastVillageFacilityId = -1;
        public string LastVillageFacilityBehaviorDef;
        public int LastVillageFacilityUseTick = -60000;
        public List<VillageLifestylePreferenceRecord> LifestylePreferences = new List<VillageLifestylePreferenceRecord>();
        public int PreferenceGenerationVersion;
        public int LastVlsMealCompletedTick = -60000;
        public int LastVlsMealDiningCellIndex = -1;
        public string LastVlsSharedMealPartnerId;
        public int LastVlsSharedMealTick = -60000;
        public string LastVlsCompletedLifeActivity;
        public int LastVlsCompletedLifeActivityTick = -60000;
        public int LastVlsCompletedLifeActivityCellIndex = -1;
        public int LastVlsSharedLifeActivityTick = -60000;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ResidentId, "residentId");
            Scribe_Values.Look(ref SettlementId, "settlementId");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref PawnKindDefName, "pawnKindDefName");
            Scribe_Values.Look(ref RoleDefName, "roleDefName");
            Scribe_Values.Look(ref AppearanceSeed, "appearanceSeed", 0);
            Scribe_Values.Look(ref Gender, "gender");
            Scribe_Values.Look(ref BedFacilityId, "bedFacilityId");
            Scribe_Values.Look(ref SleepingSlotIndex, "sleepingSlotIndex", -1);
            Scribe_Values.Look(ref HouseholdId, "householdId");
            Scribe_Values.Look(ref HouseholdType, "householdType");
            Scribe_Values.Look(ref PartnerResidentId, "partnerResidentId");
            Scribe_Values.Look(ref NextAllowedFoodSearchTick, "nextAllowedFoodSearchTick", 0);
            Scribe_Values.Look(ref LastFoodConsumptionTick, "lastFoodConsumptionTick", 0);
            Scribe_Values.Look(ref AuthorizedFoodThingId, "authorizedFoodThingId", -1);
            Scribe_Values.Look(ref AuthorizedFoodAreaId, "authorizedFoodAreaId");
            Scribe_Values.Look(ref SpawnCellIndex, "spawnCellIndex", -1);
            Scribe_Values.Look(ref DangerRecoveryUntil, "dangerRecoveryUntil");
            Scribe_Values.Look(ref NextDiseaseCheckTick, "nextDiseaseCheckTick");
            Scribe_Values.Look(ref DiseaseRecoveryTick, "diseaseRecoveryTick");
            Scribe_Values.Look(ref CivilianDiseaseDefName, "civilianDiseaseDefName");
            Scribe_Values.Look(ref Dead, "dead", false);
            Scribe_Values.Look(ref Departed, "departed", false);
            Scribe_Values.Look(ref ArrivalInProgress, "arrivalInProgress", false);
            Scribe_Values.Look(ref HasEverCompletedArrival, "hasEverCompletedArrival", false);
            Scribe_Values.Look(ref PawnLoadId, "pawnLoadId");
            Scribe_Values.Look(ref AssignedResidentialAreaId, "assignedResidentialAreaId");
            Scribe_Values.Look(ref ArrivalState, "arrivalState", HistoricalResidentArrivalState.Pending);
            Scribe_Values.Look(ref HousingState, "housingState", HistoricalResidentHousingState.TemporarilyUnhoused);
            Scribe_Values.Look(ref FirstArrivalGameTick, "firstArrivalGameTick", 0);
            Scribe_Values.Look(ref FirstArrivalHistoricalDate, "firstArrivalHistoricalDate", 0);
            Scribe_Values.Look(ref StarvationProtectionInitialized, "starvationProtectionInitialized", false);
            Scribe_Values.Look(ref NextVillageActivityTick, "nextVillageActivityTick", 0);
            Scribe_Values.Look(ref MorningOffsetMinutes, "vlsMorningOffsetMinutes", 0);
            Scribe_Values.Look(ref ActivityOffsetMinutes, "vlsActivityOffsetMinutes", 0);
            Scribe_Values.Look(ref GatheringOffsetMinutes, "vlsGatheringOffsetMinutes", 0);
            Scribe_Values.Look(ref SleepOffsetMinutes, "vlsSleepOffsetMinutes", 0);
            Scribe_Values.Look(ref VillageScheduleOffsetsInitialized, "vlsScheduleOffsetsInitialized", false);
            Scribe_Values.Look(ref WeatherShelterUntilTick, "vlsWeatherShelterUntilTick", 0);
            Scribe_Values.Look(ref NextVillageBoundaryCheckTick, "vlsNextBoundaryCheckTick", 0);
            Scribe_Values.Look(ref LastCompletedEveningMealDay, "vlsLastCompletedEveningMealDay", -1);
            Scribe_Values.Look(ref CurrentMealSessionId, "vlsCurrentMealSessionId");
            Scribe_Values.Look(ref CurrentMealState, "vlsCurrentMealState", VillageMealActivityState.None);
            Scribe_Values.Look(ref CurrentMealSource, "vlsCurrentMealSource", VillageMealSource.SelfProvidedVirtualMeal);
            Scribe_Values.Look(ref CurrentMealContext, "vlsCurrentMealContext", VillageMealContext.None);
            Scribe_Values.Look(ref CurrentMealNutritionApplied, "vlsCurrentMealNutritionApplied", false);
            Scribe_Values.Look(ref CurrentMealDiningCellIndex, "vlsCurrentMealDiningCellIndex", -1);
            Scribe_Values.Look(ref CurrentRefuelSessionId, "vlsCurrentRefuelSessionId");
            Scribe_Values.Look(ref CurrentRefuelFacilityThingId, "vlsCurrentRefuelFacilityThingId", -1);
            Scribe_Values.Look(ref CurrentRefuelFuelApplied, "vlsCurrentRefuelFuelApplied", false);
            Scribe_Values.Look(ref NextVillageFuelEvaluationTick, "vlsNextVillageFuelEvaluationTick", 0);
            Scribe_Values.Look(ref VillageFuelFailureUntilTick, "vlsVillageFuelFailureUntilTick", 0);
            Scribe_Values.Look(ref NextVillageMaintenanceEvaluationTick, "vlsNextVillageMaintenanceEvaluationTick", 0);
            Scribe_Values.Look(ref VillageMaintenanceFailureUntilTick, "vlsVillageMaintenanceFailureUntilTick", 0);
            Scribe_Values.Look(ref VillageMaintenanceBudgetDay, "vlsVillageMaintenanceBudgetDay", -1);
            Scribe_Values.Look(ref VillageMaintenanceTicksToday, "vlsVillageMaintenanceTicksToday", 0);
            Scribe_Values.Look(ref VillageMaintenanceWorkLastTick, "vlsVillageMaintenanceWorkLastTick", 0);
            Scribe_Values.Look(ref LastVillagePatientVisitTick, "vlsLastVillagePatientVisitTick", -60000);
            Scribe_Values.Look(ref NextVillageFacilityEvaluationTick, "vlsNextVillageFacilityEvaluationTick", 0);
            Scribe_Values.Look(ref VillageFacilityFailureUntilTick, "vlsVillageFacilityFailureUntilTick", 0);
            Scribe_Values.Look(ref LastVillageFacilityId, "vlsLastVillageFacilityId", -1);
            Scribe_Values.Look(ref LastVillageFacilityBehaviorDef, "vlsLastVillageFacilityBehaviorDef");
            Scribe_Values.Look(ref LastVillageFacilityUseTick, "vlsLastVillageFacilityUseTick", -60000);
            Scribe_Collections.Look(ref LifestylePreferences, "vls10LifestylePreferences", LookMode.Deep);
            Scribe_Values.Look(ref PreferenceGenerationVersion, "vls10PreferenceGenerationVersion", 0);
            Scribe_Values.Look(ref LastVlsMealCompletedTick, "vls10LastMealCompletedTick", -60000);
            Scribe_Values.Look(ref LastVlsMealDiningCellIndex, "vls10LastMealDiningCellIndex", -1);
            Scribe_Values.Look(ref LastVlsSharedMealPartnerId, "vls10LastSharedMealPartnerId");
            Scribe_Values.Look(ref LastVlsSharedMealTick, "vls10LastSharedMealTick", -60000);
            Scribe_Values.Look(ref LastVlsCompletedLifeActivity, "vls10LastCompletedLifeActivity");
            Scribe_Values.Look(ref LastVlsCompletedLifeActivityTick, "vls10LastCompletedLifeActivityTick", -60000);
            Scribe_Values.Look(ref LastVlsCompletedLifeActivityCellIndex, "vls10LastCompletedLifeActivityCellIndex", -1);
            Scribe_Values.Look(ref LastVlsSharedLifeActivityTick, "vls10LastSharedLifeActivityTick", -60000);
            Scribe_Values.Look(ref BiologicalAge, "biologicalAge", 0f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && HasEverCompletedArrival)
            {
                CurrentMaintenanceSessionId = null;
                CurrentMaintenanceType = null;
                CurrentMaintenanceTargetThingId = -1;
                CurrentMaintenanceTargetResidentThingId = -1;
                CurrentMaintenanceStartedTick = 0;
                CurrentMaintenanceHitPointsBefore = 0;
                if (ArrivalState == HistoricalResidentArrivalState.Pending) ArrivalState = HistoricalResidentArrivalState.Arrived;
                if (!string.IsNullOrEmpty(BedFacilityId)) HousingState = HistoricalResidentHousingState.Housed;
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit && string.IsNullOrEmpty(CurrentMealSessionId))
            {
                CurrentMealState = VillageMealActivityState.None;
                CurrentMealContext = VillageMealContext.None;
                CurrentMealDiningCellIndex = -1;
                CurrentMealNutritionApplied = false;
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                LifestylePreferences = LifestylePreferences ?? new List<VillageLifestylePreferenceRecord>();
        }
    }
}
