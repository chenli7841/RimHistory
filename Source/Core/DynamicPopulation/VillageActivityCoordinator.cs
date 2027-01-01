using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>Low-frequency activity-area selection. A resident's current activity job is its temporary slot reservation.</summary>
    internal static class VillageActivityCoordinator
    {
        public static Job TryCreateCommunalGatheringJob(Pawn pawn, CivilianResidentRecord resident, int duration)
        {
            if (pawn?.Spawned != true || resident == null) return null;
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            if (project == null || project.VillageId != resident.SettlementId) return null;
            List<IntVec3> hall = HistoricalVillageBlueprintService.GetAreas(project, pawn.Map, "CommunalHall")
                .Where(cell => cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                    && pawn.Map.roofGrid.Roofed(cell)
                    && (!project.StandardBlueprintRegistered || HistoricalVillageBlueprintService.IsActivityCell(pawn.Map, project, cell)))
                .Distinct().ToList();
            if (hall.Count == 0) return null;
            HashSet<IntVec3> reservedCells = new HashSet<IntVec3>(CivilianResidentGenerator
                .GetSpawnedResidents(pawn.Map, project.VillageId)
                .Where(other => other != pawn && other.CurJob?.GetCachedDriver(other) is JobDriver_CivilianActivity)
                .Select(other => other.CurJob.targetA.Cell));
            return MakeJob(pawn, hall, reservedCells, new HashSet<IntVec3>(), hall.Count, 5,
                CivilianActivity.Socializing, duration);
        }

        public static Job TryCreateJob(Pawn pawn, string type, CivilianActivity activity, int duration)
        {
            if (pawn?.Spawned != true || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident))
                return null;
            VillageConstructionProject project = VillageConstructionService.GetProject(pawn.Map);
            if (project == null || project.VillageId != resident.SettlementId) return null;
            CivilianSettlementState state = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()?.GetByTile((int)pawn.Map.Tile);
            if (state == null) return null;

            HashSet<IntVec3> reservedCells = new HashSet<IntVec3>(CivilianResidentGenerator
                .GetSpawnedResidents(pawn.Map, project.VillageId)
                .Where(other => other != pawn && other.CurJob?.GetCachedDriver(other) is JobDriver_CivilianActivity)
                .Select(other => other.CurJob.targetA.Cell));
            HashSet<IntVec3> reservedRegion = new HashSet<IntVec3>(project.MapCells(pawn.Map, project.ReservedCells));
            foreach (VillageActivityArea area in project.GetActivityAreas(type)
                .OrderBy(candidate => candidate.Cells.Count(cell => cell >= 0)))
            {
                List<IntVec3> cells = project.MapCells(pawn.Map, area.Cells).Where(cell =>
                    !project.StandardBlueprintRegistered || HistoricalVillageBlueprintService.IsActivityCell(pawn.Map, project, cell))
                    .Distinct().ToList();
                int occupiedCount = cells.Count(reservedCells.Contains);
                if (occupiedCount >= area.Capacity) continue;
                Job areaJob = MakeJob(pawn, cells, reservedCells, reservedRegion, area.Capacity,
                    TypeCode(type), activity, duration);
                if (areaJob != null) return areaJob;
            }
            if (type == "Public" && !(project.ActivityAreas ?? new List<VillageActivityArea>()).Any(area => area?.Type == "Public"))
            {
                List<IntVec3> publicCells = project.MapCells(pawn.Map, project.PublicSpaceCells).Where(cell =>
                    !project.StandardBlueprintRegistered || HistoricalVillageBlueprintService.IsActivityCell(pawn.Map, project, cell))
                    .Distinct().ToList();
                if (publicCells.Count(reservedCells.Contains) < 4)
                {
                    Job publicJob = MakeJob(pawn, publicCells, reservedCells, reservedRegion, 4, 3, activity, duration);
                    if (publicJob != null) return publicJob;
                }
            }
            return null;
        }

        private static Job MakeJob(Pawn pawn, List<IntVec3> cells, HashSet<IntVec3> reservedCells,
            HashSet<IntVec3> reservedRegion, int capacity, int typeCode, CivilianActivity activity, int duration)
        {
            if (cells.Count(reservedCells.Contains) >= capacity) return null;
            IEnumerable<IntVec3> candidates = cells.Where(cell => !reservedCells.Contains(cell) && !reservedRegion.Contains(cell)
                    && cell.InBounds(pawn.Map) && cell.Standable(pawn.Map)
                    && SettlementRegionService.IsProtectedCell(pawn.Map, cell) && !IsDoorApproach(pawn.Map, cell)
                    && !pawn.Map.thingGrid.ThingsListAtFast(cell).Any(thing => thing.def == ThingDefOf.Fire)
                    && CivilianLife.DangerAt(pawn.Map, cell) != CivilianDanger.Emergency
                    && pawn.CanReserve(cell))
                .OrderBy(cell => cell.DistanceToSquared(pawn.Position));
            IntVec3 target = IntVec3.Invalid;
            foreach (IntVec3 candidate in candidates)
                if (pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some)) { target = candidate; break; }
            if (!target.IsValid) return null;
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HRW_CivilianActivity"), target);
            job.count = (int)activity;
            job.expiryInterval = duration + 1800;
            job.countQueue = new List<int> { System.Math.Max(60, duration), typeCode };
            return job;
        }

        public static bool IsAreaTargetActive(Map map, VillageConstructionProject project, int typeCode, IntVec3 cell)
        {
            string type = typeCode == 1 ? "Farm" : typeCode == 2 ? "Workshop" : typeCode == 3 ? "Public"
                : typeCode == 4 ? "TemporaryRest" : typeCode == 5 ? "CommunalHall" : null;
            if (type == null || map == null || project == null) return false;
            if (project.StandardBlueprintRegistered && !HistoricalVillageBlueprintService.IsActivityCell(map, project, cell)) return false;
            if (type == "CommunalHall") return HistoricalVillageBlueprintService.IsCellInArea(project, map, cell, "CommunalHall");
            if (type == "Public" && !(project.ActivityAreas ?? new List<VillageActivityArea>()).Any(area => area?.Type == "Public"))
                return project.MapCells(map, project.PublicSpaceCells).Contains(cell);
            return project.GetActivityAreas(type).Any(area => project.MapCells(map, area.Cells).Contains(cell));
        }

        private static int TypeCode(string type) => type == "Farm" ? 1 : type == "Workshop" ? 2
            : type == "Public" ? 3 : type == "TemporaryRest" ? 4 : 0;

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

        public static string Describe(Map map, VillageConstructionProject project)
        {
            if (map == null || project == null) return "活动区 0";
            int enabled = project.ActivityAreas?.Count(area => area?.Enabled == true && area.Cells?.Count > 0) ?? 0;
            int reachable = project.ActivityAreas?.Count(area => area?.Enabled == true && area.Cells?.Count > 0
                && project.MapCells(map, area.Cells).Any(cell => cell.Standable(map))) ?? 0;
            return "活动区 " + reachable + "/" + enabled + " 可用";
        }
    }
}
