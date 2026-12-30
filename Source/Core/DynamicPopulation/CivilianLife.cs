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
        public int workHour = 7;
        public int lunchHour = 12;
        public int afternoonWorkHour = 13;
        public int dinnerHour = 17;
        public int leisureHour = 18;
        public int homeHour = 21;
        public int sleepHour = 22;
        public int workDuration = 2500;
        public int combatAlertRadius = 35;
        public int combatEmergencyRadius = 20;
        public int fireAlertRadius = 12;
        public int fireEmergencyRadius = 6;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (wakeHour < 0 || sleepHour > 24 || wakeHour >= workHour || workHour >= lunchHour
                || lunchHour >= afternoonWorkHour || afternoonWorkHour >= dinnerHour
                || dinnerHour >= leisureHour || leisureHour >= homeHour || homeHour >= sleepHour
                || workDuration < 60)
                yield return "Hours must be ascending within 0–24 and workDuration must be at least 60 ticks.";
            if (combatEmergencyRadius < 1 || fireEmergencyRadius < 1
                || combatAlertRadius < combatEmergencyRadius || fireAlertRadius < fireEmergencyRadius)
                yield return "Alert radii must be greater than or equal to positive emergency radii.";
        }
    }

    internal enum CivilianActivity
    {
        Resting, Sleeping, Eating, Farming, Crafting, Cooking, DrawingWater,
        Walking, Socializing, Playing, SickRest, Sheltering, ReturningHome
    }

    internal enum CivilianDanger { Safe, Alert, Emergency }

    internal static class CivilianLife
    {
        private static readonly ConditionalWeakTable<Map, DangerCache> cache = new ConditionalWeakTable<Map, DangerCache>();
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

        internal static string Describe(Pawn pawn)
        {
            Job job = pawn.CurJob;
            string disease = CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record)
                && record.CivilianDiseaseDefName != null
                    ? "\n健康状态：" + (DefDatabase<HediffDef>.GetNamedSilentFail(record.CivilianDiseaseDefName)?.label ?? "身体不适") : "";
            return disease + (job?.GetCachedDriver(pawn) is JobDriver_CivilianActivity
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
            var settings = RimHistoryMod.CurrentSettings;
            CivilianDanger danger = DangerAt(map, pawn.Position);
            if (danger == CivilianDanger.Emergency) MarkEmergency(pawn);
            if (danger == CivilianDanger.Emergency
                || (settings?.EnableCivilianDangerResponse != false && now < resident.DangerRecoveryUntil))
                return Shelter(pawn);

            if (HealthAIUtility.ShouldSeekMedicalRest(pawn)) return AtBed(pawn, CivilianActivity.SickRest, 1200);
            if (resident.CivilianDiseaseDefName != null) return AtBed(pawn, CivilianActivity.SickRest, 1200);
            Job foodJob = VillageFoodSupplyService.TryCreateIngestJob(pawn, resident);
            if (foodJob != null) return foodJob;
            if (pawn.needs?.rest?.CurLevelPercentage < 0.18f) return AtBed(pawn, CivilianActivity.Sleeping, 1500);

            if (!CivilianResidentIdentity.IsInsideOwnSettlement(pawn, pawn.Position))
                return Near(pawn, CivilianActivity.ReturningHome, 180);
            if (settings?.EnableCivilianDailyLife == false)
                return Make(CivilianActivity.Resting, pawn.Position, 300);

            var schedule = Schedule;
            if (schedule == null) return Make(CivilianActivity.Resting, pawn.Position, 300);
            float hour = (GenLocalDate.HourFloat(map) + 24f + ((int)((uint)resident.AppearanceSeed % 61) - 30) / 60f) % 24f;
            if (hour < schedule.wakeHour || hour >= schedule.sleepHour) return AtBed(pawn, CivilianActivity.Sleeping, 1500);
            if (hour < schedule.workHour || (hour >= schedule.lunchHour && hour < schedule.afternoonWorkHour)
                || (hour >= schedule.dinnerHour && hour < schedule.leisureHour))
                return Make(CivilianActivity.Resting, pawn.Position, 360);
            if (hour >= schedule.homeHour) return AtBed(pawn, CivilianActivity.Resting, 600);

            string role = CivilianResidentGenerator.GetResidentRole(pawn)?.activityProfile;
            bool leisure = hour >= schedule.leisureHour;
            bool poorWeather = settings?.EnableCivilianWeatherBehavior != false
                && (map.weatherManager.RainRate > 0.1f || map.weatherManager.SnowRate > 0.1f
                    || pawn.AmbientTemperature < -10f || pawn.AmbientTemperature > 36f);
            if (danger == CivilianDanger.Alert || poorWeather) return AtBed(pawn, CivilianActivity.Resting, 600);
            if (resident.NextVillageActivityTick <= 0)
                resident.NextVillageActivityTick = now + (int)((uint)resident.AppearanceSeed % 1100);
            if (now < resident.NextVillageActivityTick)
                return Near(pawn, CivilianActivity.Resting, 360);
            if (leisure)
            {
                Job chess = TryCreatePublicChessJob(pawn, resident);
                if (chess != null)
                {
                    resident.NextVillageActivityTick = now + 4000 + (int)((uint)resident.AppearanceSeed % 900);
                    return chess;
                }
            }
            if (role == "Child") return AtVillageActivity(pawn, resident, "Public", CivilianActivity.Playing, 540)
                ?? AtFacility(pawn, CivilianActivity.Playing, SettlementFacilityType.RecreationSpot, 540)
                ?? Near(pawn, CivilianActivity.Playing, 420);
            if (role == "Elder" && !leisure)
                return AtFacility(pawn, CivilianActivity.Resting, SettlementFacilityType.RestSpot, 800)
                    ?? AtBed(pawn, CivilianActivity.Resting, 600);
            if (!leisure)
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

            if ((leisure || role != "Child") && Rand.Chance(leisure ? 0.58f : 0.28f))
            {
                Job publicActivity = AtVillageActivity(pawn, resident, "Public",
                    leisure ? CivilianActivity.Socializing : CivilianActivity.Walking, leisure ? 600 : 360);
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
                    ?? Near(pawn, CivilianActivity.Walking, 420);
            resident.NextVillageActivityTick = now + Rand.RangeInclusive(650, 1800)
                + (int)((uint)resident.AppearanceSeed % 500);
            return Near(pawn, CivilianActivity.Walking, 420);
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
                ?? VillageActivityCoordinator.TryCreateJob(pawn, "TemporaryRest", activity, duration)
                ?? Near(pawn, activity, duration);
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
            if (thing is Building_Bed bed && (activity == CivilianActivity.Sleeping || activity == CivilianActivity.SickRest))
            {
                int slotIndex = CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                    ? Math.Max(0, Math.Min(resident.SleepingSlotIndex, bed.SleepingSlotsCount - 1)) : 0;
                cell = bed.GetSleepingSlotPos(slotIndex);
            }
            if (!CivilianResidentIdentity.IsInsideOwnSettlement(pawn, cell)
                || !SafeToUse(pawn, cell) || !pawn.CanReserve(cell)) return null;
            return Make(activity, cell, duration, thing);
        }

        private static Job Near(Pawn pawn, CivilianActivity activity, int duration)
        {
            Map map = pawn.Map;
            IntVec3 center = pawn.Position;
            if (!CivilianResidentIdentity.IsInsideOwnSettlement(pawn, center))
                center = map.GetComponent<MapComponent_ProtectedSettlement>()?.ProtectedArea?.Bounds.CenterCell ?? center;
            for (int i = 0; i < 12; i++)
            {
                IntVec3 cell = center + new IntVec3(Rand.RangeInclusive(-5, 5), 0, Rand.RangeInclusive(-5, 5));
                if (CivilianResidentIdentity.IsInsideOwnSettlement(pawn, cell) && SafeToUse(pawn, cell)
                    && pawn.CanReserve(cell))
                    return Make(activity, cell, duration);
            }
            // A harmless idle/rest job can stay on the pawn's own cell without a
            // reservation. Never send two residents to the same fallback cell and
            // then ask both jobs to reserve it.
            if (CivilianResidentIdentity.IsInsideOwnSettlement(pawn, pawn.Position) && SafeToUse(pawn, pawn.Position))
                return Make(activity, pawn.Position, duration);
            return Make(activity, pawn.Position, duration);
        }

        private static Job Shelter(Pawn pawn)
        {
            Job home = AtBed(pawn, CivilianActivity.Sheltering, 240);
            if (home.targetA.Cell != pawn.Position && DangerAt(pawn.Map, home.targetA.Cell) == CivilianDanger.Safe)
                return home;
            if (DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Safe)
                return Make(CivilianActivity.Sheltering, pawn.Position, 240);
            for (int i = 0; i < 24; i++)
            {
                IntVec3 cell = pawn.Position + new IntVec3(Rand.RangeInclusive(-30, 30), 0, Rand.RangeInclusive(-30, 30));
                if (SafeToUse(pawn, cell) && DangerAt(pawn.Map, cell) == CivilianDanger.Safe && pawn.CanReserve(cell))
                    return Make(CivilianActivity.Sheltering, cell, 240);
            }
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
            VillageFoodSupplyService.ClearStaleClaim(___pawn, record);
            if (HistoricalCinematicManager.IsControlled(___pawn)
                || HistoricalCeremonySeatingService.IsControlled(___pawn)) return true;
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
            __result = new ThinkResult(CivilianLife.Choose(___pawn, record), null);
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
            if (HistoricalCeremonySeatingService.IsControlled(___pawn)) return;
            if (___pawn.CurJob?.GetCachedDriver(___pawn) is JobDriver_CivilianActivity
                && ___pawn.CurJob.count == (int)CivilianActivity.Eating)
            {
                __instance.EndCurrentJob(JobCondition.InterruptForced);
                return;
            }
            VillageFoodSupplyService.ClearStaleClaim(___pawn, resident);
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
