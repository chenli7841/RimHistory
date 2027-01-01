using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Serializable targets for a ceremony layout. Marker-derived data is rebuilt when the map changes.</summary>
    public sealed class HistoricalCeremonyFormationSlot : IExposable
    {
        public string slotId;
        public string roleGroupId;
        public Pawn pawn;
        public IntVec3 targetCell = IntVec3.Invalid;
        public int assignedTick = -1;
        public string state;
        public string failureReason;

        public void ExposeData()
        {
            Scribe_Values.Look(ref slotId, "slotId");
            Scribe_Values.Look(ref roleGroupId, "roleGroupId");
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref assignedTick, "assignedTick", -1);
            Scribe_Values.Look(ref state, "state");
            Scribe_Values.Look(ref failureReason, "failureReason");
        }
    }

    public sealed class HistoricalCeremonyLayoutContext : IExposable
    {
        public int mapUniqueId = -1;
        public IntVec3 axisOrigin = IntVec3.Invalid;
        public IntVec3 axisDestination = IntVec3.Invalid;
        public bool axisValid;
        public string axisSource;
        public List<IntVec3> protectedRouteCells = new List<IntVec3>();
        public List<HistoricalCeremonyFormationSlot> slots = new List<HistoricalCeremonyFormationSlot>();
        public int lastBuiltTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref mapUniqueId, "mapUniqueId", -1);
            Scribe_Values.Look(ref axisOrigin, "axisOrigin", IntVec3.Invalid);
            Scribe_Values.Look(ref axisDestination, "axisDestination", IntVec3.Invalid);
            Scribe_Values.Look(ref axisValid, "axisValid", false);
            Scribe_Values.Look(ref axisSource, "axisSource");
            Scribe_Collections.Look(ref protectedRouteCells, "protectedRouteCells", LookMode.Value);
            Scribe_Collections.Look(ref slots, "formationSlots", LookMode.Deep);
            Scribe_Values.Look(ref lastBuiltTick, "lastBuiltTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                protectedRouteCells = protectedRouteCells ?? new List<IntVec3>();
                slots = (slots ?? new List<HistoricalCeremonyFormationSlot>()).Where(slot => slot != null).ToList();
            }
        }
    }

    /// <summary>Stable, collision-aware spatial assignment using the actual map, markers, and walkability.</summary>
    public static class HistoricalCeremonySpatialAssignmentService
    {
        public const string HoldJobDefName = "HR_HistoricalCeremonyHoldFormation";

        public static void Maintain(HistoricalAccessionSceneRuntime runtime, Map map)
        {
            if (runtime?.layout?.slots == null || map == null || map.Disposed || runtime.phase >= 5) return;
            JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HoldJobDefName);
            if (holdDef == null) return;
            foreach (HistoricalCeremonyFormationSlot slot in runtime.layout.slots)
            {
                Pawn pawn = slot?.pawn;
                if (pawn == null || !pawn.Spawned || pawn.Map != map || pawn.Dead || pawn.Downed
                    || runtime.performance?.processionStarted == true && runtime.attendants?.Contains(pawn) == true
                    || runtime.seating?.assignments?.Any(item => item?.pawn == pawn && item.seat != null) == true
                    || !slot.targetCell.InBounds(map) || !IsUsable(slot.targetCell, map)) continue;
                if (pawn.InMentalState || pawn.CurJob?.def == holdDef) continue;
                if (pawn.Position != slot.targetCell)
                {
                    if (pawn.CurJob?.def != JobDefOf.Goto || pawn.CurJob.targetA.Cell != slot.targetCell)
                        IssueGoto(pawn, slot.targetCell);
                    continue;
                }
                Job hold = JobMaker.MakeJob(holdDef, slot.targetCell);
                hold.playerForced = true;
                pawn.jobs?.TryTakeOrderedJob(hold, JobTag.Misc);
                slot.state = "Ready";
            }
        }

        public static void Release(HistoricalAccessionSceneRuntime runtime)
        {
            foreach (HistoricalCeremonyFormationSlot slot in runtime?.layout?.slots ?? new List<HistoricalCeremonyFormationSlot>())
            {
                Pawn pawn = slot?.pawn;
                if (pawn?.Spawned == true && pawn.CurJob?.GetCachedDriver(pawn) is JobDriver_HistoricalCeremonyHoldFormation)
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                if (slot != null) slot.state = "Released";
            }
        }

        public static bool TryGetControlJob(Pawn pawn, out Job job)
        {
            job = null;
            if (pawn == null || !pawn.Spawned || pawn.Map == null) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances?.FirstOrDefault(item =>
                (item?.state == HistoricalEventState.Active || item?.state == HistoricalEventState.Scheduled)
                && item.accessionScene?.phase < 5
                && item.accessionScene.layout?.slots?.Any(slot => slot?.pawn == pawn
                    && slot.targetCell.InBounds(pawn.Map)) == true);
            HistoricalCeremonyFormationSlot assignment = instance?.accessionScene?.layout?.slots?.FirstOrDefault(slot => slot?.pawn == pawn);
            if (assignment == null) return false;
            if (instance.accessionScene.performance?.processionStarted == true
                && instance.accessionScene.attendants?.Contains(pawn) == true) return false;
            if (instance.accessionScene.seating?.audienceInitialized == true
                && instance.accessionScene.seating.assignments?.Any(item => item?.pawn == pawn && item.seat != null) == true) return false;
            if (CivilianResidentIdentity.IsCivilianResident(pawn)
                && (CivilianLife.DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Emergency
                    || HealthAIUtility.ShouldSeekMedicalRest(pawn))) return false;
            JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HoldJobDefName);
            if (holdDef == null || !assignment.targetCell.InBounds(pawn.Map) || !IsUsable(assignment.targetCell, pawn.Map)) return false;
            job = pawn.Position == assignment.targetCell
                ? JobMaker.MakeJob(holdDef, assignment.targetCell)
                : JobMaker.MakeJob(JobDefOf.Goto, assignment.targetCell);
            job.playerForced = true;
            return true;
        }

        public static void ReleaseSlot(Pawn pawn)
        {
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances
                ?? Enumerable.Empty<HistoricalEventInstance>())
                instance?.accessionScene?.layout?.slots?.RemoveAll(slot => slot?.pawn == pawn);
        }

        public static HistoricalCeremonyLayoutContext Prepare(Map map, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime)
        {
            if (map == null || scene == null || runtime == null) return null;
            HistoricalCeremonyLayoutContext context = runtime.layout ?? (runtime.layout = new HistoricalCeremonyLayoutContext());
            if (context.mapUniqueId == map.uniqueID && context.axisValid && context.protectedRouteCells.Count > 0) return context;

            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> entrance = ResolveCells(layouts, map, scene.entrancePositionMarkerId);
            List<IntVec3> principal = ResolveCells(layouts, map, scene.mainPositionMarkerId);
            context.mapUniqueId = map.uniqueID;
            context.axisOrigin = BestMarkerCell(entrance, map);
            context.axisDestination = BestMarkerCell(principal, map);
            context.axisValid = context.axisOrigin.IsValid && context.axisDestination.IsValid
                && context.axisOrigin != context.axisDestination;
            context.axisSource = context.axisValid ? "MarkerDerived" : "Fallback";
            context.protectedRouteCells = BuildProtectedRoute(map, layouts, scene, context);
            context.lastBuiltTick = Find.TickManager?.TicksGame ?? 0;
            context.slots = (context.slots ?? new List<HistoricalCeremonyFormationSlot>())
                .Where(slot => slot?.pawn != null && slot.pawn.Spawned && slot.pawn.Map == map
                    && slot.targetCell.InBounds(map)).ToList();
            return context;
        }

        public static void MoveGroup(IEnumerable<Pawn> source, Map map, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, string roleGroupId, string markerId, string fallbackMarkerId,
            bool symmetricFlanks = false, int minimumRouteDistance = 2)
        {
            if (map == null || scene == null || runtime == null || string.IsNullOrEmpty(roleGroupId)) return;
            HistoricalCeremonyLayoutContext context = Prepare(map, scene, runtime);
            List<Pawn> pawns = (source ?? Enumerable.Empty<Pawn>()).Where(pawn => pawn != null && pawn.Spawned
                && pawn.Map == map && !pawn.Dead && !pawn.Downed).Distinct().ToList();
            if (pawns.Count == 0) return;

            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> candidates = ResolveCells(layouts, map, markerId);
            if (candidates.Count == 0) candidates = ResolveCells(layouts, map, fallbackMarkerId);
            HashSet<IntVec3> eventArea = new HashSet<IntVec3>(ResolveCells(layouts, map, scene.eventAreaMarkerId));
            if (eventArea.Count > 0) candidates = candidates.Where(eventArea.Contains).ToList();
            candidates = candidates.Where(cell => IsUsable(cell, map)).Distinct().ToList();
            if (context.axisValid && context.protectedRouteCells.Count > 0)
                candidates = candidates.Where(cell => DistanceToRoute(cell, context.protectedRouteCells) >= minimumRouteDistance).ToList();
            if (candidates.Count == 0) return;

            var held = new HashSet<IntVec3>(context.slots.Where(slot => slot != null && slot.pawn != null
                && slot.pawn.Spawned && slot.pawn.Map == map && slot.roleGroupId != roleGroupId
                && slot.targetCell.InBounds(map)).Select(slot => slot.targetCell));
            candidates.RemoveAll(held.Contains);
            if (candidates.Count == 0) return;

            int leftRemaining = (pawns.Count + 1) / 2;
            int rightRemaining = pawns.Count / 2;
            foreach (Pawn pawn in pawns.OrderBy(item => item.thingIDNumber))
            {
                HistoricalCeremonyFormationSlot existing = context.slots.FirstOrDefault(slot => slot?.pawn == pawn
                    && slot.roleGroupId == roleGroupId && slot.targetCell.InBounds(map)
                    && IsUsable(slot.targetCell, map));
                if (existing != null)
                {
                    candidates.Remove(existing.targetCell);
                    if (pawn.Position != existing.targetCell) IssueGoto(pawn, existing.targetCell);
                    continue;
                }

                bool wantLeft = symmetricFlanks && leftRemaining > rightRemaining;
                if (symmetricFlanks && leftRemaining == rightRemaining)
                    wantLeft = candidates.Count(cell => Lateral(cell, context) < 0) >= candidates.Count(cell => Lateral(cell, context) > 0);
                List<IntVec3> side = symmetricFlanks
                    ? candidates.Where(cell => (Lateral(cell, context) < 0) == wantLeft).ToList()
                    : candidates;
                if (side.Count == 0) side = candidates;
                IntVec3 target = side.Where(cell => pawn.CanReach(cell, PathEndMode.OnCell, Danger.Some))
                    .OrderBy(cell => Math.Abs(Longitudinal(cell, context) - Longitudinal(pawn.Position, context)) * 3
                        + Math.Abs(Lateral(cell, context)) * 0.15f + cell.DistanceToSquared(pawn.Position) * 0.01f)
                    .ThenBy(cell => cell.z).ThenBy(cell => cell.x).FirstOrDefault();
                if (!target.IsValid) continue;
                context.slots.Add(new HistoricalCeremonyFormationSlot
                {
                    slotId = roleGroupId + "_" + pawn.thingIDNumber,
                    roleGroupId = roleGroupId,
                    pawn = pawn,
                    targetCell = target,
                    assignedTick = Find.TickManager?.TicksGame ?? 0,
                    state = pawn.Position == target ? "Ready" : "Assigned"
                });
                candidates.Remove(target);
                if (symmetricFlanks)
                {
                    if (wantLeft) leftRemaining--; else rightRemaining--;
                }
                if (pawn.Position != target) IssueGoto(pawn, target);
            }
        }

        private static void IssueGoto(Pawn pawn, IntVec3 target)
        {
            if (pawn == null || !pawn.Spawned || pawn.Position == target) return;
            if (pawn.CurJob?.def == JobDefOf.Goto && pawn.CurJob.targetA.Cell == target) return;
            pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, target), JobTag.Misc);
        }

        private static bool IsUsable(IntVec3 cell, Map map) => cell.InBounds(map) && cell.Standable(map)
            && cell.GetEdifice(map)?.def.passability != Traversability.Impassable;

        private static float Longitudinal(IntVec3 cell, HistoricalCeremonyLayoutContext context)
        {
            if (context == null || !context.axisValid) return cell.z;
            float dx = context.axisDestination.x - context.axisOrigin.x;
            float dz = context.axisDestination.z - context.axisOrigin.z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            return ((cell.x - context.axisOrigin.x) * dx + (cell.z - context.axisOrigin.z) * dz) / length;
        }

        private static float Lateral(IntVec3 cell, HistoricalCeremonyLayoutContext context)
        {
            if (context == null || !context.axisValid) return cell.x - (context?.axisOrigin.x ?? 0);
            float dx = context.axisDestination.x - context.axisOrigin.x;
            float dz = context.axisDestination.z - context.axisOrigin.z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            return ((cell.x - context.axisOrigin.x) * dz - (cell.z - context.axisOrigin.z) * dx) / length;
        }

        private static int DistanceToRoute(IntVec3 cell, IEnumerable<IntVec3> route)
        {
            int squared = route.Select(routeCell => cell.DistanceToSquared(routeCell)).DefaultIfEmpty(int.MaxValue).Min();
            return squared == int.MaxValue ? int.MaxValue : (int)Math.Sqrt(squared);
        }

        private static List<IntVec3> BuildProtectedRoute(Map map, EasternZhouLocalTerrainLayoutWorldComponent layouts,
            HistoricalAccessionSceneDef scene, HistoricalCeremonyLayoutContext context)
        {
            List<IntVec3> explicitCells = ResolveCells(layouts, map, "zw_accession_processional_route")
                .Where(cell => cell.InBounds(map)).Distinct().ToList();
            if (explicitCells.Count > 0) return explicitCells;
            if (!context.axisValid) return new List<IntVec3>();
            int steps = Math.Max(Math.Abs(context.axisDestination.x - context.axisOrigin.x),
                Math.Abs(context.axisDestination.z - context.axisOrigin.z));
            if (steps <= 0) return new List<IntVec3>();
            var route = new HashSet<IntVec3>();
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                IntVec3 center = new IntVec3(Mathf.RoundToInt(Mathf.Lerp(context.axisOrigin.x, context.axisDestination.x, t)),
                    0, Mathf.RoundToInt(Mathf.Lerp(context.axisOrigin.z, context.axisDestination.z, t)));
                if (center.InBounds(map) && center.Standable(map)) route.Add(center);
            }
            return route.OrderBy(cell => Longitudinal(cell, context)).ToList();
        }

        private static IntVec3 BestMarkerCell(IEnumerable<IntVec3> cells, Map map) => (cells ?? Enumerable.Empty<IntVec3>())
            .Where(cell => IsUsable(cell, map)).OrderBy(cell => cell.DistanceToSquared(map.Center)).FirstOrDefault();

        private static List<IntVec3> ResolveCells(EasternZhouLocalTerrainLayoutWorldComponent layouts, Map map, string markerId)
        {
            if (layouts == null || map == null || string.IsNullOrEmpty(markerId)) return new List<IntVec3>();
            EasternZhouBattleMarker marker = layouts.GetMarkerById(map, markerId);
            if (marker?.Shape == "Point" && layouts.TryGetPointCell(map, markerId, out IntVec3 point)) return new List<IntVec3> { point };
            return marker?.Shape == "Zone" ? layouts.GetZoneCells(map, markerId).Where(cell => cell.InBounds(map)).Distinct().ToList()
                : new List<IntVec3>();
        }
    }

    public sealed class JobDriver_HistoricalCeremonyHoldFormation : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.Dead || pawn.Downed || pawn.InMentalState);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            Toil hold = Toils_General.Wait(int.MaxValue);
            hold.defaultCompleteMode = ToilCompleteMode.Never;
            hold.handlingFacing = false;
            yield return hold;
        }
    }
}
