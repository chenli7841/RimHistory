using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageMealSource { SelfProvidedVirtualMeal, PlayerProvidedRealFood, HistoricalEventFood, EmergencyAbstractRation }
    public enum VillageMealContext { None, DailyNeed, EveningGathering, NightEmergency, EmergencyFallback }
    public enum VillageMealActivityState { None, SeekingMeal, CollectingRealFood, SeekingDiningSeat, WalkingToDiningSeat, Seated, Eating, Completed, Interrupted }

    public sealed class VillageMealEventArgs : EventArgs
    {
        public Pawn Pawn { get; internal set; }
        public string ResidentId { get; internal set; }
        public string VillageId { get; internal set; }
        public string HouseholdId { get; internal set; }
        public string SessionId { get; internal set; }
        public VillageMealSource Source { get; internal set; }
        public VillageMealContext Context { get; internal set; }
        public string FoodDefName { get; internal set; }
        public int ConsumedUnits { get; internal set; }
        public float Nutrition { get; internal set; }
        public FoodPreferability? Quality { get; internal set; }
        public int Tick { get; internal set; }
        public int DiningCellIndex { get; internal set; }
    }

    /// <summary>
    /// Resident-only meal scheduling. Virtual meals never create a Thing and apply nutrition only
    /// after the resident has reached a legal dining cell and completed its meal toil.
    /// </summary>
    public static class VillageMealService
    {
        public static event EventHandler<VillageMealEventArgs> MealCompleted;
        public static event Action<Pawn, string, VillageMealActivityState> MealActivityChanged;
        private static int nextSession;

        public static Job TryCreateJob(VillageLifeContext context)
        {
            Pawn pawn = context?.Pawn;
            CivilianResidentRecord resident = context?.Resident;
            if (!IsEligible(pawn, resident, context.Project) || pawn.needs?.food == null) return null;
            VillageFoodSupplyDef config = VillageFoodSupplyService.ConfigurationFor(resident.SettlementId);
            if (config == null) return null;
            int day = CurrentLocalDay(pawn.Map);
            bool dinnerWindow = context.Phase == VillageLifePhase.EveningGathering;
            bool dinnerDue = dinnerWindow && resident.LastCompletedEveningMealDay != day;
            float food = pawn.needs.food.CurLevelPercentage;
            int threshold;
            VillageMealContext mealContext;
            if (dinnerDue)
            {
                threshold = config.eveningRealFoodThresholdPercent;
                mealContext = VillageMealContext.EveningGathering;
            }
            else if (context.Phase == VillageLifePhase.NightSleep)
            {
                threshold = config.nighttimeVirtualMealThresholdPercent;
                mealContext = VillageMealContext.NightEmergency;
                if (food > threshold / 100f) return null;
            }
            else
            {
                threshold = config.daytimeVirtualMealThresholdPercent;
                mealContext = VillageMealContext.DailyNeed;
                if (food > threshold / 100f) return null;
            }

            if (dinnerDue && food >= 0.98f)
            {
                return CreateVirtualMeal(pawn, resident, config, mealContext, true, day);
            }

            Job realFoodJob = VillageFoodSupplyService.TryCreateIngestJob(pawn, resident, threshold);
            if (realFoodJob != null)
            {
                BeginSession(resident, VillageMealSource.PlayerProvidedRealFood, mealContext, -1);
                resident.CurrentMealState = VillageMealActivityState.CollectingRealFood;
                return realFoodJob;
            }

            if (!dinnerDue && food > threshold / 100f) return null;
            if (!dinnerDue && Find.TickManager.TicksGame < resident.NextAllowedFoodSearchTick
                && food > config.nighttimeVirtualMealThresholdPercent / 100f) return null;
            return CreateVirtualMeal(pawn, resident, config, mealContext,
                dinnerDue && food >= 0.98f, day);
        }

        private static bool IsEligible(Pawn pawn, CivilianResidentRecord resident, VillageConstructionProject project)
        {
            return pawn != null && pawn.Spawned && pawn.Map != null && !pawn.Map.Disposed
                && !pawn.Dead && !pawn.Downed && pawn.CarriedBy == null && resident != null
                && resident.HasEverCompletedArrival && !resident.ArrivalInProgress
                && !string.IsNullOrWhiteSpace(resident.ResidentId)
                && !string.IsNullOrWhiteSpace(resident.SettlementId)
                && project != null && project.Enabled && project.VillageId == resident.SettlementId
                && !HistoricalCinematicManager.IsControlled(pawn)
                && !HistoricalCeremonySeatingService.IsControlled(pawn)
                && !HealthAIUtility.ShouldSeekMedicalRest(pawn)
                && resident.CivilianDiseaseDefName == null && pawn.RaceProps?.Humanlike == true;
        }

        private static Job CreateVirtualMeal(Pawn pawn, CivilianResidentRecord resident,
            VillageFoodSupplyDef config, VillageMealContext mealContext, bool smallMeal, int day)
        {
            IntVec3 diningCell;
            bool hasDiningSpot = TryFindDiningCell(pawn, out diningCell);
            if (!hasDiningSpot)
            {
                VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
                List<IntVec3> hall = HistoricalVillageBlueprintService.GetAreas(project, pawn.Map, "DiningArea");
                List<IntVec3> safeDiningCells = hall.Where(cell => cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                        && CivilianLife.SafeToUse(pawn, cell)
                        && pawn.CanReserveAndReach(cell, PathEndMode.OnCell, Danger.Some))
                    .OrderBy(cell => cell.DistanceToSquared(pawn.Position)).ToList();
                if (safeDiningCells.Count > 0) diningCell = safeDiningCells[0];
                else
                {
                    List<IntVec3> nearbyCells = GenRadial.RadialCellsAround(pawn.Position, 8f, true)
                        .Where(cell => cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                            && CivilianLife.SafeToUse(pawn, cell)
                            && pawn.CanReserveAndReach(cell, PathEndMode.OnCell, Danger.Some))
                        .OrderBy(cell => cell.DistanceToSquared(pawn.Position)).ToList();
                    if (nearbyCells.Count == 0)
                    {
                        resident.NextAllowedFoodSearchTick = Find.TickManager.TicksGame + config.mealSearchCooldownTicks;
                        return null;
                    }
                    diningCell = nearbyCells[0];
                }
            }

            // A destination can become occupied or reserved between candidate selection and
            // job creation. Do not create a virtual-meal job that will fail its start-time
            // reservation and produce a noisy StartJob warning.
            if (!pawn.CanReserveAndReach(diningCell, PathEndMode.OnCell, Danger.Some))
            {
                resident.NextAllowedFoodSearchTick = Find.TickManager.TicksGame + config.mealSearchCooldownTicks;
                return null;
            }

            BeginSession(resident, VillageMealSource.SelfProvidedVirtualMeal, mealContext,
                pawn.Map.cellIndices.CellToIndex(diningCell));
            resident.CurrentMealState = pawn.Position == diningCell
                ? VillageMealActivityState.SeekingDiningSeat : VillageMealActivityState.WalkingToDiningSeat;
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HRW_VillageVirtualMeal"), diningCell);
            job.count = Math.Max(60, config.virtualMealDurationTicks);
            job.playerForced = false;
            job.expiryInterval = config.virtualMealDurationTicks + 1200;
            // Persisted queue metadata carries the scheduled day and visual-only flag.
            job.countQueue = new List<int> { day, smallMeal ? 1 : 0 };
            return job;
        }

        private static void BeginSession(CivilianResidentRecord resident, VillageMealSource source,
            VillageMealContext context, int diningCellIndex)
        {
            resident.CurrentMealSessionId = (resident.ResidentId ?? "resident") + ":meal:" +
                (Find.TickManager?.TicksGame ?? 0) + ":" + (++nextSession);
            resident.CurrentMealSource = source;
            resident.CurrentMealContext = context;
            resident.CurrentMealState = VillageMealActivityState.SeekingMeal;
            resident.CurrentMealNutritionApplied = false;
            resident.CurrentMealDiningCellIndex = diningCellIndex;
        }

        public static bool TryFindDiningCell(Pawn pawn, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (pawn?.Map == null) return false;
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || project == null || project.VillageId != resident.SettlementId) return false;

            List<IntVec3> areaCells = HistoricalVillageBlueprintService.GetAreas(project, pawn.Map, "DiningArea");
            if (areaCells.Count == 0) return false;
            var area = new HashSet<IntVec3>(areaCells);
            var candidates = new List<IntVec3>();
            foreach (IntVec3 seatCell in areaCells)
            {
                if (!seatCell.InBounds(pawn.Map) || !seatCell.Standable(pawn.Map)
                    || !CivilianLife.SafeToUse(pawn, seatCell)) continue;
                Building seat = seatCell.GetEdifice(pawn.Map);
                if (seat?.def?.building?.isSittable != true || pawn.Map.thingGrid.ThingsListAtFast(seatCell).OfType<Pawn>().Any(other => other != pawn)) continue;
                bool nearRealTable = false;
                foreach (IntVec3 tableCell in GenAdj.CellsAdjacent8Way(seat))
                {
                    if (!tableCell.InBounds(pawn.Map)) continue;
                    Building table = tableCell.GetEdifice(pawn.Map);
                    if (table?.def?.building?.isMealSource == true &&
                        (area.Contains(tableCell) || table.OccupiedRect().Cells.Any(area.Contains)))
                    {
                        nearRealTable = true;
                        break;
                    }
                }
                if (nearRealTable && pawn.CanReserveAndReach(seatCell, PathEndMode.OnCell, Danger.Some))
                    candidates.Add(seatCell);
            }
            if (candidates.Count == 0) return false;
            int savedIndex = resident?.CurrentMealDiningCellIndex ?? -1;
            if (savedIndex >= 0)
            {
                IntVec3 saved = pawn.Map.cellIndices.IndexToCell(savedIndex);
                if (candidates.Contains(saved)) { cell = saved; return true; }
            }
            if (HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord residentRecord))
            {
                Pawn spouse = CivilianResidentGenerator.GetSpawnedResidents(pawn.Map, residentRecord.SettlementId).FirstOrDefault(other =>
                    other != pawn && VillageLifestylePreferenceService.IsActualRegisteredSpouse(pawn, other, out _, out _)
                    && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(other, out CivilianResidentRecord partnerRecord)
                    && partnerRecord.CurrentMealDiningCellIndex >= 0
                    && partnerRecord.CurrentMealState != VillageMealActivityState.None);
                if (spouse != null && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(spouse, out CivilianResidentRecord spouseRecord))
                {
                    IntVec3 spouseSeat = pawn.Map.cellIndices.IndexToCell(spouseRecord.CurrentMealDiningCellIndex);
                    IntVec3 nearbySeat = candidates.Where(candidate => candidate.DistanceTo(spouseSeat) <= 2
                            && ShareDiningTable(pawn.Map, candidate, spouseSeat))
                        .OrderBy(candidate => candidate.DistanceToSquared(spouseSeat)).FirstOrDefault();
                    if (nearbySeat.IsValid && candidates.Contains(nearbySeat)) { cell = nearbySeat; return true; }
                }
            }
            cell = candidates.OrderBy(candidate => candidate.DistanceToSquared(pawn.Position))
                .ThenBy(candidate => pawn.Map.cellIndices.CellToIndex(candidate)).First();
            return true;
        }

        internal static bool ShareDiningTable(Map map, IntVec3 firstSeat, IntVec3 secondSeat)
        {
            if (map == null || !firstSeat.InBounds(map) || !secondSeat.InBounds(map)) return false;
            Building firstChair = firstSeat.GetEdifice(map);
            Building secondChair = secondSeat.GetEdifice(map);
            if (firstChair?.def?.building?.isSittable != true || secondChair?.def?.building?.isSittable != true) return false;
            List<Building> firstTables = GenAdj.CellsAdjacent8Way(firstChair).Where(cell => cell.InBounds(map))
                .Select(cell => cell.GetEdifice(map)).Where(thing => thing?.def?.building?.isMealSource == true).ToList();
            return GenAdj.CellsAdjacent8Way(secondChair).Where(cell => cell.InBounds(map))
                .Select(cell => cell.GetEdifice(map)).Any(table => table?.def?.building?.isMealSource == true && firstTables.Contains(table));
        }

        public static bool IsActiveMealSession(Pawn pawn) =>
            CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
            && !string.IsNullOrEmpty(resident.CurrentMealSessionId)
            && resident.CurrentMealContext != VillageMealContext.None;

        internal static void PublishActivity(Pawn pawn, CivilianResidentRecord resident, VillageMealActivityState state)
        {
            if (resident == null) return;
            resident.CurrentMealState = state;
            try { MealActivityChanged?.Invoke(pawn, resident.ResidentId, state); }
            catch (Exception exception) { Log.Warning("[RimHistory][VLS] Meal-activity listener failed: " + exception.GetBaseException().Message); }
        }

        internal static void CancelVirtualMeal(CivilianResidentRecord resident) => ResetSession(resident);
        internal static void CancelMealSession(CivilianResidentRecord resident) => ResetSession(resident);

        public static void ClearStaleSession(Pawn pawn, CivilianResidentRecord resident)
        {
            if (resident == null || string.IsNullOrEmpty(resident.CurrentMealSessionId)) return;
            JobDef virtualMeal = DefDatabase<JobDef>.GetNamedSilentFail("HRW_VillageVirtualMeal");
            if (pawn?.CurJob?.def == JobDefOf.Ingest || pawn?.CurJob?.def == virtualMeal) return;
            if (resident.CurrentMealState == VillageMealActivityState.Completed) return;
            resident.CurrentMealState = VillageMealActivityState.Interrupted;
            ResetSession(resident);
        }

        internal static void OnRealFoodConsumed(Pawn pawn, CivilianResidentRecord resident,
            string foodDefName, int units, float nutrition)
        {
            if (pawn == null || resident == null || string.IsNullOrEmpty(resident.CurrentMealSessionId)
                || resident.CurrentMealSource != VillageMealSource.PlayerProvidedRealFood) return;
            string session = resident.CurrentMealSessionId;
            VillageMealContext context = resident.CurrentMealContext;
            VillageMealEventArgs args = MakeEvent(pawn, resident, session,
                VillageMealSource.PlayerProvidedRealFood, context, foodDefName, units, nutrition);
            resident.CurrentMealState = VillageMealActivityState.Eating;
            resident.CurrentMealNutritionApplied = true;
            Raise(args);
        }

        internal static void CompleteRealMeal(Pawn pawn, CivilianResidentRecord resident)
        {
            if (resident == null || string.IsNullOrEmpty(resident.CurrentMealSessionId)
                || resident.CurrentMealSource != VillageMealSource.PlayerProvidedRealFood) return;
            if (resident.CurrentMealContext == VillageMealContext.EveningGathering
                && resident.CurrentMealNutritionApplied)
                resident.LastCompletedEveningMealDay = CurrentLocalDay(pawn?.Map);
            resident.CurrentMealState = VillageMealActivityState.Completed;
            ResetSession(resident);
        }

        internal static void CompleteVirtualMeal(Pawn pawn, bool applyNutrition)
        {
            if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || string.IsNullOrEmpty(resident.CurrentMealSessionId)
                || resident.CurrentMealSource != VillageMealSource.SelfProvidedVirtualMeal) return;
            string session = resident.CurrentMealSessionId;
            VillageMealContext context = resident.CurrentMealContext;
            float nutrition = 0f;
            if (applyNutrition && !resident.CurrentMealNutritionApplied && pawn.needs?.food != null)
            {
                ThingDef simpleMeal = DefDatabase<ThingDef>.GetNamedSilentFail("MealSimple");
                if (simpleMeal?.ingestible != null)
                {
                    VillageFoodSupplyDef config = VillageFoodSupplyService.ConfigurationFor(resident.SettlementId);
                    float fraction = resident.CurrentMealContext == VillageMealContext.EveningGathering
                        && pawn.needs.food.CurLevelPercentage >= 0.90f
                        ? config?.smallEveningMealNutritionFraction ?? 0.15f : 1f;
                    Thing simpleMealSample = ThingMaker.MakeThing(simpleMeal);
                    try { nutrition = Math.Max(0f, FoodUtility.NutritionForEater(pawn, simpleMealSample) * fraction); }
                    finally { simpleMealSample.Destroy(DestroyMode.Vanish); }
                    float before = pawn.needs.food.CurLevel;
                    pawn.needs.food.CurLevel = Math.Min(pawn.needs.food.MaxLevel, before + nutrition);
                    nutrition = Math.Max(0f, pawn.needs.food.CurLevel - before);
                    resident.CurrentMealNutritionApplied = true;
                }
            }
            if (context == VillageMealContext.EveningGathering)
                resident.LastCompletedEveningMealDay = CurrentLocalDay(pawn.Map);
            resident.CurrentMealState = VillageMealActivityState.Completed;
            Raise(MakeEvent(pawn, resident, session, VillageMealSource.SelfProvidedVirtualMeal,
                context, "MealSimple", 0, nutrition));
            ResetSession(resident);
        }

        private static VillageMealEventArgs MakeEvent(Pawn pawn, CivilianResidentRecord resident,
            string session, VillageMealSource source, VillageMealContext context, string food,
            int units, float nutrition)
        {
            ThingDef foodDef = DefDatabase<ThingDef>.GetNamedSilentFail(food);
            return new VillageMealEventArgs { Pawn = pawn, ResidentId = resident.ResidentId,
                VillageId = resident.SettlementId, HouseholdId = resident.HouseholdId, SessionId = session, Source = source,
                Context = context, FoodDefName = food, ConsumedUnits = units, Nutrition = nutrition,
                Quality = foodDef?.ingestible?.preferability, Tick = Find.TickManager?.TicksGame ?? 0,
                DiningCellIndex = resident.CurrentMealDiningCellIndex };
        }

        private static void Raise(VillageMealEventArgs args)
        {
            try { MealCompleted?.Invoke(null, args); }
            catch (Exception exception) { Log.Warning("[RimHistory][VLS] Meal-event listener failed: " + exception.GetBaseException().Message); }
        }

        private static int CurrentLocalDay(Map map) => map == null ? (Find.TickManager?.TicksGame ?? 0) / 60000
            : GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map);

        private static void ResetSession(CivilianResidentRecord resident)
        {
            resident.CurrentMealSessionId = null;
            resident.CurrentMealContext = VillageMealContext.None;
            resident.CurrentMealState = VillageMealActivityState.None;
            resident.CurrentMealNutritionApplied = false;
            resident.CurrentMealDiningCellIndex = -1;
        }
    }

    public sealed class JobDriver_VillageVirtualMeal : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, false);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.Downed || pawn.Dead || !job.targetA.Cell.InBounds(pawn.Map)
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out _)
                || HistoricalCinematicManager.IsControlled(pawn)
                || HistoricalCeremonySeatingService.IsControlled(pawn));
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            Toil meal = Toils_General.Wait(Math.Max(60, job.count));
            meal.AddPreInitAction(() =>
            {
                if (!CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)) return;
                resident.CurrentMealState = VillageMealActivityState.Eating;
                VillageMealService.PublishActivity(pawn, resident, VillageMealActivityState.Eating);
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "自备简餐", UnityEngine.Color.white);
            });
            bool visualOnly = job.countQueue != null && job.countQueue.Count > 1 && job.countQueue[1] == 1;
            meal.AddFinishAction(() => VillageMealService.CompleteVirtualMeal(pawn, !visualOnly));
            yield return meal;
        }

    }

    [HarmonyPatch(typeof(JobDriver), "Cleanup", new Type[] { typeof(JobCondition) })]
    internal static class VillageMealJobCleanupPatch
    {
        private static void Prefix(JobDriver __instance, JobCondition condition)
        {
            if (__instance?.pawn == null
                || !CivilianResidentIdentity.TryGetResidentRecord(__instance.pawn, out CivilianResidentRecord resident)
                || string.IsNullOrEmpty(resident.CurrentMealSessionId)) return;
            bool isVirtualMeal = __instance is JobDriver_VillageVirtualMeal;
            bool isRealIngest = __instance.job?.def == JobDefOf.Ingest;
            if ((!isVirtualMeal && !isRealIngest) || resident.CurrentMealState == VillageMealActivityState.Completed) return;
            if (isRealIngest && condition == JobCondition.Succeeded)
            {
                VillageMealService.CompleteRealMeal(__instance.pawn, resident);
                return;
            }
            resident.CurrentMealState = VillageMealActivityState.Interrupted;
            VillageMealService.CancelMealSession(resident);
        }
    }
}
