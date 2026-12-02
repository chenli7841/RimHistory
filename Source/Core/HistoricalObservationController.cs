using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Starts and ends witness restrictions using the static tile-template marker data.</summary>
    internal static class HistoricalObservationController
    {
        private const string BeaconDefName = "HistoricalObservationBeacon";
        internal static readonly HashSet<Pawn> CorrectingTeleports = new HashSet<Pawn>();
        internal static readonly HashSet<Pawn> EvacuationPaths = new HashSet<Pawn>();

        public static bool TryBegin(HistoricalEventInstance instance, HistoricalEventDef def)
        {
            if (instance == null || def == null) return false;
            Map map = FindWitnessMap(instance.targetTileId);
            if (map == null)
            {
                Log.Error("[RimHistory] Cannot begin live historical event '" + def.defName
                    + "': no player map is loaded on Tile " + instance.targetTileId + ".");
                return false;
            }

            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (templates == null)
            {
                Log.Error("[RimHistory] Cannot begin live historical event '" + def.defName
                    + "': tile-template marker data is unavailable.");
                return false;
            }

            EasternZhouBattleMarker beaconMarker = templates.GetRequiredMarker(map,
                def.observationBeaconMarkerId, "ObservationBeacon", "Point");
            EasternZhouBattleMarker zoneMarker = templates.GetRequiredMarker(map,
                def.observationZoneMarkerId, "ObservationZone", "Zone");
            EasternZhouBattleMarker gateMarker = null;
            if (!string.IsNullOrWhiteSpace(def.observationExitGateMarkerId))
                gateMarker = templates.GetRequiredMarker(map, def.observationExitGateMarkerId,
                    "ObservationExitGate", "Zone");
            if (beaconMarker == null || zoneMarker == null
                || (!string.IsNullOrWhiteSpace(def.observationExitGateMarkerId) && gateMarker == null))
                return false;

            if (!templates.TryGetPointCell(map, beaconMarker.Id, out IntVec3 beaconCell))
            {
                Log.Error("[RimHistory] Observation beacon marker '" + beaconMarker.Id
                    + "' has no usable point cell on Tile " + instance.targetTileId + ".");
                return false;
            }

            HashSet<IntVec3> gateCells = gateMarker == null
                ? new HashSet<IntVec3>()
                : new HashSet<IntVec3>(templates.GetZoneCells(map, gateMarker.Id));
            List<Pawn> pawns = CollectPlayerUnits(map);
            List<IntVec3> destinations = GetZoneCells(templates, map, zoneMarker.Id)
                .Where(cell => cell != beaconCell && !gateCells.Contains(cell)
                    && IsSuitableDestination(map, cell, pawns))
                .OrderBy(cell => cell.DistanceToSquared(beaconCell))
                .ToList();
            if (destinations.Count < pawns.Count)
            {
                Log.Error("[RimHistory] Cannot safely transfer " + pawns.Count
                    + " player unit(s) for event '" + def.defName + "': observation zone '"
                    + zoneMarker.Id + "' has only " + destinations.Count + " usable cell(s) on Tile "
                    + instance.targetTileId + ". No units were transferred.");
                return false;
            }

            for (int index = 0; index < pawns.Count; index++)
            {
                Pawn pawn = pawns[index];
                pawn.jobs?.StopAll(false, true);
                pawn.pather?.StopDead();
                if (pawn.Spawned)
                    pawn.DeSpawn();
                else if (pawn.ParentHolder?.GetDirectlyHeldThings()?.Remove(pawn) != true)
                {
                    Log.Error("[RimHistory] Could not detach player pawn " + pawn
                        + " from its holder while starting event '" + def.defName + "'.");
                    return false;
                }

                GenSpawn.Spawn(pawn, destinations[index], map, WipeMode.Vanish);
            }

            if (!EnsureBeacon(map, templates, beaconMarker, beaconCell)) return false;

            instance.playerUnitsTransferred = true;
            instance.observationRestrictionActive = true;
            instance.observationGateClosed = gateMarker != null;
            Log.Message("[RimHistory] Transferred " + pawns.Count + " player unit(s) to observation zone '"
                + zoneMarker.Id + "' around beacon '" + beaconMarker.Id + "' for event '"
                + def.defName + "' on Tile " + instance.targetTileId + ".");
            if (gateMarker == null)
                Log.Warning("[RimHistory] Event '" + def.defName
                    + "' has no configured ObservationExitGate marker; the ObservationZone boundary is enforced without a separate gate.");
            return true;
        }

        public static void Restore(HistoricalEventInstance instance, HistoricalEventDef def)
        {
            if (instance == null || def == null || !instance.playerUnitsTransferred) return;
            Map map = FindMap(instance.targetTileId);
            if (map == null) return;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = templates?.GetRequiredMarker(map,
                def.observationBeaconMarkerId, "ObservationBeacon", "Point");
            if (marker == null || !templates.TryGetPointCell(map, marker.Id, out IntVec3 cell)) return;
            EnsureBeacon(map, templates, marker, cell);
        }

        public static void End(HistoricalEventInstance instance)
        {
            if (instance == null) return;
            instance.observationRestrictionActive = false;
            instance.observationGateClosed = false;
        }

        public static bool IsObservationRestricted(Map map, out HistoricalEventInstance instance,
            out HistoricalEventDef def)
        {
            instance = null;
            def = null;
            if (map == null || map.IsPocketMap || !map.Tile.Valid) return false;
            instance = HistoricalEventManager.Current?.GetLiveEventForTile((int)map.Tile);
            def = instance?.Definition;
            return instance != null && def != null;
        }

        public static bool IsAllowedCell(Map map, IntVec3 cell)
        {
            if (!IsObservationRestricted(map, out HistoricalEventInstance instance, out HistoricalEventDef def))
                return true;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (templates == null || !cell.InBounds(map)
                || !templates.IsCellInMarkerZone(map, def.observationZoneMarkerId, cell)) return false;
            if (!instance.observationGateClosed || string.IsNullOrWhiteSpace(def.observationExitGateMarkerId))
                return true;
            return !templates.IsCellInMarkerZone(map, def.observationExitGateMarkerId, cell);
        }

        public static bool IsTileEvacuationDestination(Pawn pawn, IntVec3 destination)
        {
            Map map = pawn?.Map;
            return IsObservationRestricted(map, out _, out _)
                && destination.InBounds(map)
                && (destination.x == 0 || destination.z == 0
                    || destination.x == map.Size.x - 1 || destination.z == map.Size.z - 1);
        }

        public static bool IsPlayerUnit(Pawn pawn) => pawn != null && !pawn.Dead
            && pawn.Faction == Faction.OfPlayer;

        public static bool TryFindNearestAllowedCell(Map map, IntVec3 from, Pawn movingPawn,
            out IntVec3 destination)
        {
            destination = IntVec3.Invalid;
            if (!IsObservationRestricted(map, out _, out _)) return false;
            List<IntVec3> cells = map.AllCells.Where(cell => IsAllowedCell(map, cell)
                    && IsSuitableDestination(map, cell, null, movingPawn))
                .OrderBy(cell => cell.DistanceToSquared(from)).Take(1).ToList();
            if (cells.Count == 0) return false;
            destination = cells[0];
            return true;
        }

        private static List<IntVec3> GetZoneCells(EasternZhouLocalTerrainLayoutWorldComponent templates,
            Map map, string markerId) => templates.GetZoneCells(map, markerId);

        private static Map FindWitnessMap(int tileId)
        {
            foreach (Map map in Find.Maps ?? new List<Map>())
            {
                if (map == null || map.IsPocketMap || !map.Tile.Valid || (int)map.Tile != tileId) continue;
                if (CollectPlayerUnits(map).Any(pawn => pawn.IsColonist && !pawn.Dead)) return map;
            }
            return null;
        }

        private static Map FindMap(int tileId) => (Find.Maps ?? new List<Map>())
            .FirstOrDefault(map => map != null && !map.IsPocketMap && map.Tile.Valid && (int)map.Tile == tileId);

        private static List<Pawn> CollectPlayerUnits(Map map)
        {
            HashSet<Pawn> pawns = new HashSet<Pawn>();
            HashSet<IThingHolder> visited = new HashSet<IThingHolder>();
            foreach (Pawn pawn in map.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                if (IsPlayerUnit(pawn)) pawns.Add(pawn);
            foreach (Thing thing in map.listerThings?.AllThings ?? new List<Thing>())
                if (thing is IThingHolder holder) CollectHeldPlayerUnits(holder, visited, pawns);
            return pawns.ToList();
        }

        private static void CollectHeldPlayerUnits(IThingHolder holder, HashSet<IThingHolder> visited,
            HashSet<Pawn> pawns)
        {
            if (holder == null || !visited.Add(holder)) return;
            ThingOwner owner = holder.GetDirectlyHeldThings();
            if (owner != null)
            {
                foreach (Thing thing in owner)
                {
                    if (thing is Pawn pawn && IsPlayerUnit(pawn)) pawns.Add(pawn);
                    if (thing is IThingHolder child) CollectHeldPlayerUnits(child, visited, pawns);
                }
            }
            List<IThingHolder> children = new List<IThingHolder>();
            holder.GetChildHolders(children);
            foreach (IThingHolder child in children) CollectHeldPlayerUnits(child, visited, pawns);
        }

        private static bool IsSuitableDestination(Map map, IntVec3 cell, List<Pawn> movingPawns,
            Pawn movingPawn = null)
        {
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.GetEdifice(map) != null) return false;
            foreach (Thing thing in map.thingGrid.ThingsListAt(cell))
            {
                if (thing == null || thing.Destroyed || thing == movingPawn) continue;
                if (thing is Pawn pawn)
                {
                    if (movingPawns?.Contains(pawn) == true) continue;
                    return false;
                }
                if (thing.def.category == ThingCategory.Item) return false;
                if (thing.def.passability == Traversability.Impassable) return false;
            }
            return true;
        }

        private static bool EnsureBeacon(Map map, EasternZhouLocalTerrainLayoutWorldComponent templates,
            EasternZhouBattleMarker marker, IntVec3 cell)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(BeaconDefName);
            if (def == null)
            {
                Log.Error("[RimHistory] ThingDef '" + BeaconDefName + "' is missing; cannot create an observation beacon.");
                return false;
            }
            List<HistoricalObservationBeacon> beacons = map.listerThings.ThingsOfDef(def)
                .OfType<HistoricalObservationBeacon>().ToList();
            HistoricalObservationBeacon beacon = beacons.FirstOrDefault();
            foreach (HistoricalObservationBeacon duplicate in beacons.Skip(1))
                duplicate.DeSpawn();
            if (beacon != null)
            {
                if (beacon.Position != cell)
                {
                    if (!IsBeaconCellUsable(map, cell, beacon))
                    {
                        Log.Error("[RimHistory] Observation beacon marker '" + marker.Id
                            + "' maps to an occupied or impassable cell on Tile " + (int)map.Tile + ".");
                        return false;
                    }
                    beacon.DeSpawn();
                    GenSpawn.Spawn(beacon, cell, map, WipeMode.Vanish);
                }
                return true;
            }
            if (!IsBeaconCellUsable(map, cell, null))
            {
                Log.Error("[RimHistory] Observation beacon marker '" + marker.Id
                    + "' maps to an occupied or impassable cell on Tile " + (int)map.Tile + ".");
                return false;
            }
            HistoricalObservationBeacon created = (HistoricalObservationBeacon)ThingMaker.MakeThing(def);
            GenSpawn.Spawn(created, cell, map, WipeMode.Vanish);
            return created.Spawned;
        }

        private static bool IsBeaconCellUsable(Map map, IntVec3 cell, HistoricalObservationBeacon existing)
        {
            if (!cell.InBounds(map) || !cell.Standable(map)) return false;
            if (cell.GetEdifice(map) != null && cell.GetEdifice(map) != existing) return false;
            return !map.thingGrid.ThingsListAt(cell).Any(thing => thing != null && !thing.Destroyed
                && thing != existing && (thing is Pawn || thing.def.category == ThingCategory.Item
                    || thing.def.passability == Traversability.Impassable));
        }
    }

    public sealed class HistoricalObservationBeacon : Building { }

    [HarmonyPatch(typeof(Pawn_PathFollower), nameof(Pawn_PathFollower.StartPath))]
    internal static class HistoricalObservationStartPathPatch
    {
        private static bool Prefix(Pawn_PathFollower __instance, LocalTargetInfo dest, Pawn ___pawn)
        {
            if (!HistoricalObservationController.IsPlayerUnit(___pawn)) return true;
            if (HistoricalObservationController.IsTileEvacuationDestination(___pawn, dest.Cell))
            {
                HistoricalObservationController.EvacuationPaths.Add(___pawn);
                return true;
            }
            HistoricalObservationController.EvacuationPaths.Remove(___pawn);
            if (HistoricalObservationController.IsAllowedCell(___pawn.Map, dest.Cell)) return true;
            __instance.StopDead();
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), "TryEnterNextPathCell")]
    internal static class HistoricalObservationPathStepPatch
    {
        private static bool Prefix(Pawn_PathFollower __instance, Pawn ___pawn, IntVec3 ___nextCell)
        {
            if (!HistoricalObservationController.IsPlayerUnit(___pawn)) return true;
            if (HistoricalObservationController.EvacuationPaths.Contains(___pawn)) return true;
            if (HistoricalObservationController.IsTileEvacuationDestination(___pawn,
                __instance.Destination.Cell)) return true;
            if (HistoricalObservationController.IsAllowedCell(___pawn.Map, ___nextCell)) return true;
            __instance.StopDead();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class HistoricalObservationSpawnRestrictionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => typeof(GenSpawn)
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(method => method.Name == nameof(GenSpawn.Spawn)
                && method.GetParameters().Length >= 3
                && method.GetParameters()[0].ParameterType == typeof(Thing));

        private static bool Prefix(object[] __args, ref Thing __result)
        {
            Pawn pawn = __args.OfType<Pawn>().FirstOrDefault();
            Map map = __args.OfType<Map>().FirstOrDefault();
            int cellIndex = Array.FindIndex(__args, argument => argument is IntVec3);
            if (!HistoricalObservationController.IsPlayerUnit(pawn) || map == null || cellIndex < 0
                || HistoricalObservationController.IsAllowedCell(map, (IntVec3)__args[cellIndex])) return true;

            if (!HistoricalObservationController.TryFindNearestAllowedCell(map,
                (IntVec3)__args[cellIndex], pawn, out IntVec3 allowedCell))
            {
                Log.Error("[RimHistory] Prevented spawning player pawn " + pawn + " outside the active observation zone; "
                    + "no safe observation cell was available on Tile " + (int)map.Tile + ".");
                __result = null;
                return false;
            }
            __args[cellIndex] = allowedCell;
            return true;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_Teleported))]
    internal static class HistoricalObservationTeleportPatch
    {
        private static void Postfix(Pawn __instance)
        {
            HistoricalObservationController.EvacuationPaths.Remove(__instance);
            if (!HistoricalObservationController.IsPlayerUnit(__instance) || !__instance.Spawned
                || HistoricalObservationController.IsAllowedCell(__instance.Map, __instance.Position)) return;
            if (!HistoricalObservationController.TryFindNearestAllowedCell(__instance.Map,
                __instance.Position, __instance, out IntVec3 cell))
            {
                Log.Error("[RimHistory] Could not return teleported player pawn " + __instance
                    + " to its observation zone on Tile " + (int)__instance.Map.Tile + ".");
                return;
            }
            __instance.jobs?.StopAll(false, true);
            __instance.pather?.StopDead();
            if (!HistoricalObservationController.CorrectingTeleports.Add(__instance)) return;
            try
            {
                Map map = __instance.Map;
                __instance.DeSpawn();
                GenSpawn.Spawn(__instance, cell, map, WipeMode.Vanish);
            }
            finally
            {
                HistoricalObservationController.CorrectingTeleports.Remove(__instance);
            }
        }
    }
}
