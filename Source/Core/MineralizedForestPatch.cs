using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimHistory.Core.DynamicPopulation;
using System;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Adds a weighted mineral bonus when a player chops a mature tree on a marked tile.</summary>
    [HarmonyPatch(typeof(Plant), nameof(Plant.PlantCollected))]
    internal static class MineralizedForestPatch
    {
        private static void Prefix(Plant __instance, Pawn by, PlantDestructionMode plantDestructionMode,
            out TreeCutState __state)
        {
            __state = null;
            if (__instance == null || plantDestructionMode != PlantDestructionMode.Chop
                || __instance.def?.plant?.IsTree != true
                || __instance.Map == null || __instance.PositionHeld == IntVec3.Invalid)
                return;

            bool playerChop = by?.Faction?.IsPlayer == true;
            bool villageMap = VillageConstructionService.GetProject(__instance.Map)?.Enabled == true;
            if (!playerChop && !villageMap) return;

            int tileId = __instance.Map.Tile;
            EasternZhouLocalTerrainLayoutWorldComponent component = Find.World?.GetComponent<
                EasternZhouLocalTerrainLayoutWorldComponent>();
            bool mineralizedBonus = playerChop && component?.IsMineralizedForestTile(tileId) == true;
            if (!mineralizedBonus && !villageMap) return;

            __state = new TreeCutState(__instance.Map, __instance.PositionHeld,
                Math.Max(1, __instance.YieldNow()), mineralizedBonus, VillagePerformanceDiagnostics.Begin());
        }

        private static void Postfix(Plant __instance, TreeCutState __state)
        {
            if (__state == null) return;

            if (__state.MineralizedBonus && __instance?.Destroyed == true)
            {
                int roll = Rand.Range(0, 100);
                ThingDef mineral;
                float outputRatio;
                if (roll < 45) { mineral = Resource("Steel"); outputRatio = 1f / 4f; }
                else if (roll < 85) { mineral = Resource("Plasteel"); outputRatio = 1f / 4f; }
                else if (roll < 95) { mineral = Resource("Uranium"); outputRatio = 1f / 6f; }
                else { mineral = Resource("Gold"); outputRatio = 1f / 8f; }

                if (mineral != null)
                {
                    int count = Math.Max(1, (int)Math.Round(__state.WoodYield * outputRatio,
                        MidpointRounding.AwayFromZero));
                    Thing bonus = ThingMaker.MakeThing(mineral);
                    bonus.stackCount = count;
                    GenPlace.TryPlaceThing(bonus, __state.Cell, __state.Map, ThingPlaceMode.Near);
                }
            }
            VillagePerformanceDiagnostics.Report("TreeHarvest", __state.Map, __state.StartedAt,
                "cell=" + __state.Cell + ", mineralBonus=" + __state.MineralizedBonus);
        }

        private static ThingDef Resource(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null)
                Log.ErrorOnce("[RimHistory] Mineralized Forest could not find resource ThingDef " + defName + ".",
                    Gen.HashCombineInt("MineralizedForest".GetHashCode(), defName.GetHashCode()));
            return def;
        }

        private sealed class TreeCutState
        {
            public readonly Map Map;
            public readonly IntVec3 Cell;
            public readonly int WoodYield;
            public readonly bool MineralizedBonus;
            public readonly long StartedAt;

            public TreeCutState(Map map, IntVec3 cell, int woodYield, bool mineralizedBonus, long startedAt)
            {
                Map = map;
                Cell = cell;
                WoodYield = woodYield;
                MineralizedBonus = mineralizedBonus;
                StartedAt = startedAt;
            }
        }
    }
}
