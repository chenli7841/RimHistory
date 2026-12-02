using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimHistory.Core
{
    /// <summary>Runs local historical combat, reinforcement waves, and configured victory checks.</summary>
    internal static class HistoricalBattleController
    {
        private const int ControllerIntervalTicks = 60;
        private const int RetryIntervalTicks = 2500;
        private static readonly HashSet<string> MissingTargetWarnings = new HashSet<string>();

        public static bool HistoricalGoalAchieved(HistoricalEventInstance instance,
            HistoricalEventDef eventDef)
        {
            if (instance == null || eventDef?.victoryConditions == null
                || eventDef.victoryConditions.Count == 0) return false;
            HistoricalEventManager manager = HistoricalEventManager.Current;
            foreach (HistoricalVictoryCondition condition in eventDef.victoryConditions)
            {
                if (condition == null || condition.type != "HistoricalCharacterDeath") return false;
                if (!manager.TryGetHistoricalCharacter(condition.historicalCharacterId, out Pawn pawn))
                {
                    if (MissingTargetWarnings.Add(eventDef.defName + ":" + condition.historicalCharacterId))
                        Log.Error("[RimHistory] Historical victory target '" + condition.historicalCharacterId
                            + "' for event '" + eventDef.defName + "' has no generated Pawn reference.");
                    return false;
                }
                if (!pawn.Dead) return false;
            }
            return true;
        }

        public static void Tick(HistoricalEventInstance instance, HistoricalEventDef eventDef, long now)
        {
            if (instance == null || eventDef == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation
                || !instance.combatantsGenerated || now - instance.lastBattleControllerTick < ControllerIntervalTicks)
                return;
            instance.lastBattleControllerTick = now;
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map == null) return;

            HistoricalEventManager manager = HistoricalEventManager.Current;
            foreach (HistoricalArmyDef armyDef in eventDef.armies ?? new List<HistoricalArmyDef>())
            {
                HistoricalArmyRuntime runtime = instance.armies?.FirstOrDefault(item =>
                    item != null && item.armyId == armyDef?.armyId);
                if (runtime == null || armyDef == null) continue;
                EnsureAssaultLord(instance, runtime, map);
                if (armyDef.reinforcementsEnabled)
                    TryReinforce(instance, eventDef, armyDef, runtime, map, now);
            }

            if (now % RetryIntervalTicks < ControllerIntervalTicks)
                CheckBattleStall(instance, eventDef, map);
        }

        private static void EnsureAssaultLord(HistoricalEventInstance instance,
            HistoricalArmyRuntime runtime, Map map)
        {
            List<Pawn> historicalCharacters = (instance.historicalCharacters
                ?? new List<HistoricalCharacterRuntime>()).Where(record => record?.pawn != null)
                .Select(record => record.pawn).ToList();
            List<Pawn> soldiers = (runtime.members ?? new List<Pawn>()).Where(pawn => pawn != null
                && !historicalCharacters.Contains(pawn) && IsActiveOnMap(pawn, map)).ToList();
            AttachToAssaultLord(runtime.faction, soldiers, map, canTimeoutOrFlee: true);

            foreach (Pawn character in historicalCharacters.Where(pawn => runtime.members?.Contains(pawn) == true
                && IsActiveOnMap(pawn, map)))
                AttachToAssaultLord(character.Faction, new List<Pawn> { character }, map,
                    canTimeoutOrFlee: false);
        }

        private static void AttachToAssaultLord(Faction faction, List<Pawn> pawns, Map map,
            bool canTimeoutOrFlee)
        {
            if (faction == null || pawns == null || pawns.Count == 0) return;
            Lord assaultLord = pawns.Select(pawn => pawn.GetLord()).FirstOrDefault(lord => lord != null
                && lord.LordJob is LordJob_AssaultColony);
            if (assaultLord == null)
            {
                List<Pawn> withoutLord = pawns.Where(pawn => pawn.GetLord() == null).ToList();
                if (withoutLord.Count == 0) return;
                LordJob_AssaultColony job = new LordJob_AssaultColony(faction,
                    canKidnap: false,
                    canTimeoutOrFlee: canTimeoutOrFlee,
                    sappers: false,
                    useAvoidGridSmart: true,
                    canSteal: false,
                    breachers: false,
                    canPickUpOpportunisticWeapons: false);
                assaultLord = LordMaker.MakeNewLord(faction, job, map, withoutLord);
            }
            foreach (Pawn pawn in pawns)
                if (pawn.GetLord() == null) assaultLord.AddPawn(pawn);
        }

        private static void TryReinforce(HistoricalEventInstance instance, HistoricalEventDef eventDef,
            HistoricalArmyDef armyDef, HistoricalArmyRuntime runtime, Map map, long now)
        {
            int effectiveCount = GetEffectiveCombatantCount(instance, runtime, map);
            if (effectiveCount >= armyDef.reinforcementTriggerBelow
                || effectiveCount >= armyDef.maximumActiveCombatants) return;
            if (armyDef.reinforcementLimit >= 0
                && runtime.reinforcementsSpawned >= armyDef.reinforcementLimit) return;
            if (now - runtime.lastReinforcementAttemptTick < RetryIntervalTicks) return;
            if (runtime.lastReinforcementTick >= 0
                && now - runtime.lastReinforcementTick < armyDef.reinforcementCooldownTicks) return;

            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = templates?.GetMarkerById(map,
                armyDef.reinforcementSpawnZoneMarkerId);
            if (marker == null || marker.Type != "ReinforcementSpawnZone" || marker.Shape != "Zone")
            {
                if (!runtime.reinforcementMarkerWarningLogged)
                {
                    Log.Error("[RimHistory] Army '" + armyDef.armyId + "' cannot receive reinforcements: marker '"
                        + armyDef.reinforcementSpawnZoneMarkerId + "' is missing or is not a ReinforcementSpawnZone.");
                    runtime.reinforcementMarkerWarningLogged = true;
                }
                runtime.lastReinforcementAttemptTick = now;
                return;
            }

            int wanted = Rand.Range(armyDef.reinforcementMinBatchSize,
                armyDef.reinforcementMaxBatchSize + 1);
            int capacity = Math.Max(0, armyDef.maximumActiveCombatants - effectiveCount);
            int remaining = armyDef.reinforcementLimit < 0 ? int.MaxValue
                : Math.Max(0, armyDef.reinforcementLimit - runtime.reinforcementsSpawned);
            int batchSize = Math.Min(wanted, Math.Min(capacity, remaining));
            if (batchSize <= 0) return;

            runtime.lastReinforcementAttemptTick = now;
            if (!HistoricalArmyGenerator.TryGenerateReinforcements(instance, eventDef,
                armyDef, runtime, map, batchSize, out string error))
            {
                if (!runtime.reinforcementMarkerWarningLogged)
                {
                    Log.Warning("[RimHistory] Could not spawn reinforcements for army '" + armyDef.armyId
                        + "' on Tile " + instance.targetTileId + ": " + error);
                    runtime.reinforcementMarkerWarningLogged = true;
                }
                return;
            }

            runtime.reinforcementsSpawned += batchSize;
            runtime.lastReinforcementTick = now;
            runtime.reinforcementMarkerWarningLogged = false;
            Log.Message("[RimHistory] Spawned " + batchSize + " reinforcement(s) for army '"
                + armyDef.armyId + "' on Tile " + instance.targetTileId + ". Total reinforcements: "
                + runtime.reinforcementsSpawned + ".");
        }

        private static int GetEffectiveCombatantCount(HistoricalEventInstance instance,
            HistoricalArmyRuntime runtime, Map map)
        {
            HashSet<Pawn> characters = new HashSet<Pawn>((instance.historicalCharacters
                ?? new List<HistoricalCharacterRuntime>()).Where(record => record?.pawn != null)
                .Select(record => record.pawn));
            return (runtime.members ?? new List<Pawn>()).Count(pawn => pawn != null
                && !characters.Contains(pawn) && !pawn.Dead && !pawn.Destroyed && !pawn.Downed
                && pawn.Spawned && pawn.Map == map);
        }

        private static bool IsActiveOnMap(Pawn pawn, Map map) => pawn != null && !pawn.Dead
            && !pawn.Destroyed && !pawn.Downed && pawn.Spawned && pawn.Map == map;

        private static void CheckBattleStall(HistoricalEventInstance instance,
            HistoricalEventDef eventDef, Map map)
        {
            HistoricalEventManager manager = HistoricalEventManager.Current;
            foreach (HistoricalArmyDef armyDef in eventDef.armies ?? new List<HistoricalArmyDef>())
            {
                HistoricalArmyRuntime runtime = instance.armies?.FirstOrDefault(item =>
                    item != null && item.armyId == armyDef?.armyId);
                if (runtime == null) continue;
                int effective = GetEffectiveCombatantCount(instance, runtime, map);
                bool hasAssaultLord = (runtime.members ?? new List<Pawn>()).Any(pawn => pawn != null
                    && IsActiveOnMap(pawn, map) && pawn.GetLord()?.LordJob is LordJob_AssaultColony);
                if (effective > 0 && !hasAssaultLord)
                    Log.Warning("[RimHistory] Recreated missing assault Lord for army '" + runtime.armyId
                        + "' on Tile " + instance.targetTileId + ".");
            }

            foreach (HistoricalVictoryCondition condition in eventDef.victoryConditions
                ?? new List<HistoricalVictoryCondition>())
            {
                if (condition?.type != "HistoricalCharacterDeath"
                    || !manager.TryGetHistoricalCharacter(condition.historicalCharacterId, out Pawn target)
                    || target.Dead || target.Destroyed || !target.Spawned || target.Map != map) continue;
                bool enemyCanReach = (instance.armies ?? new List<HistoricalArmyRuntime>())
                    .Where(army => army != null && army.faction != target.Faction)
                    .SelectMany(army => army.members ?? new List<Pawn>())
                    .Any(pawn => IsActiveOnMap(pawn, map)
                        && map.reachability.CanReach(pawn.Position, target, PathEndMode.Touch,
                            TraverseParms.For(pawn, Danger.Deadly)));
                if (!enemyCanReach)
                    Log.Warning("[RimHistory] Historical target '" + condition.historicalCharacterId
                        + "' on Tile " + instance.targetTileId
                        + " cannot currently be reached by an active historical army member.");
            }
        }

        public static void Stop(HistoricalEventInstance instance)
        {
            if (instance == null) return;
            HashSet<Pawn> eventPawns = new HashSet<Pawn>(instance.historicalArmyPawns
                ?? new List<Pawn>());
            foreach (Map map in Find.Maps?.Where(candidate => candidate != null
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId)
                ?? Enumerable.Empty<Map>())
            {
                HashSet<Lord> lords = new HashSet<Lord>();
                foreach (Pawn pawn in eventPawns)
                {
                    Lord lord = pawn?.GetLord();
                    if (lord != null && lord.Map == map) lords.Add(lord);
                }
                foreach (Lord lord in lords)
                {
                    if (lord.ownedPawns != null && lord.ownedPawns.All(eventPawns.Contains))
                        map.lordManager.RemoveLord(lord);
                }
            }
        }
    }
}
