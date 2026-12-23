using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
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
            if (__instance == null || by?.Faction == null || !by.Faction.IsPlayer
                || plantDestructionMode != PlantDestructionMode.Chop
                || __instance.def?.plant?.IsTree != true || __instance.Growth < 1f
                || __instance.Map == null || __instance.PositionHeld == IntVec3.Invalid)
                return;

            int tileId = __instance.Map.Tile;
            EasternZhouLocalTerrainLayoutWorldComponent component = Find.World?.GetComponent<
                EasternZhouLocalTerrainLayoutWorldComponent>();
            if (component?.IsMineralizedForestTile(tileId) != true) return;

            __state = new TreeCutState(__instance.Map, __instance.PositionHeld,
                Math.Max(1, __instance.YieldNow()));
        }

        private static void Postfix(Plant __instance, TreeCutState __state)
        {
            if (__state == null || __instance == null || !__instance.Destroyed) return;

            int roll = Rand.Range(0, 100);
            ThingDef mineral;
            float outputRatio;
            if (roll < 60) { mineral = Resource("Steel"); outputRatio = 1f / 4f; }
            else if (roll < 75) { mineral = Resource("Plasteel"); outputRatio = 1f / 8f; }
            else if (roll < 85) { mineral = Resource("Uranium"); outputRatio = 1f / 8f; }
            else if (roll < 92) { mineral = Resource("Silver"); outputRatio = 1f / 4f; }
            else if (roll < 97) { mineral = Resource("Gold"); outputRatio = 1f / 15f; }
            else { mineral = Resource("Jade"); outputRatio = 1f / 10f; }

            if (mineral == null) return;
            int count = Math.Max(1, (int)Math.Round(__state.WoodYield * outputRatio,
                MidpointRounding.AwayFromZero));
            Thing bonus = ThingMaker.MakeThing(mineral);
            bonus.stackCount = count;
            GenPlace.TryPlaceThing(bonus, __state.Cell, __state.Map, ThingPlaceMode.Near);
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

            public TreeCutState(Map map, IntVec3 cell, int woodYield)
            {
                Map = map;
                Cell = cell;
                WoodYield = woodYield;
            }
        }
    }
}
