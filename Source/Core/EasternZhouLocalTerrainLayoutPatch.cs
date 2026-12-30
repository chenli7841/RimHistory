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

    /// <summary>Do not place random ancient mech clusters on hand-authored local terrain maps.</summary>
    [HarmonyPatch(typeof(GenStep_ScatterAncientMechs), nameof(GenStep_ScatterAncientMechs.Generate))]
    internal static class EasternZhouEditedTileAncientMechsPatch
    {
        private static bool Prefix(Map map)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return true;
            EasternZhouLocalTerrainLayout layout = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetLayout((int)map.Tile);
            if (layout == null || !layout.HasOverrides) return true;

            Log.Message("[RimHistory] Skipped random AncientMechs scatter on hand-edited Tile "
                + (int)map.Tile + ".");
            return false;
        }
    }

    /// <summary>Road debris has no suitable placement on the hand-authored, roadless tiles.</summary>
    [HarmonyPatch(typeof(GenStep_ScatterRoadDebris), nameof(GenStep_ScatterRoadDebris.Generate))]
    internal static class EasternZhouEditedTileRoadDebrisPatch
    {
        private static bool Prefix(Map map)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return true;
            EasternZhouLocalTerrainLayout layout = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetLayout((int)map.Tile);
            if (layout == null || !layout.HasOverrides) return true;

            Log.Message("[RimHistory] Skipped random road-debris scatter on hand-edited Tile "
                + (int)map.Tile + ".");
            return false;
        }
    }

    /// <summary>
    /// Uses hand-authored geyser cells when present, while leaving the vanilla
    /// random scatter step untouched on templates without explicit geysers.
    /// </summary>
    [HarmonyPatch(typeof(GenStep_ScatterThings), nameof(GenStep_ScatterThings.Generate))]
    internal static class EasternZhouEditedTileGeyserScatterPatch
    {
        private static bool Prefix(GenStep_ScatterThings __instance, Map map)
        {
            if (!(__instance is GenStep_ScatterGeysers)) return true;
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return true;
            EasternZhouLocalTerrainLayout layout = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()?.GetLayout((int)map.Tile);
            if (layout?.SteamGeyserCells == null || layout.SteamGeyserCells.Count == 0) return true;

            Log.Message("[RimHistory] Skipped random SteamGeyser scatter on Tile "
                + (int)map.Tile + " because the local tile map defines "
                + layout.SteamGeyserCells.Count + " geyser position(s).");
            return false;
        }
    }

    /// <summary>Places explicitly authored steam geysers after local terrain finalization.</summary>
    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    internal static class EasternZhouLocalTerrainGeyserPlacementPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Map __result)
        {
            Map map = __result;
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return;
            EasternZhouLocalTerrainLayoutWorldComponent component = Find.World
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouLocalTerrainLayout layout = component?.GetLayout((int)map.Tile);
            if (layout?.SteamGeyserCells == null || layout.SteamGeyserCells.Count == 0) return;

            ThingDef geyserDef = DefDatabase<ThingDef>.GetNamedSilentFail("SteamGeyser");
            if (geyserDef == null)
            {
                Log.Error("[RimHistory] Could not load authored steam geysers on Tile "
                    + (int)map.Tile + ": ThingDef 'SteamGeyser' is missing.");
                return;
            }

            int placed = 0;
            int skipped = 0;
            foreach (IntVec3 cell in component.GetSteamGeyserCells(map))
            {
                if (!cell.InBounds(map))
                {
                    skipped++;
                    continue;
                }
                if (map.thingGrid.ThingsListAt(cell).OfType<Building_SteamGeyser>().Any())
                    continue;

                // A selected editor cell can overlap generated natural rock.
                // Vanish removes only blockers at that cell, matching an
                // explicitly authored placement without relocating it.
                GenSpawn.Spawn(geyserDef, cell, map, WipeMode.Vanish);
                if (map.thingGrid.ThingsListAt(cell).OfType<Building_SteamGeyser>().Any())
                    placed++;
                else
                    skipped++;
            }
            Log.Message("[RimHistory] Placed " + placed + " editor-defined steam geyser(s) on Tile "
                + (int)map.Tile + (skipped == 0 ? "." : "; skipped " + skipped + " invalid position(s)."));
        }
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

            int appliedMountains = 0;
            int appliedClears = 0;
            int appliedWater = 0;
            int appliedRivers = 0;
            foreach (IntVec3 cell in map.AllCells)
            {
                char mode = EasternZhouLocalTerrainNoise.GetMode(layout, cell, map);
                if (mode == '1')
                {
                    elevation[cell] = 1f;
                    appliedMountains++;
                }
                else if (mode == '2' || mode == '3' || mode == '4')
                {
                    elevation[cell] = 0f;
                    if (mode == '2') appliedClears++;
                    else if (mode == '3') appliedWater++;
                    else appliedRivers++;
                }
            }
            Log.Message("[RimHistory] Applied local elevation mask before rock generation on Tile "
                + (int)map.Tile + ": mountain=" + appliedMountains + ", clear=" + appliedClears
                + ", deep-water=" + appliedWater + ", river=" + appliedRivers + ".");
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
            if (mode == '2' || mode == '4') return mode;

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
            TerrainDef riverWater = DefDatabase<TerrainDef>.GetNamedSilentFail("WaterMovingShallow");
            TerrainDef riverBank = DefDatabase<TerrainDef>.GetNamedSilentFail("Riverbank");
            if (deepWater == null)
            {
                Log.Error("[RimHistory] Could not apply local deep water: TerrainDef 'WaterDeep' is missing.");
                return;
            }
            if (riverWater == null)
            {
                Log.Error("[RimHistory] Could not apply local rivers: TerrainDef 'WaterMovingShallow' is missing.");
                return;
            }

            int mountainCells = 0;
            int clearedCells = 0;
            int deepWaterCells = 0;
            int riverCells = 0;
            HashSet<IntVec3> riverBankCells = new HashSet<IntVec3>();
            int blockedCells = 0;
            int preservedNonDestroyable = 0;
            int relocatedPawns = 0;
            int removedNaturalRocks = 0;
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
                    List<Thing> thingsAtCell = map.thingGrid.ThingsListAt(cell).ToList();
                    bool hasNonDestroyable = thingsAtCell.Any(thing => thing != null
                        && !thing.Destroyed && !(thing is Pawn) && !thing.def.destroyable);
                    if (hasNonDestroyable)
                    {
                        blockedCells++;
                        preservedNonDestroyable++;
                        continue;
                    }
                    foreach (Thing thing in thingsAtCell)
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
                        if (thing != null && !thing.Destroyed && thing.def.building?.isNaturalRock == true
                            && thing.def.destroyable)
                        {
                            thing.Destroy(DestroyMode.Vanish);
                            removedNaturalRocks++;
                        }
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
                else if (mode == '4')
                {
                    foreach (Thing thing in map.thingGrid.ThingsListAt(cell).ToList())
                    {
                        if (thing == null || thing.Destroyed || thing is Pawn) continue;
                        if (thing.def.destroyable) thing.Destroy(DestroyMode.Vanish);
                        else preservedNonDestroyable++;
                    }
                    map.roofGrid.SetRoof(cell, null);
                    map.terrainGrid.SetTerrain(cell, riverWater);
                    riverCells++;

                    if (riverBank != null)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (System.Math.Abs(dx) + System.Math.Abs(dz) != 1) continue;
                            IntVec3 bank = new IntVec3(cell.x + dx, 0, cell.z + dz);
                            if (!bank.InBounds(map)) continue;
                            char bankMode = EasternZhouLocalTerrainNoise.GetMode(layout, bank, map);
                            if (bankMode == '0' || bankMode == '2') riverBankCells.Add(bank);
                        }
                    }
                }
            }

            if (riverBank != null)
                foreach (IntVec3 bank in riverBankCells)
                    map.terrainGrid.SetTerrain(bank, riverBank);

            int paintedSoilCells = ApplySoilOverrides(map, layout);

            if (blockedCells > 0)
                Log.Warning("[RimHistory] Local mountain layout preserved " + blockedCells
                    + " cells occupied by non-destroyable objects or pawns without a safe relocation cell on Tile "
                    + (int)map.Tile + ".");
            if (preservedNonDestroyable > 0)
                Log.Warning("[RimHistory] Preserved " + preservedNonDestroyable
                    + " non-destroyable thing(s), such as steam geysers, on deep-water cells of Tile "
                    + (int)map.Tile + ".");
            if (relocatedPawns > 0)
                Log.Message("[RimHistory] Relocated " + relocatedPawns
                    + " pawn(s) away from newly impassable mountain/deep-water cells on Tile " + (int)map.Tile + ".");
            MovePlayerStartSpotToClearArea(map, layout, rockRoof);
            Log.Message("[RimHistory] Applied local mountain layout to Tile " + (int)map.Tile
                + ": mountain cells=" + mountainCells + ", cleared cells=" + clearedCells
                + ", deep-water cells=" + deepWaterCells + ", river cells=" + riverCells
                + ", riverbank cells=" + riverBankCells.Count + ", painted soil cells=" + paintedSoilCells
                + ", removed natural rocks/mines="
                + removedNaturalRocks + ".");
        }

        private static int ApplySoilOverrides(Map map, EasternZhouLocalTerrainLayout layout)
        {
            if (map == null || layout?.HasSoilOverrides != true) return 0;
            TerrainDef[] soilDefs =
            {
                DefDatabase<TerrainDef>.GetNamedSilentFail("Soil"),
                DefDatabase<TerrainDef>.GetNamedSilentFail("Gravel"),
                DefDatabase<TerrainDef>.GetNamedSilentFail("SoilRich")
            };
            if (soilDefs.Any(def => def == null))
            {
                Log.ErrorOnce("[RimHistory] Could not apply local soil overrides because Soil, Gravel, or SoilRich is missing.",
                    59384712);
                return 0;
            }

            int applied = 0;
            RoofDef thickRockRoof = DefDatabase<RoofDef>.GetNamedSilentFail("RoofRockThick");
            foreach (IntVec3 cell in map.AllCells)
            {
                int templateX = Mathf.Clamp(Mathf.FloorToInt((cell.x + 0.5f) * layout.GridWidth / map.Size.x),
                    0, layout.GridWidth - 1);
                int templateZFromSouth = Mathf.Clamp(Mathf.FloorToInt((cell.z + 0.5f) * layout.GridHeight / map.Size.z),
                    0, layout.GridHeight - 1);
                int templateZ = layout.GridHeight - 1 - templateZFromSouth;
                char soilMode = layout.GetSoilCell(templateX, templateZ);
                if (soilMode == '0') continue;

                char terrainMode = EasternZhouLocalTerrainNoise.GetMode(layout, cell, map);
                if (terrainMode == '1' || terrainMode == '3' || terrainMode == '4'
                    || cell.GetEdifice(map)?.def?.IsNonResourceNaturalRock == true
                    || thickRockRoof != null && map.roofGrid.RoofAt(cell) == thickRockRoof
                    || map.terrainGrid.TerrainAt(cell)?.passability == Traversability.Impassable) continue;

                // Export codes follow the editor: 1=soil, 2=stony soil (gravel), 3=fertile soil.
                map.terrainGrid.SetTerrain(cell, soilDefs[soilMode - '1']);
                applied++;
            }
            return applied;
        }

        private static void MovePlayerStartSpotToClearArea(Map map,
            EasternZhouLocalTerrainLayout layout, RoofDef rockRoof)
        {
            IntVec3 current = MapGenerator.PlayerStartSpot;
            IntVec3 best = IntVec3.Invalid;
            int bestClearNeighbors = -1;
            int bestCenterDistance = int.MaxValue;

            foreach (IntVec3 cell in map.AllCells)
            {
                if (EasternZhouLocalTerrainNoise.GetMode(layout, cell, map) != '2'
                    || !IsSafeStartingCell(map, cell, rockRoof)) continue;

                int clearNeighbors = 0;
                for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3; dz <= 3; dz++)
                {
                    IntVec3 neighbor = new IntVec3(cell.x + dx, 0, cell.z + dz);
                    if (!neighbor.InBounds(map)
                        || EasternZhouLocalTerrainNoise.GetMode(layout, neighbor, map) != '2'
                        || !IsSafeStartingCell(map, neighbor, rockRoof)) continue;
                    clearNeighbors++;
                }

                int centerDistance = (cell.x - map.Center.x) * (cell.x - map.Center.x)
                    + (cell.z - map.Center.z) * (cell.z - map.Center.z);
                if (clearNeighbors > bestClearNeighbors
                    || clearNeighbors == bestClearNeighbors && centerDistance < bestCenterDistance)
                {
                    best = cell;
                    bestClearNeighbors = clearNeighbors;
                    bestCenterDistance = centerDistance;
                }
            }

            if (!best.IsValid)
            {
                Log.Warning("[RimHistory] Could not find a safe player start cell inside the cleared area on Tile "
                    + (int)map.Tile + ".");
                return;
            }
            MapGenerator.PlayerStartSpot = best;
            Log.Message("[RimHistory] Set player start spot from " + current + " to " + best
                + " inside the hand-cleared area on Tile " + (int)map.Tile + ".");
        }

        private static bool IsSafeStartingCell(Map map, IntVec3 cell, RoofDef rockRoof)
        {
            return cell.InBounds(map)
                && cell.Standable(map)
                && cell.GetEdifice(map) == null
                && map.roofGrid.RoofAt(cell) != rockRoof
                && !map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn);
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
                        && EasternZhouLocalTerrainNoise.GetMode(layout, candidate, map) != '3'
                        && EasternZhouLocalTerrainNoise.GetMode(layout, candidate, map) != '4',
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
