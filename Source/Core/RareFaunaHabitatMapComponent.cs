using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Periodically introduces a low-commonality wild animal on marked habitat maps.</summary>
    public sealed class RareFaunaHabitatMapComponent : MapComponent
    {
        private const int MinimumIntervalTicks = 9 * GenDate.TicksPerDay;
        private const int MaximumIntervalTicks = 15 * GenDate.TicksPerDay;
        private int nextSpawnTick;

        public RareFaunaHabitatMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (nextSpawnTick <= 0 && IsMarked())
                ScheduleNextSpawn();
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null) return;
            if (nextSpawnTick <= 0)
            {
                ScheduleNextSpawn();
                return;
            }
            if (Find.TickManager.TicksGame < nextSpawnTick) return;

            SpawnRareAnimal();
            ScheduleNextSpawn();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextSpawnTick, "rareFaunaHabitatNextSpawnTick", 0);
        }

        private bool IsMarked()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsRareFaunaHabitatTile((int)map.Tile) == true;
        }

        private void ScheduleNextSpawn()
        {
            if (Find.TickManager == null) return;
            nextSpawnTick = Find.TickManager.TicksGame + Rand.Range(MinimumIntervalTicks, MaximumIntervalTicks + 1);
        }

        private void SpawnRareAnimal()
        {
            List<PawnKindDef> candidates = (map.Biome?.AllWildAnimals ?? Enumerable.Empty<PawnKindDef>())
                .Where(kind => kind?.RaceProps?.Animal == true)
                .Where(kind =>
                {
                    float commonality = map.Biome.CommonalityOfAnimal(kind);
                    return commonality > 0f && commonality <= 10f;
                })
                .Where(kind => !map.mapPawns.AllPawnsSpawned.Any(pawn => pawn != null && !pawn.Dead
                    && pawn.kindDef == kind))
                .ToList();
            if (candidates.Count == 0) return;

            PawnKindDef chosenKind = candidates.RandomElementByWeight(kind => map.Biome.CommonalityOfAnimal(kind));
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 spawnCell, map, 0f, false,
                    cell => cell.Standable(map) && !cell.Fogged(map)))
                return;

            Pawn animal = PawnGenerator.GeneratePawn(chosenKind);
            if (animal == null) return;
            GenSpawn.Spawn(animal, spawnCell, map, WipeMode.Vanish);
            Log.Message("[RimHistory] Rare Fauna Habitat introduced " + chosenKind.LabelCap
                + " on Tile " + (int)map.Tile + ".");
        }
    }
}
