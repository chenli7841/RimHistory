using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Schedules additional dormant mech clusters on Mech Relic tiles.</summary>
    public sealed class MechRelicMapComponent : MapComponent
    {
        private const int MinimumIntervalTicks = 8 * GenDate.TicksPerDay;
        private const int MaximumIntervalTicks = 12 * GenDate.TicksPerDay;
        private const int MaximumTrackedClusters = 2;
        private const int CheckIntervalTicks = 250;
        private const string PowerCellDefName = "UnstablePowerCell";
        private const string CountdownActivatorDefName = "ActivatorCountdown";
        private static readonly HashSet<string> CapturableClusterCoreDefNames = new HashSet<string>
        {
            "UnstablePowerCell",
            "BroadshieldCore",
            "ShieldGeneratorBullets",
            "ShieldGeneratorMortar",
            "Gloomlight"
        };

        private List<MechRelicClusterRecord> generatedClusters = new List<MechRelicClusterRecord>();
        private int nextClusterTick;
        private int nextCheckTick;

        public MechRelicMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            generatedClusters = generatedClusters ?? new List<MechRelicClusterRecord>();
            if (IsMarked() && nextClusterTick <= 0)
                ScheduleNextCluster();
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null || Find.TickManager.TicksGame < nextCheckTick) return;

            nextCheckTick = Find.TickManager.TicksGame + CheckIntervalTicks;
            RemoveExpiredRecords();
            if (Find.TickManager.TicksGame < nextClusterTick) return;

            if (CountExistingClusters() >= MaximumTrackedClusters)
            {
                ScheduleNextCluster();
                return;
            }

            if (TrySpawnCluster())
                ScheduleNextCluster();
            else
                nextClusterTick = Find.TickManager.TicksGame + GenDate.TicksPerDay;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref generatedClusters, "mechRelicGeneratedClusters", LookMode.Deep);
            Scribe_Values.Look(ref nextClusterTick, "mechRelicNextClusterTick", 0);
            Scribe_Values.Look(ref nextCheckTick, "mechRelicNextCheckTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                generatedClusters = generatedClusters ?? new List<MechRelicClusterRecord>();
        }

        private bool IsMarked()
        {
            return map != null && !map.IsPocketMap && map.Tile.Valid && Find.World != null
                && Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                    ?.IsMechRelicTile((int)map.Tile) == true;
        }

        private int CountExistingClusters() => generatedClusters?.Count(record =>
            HasRemainingSpawnedThings(record) && !HasCapturedCore(record)) ?? 0;

        private static bool HasRemainingSpawnedThings(MechRelicClusterRecord record) =>
            record?.Things?.Any(thing => thing != null && !thing.Destroyed && thing.Spawned) == true;

        private static bool HasCapturedCore(MechRelicClusterRecord record)
        {
            Faction playerFaction = Faction.OfPlayer;
            return record?.Things?.Any(thing => thing != null && !thing.Destroyed
                && CapturableClusterCoreDefNames.Contains(thing.def?.defName)
                && thing.Faction == playerFaction) == true;
        }

        private void RemoveExpiredRecords()
        {
            generatedClusters?.RemoveAll(record => record == null
                || record.Things == null
                || HasCapturedCore(record)
                || !record.Things.Any(thing => thing != null && !thing.Destroyed && thing.Spawned));
        }

        private bool TrySpawnCluster()
        {
            float points = StorytellerUtility.DefaultThreatPointsNow(map);
            MechClusterSketch sketch = MechClusterGenerator.GenerateClusterSketch(points, map, true, false);

            if (sketch?.buildingsSketch == null || sketch.buildingsSketch.Empty) return false;
            sketch.startDormant = true;
            RemoveCountdownActivators(sketch);
            AddOptionalPowerCells(sketch);

            IntVec3 center = MechClusterUtility.FindClusterPosition(map, sketch, 100, 0f);
            if (!center.IsValid) return false;

            List<Thing> spawnedThings = MechClusterUtility.SpawnCluster(center, map, sketch,
                false, false, null);
            if (spawnedThings == null || spawnedThings.Count == 0) return false;

            foreach (Thing thing in spawnedThings)
                thing?.TryGetComp<CompCanBeDormant>()?.ToSleep();

            generatedClusters.Add(new MechRelicClusterRecord(spawnedThings));
            Messages.Message("机械遗存之地出现了一处新的休眠机械集群。",
                new LookTargets(spawnedThings), MessageTypeDefOf.ThreatBig);
            Log.Message("[RimHistory] Spawned a dormant mech relic cluster on Tile "
                + (int)map.Tile + " using " + points.ToString("0") + " storyteller points.");
            return true;
        }

        private static void RemoveCountdownActivators(MechClusterSketch sketch)
        {
            foreach (SketchThing countdown in sketch.buildingsSketch.Things
                .Where(thing => thing?.def?.defName == CountdownActivatorDefName).ToList())
                sketch.buildingsSketch.Remove(countdown);
        }

        private static void AddOptionalPowerCells(MechClusterSketch sketch)
        {
            ThingDef powerCell = DefDatabase<ThingDef>.GetNamedSilentFail(PowerCellDefName);
            if (powerCell == null) return;

            Sketch buildings = sketch.buildingsSketch;
            foreach (SketchThing existing in buildings.Things
                .Where(thing => thing?.def == powerCell).ToList())
                buildings.Remove(existing);

            if (!Rand.Chance(0.9f)) return;

            int requestedCount = Rand.RangeInclusive(1, 4);
            CellRect originalRect = buildings.OccupiedRect;
            List<IntVec3> candidateCells = originalRect.ExpandedBy(3).Cells
                .Where(cell => !originalRect.Contains(cell) && !buildings.AnyThingAt(cell))
                .InRandomOrder().ToList();
            int placedCount = 0;
            foreach (IntVec3 cell in candidateCells)
            {
                if (!buildings.AddThing(powerCell, cell, Rot4.North)) continue;
                placedCount++;
                if (placedCount >= requestedCount) break;
            }

            if (placedCount < requestedCount)
                Log.Warning("[RimHistory] Could only place " + placedCount + " of "
                    + requestedCount + " power cells in a generated mech cluster.");
        }

        private void ScheduleNextCluster()
        {
            int interval = Rand.Range(MinimumIntervalTicks, MaximumIntervalTicks + 1);
            nextClusterTick = (Find.TickManager?.TicksGame ?? 0) + interval;
        }
    }

    public sealed class MechRelicClusterRecord : IExposable
    {
        public List<Thing> Things = new List<Thing>();

        public MechRelicClusterRecord() { }

        public MechRelicClusterRecord(IEnumerable<Thing> things)
        {
            Things = things?.Where(thing => thing != null).ToList() ?? new List<Thing>();
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref Things, "things", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                Things = Things ?? new List<Thing>();
        }
    }
}
