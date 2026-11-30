using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Vanilla flight trackers dereference job.def without checking for a null job.</summary>
    [HarmonyPatch(typeof(Pawn_FlightTracker), nameof(Pawn_FlightTracker.Notify_JobStarted))]
    internal static class EasternZhouNullFlightJobGuardPatch
    {
        private static bool Prefix(Job job) => job != null;
    }

    /// <summary>Sets the native elevation grid before RimWorld places natural rock.</summary>
    [HarmonyPatch(typeof(GenStep_RocksFromGrid), nameof(GenStep_RocksFromGrid.Generate))]
    internal static class EasternZhouLocalTerrainElevationPatch
    {
        private static void Prefix(object[] __args, out List<MineableCommonalityState> __state)
        {
            __state = null;
            Map map = __args?.OfType<Map>().FirstOrDefault();
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return;

            EasternZhouLocalTerrainLayout layout = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetLayout((int)map.Tile);
            if (layout == null || !layout.HasOverrides) return;

            // Raise ore vein weights only for this map-generation call. The Defs
            // are shared, so their original values are restored in the postfix.
            __state = new List<MineableCommonalityState>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                BuildingProperties building = def?.building;
                if (building == null || !building.veinMineable || building.mineableThing == null
                    || building.mineableScatterCommonality <= 0f) continue;
                __state.Add(new MineableCommonalityState(building, building.mineableScatterCommonality));
                building.mineableScatterCommonality *= 1.5f;
            }

            MapGenFloatGrid elevation = MapGenerator.Elevation;
            if (elevation == null) return;

            foreach (IntVec3 cell in map.AllCells)
            {
                char mode = EasternZhouLocalTerrainNoise.GetMode(layout, cell, map);
                if (mode == '1') elevation[cell] = 1f;
                else if (mode == '2' || mode == '3') elevation[cell] = 0f;
            }
        }

        private static void Postfix(List<MineableCommonalityState> __state)
        {
            if (__state == null) return;
            foreach (MineableCommonalityState item in __state)
                item.Building.mineableScatterCommonality = item.OriginalCommonality;
        }

        private sealed class MineableCommonalityState
        {
            public readonly BuildingProperties Building;
            public readonly float OriginalCommonality;

            public MineableCommonalityState(BuildingProperties building, float originalCommonality)
            {
                Building = building;
                OriginalCommonality = originalCommonality;
            }
        }
    }

    internal static class EasternZhouLocalTerrainNoise
    {
        private const float BroadNoiseScale = 24f;
        private const float FineNoiseScale = 8f;

        public static char GetMode(EasternZhouLocalTerrainLayout layout, IntVec3 cell, Map map)
        {
            char mode = BaseMode(layout, cell.x, cell.z, map);
            if (mode == '2') return mode;

            int layoutX = System.Math.Min(layout.GridWidth - 1,
                cell.x * layout.GridWidth / map.Size.x);
            int layoutZ = System.Math.Min(layout.GridHeight - 1,
                cell.z * layout.GridHeight / map.Size.z);
            bool mountainWaterEdge = mode == '1' && HasAdjacentMode(layout, layoutX, layoutZ, '3')
                || mode == '3' && HasAdjacentMode(layout, layoutX, layoutZ, '1');

            float xOffset = ((int)map.Tile * 37 % 101) + 17f;
            float zOffset = ((int)map.Tile * 53 % 97) + 29f;
            float broadX = Mathf.PerlinNoise((cell.x + xOffset) / BroadNoiseScale,
                (cell.z + zOffset) / BroadNoiseScale);
            float fineX = Mathf.PerlinNoise((cell.x + xOffset * 1.7f) / FineNoiseScale,
                (cell.z + zOffset * 1.3f) / FineNoiseScale);
            float broadZ = Mathf.PerlinNoise((cell.x + xOffset + 41f) / BroadNoiseScale,
                (cell.z + zOffset + 67f) / BroadNoiseScale);
            float fineZ = Mathf.PerlinNoise((cell.x + xOffset * 1.3f + 23f) / FineNoiseScale,
                (cell.z + zOffset * 1.7f + 53f) / FineNoiseScale);

            // On a directly painted mountain/water border, noise chooses one
            // of those two terrains. Use a narrower transition band here than
            // at mountain/random-ground edges, and never insert blank ground.
            if (mountainWaterEdge)
            {
                float interfaceNoise = broadX * 0.7f + fineX * 0.3f;
                if (mode == '1' && interfaceNoise < 0.35f) return '3';
                if (mode == '3' && interfaceNoise > 0.65f) return '1';
                return mode;
            }

            // Warp the sampled mask itself: broad noise shifts the outline by up
            // to 12 map cells, with another 5 cells of finer edge variation.
            int shiftX = Mathf.RoundToInt((broadX - 0.5f) * 24f + (fineX - 0.5f) * 10f);
            int shiftZ = Mathf.RoundToInt((broadZ - 0.5f) * 24f + (fineZ - 0.5f) * 10f);
            char sampledMode = BaseMode(layout, cell.x + shiftX, cell.z + shiftZ, map);
            if (sampledMode == '1') return '1';
            if (mode == '1' && sampledMode == '3') return '3';

            // A clipped mountain edge must be explicitly cleared after vanilla
            // map generation; leaving it as mode 0 could preserve random rock.
            return mode == '1' ? '2' : mode;
        }

        private static bool HasAdjacentMode(EasternZhouLocalTerrainLayout layout, int x, int z, char target)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                int neighborX = x + dx;
                int neighborZ = z + dz;
                if (neighborX >= 0 && neighborX < layout.GridWidth
                    && neighborZ >= 0 && neighborZ < layout.GridHeight
                    && layout.GetCell(neighborX, neighborZ) == target)
                    return true;
            }
            return false;
        }

        private static char BaseMode(EasternZhouLocalTerrainLayout layout, int cellX, int cellZ, Map map)
        {
            if (cellX < 0 || cellX >= map.Size.x || cellZ < 0 || cellZ >= map.Size.z) return '0';
            int x = System.Math.Min(layout.GridWidth - 1,
                cellX * layout.GridWidth / map.Size.x);
            int z = System.Math.Min(layout.GridHeight - 1,
                cellZ * layout.GridHeight / map.Size.z);
            return layout.GetCell(x, z);
        }
    }

    /// <summary>Finalizes mountain and cleared cells after all map generation steps finish.</summary>
    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    internal static class EasternZhouLocalTerrainFinalizationPatch
    {
        private static void Postfix(Map __result)
        {
            Map map = __result;
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return;

            EasternZhouLocalTerrainLayout layout = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetLayout((int)map.Tile);
            if (layout == null || !layout.HasOverrides) return;

            ThingDef rockDef = FindRockDef(map);
            RoofDef rockRoof = DefDatabase<RoofDef>.GetNamedSilentFail("RoofRockThick");
            TerrainDef deepWater = DefDatabase<TerrainDef>.GetNamedSilentFail("WaterDeep");
            if (deepWater == null)
            {
                Log.Error("[RimHistory] Could not apply local deep water: TerrainDef 'WaterDeep' is missing.");
                return;
            }

            int mountainCells = 0;
            int clearedCells = 0;
            int deepWaterCells = 0;
            int blockedCells = 0;
            int preservedNonDestroyable = 0;
            int relocatedPawns = 0;
            foreach (IntVec3 cell in map.AllCells)
            {
                char mode = EasternZhouLocalTerrainNoise.GetMode(layout, cell, map);
                if (mode == '1')
                {
                    if (rockDef == null || rockRoof == null)
                    {
                        Log.ErrorOnce("[RimHistory] Could not apply mountain cells: natural rock or thick rock roof is missing.",
                            72918463);
                        continue;
                    }
                    if (!RelocatePawnsFromCell(map, cell, layout, ref relocatedPawns))
                    {
                        blockedCells++;
                        continue;
                    }
                    Thing edifice = cell.GetEdifice(map);
                    if (edifice != null && !edifice.def.IsNonResourceNaturalRock)
                    {
                        blockedCells++;
                        continue;
                    }
                    foreach (Thing thing in map.thingGrid.ThingsListAt(cell).ToList())
                        if (thing != null && !thing.Destroyed && !(thing is Pawn) && thing.def.destroyable)
                            thing.Destroy(DestroyMode.Vanish);
                    if (GenSpawn.Spawn(rockDef, cell, map, WipeMode.Vanish) != null)
                    {
                        map.roofGrid.SetRoof(cell, rockRoof);
                        mountainCells++;
                    }
                }
                else if (mode == '2')
                {
                    foreach (Thing thing in map.thingGrid.ThingsListAt(cell).ToList())
                        if (thing != null && !thing.Destroyed && thing.def.IsNonResourceNaturalRock
                            && thing.def.destroyable)
                            thing.Destroy(DestroyMode.Vanish);
                    if (map.roofGrid.RoofAt(cell) == rockRoof)
                        map.roofGrid.SetRoof(cell, null);
                    clearedCells++;
                }
                else if (mode == '3')
                {
                    if (!RelocatePawnsFromCell(map, cell, layout, ref relocatedPawns))
                    {
                        blockedCells++;
                        continue;
                    }
                    foreach (Thing thing in map.thingGrid.ThingsListAt(cell).ToList())
                    {
                        if (thing == null || thing.Destroyed || thing is Pawn) continue;
                        if (thing.def.destroyable) thing.Destroy(DestroyMode.Vanish);
                        else preservedNonDestroyable++;
                    }
                    map.roofGrid.SetRoof(cell, null);
                    map.terrainGrid.SetTerrain(cell, deepWater);
                    deepWaterCells++;
                }
            }

            if (blockedCells > 0)
                Log.Warning("[RimHistory] Local mountain layout preserved " + blockedCells
                    + " cells occupied by non-natural buildings on Tile " + (int)map.Tile + ".");
            if (preservedNonDestroyable > 0)
                Log.Warning("[RimHistory] Preserved " + preservedNonDestroyable
                    + " non-destroyable thing(s), such as steam geysers, on deep-water cells of Tile "
                    + (int)map.Tile + ".");
            if (relocatedPawns > 0)
                Log.Message("[RimHistory] Relocated " + relocatedPawns
                    + " pawn(s) away from newly impassable mountain/deep-water cells on Tile " + (int)map.Tile + ".");
            Log.Message("[RimHistory] Applied local mountain layout to Tile " + (int)map.Tile
                + ": mountain cells=" + mountainCells + ", cleared cells=" + clearedCells
                + ", deep-water cells=" + deepWaterCells + ".");
        }

        private static bool RelocatePawnsFromCell(Map map, IntVec3 source,
            EasternZhouLocalTerrainLayout layout, ref int relocatedCount)
        {
            List<Pawn> pawns = map.thingGrid.ThingsListAt(source).OfType<Pawn>()
                .Where(pawn => pawn != null && !pawn.Destroyed && pawn.Spawned).ToList();
            foreach (Pawn pawn in pawns)
            {
                bool found = CellFinder.TryFindRandomCellNear(source, map,
                    System.Math.Max(map.Size.x, map.Size.z), candidate =>
                        candidate.Standable(map)
                        && candidate.GetEdifice(map) == null
                        && !map.thingGrid.ThingsListAt(candidate).Any(thing => thing is Pawn)
                        && EasternZhouLocalTerrainNoise.GetMode(layout, candidate, map) != '1'
                        && EasternZhouLocalTerrainNoise.GetMode(layout, candidate, map) != '3',
                    out IntVec3 destination);
                if (!found) return false;

                pawn.DeSpawn();
                GenSpawn.Spawn(pawn, destination, map, WipeMode.Vanish);
                relocatedCount++;
            }
            return true;
        }

        private static ThingDef FindRockDef(Map map)
        {
            bool IsNaturalRock(ThingDef def) => def?.building?.isNaturalRock == true && def.IsNonResourceNaturalRock;
            return map.Biome?.forceRockTypes?.FirstOrDefault(IsNaturalRock)
                ?? map.Biome?.extraRockTypes?.FirstOrDefault(IsNaturalRock)
                ?? map.listerThings?.AllThings?.Select(thing => thing?.def).FirstOrDefault(IsNaturalRock)
                ?? DefDatabase<ThingDef>.AllDefsListForReading.FirstOrDefault(IsNaturalRock);
        }
    }
}
