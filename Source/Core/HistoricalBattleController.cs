using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
            foreach (HistoricalCharacterDef character in DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                .Where(def => def != null && def.eventId == eventDef.defName && def.requiresActualBattleDeath))
            {
                // Older in-flight saves can legitimately lack characters added by a newer mod version.
                // Such saves keep their original victory rules and must never spawn a replacement Pawn.
                if (!manager.TryGetHistoricalCharacter(character.uniqueId, out Pawn pawn)) continue;
                if (pawn != null && !pawn.Dead) return false;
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

            ContinueAttackingDownedHistoricalTargets(instance, eventDef, map);

            if (now % RetryIntervalTicks < ControllerIntervalTicks)
                CheckBattleStall(instance, eventDef, map);
        }

        private static void ContinueAttackingDownedHistoricalTargets(HistoricalEventInstance instance,
            HistoricalEventDef eventDef, Map map)
        {
            HistoricalEventManager manager = HistoricalEventManager.Current;
            List<string> targetIds = (eventDef.victoryConditions ?? new List<HistoricalVictoryCondition>())
                .Where(condition => condition?.type == "HistoricalCharacterDeath")
                .Select(condition => condition.historicalCharacterId).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
            HistoricalBattlePhaseDef phaseConfig = DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == eventDef.defName);
            if (!string.IsNullOrWhiteSpace(phaseConfig?.zhengDukeUniqueId))
                targetIds.Add(phaseConfig.zhengDukeUniqueId);

            instance.historicalExecutionTargetsStarted = instance.historicalExecutionTargetsStarted
                ?? new List<string>();
            List<KeyValuePair<string, Pawn>> activeTargets = new List<KeyValuePair<string, Pawn>>();
            foreach (string targetId in targetIds.Distinct())
            {
                if (!manager.TryGetHistoricalCharacter(targetId, out Pawn target)
                    || target == null || target.Dead || target.Destroyed || !target.Spawned || target.Map != map)
                    continue;

                bool executionStarted = instance.historicalExecutionTargetsStarted.Contains(targetId);
                if (!executionStarted && !target.Downed) continue;
                if (!executionStarted)
                {
                    instance.historicalExecutionTargetsStarted.Add(targetId);
                    Log.Message("[RimHistory] Historical target '" + targetId
                        + "' is downed. Enemy historical forces will keep attacking until death.");
                }
                activeTargets.Add(new KeyValuePair<string, Pawn>(targetId, target));
            }
            if (activeTargets.Count == 0) return;

            HashSet<Pawn> activeTargetPawns = new HashSet<Pawn>(activeTargets.Select(pair => pair.Value));
            List<Pawn> attackers = (instance.armies ?? new List<HistoricalArmyRuntime>())
                .Where(army => army?.faction != null && activeTargets.Any(target => army.faction != target.Value.Faction))
                .SelectMany(army => army.members ?? new List<Pawn>())
                .Where(pawn => IsActiveOnMap(pawn, map) && !activeTargetPawns.Contains(pawn)
                    && activeTargets.Any(target => pawn.Faction != target.Value.Faction))
                .Distinct().ToList();

            Dictionary<Pawn, int> attackersPerTarget = activeTargets.ToDictionary(pair => pair.Value, _ => 0);
            HashSet<Pawn> assignedAttackers = new HashSet<Pawn>();
            foreach (Pawn attacker in attackers)
            {
                Pawn alreadyTargeted = attacker.jobs?.curJob?.targetA.Thing as Pawn;
                if (alreadyTargeted == null || !attackersPerTarget.ContainsKey(alreadyTargeted)
                    || (attacker.jobs.curJob.def != JobDefOf.AttackMelee
                        && attacker.jobs.curJob.def != JobDefOf.AttackStatic)) continue;
                attackersPerTarget[alreadyTargeted]++;
                assignedAttackers.Add(attacker);
            }

            foreach (Pawn attacker in attackers.Where(pawn => !assignedAttackers.Contains(pawn)))
            {
                KeyValuePair<string, Pawn> target = activeTargets
                    .Where(pair => attacker.Faction != pair.Value.Faction)
                    .OrderBy(pair => attackersPerTarget[pair.Value]).FirstOrDefault();
                if (target.Value == null) continue;
                Verb attackVerb = attacker.TryGetAttackVerb(target.Value, allowManualCastWeapons: false, allowTurrets: false)
                    ?? attacker.equipment?.Primary?.TryGetComp<CompEquippable>()?.PrimaryVerb;
                JobDef jobDef = attackVerb?.verbProps?.IsMeleeAttack == false
                    ? JobDefOf.AttackStatic : JobDefOf.AttackMelee;
                attacker.jobs?.StopAll(false, true);
                attacker.pather?.StopDead();
                if (attacker.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(jobDef, target.Value), JobTag.Misc) == true)
                {
                    attackersPerTarget[target.Value]++;
                }
            }
        }

        private static void EnsureAssaultLord(HistoricalEventInstance instance,
            HistoricalArmyRuntime runtime, Map map)
        {
            List<Pawn> historicalCharacters = (instance.historicalCharacters
                ?? new List<HistoricalCharacterRuntime>()).Where(record => record?.pawn != null)
                .Select(record => record.pawn).ToList();
            List<Pawn> soldiers = (runtime.members ?? new List<Pawn>()).Where(pawn => pawn != null
                && !historicalCharacters.Contains(pawn) && !HistoricalBattlePhaseController.IsHeldPawn(pawn)
                && IsActiveOnMap(pawn, map)).ToList();
            AttachToAssaultLord(runtime.faction, soldiers, map, canTimeoutOrFlee: true);

            foreach (Pawn character in historicalCharacters.Where(pawn => runtime.members?.Contains(pawn) == true
                && !HistoricalBattlePhaseController.IsHeldPawn(pawn) && IsActiveOnMap(pawn, map)))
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

        public static void RecordCombatInteraction(Thing victim, DamageInfo damageInfo)
        {
            if (victim?.Map == null || victim.Map.IsPocketMap || !victim.Map.Tile.Valid) return;
            HistoricalEventInstance instance = HistoricalEventManager.Current?
                .GetLiveEventForTile((int)victim.Map.Tile);
            if (instance == null || !instance.combatantsGenerated) return;
            Thing attacker = damageInfo.Instigator;
            if (attacker == null) return;
            bool attackerIsHistorical = IsHistoricalCombatant(instance, attacker);
            bool victimIsHistorical = IsHistoricalCombatant(instance, victim);
            if (attackerIsHistorical && !victimIsHistorical && victim.Faction != null
                && victim.Faction != Faction.OfPlayer)
                AddThirdPartyFaction(instance.battleReport, victim.Faction);
            if (victimIsHistorical && !attackerIsHistorical && attacker.Faction != null
                && attacker.Faction != Faction.OfPlayer)
                AddThirdPartyFaction(instance.battleReport, attacker.Faction);
        }

        private static bool IsHistoricalCombatant(HistoricalEventInstance instance, Thing thing) =>
            thing is Pawn pawn && instance.historicalArmyPawns?.Contains(pawn) == true
            || thing.Faction != null && instance.historicalArmyFactions?.Contains(thing.Faction) == true;

        private static void AddThirdPartyFaction(HistoricalBattleReport report, Faction faction)
        {
            if (report == null || faction == null) return;
            report.hasLiveBattleData = true;
            report.thirdPartyFactions = report.thirdPartyFactions ?? new List<string>();
            string label = faction.Name.NullOrEmpty() ? faction.def?.LabelCap.ToString() : faction.Name;
            if (!label.NullOrEmpty() && !report.thirdPartyFactions.Contains(label))
                report.thirdPartyFactions.Add(label);
        }

        private static void RecordHistoricalCharacterDeath(Pawn pawn, object[] args)
        {
            if (pawn == null || pawn.Map == null || !pawn.Map.Tile.Valid) return;
            HistoricalEventInstance instance = HistoricalEventManager.Current?
                .GetLiveEventForTile((int)pawn.Map.Tile);
            HistoricalCharacterRuntime character = instance?.historicalCharacters?
                .FirstOrDefault(record => record?.pawn == pawn);
            if (character == null) return;
            HistoricalBattlePhaseController.NotifyCommanderDeath(instance, instance.Definition, character.uniqueId);

            DamageInfo? damage = args?.OfType<DamageInfo>().Select(info => (DamageInfo?)info).FirstOrDefault();
            if (damage.HasValue)
            {
                Thing instigator = damage.Value.Instigator;
                string cause = damage.Value.Def?.LabelCap.ToString();
                if (instigator != null)
                    cause = instigator.LabelShort + (cause.NullOrEmpty() ? string.Empty : "（" + cause + "）");
                instance.battleReport = instance.battleReport ?? new HistoricalBattleReport();
                instance.battleReport.historicalTargetDeathCause = cause;
                if (instigator != null && !IsHistoricalCombatant(instance, instigator)
                    && instigator.Faction != null && instigator.Faction != Faction.OfPlayer)
                    AddThirdPartyFaction(instance.battleReport, instigator.Faction);
            }
        }

        public static void OrderSurvivorsToExit(HistoricalEventInstance instance)
        {
            if (instance == null || instance.survivorsOrderedToExit) return;
            instance.survivorsOrderedToExit = true;
            HistoricalEventManager.Current?.MarkHistoricalBattleforceForDeparture(instance);
            foreach (Map map in Find.Maps?.Where(candidate => candidate != null && candidate.Tile.Valid
                && (int)candidate.Tile == instance.targetTileId) ?? Enumerable.Empty<Map>())
            {
                HistoricalEventManager manager = HistoricalEventManager.Current;
                foreach (HistoricalArmyRuntime army in instance.armies ?? new List<HistoricalArmyRuntime>())
                {
                    List<IntVec3> exits = manager?.GetArmyExitCells(instance.eventId, army.armyId, map)
                        ?.Where(cell => cell.InBounds(map) && cell.Standable(map)).ToList()
                        ?? new List<IntVec3>();
                    if (exits.Count == 0)
                    {
                        Log.Warning("[RimHistory] No usable ExitZone cell for surviving army '"
                            + army.armyId + "' on Tile " + instance.targetTileId + ".");
                        continue;
                    }
                    foreach (Pawn pawn in (army.members ?? new List<Pawn>()).Where(member =>
                        member != null && !member.Dead && !member.Destroyed && !member.Downed
                        && member.Spawned && member.Map == map
                        && !HistoricalReliefUtility.IsPatient(instance, member)))
                    {
                        IntVec3 exit = exits.Where(cell => map.reachability.CanReach(pawn.Position, cell,
                                PathEndMode.OnCell, TraverseParms.For(pawn, Danger.Deadly)))
                            .OrderBy(cell => cell.DistanceToSquared(pawn.Position))
                            .DefaultIfEmpty(IntVec3.Invalid).First();
                        if (!exit.IsValid) continue;
                        pawn.jobs?.StopAll(false, true);
                        pawn.pather?.StopDead();
                        pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, exit), JobTag.Misc);
                    }
                }
            }
        }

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

        public static void Stop(HistoricalEventInstance instance, bool cancelJobs = false)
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
            if (!cancelJobs) return;
            foreach (Pawn pawn in eventPawns.Where(member => member != null && !member.Dead && !member.Destroyed))
            {
                pawn.jobs?.StopAll(false, true);
                pawn.pather?.StopDead();
            }
        }

        [HarmonyPatch]
        private static class HistoricalCharacterDeathRecordPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Pawn)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "Kill" && method.GetParameters()
                    .Any(parameter => parameter.ParameterType == typeof(DamageInfo?)));

            private static void Prefix(Pawn __instance, object[] __args) =>
                RecordHistoricalCharacterDeath(__instance, __args);
        }
    }
}
