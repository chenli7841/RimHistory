using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Low-frequency, event-scoped reserve and protected-commander controls.</summary>
    public sealed class HistoricalBattlePhaseDef : Def
    {
        public string eventId;
        public string royalArmyId;
        public string enemyArmyId;
        public string commanderUniqueId;
        public string zhengDukeUniqueId;
        public string zhengDukeActorId;
        public string reserveGroupId;
        public string zhengReserveGroupId;
        public string commandPointMarkerId;
        public int commandRadiusCells = 5;
        public float weakeningRatio = 0.50f;
        public float reserveReleaseRatio = 0.20f;
        public float commanderReleaseRatio = 0.10f;
        public int bodyguardMaxReserveTicks = 10800;
        public int commanderMaxProtectedTicks = 18000;
        public float zhengReserveReleaseRatio = 0.50f;
        public int zhengMaxReserveTicks = 7200;
        public string battleStartedText;
        public string weakeningText;
        public string bodyguardsText;
        public string commanderExposedText;
        public string commanderDeathText;
        public string zhengEntersBattleText;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (!string.IsNullOrWhiteSpace(eventId)
                && DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId) == null) yield return "eventId must reference a HistoricalEventDef.";
            if (string.IsNullOrWhiteSpace(royalArmyId) || string.IsNullOrWhiteSpace(enemyArmyId)) yield return "Royal and enemy army IDs are required.";
            if (string.IsNullOrWhiteSpace(commanderUniqueId)) yield return "commanderUniqueId is required.";
            if (string.IsNullOrWhiteSpace(reserveGroupId)) yield return "reserveGroupId is required.";
            if (!string.IsNullOrWhiteSpace(zhengDukeUniqueId) && string.IsNullOrWhiteSpace(zhengReserveGroupId))
                yield return "zhengReserveGroupId is required when zhengDukeUniqueId is configured.";
            if (weakeningRatio < 0f || weakeningRatio > 1f || reserveReleaseRatio < 0f || reserveReleaseRatio > 1f
                || commanderReleaseRatio < 0f || commanderReleaseRatio > 1f) yield return "Battle ratios must be between 0 and 1.";
            if (zhengReserveReleaseRatio < 0f || zhengReserveReleaseRatio > 1f || zhengMaxReserveTicks < 1)
                yield return "Zheng reserve release settings are invalid.";
            if (bodyguardMaxReserveTicks < 1 || commanderMaxProtectedTicks < 1) yield return "Protection timeouts must be positive.";
            if (commandRadiusCells < 0) yield return "commandRadiusCells cannot be negative.";
        }
    }

    internal static class HistoricalBattlePhaseController
    {
        private const int CheckIntervalTicks = 60;

        public static void Tick(HistoricalEventInstance instance, HistoricalEventDef eventDef, long now)
        {
            if (instance == null || eventDef == null || !instance.battlePhasesEligible
                || instance.state != HistoricalEventState.Active || !instance.combatantsGenerated) return;
            HistoricalBattlePhaseDef config = DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == eventDef.defName);
            if (config == null) return;
            HistoricalBattlePhaseRuntime state = instance.battlePhase ?? (instance.battlePhase = new HistoricalBattlePhaseRuntime());
            if (state.phase == HistoricalBattlePhase.BattleFinished || state.phase == HistoricalBattlePhase.Aborted) return;
            if (state.lastCheckTick >= 0 && now - state.lastCheckTick < CheckIntervalTicks) return;
            state.lastCheckTick = now;

            HistoricalArmyRuntime royal = instance.armies?.FirstOrDefault(army => army?.armyId == config.royalArmyId);
            HistoricalArmyRuntime enemy = instance.armies?.FirstOrDefault(army => army?.armyId == config.enemyArmyId);
            if (royal == null || enemy == null) return;
            Pawn commander = instance.historicalCharacters?.FirstOrDefault(character =>
                character?.uniqueId == config.commanderUniqueId)?.pawn;
            if (state.phase == HistoricalBattlePhase.NotStarted)
            {
                state.combatStartTick = now;
                state.initialMainCount = MainMembers(instance, royal).Count(IsEffective);
                state.initialRoyalCount = RoyalMembers(instance, royal).Count(IsEffective);
                SetPhase(instance, state, HistoricalBattlePhase.MainBattle, now);
                Show(config.battleStartedText);
                ClearProtectedTargets(instance, royal, commander, config);
            }

            if (enemy.members == null || !enemy.members.Any(IsEffective))
            {
                SetPhase(instance, state, HistoricalBattlePhase.BattleFinished, now);
                return;
            }
            if (commander == null || commander.Destroyed || commander.Dead || !commander.Spawned)
            {
                SetPhase(instance, state, HistoricalBattlePhase.BattleFinished, now);
                return;
            }

            float mainRatio = state.initialMainCount <= 0 ? 0f
                : (float)MainMembers(instance, royal).Count(IsEffective) / state.initialMainCount;
            float totalRatio = state.initialRoyalCount <= 0 ? 0f
                : (float)RoyalMembers(instance, royal).Count(IsEffective) / state.initialRoyalCount;
            int elapsed = state.combatStartTick < 0 ? 0 : (int)Math.Min(int.MaxValue, now - state.combatStartTick);

            if (state.phase == HistoricalBattlePhase.MainBattle && mainRatio <= config.weakeningRatio)
            {
                SetPhase(instance, state, HistoricalBattlePhase.RoyalArmyWeakening, now);
                state.weakeningNarrationPlayed = true;
                Show(config.weakeningText);
            }
            if ((state.phase == HistoricalBattlePhase.MainBattle || state.phase == HistoricalBattlePhase.RoyalArmyWeakening)
                && (mainRatio <= config.reserveReleaseRatio || elapsed >= config.bodyguardMaxReserveTicks
                    || royal.reserveMembers == null || !royal.reserveMembers.Any(IsEffective)))
            {
                SetPhase(instance, state, HistoricalBattlePhase.BodyguardsEngaged, now);
                state.bodyguardsNarrationPlayed = true;
                ClearProtectedTargets(instance, royal, commander, config);
                Show(config.bodyguardsText);
            }
            if (!state.zhengReserveReleased && !string.IsNullOrWhiteSpace(config.zhengReserveGroupId)
                && (mainRatio <= config.zhengReserveReleaseRatio || elapsed >= config.zhengMaxReserveTicks))
            {
                state.zhengReserveReleased = true;
                HistoricalCinematicManager.ReleaseBattleGroup(eventDef.defName,
                    config.zhengReserveGroupId, config.zhengDukeActorId);
                ClearProtectedTargets(instance, royal, commander, config);
                bool dukeAlive = instance.historicalCharacters?.Any(character =>
                    character?.uniqueId == config.zhengDukeUniqueId && character.pawn != null
                    && !character.pawn.Dead && !character.pawn.Destroyed) == true;
                if (dukeAlive) Show(config.zhengEntersBattleText);
            }
            if (state.phase != HistoricalBattlePhase.CommanderExposed
                && (totalRatio <= config.commanderReleaseRatio || elapsed >= config.commanderMaxProtectedTicks))
            {
                SetPhase(instance, state, HistoricalBattlePhase.CommanderExposed, now);
                state.commanderNarrationPlayed = true;
                ClearProtectedTargets(instance, royal, commander, config);
                Show(config.commanderExposedText);
            }
        }

        private static List<Pawn> MainMembers(HistoricalEventInstance instance, HistoricalArmyRuntime army)
        {
            HashSet<Pawn> characters = new HashSet<Pawn>((instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>())
                .Where(record => record?.pawn != null).Select(record => record.pawn));
            return (army.members ?? new List<Pawn>()).Where(pawn => pawn != null && !characters.Contains(pawn)
                && !(army.reserveMembers?.Contains(pawn) == true)
                && !(army.secondaryReserveMembers?.Contains(pawn) == true)).ToList();
        }

        private static List<Pawn> RoyalMembers(HistoricalEventInstance instance, HistoricalArmyRuntime army)
        {
            HashSet<Pawn> characters = new HashSet<Pawn>((instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>())
                .Where(record => record?.pawn != null).Select(record => record.pawn));
            return (army.members ?? new List<Pawn>()).Where(pawn => pawn != null && !characters.Contains(pawn)).ToList();
        }

        private static bool IsEffective(Pawn pawn) => pawn != null && pawn.Spawned && !pawn.Dead
            && !pawn.Destroyed && !pawn.Downed
            && !(pawn.mindState?.mentalStateHandler?.CurStateDef?.defName?
                .IndexOf("Flee", StringComparison.OrdinalIgnoreCase) >= 0);

        public static bool IsHeldPawn(Pawn pawn)
        {
            if (pawn?.Map == null || pawn.Map.IsPocketMap || !pawn.Map.Tile.Valid) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetLiveEventForTile((int)pawn.Map.Tile);
            HistoricalBattlePhaseDef config = instance?.Definition == null ? null
                : DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading.FirstOrDefault(def => def.eventId == instance.eventId);
            if (instance == null || config == null || !instance.battlePhasesEligible
                || instance.battlePhase == null || instance.battlePhase.combatStartTick < 0) return false;
            HistoricalArmyRuntime royal = instance.armies?.FirstOrDefault(army => army?.armyId == config.royalArmyId);
            if (royal == null) return false;
            if ((royal.reserveMembers?.Contains(pawn) == true
                || royal.secondaryReserveMembers?.Contains(pawn) == true)
                && instance.battlePhase.phase != HistoricalBattlePhase.BodyguardsEngaged
                && instance.battlePhase.phase != HistoricalBattlePhase.CommanderExposed
                && instance.battlePhase.phase != HistoricalBattlePhase.BattleFinished
                && ((royal.reserveMembers?.Contains(pawn) == true
                        && (Find.TickManager?.TicksGame ?? 0) - instance.battlePhase.combatStartTick < config.bodyguardMaxReserveTicks)
                    || (royal.secondaryReserveMembers?.Contains(pawn) == true && !instance.battlePhase.zhengReserveReleased)))
                return true;
            bool isZhengDuke = !string.IsNullOrWhiteSpace(config.zhengDukeUniqueId)
                && instance.historicalCharacters?.Any(character => character?.uniqueId == config.zhengDukeUniqueId
                    && character.pawn == pawn) == true;
            if (isZhengDuke && !instance.battlePhase.zhengReserveReleased) return true;
            bool isCommander = instance.historicalCharacters?.Any(character => character?.uniqueId == config.commanderUniqueId
                && character.pawn == pawn) == true;
            return isCommander && instance.battlePhase.phase != HistoricalBattlePhase.CommanderExposed
                && instance.battlePhase.phase != HistoricalBattlePhase.BattleFinished
                && (Find.TickManager?.TicksGame ?? 0) - instance.battlePhase.combatStartTick < config.commanderMaxProtectedTicks;
        }

        public static bool IsProtectedTargetForFaction(Pawn target, Faction attackingFaction)
        {
            if (target?.Map == null || attackingFaction == null || !IsHeldPawn(target)) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetLiveEventForTile((int)target.Map.Tile);
            HistoricalBattlePhaseDef config = instance?.Definition == null ? null
                : DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading.FirstOrDefault(def => def.eventId == instance.eventId);
            return instance?.armies?.FirstOrDefault(army => army?.armyId == config?.enemyArmyId)?.faction == attackingFaction;
        }

        public static void NotifyCommanderDeath(HistoricalEventInstance instance, HistoricalEventDef eventDef,
            string historicalCharacterId)
        {
            if (instance?.battlePhase == null || !instance.battlePhasesEligible || eventDef == null) return;
            HistoricalBattlePhaseDef config = DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == eventDef.defName);
            if (config == null || config.commanderUniqueId != historicalCharacterId
                || instance.battlePhase.deathNarrationPlayed) return;
            instance.battlePhase.deathNarrationPlayed = true;
            SetPhase(instance, instance.battlePhase, HistoricalBattlePhase.BattleFinished, Find.TickManager?.TicksGame ?? 0);
            Show(config.commanderDeathText);
        }

        public static bool ReleaseReserveFromDevMode(HistoricalEventInstance instance)
        {
            if (!TryResolve(instance, out HistoricalBattlePhaseDef config, out HistoricalArmyRuntime royal, out Pawn commander)) return false;
            if ((int)instance.battlePhase.phase < (int)HistoricalBattlePhase.BodyguardsEngaged)
                SetPhase(instance, instance.battlePhase, HistoricalBattlePhase.BodyguardsEngaged, Find.TickManager?.TicksGame ?? 0);
            ClearProtectedTargets(instance, royal, commander, config);
            return true;
        }

        public static bool ReleaseCommanderFromDevMode(HistoricalEventInstance instance)
        {
            if (!TryResolve(instance, out HistoricalBattlePhaseDef config, out HistoricalArmyRuntime royal, out Pawn commander)) return false;
            SetPhase(instance, instance.battlePhase, HistoricalBattlePhase.CommanderExposed, Find.TickManager?.TicksGame ?? 0);
            ClearProtectedTargets(instance, royal, commander, config);
            return true;
        }

        public static bool ResetFromDevMode(HistoricalEventInstance instance)
        {
            if (instance?.battlePhase == null) return false;
            SetPhase(instance, instance.battlePhase, HistoricalBattlePhase.Aborted, Find.TickManager?.TicksGame ?? 0);
            return true;
        }

        private static void SetPhase(HistoricalEventInstance instance, HistoricalBattlePhaseRuntime state,
            HistoricalBattlePhase phase, long tick)
        {
            if (state == null || state.phase == phase) return;
            state.phase = phase;
            HistoricalEventTimelineService.RecordBattlePhase(instance, phase, tick);
        }

        public static bool TriggerNarrationFromDevMode(HistoricalEventInstance instance, string trigger)
        {
            if (!TryResolve(instance, out HistoricalBattlePhaseDef config, out _, out _)) return false;
            string text = trigger == "MainBattle" ? config.battleStartedText
                : trigger == "RoyalArmyWeakening" ? config.weakeningText
                : trigger == "BodyguardsEngaged" ? config.bodyguardsText
                : trigger == "CommanderExposed" ? config.commanderExposedText
                : trigger == "CommanderDeath" ? config.commanderDeathText : null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            Show(text);
            return true;
        }

        public static string Inspect(HistoricalEventInstance instance)
        {
            if (!TryResolve(instance, out HistoricalBattlePhaseDef config, out HistoricalArmyRuntime royal, out Pawn commander))
                return "No configured live HCE-005 battle on this tile.";
            HistoricalBattlePhaseRuntime state = instance.battlePhase;
            int main = MainMembers(instance, royal).Count(IsEffective);
            int total = RoyalMembers(instance, royal).Count(IsEffective);
            int guards = (royal.reserveMembers ?? new List<Pawn>()).Count(IsEffective);
            int zhengGuards = (royal.secondaryReserveMembers ?? new List<Pawn>()).Count(IsEffective);
            float mainRatio = state.initialMainCount > 0 ? (float)main / state.initialMainCount : 0f;
            float totalRatio = state.initialRoyalCount > 0 ? (float)total / state.initialRoyalCount : 0f;
            return "Phase=" + state.phase + "; main=" + main + "/" + state.initialMainCount
                + " (" + mainRatio.ToString("0%") + "); guards=" + guards + "/"
                + (royal.reserveMembers?.Count ?? 0) + "; totalRoyal=" + total + "/" + state.initialRoyalCount
                + "; Zheng reserve=" + zhengGuards + "/" + (royal.secondaryReserveMembers?.Count ?? 0)
                + " released=" + state.zhengReserveReleased
                + " (" + totalRatio.ToString("0%") + "); commander=" + (commander?.LabelShort ?? "missing")
                + "; held=" + IsHeldPawn(commander);
        }

        private static bool TryResolve(HistoricalEventInstance instance, out HistoricalBattlePhaseDef config,
            out HistoricalArmyRuntime royal, out Pawn commander)
        {
            config = instance?.Definition == null ? null
                : DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading.FirstOrDefault(def => def.eventId == instance.eventId);
            string royalArmyId = config?.royalArmyId;
            string commanderId = config?.commanderUniqueId;
            royal = instance?.armies?.FirstOrDefault(army => army?.armyId == royalArmyId);
            commander = instance?.historicalCharacters?.FirstOrDefault(character => character?.uniqueId == commanderId)?.pawn;
            return instance != null && config != null && royal != null && instance.battlePhase != null;
        }

        private static void ClearProtectedTargets(HistoricalEventInstance instance, HistoricalArmyRuntime royal,
            Pawn commander, HistoricalBattlePhaseDef config)
        {
            Map map = commander?.Map ?? royal.members?.FirstOrDefault(member => member?.Map != null)?.Map;
            if (map == null) return;
            IEnumerable<Pawn> targets = (royal.reserveMembers ?? new List<Pawn>())
                .Concat(royal.secondaryReserveMembers ?? new List<Pawn>()).Where(IsHeldPawn)
                .Concat(commander != null && IsHeldPawn(commander) ? new[] { commander } : Array.Empty<Pawn>())
                .Distinct();
            foreach (Pawn attacker in (instance.armies ?? new List<HistoricalArmyRuntime>())
                .Where(army => army?.armyId == config.enemyArmyId).SelectMany(army => army.members ?? new List<Pawn>()))
            {
                Pawn target = targets.FirstOrDefault(candidate => attacker?.jobs?.curJob != null
                    && attacker.jobs.curJob.targetA.Thing == candidate);
                if (target == null) continue;
                attacker.jobs.StopAll(false, true);
                attacker.pather?.StopDead();
            }
        }

        private static void Show(string text)
        {
            if (!string.IsNullOrWhiteSpace(text)) Messages.Message(text, MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
