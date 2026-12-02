using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalEventInstance : IExposable
    {
        public string eventId;
        public long scheduledTick;
        public long actualStartTick = -1;
        public long actualEndTick = -1;
        public HistoricalEventState state = HistoricalEventState.Scheduled;
        public HistoricalWitnessStatus witnessStatus = HistoricalWitnessStatus.Pending;
        public HistoricalExecutionMode executionMode = HistoricalExecutionMode.None;
        public List<int> sentReminderDays = new List<int>();
        public bool witnessEligibilityEvaluated;
        public bool playerQualifiedAtStart;
        public bool historicalGoalAchieved;
        public bool resultApplied;
        public bool resultNotificationSent;
        public bool playerUnitsTransferred;
        public bool observationRestrictionActive;
        public bool observationGateClosed;
        public bool combatantsGenerated;
        public long lastBattleControllerTick = -1;
        public int targetTileId = -1;
        public List<Faction> historicalArmyFactions = new List<Faction>();
        public List<Pawn> historicalArmyPawns = new List<Pawn>();
        public List<HistoricalArmyRuntime> armies = new List<HistoricalArmyRuntime>();
        public List<HistoricalCharacterRuntime> historicalCharacters = new List<HistoricalCharacterRuntime>();

        public HistoricalEventDef Definition => DefDatabase<HistoricalEventDef>.GetNamedSilentFail(eventId);
        public bool IsTerminal => state == HistoricalEventState.Completed;

        public void ExposeData()
        {
            Scribe_Values.Look(ref eventId, "eventId");
            Scribe_Values.Look(ref scheduledTick, "scheduledTick");
            Scribe_Values.Look(ref actualStartTick, "actualStartTick", -1L);
            Scribe_Values.Look(ref actualEndTick, "actualEndTick", -1L);
            Scribe_Values.Look(ref state, "state", HistoricalEventState.Scheduled);
            Scribe_Values.Look(ref witnessStatus, "witnessStatus", HistoricalWitnessStatus.Pending);
            Scribe_Values.Look(ref executionMode, "executionMode", HistoricalExecutionMode.None);
            Scribe_Collections.Look(ref sentReminderDays, "sentReminderDays", LookMode.Value);
            Scribe_Values.Look(ref witnessEligibilityEvaluated, "witnessEligibilityEvaluated", false);
            Scribe_Values.Look(ref playerQualifiedAtStart, "playerQualifiedAtStart", false);
            Scribe_Values.Look(ref historicalGoalAchieved, "historicalGoalAchieved", false);
            Scribe_Values.Look(ref resultApplied, "resultApplied", false);
            Scribe_Values.Look(ref resultNotificationSent, "resultNotificationSent", false);
            Scribe_Values.Look(ref playerUnitsTransferred, "playerUnitsTransferred", false);
            Scribe_Values.Look(ref observationRestrictionActive, "observationRestrictionActive", false);
            Scribe_Values.Look(ref observationGateClosed, "observationGateClosed", false);
            Scribe_Values.Look(ref combatantsGenerated, "combatantsGenerated", false);
            Scribe_Values.Look(ref lastBattleControllerTick, "lastBattleControllerTick", -1L);
            Scribe_Values.Look(ref targetTileId, "targetTileId", -1);
            Scribe_Collections.Look(ref historicalArmyFactions, "historicalArmyFactions", LookMode.Reference);
            Scribe_Collections.Look(ref historicalArmyPawns, "historicalArmyPawns", LookMode.Reference);
            Scribe_Collections.Look(ref armies, "historicalArmies", LookMode.Deep);
            Scribe_Collections.Look(ref historicalCharacters, "historicalCharacters", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                sentReminderDays = sentReminderDays ?? new List<int>();
                historicalArmyFactions = historicalArmyFactions ?? new List<Faction>();
                historicalArmyPawns = historicalArmyPawns ?? new List<Pawn>();
                historicalArmyFactions.RemoveAll(faction => faction == null);
                historicalArmyPawns.RemoveAll(pawn => pawn == null);
                armies = armies ?? new List<HistoricalArmyRuntime>();
                armies.RemoveAll(army => army == null || string.IsNullOrWhiteSpace(army.armyId));
                historicalCharacters = historicalCharacters ?? new List<HistoricalCharacterRuntime>();
                historicalCharacters.RemoveAll(character => character == null
                    || string.IsNullOrWhiteSpace(character.uniqueId));
            }
        }
    }

    public sealed class HistoricalArmyRuntime : IExposable
    {
        public string armyId;
        public string exitZoneMarkerId;
        public Faction faction;
        public int reinforcementsSpawned;
        public long lastReinforcementTick = -1;
        public long lastReinforcementAttemptTick = -1;
        public bool reinforcementMarkerWarningLogged;
        public List<Pawn> members = new List<Pawn>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref armyId, "armyId");
            Scribe_Values.Look(ref exitZoneMarkerId, "exitZoneMarkerId");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref reinforcementsSpawned, "reinforcementsSpawned", 0);
            Scribe_Values.Look(ref lastReinforcementTick, "lastReinforcementTick", -1L);
            Scribe_Values.Look(ref lastReinforcementAttemptTick, "lastReinforcementAttemptTick", -1L);
            Scribe_Values.Look(ref reinforcementMarkerWarningLogged, "reinforcementMarkerWarningLogged", false);
            Scribe_Collections.Look(ref members, "members", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                members = members ?? new List<Pawn>();
                members.RemoveAll(pawn => pawn == null);
            }
        }
    }

    public sealed class HistoricalCharacterRuntime : IExposable
    {
        public string uniqueId;
        public Pawn pawn;

        public void ExposeData()
        {
            Scribe_Values.Look(ref uniqueId, "uniqueId");
            Scribe_References.Look(ref pawn, "pawn");
        }
    }

    /// <summary>World-independent scheduler and persisted state for configured historical events.</summary>
    public sealed class HistoricalEventManager : GameComponent
    {
        private List<HistoricalEventInstance> instances = new List<HistoricalEventInstance>();
        private readonly List<HistoricalEventInstance> eventScratch = new List<HistoricalEventInstance>();
        private bool restoreObservationStatePending;

        /// <summary>Raised when a qualified player should enter the live event simulation.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> LiveSimulationRequested;

        /// <summary>Raised once when an event's configured historical result is applied abstractly.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> AbstractOutcomeResolved;

        /// <summary>Raised after all configured historical armies and characters have spawned successfully.</summary>
        public event Action<HistoricalEventInstance, HistoricalEventDef> CombatantsGenerated;

        public HistoricalEventManager(Game game) { }

        public static HistoricalEventManager Current => Verse.Current.Game?.GetComponent<HistoricalEventManager>();

        public override void StartedNewGame() => EnsureEventInstances();

        public override void LoadedGame()
        {
            EnsureEventInstances();
            restoreObservationStatePending = true;
        }

        public override void FinalizeInit()
        {
            EnsureEventInstances();
            restoreObservationStatePending = true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref instances, "historicalEventInstances", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                instances = instances ?? new List<HistoricalEventInstance>();
                instances.RemoveAll(item => item == null || string.IsNullOrWhiteSpace(item.eventId));
            }
        }

        public override void GameComponentTick()
        {
            if (Find.Scenario == null || Find.World == null || Find.TickManager == null) return;
            EnsureEventInstances();
            if (restoreObservationStatePending)
            {
                restoreObservationStatePending = false;
                foreach (HistoricalEventInstance active in instances.Where(item =>
                    item.state == HistoricalEventState.Active
                    && item.executionMode == HistoricalExecutionMode.LiveSimulation
                    && item.observationRestrictionActive).ToList())
                    HistoricalObservationController.Restore(active, active.Definition);
            }
            long now = Find.TickManager.TicksAbs;
            eventScratch.Clear();
            eventScratch.AddRange(instances);
            foreach (HistoricalEventInstance instance in eventScratch)
            {
                HistoricalEventDef def = instance.Definition;
                if (def == null || def.scenarioName != Find.Scenario.name || instance.IsTerminal) continue;

                if (instance.state == HistoricalEventState.Scheduled)
                {
                    SendDueReminders(instance, def, now);
                    if (now >= instance.scheduledTick) StartEvent(instance, def, now);
                }
                else if (instance.state == HistoricalEventState.Active)
                {
                    if (instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && instance.combatantsGenerated
                        && HistoricalBattleController.HistoricalGoalAchieved(instance, def))
                    {
                        MarkHistoricalGoalAchieved(instance.eventId);
                        continue;
                    }
                    if (instance.historicalGoalAchieved)
                        CompleteLiveEvent(instance, def, now, true);
                    else if (!HasLivingPlayerColonistOnTile(instance.targetTileId))
                        BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.PartiallyWitnessed);
                    else if (instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && !instance.combatantsGenerated)
                        EnsureCombatants(instance, def, now);
                    if (instance.state == HistoricalEventState.Active
                        && instance.executionMode == HistoricalExecutionMode.LiveSimulation
                        && instance.combatantsGenerated)
                        HistoricalBattleController.Tick(instance, def, now);
                }
                else if (instance.state == HistoricalEventState.Resolving)
                {
                    FinishAbstractResolution(instance, def, now);
                }
            }
        }

        public IEnumerable<HistoricalEventInstance> EventsForCurrentScenario
        {
            get
            {
                EnsureEventInstances();
                string scenarioName = Find.Scenario?.name;
                return instances.Where(item => item.Definition != null
                        && item.Definition.scenarioName == scenarioName)
                    .OrderBy(item => item.scheduledTick).ToList();
            }
        }

        public IEnumerable<HistoricalEventInstance> GetUpcomingEvents(int count = 5) =>
            EventsForCurrentScenario.Where(item => item.state == HistoricalEventState.Scheduled)
                .Take(Math.Max(0, count)).ToList();

        public IEnumerable<HistoricalEventInstance> GetRecentEvents(int count = 10) =>
            EventsForCurrentScenario.Where(item => item.state == HistoricalEventState.Completed)
                .OrderByDescending(item => item.actualEndTick).Take(Math.Max(0, count)).ToList();

        public HistoricalEventInstance GetEvent(string eventId) =>
            instances.FirstOrDefault(item => item.eventId == eventId);

        public HistoricalEventInstance GetLiveEventForTile(int tileId) =>
            instances.FirstOrDefault(item => item != null && item.targetTileId == tileId
                && item.state == HistoricalEventState.Active
                && item.executionMode == HistoricalExecutionMode.LiveSimulation
                && item.observationRestrictionActive);

        /// <summary>Registers a dedicated historical army faction for scoped combat rules and target selection.</summary>
        public bool RegisterHistoricalArmyFaction(string eventId, Faction faction)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || faction == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalArmyFactions = instance.historicalArmyFactions ?? new List<Faction>();
            if (!instance.historicalArmyFactions.Contains(faction)) instance.historicalArmyFactions.Add(faction);
            return true;
        }

        /// <summary>Registers an individual historical combatant when it does not use a dedicated faction.</summary>
        public bool RegisterHistoricalArmyPawn(string eventId, Pawn pawn)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || pawn == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalArmyPawns = instance.historicalArmyPawns ?? new List<Pawn>();
            if (!instance.historicalArmyPawns.Contains(pawn)) instance.historicalArmyPawns.Add(pawn);
            return true;
        }

        public bool IsHistoricalMilitaryPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null || pawn.Map.IsPocketMap || !pawn.Map.Tile.Valid) return false;
            HistoricalEventInstance instance = GetLiveEventForTile((int)pawn.Map.Tile);
            return instance != null && (instance.historicalArmyPawns?.Contains(pawn) == true
                || (pawn.Faction != null && instance.historicalArmyFactions?.Contains(pawn.Faction) == true));
        }

        public bool CanHistoricalArmyTarget(Thing target, Faction attackingFaction) =>
            HistoricalBattleCombatRules.CanTargetPlayerBuilding(target, attackingFaction);

        public IEnumerable<Pawn> GetArmyMembers(string eventId, string armyId) =>
            GetEvent(eventId)?.armies?.FirstOrDefault(army => army.armyId == armyId)?.members
                ?.Where(pawn => pawn != null).ToList() ?? new List<Pawn>();

        public IEnumerable<HistoricalArmyRuntime> GetArmies(string eventId) =>
            GetEvent(eventId)?.armies?.Where(army => army != null).ToList()
                ?? new List<HistoricalArmyRuntime>();

        public IEnumerable<Pawn> GetLivingArmyMembers(string eventId, string armyId) =>
            GetArmyMembers(eventId, armyId).Where(pawn => !pawn.Dead && !pawn.Destroyed).ToList();

        public IEnumerable<Pawn> GetActiveArmyCombatants(string eventId, string armyId) =>
            GetArmyMembers(eventId, armyId).Where(pawn => !pawn.Dead && !pawn.Destroyed
                && !pawn.Downed && pawn.Spawned
                && pawn.Map != null && pawn.Map.Tile.Valid
                && (int)pawn.Map.Tile == GetEvent(eventId)?.targetTileId).ToList();

        public bool TryGetHistoricalCharacter(string uniqueId, out Pawn pawn)
        {
            HistoricalCharacterRuntime record = instances.SelectMany(instance =>
                    instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>())
                .FirstOrDefault(character => character != null && character.uniqueId == uniqueId);
            pawn = record?.pawn;
            return pawn != null;
        }

        public bool HasGeneratedHistoricalCharacter(string uniqueId) => instances.Any(instance =>
            instance?.historicalCharacters?.Any(character => character?.uniqueId == uniqueId) == true);

        public List<IntVec3> GetArmyExitCells(string eventId, string armyId, Map map)
        {
            string markerId = GetEvent(eventId)?.armies?
                .FirstOrDefault(army => army.armyId == armyId)?.exitZoneMarkerId;
            return Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.GetZoneCells(map, markerId) ?? new List<IntVec3>();
        }

        public long TicksUntil(HistoricalEventInstance instance) =>
            Math.Max(0L, (instance?.scheduledTick ?? 0L) - (Find.TickManager?.TicksAbs ?? 0));

        public string GetLocationLabel(HistoricalEventInstance instance)
        {
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            EasternZhouMapLocation location = settings?.locations?.FirstOrDefault(item =>
                item != null && item.defName == instance?.Definition?.locationId);
            return location == null ? instance?.Definition?.locationId ?? string.Empty : location.label;
        }

        public bool HasLivingPlayerColonistOnTile(int tileId)
        {
            if (tileId < 0 || Find.Maps == null) return false;
            foreach (Map map in Find.Maps)
            {
                if (map == null || map.IsPocketMap || !map.Tile.Valid || (int)map.Tile != tileId) continue;
                if (map.mapPawns?.AllPawnsSpawned?.Any(IsLivingPlayerColonist) == true) return true;

                HashSet<IThingHolder> visitedHolders = new HashSet<IThingHolder>();
                HashSet<Pawn> visitedPawns = new HashSet<Pawn>();
                foreach (Thing thing in map.listerThings?.AllThings ?? new List<Thing>())
                {
                    if (thing is Pawn pawn && IsLivingPlayerColonist(pawn)) return true;
                    if (thing is IThingHolder holder
                        && HolderContainsPlayerColonist(holder, visitedHolders, visitedPawns)) return true;
                }
            }
            return false;
        }

        /// <summary>Entry-point policy for future caravan, shuttle, and map-entry patches.</summary>
        public bool CanEnterTile(int tileId, out string denialKey)
        {
            denialKey = null;
            long now = Find.TickManager?.TicksAbs ?? 0;
            foreach (HistoricalEventInstance instance in instances)
            {
                if (instance.targetTileId != tileId || instance.state != HistoricalEventState.Active) continue;
                if (instance.executionMode != HistoricalExecutionMode.LiveSimulation) continue;

                if (!instance.playerQualifiedAtStart || instance.witnessStatus == HistoricalWitnessStatus.Missed
                    || instance.witnessStatus == HistoricalWitnessStatus.PartiallyWitnessed)
                {
                    denialKey = "该历史事件已开始，当前不能进入目标地图。";
                    return false;
                }
                if (!HasLivingPlayerColonistOnTile(tileId))
                {
                    HistoricalEventDef def = instance.Definition;
                    BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.PartiallyWitnessed);
                    denialKey = "该历史事件已开始，当前不能进入目标地图。";
                    return false;
                }
            }
            return true;
        }

        /// <summary>Battle-module callback: record completion after the historical objective is achieved.</summary>
        public bool MarkHistoricalGoalAchieved(string eventId)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalGoalAchieved = true;
            CompleteLiveEvent(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0, true);
            return true;
        }

        /// <summary>Battle-module callback for a live simulation that ends without its historical objective.</summary>
        public bool CompleteLiveSimulation(string eventId, bool historicalGoalAchieved)
        {
            HistoricalEventInstance instance = GetEvent(eventId);
            if (instance == null || instance.state != HistoricalEventState.Active
                || instance.executionMode != HistoricalExecutionMode.LiveSimulation) return false;
            instance.historicalGoalAchieved = historicalGoalAchieved;
            if (historicalGoalAchieved)
                CompleteLiveEvent(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0, true);
            else
                BeginAbstractResolution(instance, instance.Definition, Find.TickManager?.TicksAbs ?? 0,
                    HistoricalWitnessStatus.PartiallyWitnessed);
            return true;
        }

        public bool TryGetTargetTile(HistoricalEventInstance instance, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            if (instance == null || instance.targetTileId < 0 || Find.WorldGrid?.Surface == null) return false;
            tile = new PlanetTile(instance.targetTileId, Find.WorldGrid.Surface);
            return tile.Valid;
        }

        private void EnsureEventInstances()
        {
            string scenarioName = Find.Scenario?.name;
            if (string.IsNullOrEmpty(scenarioName)) return;
            instances = instances ?? new List<HistoricalEventInstance>();
            foreach (HistoricalEventInstance saved in instances)
            {
                if (saved.targetTileId >= 0) continue;
                HistoricalEventDef savedDef = saved.Definition;
                if (savedDef != null && savedDef.scenarioName == scenarioName)
                    saved.targetTileId = ResolveTargetTile(savedDef);
            }
            foreach (HistoricalEventDef def in DefDatabase<HistoricalEventDef>.AllDefsListForReading)
            {
                if (def == null || def.scenarioName != scenarioName
                    || instances.Any(item => item.eventId == def.defName)) continue;

                int targetTileId = ResolveTargetTile(def);
                instances.Add(new HistoricalEventInstance
                {
                    eventId = def.defName,
                    scheduledTick = HistoricalCalendar.TicksAt(def.historicalYear, def.dayOfYear, def.hourOfDay),
                    targetTileId = targetTileId
                });
                if (targetTileId < 0)
                    Log.Warning("[RimHistory] Historical event " + def.defName
                        + " has no resolvable map tile for location " + def.locationId + ".");
            }
        }

        private static int ResolveTargetTile(HistoricalEventDef def)
        {
            EasternZhouWorldMapSettingsDef settings = EasternZhouWorldMapSettings.GetCurrentSettings();
            EasternZhouMapLocation location = settings?.locations?.FirstOrDefault(item =>
                item != null && item.defName == def.locationId);
            return EasternZhouMapLocationPlacer.FindTileForLocation(Find.World, settings, location);
        }

        private void SendDueReminders(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            foreach (int days in (def.reminderDays ?? new List<int>()).Distinct().OrderByDescending(value => value))
            {
                if (instance.sentReminderDays.Contains(days)) continue;
                long reminderTick = instance.scheduledTick - (long)days * HistoricalCalendar.TicksPerDay;
                if (now < reminderTick || now >= instance.scheduledTick) continue;
                SendLetter("历史事件将至：" + def.label,
                    def.label + "将于" + HistoricalCalendar.FormatDateTime(instance.scheduledTick)
                        + "在" + GetLocationLabel(instance) + "发生。",
                    "NeutralEvent");
                instance.sentReminderDays.Add(days);
            }
        }

        private void StartEvent(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance.state != HistoricalEventState.Scheduled) return;
            instance.state = HistoricalEventState.Active;
            instance.actualStartTick = now;
            instance.witnessEligibilityEvaluated = true;
            instance.playerQualifiedAtStart = HasLivingPlayerColonistOnTile(instance.targetTileId);
            if (instance.playerQualifiedAtStart)
            {
                instance.witnessStatus = HistoricalWitnessStatus.Pending;
                instance.executionMode = HistoricalExecutionMode.LiveSimulation;
                if (!HistoricalObservationController.TryBegin(instance, def))
                {
                    instance.witnessStatus = HistoricalWitnessStatus.Missed;
                    BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
                    return;
                }
                if (!EnsureCombatants(instance, def, now)) return;
                Log.Message("[RimHistory] Historical event " + def.defName
                    + " started in live mode; player colonists are present on Tile " + instance.targetTileId + ".");
                return;
            }

            instance.witnessStatus = HistoricalWitnessStatus.Missed;
            BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
        }

        private bool EnsureCombatants(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance.combatantsGenerated) return true;
            if (!HistoricalArmyGenerator.TryGenerate(instance, def, out string generationError))
            {
                Log.Error("[RimHistory] Could not generate combatants for event '" + def.defName
                    + "': " + generationError);
                HistoricalObservationController.End(instance);
                BeginAbstractResolution(instance, def, now, HistoricalWitnessStatus.Missed);
                return false;
            }
            CombatantsGenerated?.Invoke(instance, def);
            LiveSimulationRequested?.Invoke(instance, def);
            return true;
        }

        private void BeginAbstractResolution(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, HistoricalWitnessStatus witnessStatus)
        {
            if (instance == null || instance.state == HistoricalEventState.Completed) return;
            HistoricalBattleController.Stop(instance);
            instance.state = HistoricalEventState.Resolving;
            instance.executionMode = HistoricalExecutionMode.AbstractResolution;
            instance.witnessStatus = witnessStatus;
            FinishAbstractResolution(instance, def, now);
        }

        private void FinishAbstractResolution(HistoricalEventInstance instance, HistoricalEventDef def, long now)
        {
            if (instance == null || def == null || instance.state != HistoricalEventState.Resolving) return;
            HistoricalObservationController.End(instance);
            if (!instance.resultApplied)
            {
                instance.resultApplied = true;
                AbstractOutcomeResolved?.Invoke(instance, def);
            }
            if (!instance.resultNotificationSent)
            {
                SendLetter("历史事件结算：" + def.label,
                    def.label + "已结束。\n地点：" + GetLocationLabel(instance)
                        + "\n历史结果：" + def.outcomeDescription
                        + "\n见证记录：" + WitnessLabel(instance.witnessStatus),
                    "NeutralEvent");
                instance.resultNotificationSent = true;
            }
            instance.state = HistoricalEventState.Completed;
            instance.actualEndTick = now;
            Log.Message("[RimHistory] Historical event " + def.defName + " resolved abstractly.");
        }

        private void CompleteLiveEvent(HistoricalEventInstance instance, HistoricalEventDef def,
            long now, bool historicalGoalAchieved)
        {
            if (instance == null || def == null || instance.state != HistoricalEventState.Active) return;
            HistoricalBattleController.Stop(instance);
            HistoricalObservationController.End(instance);
            instance.state = HistoricalEventState.Resolving;
            instance.witnessStatus = historicalGoalAchieved
                ? HistoricalWitnessStatus.Witnessed
                : HistoricalWitnessStatus.PartiallyWitnessed;
            instance.executionMode = HistoricalExecutionMode.LiveSimulation;
            instance.historicalGoalAchieved = historicalGoalAchieved;
            instance.resultApplied = true;
            instance.state = HistoricalEventState.Completed;
            instance.actualEndTick = now;
            if (!instance.resultNotificationSent)
            {
                SendLetter("历史事件结算：" + def.label,
                    def.label + "已结束。\n地点：" + GetLocationLabel(instance)
                        + "\n历史结果：" + def.outcomeDescription
                        + "\n见证记录：" + WitnessLabel(instance.witnessStatus),
                    "NeutralEvent");
                instance.resultNotificationSent = true;
            }
            Log.Message("[RimHistory] Historical event " + def.defName + " completed in live mode; goal="
                + historicalGoalAchieved + ".");
        }

        private static string WitnessLabel(HistoricalWitnessStatus status)
        {
            switch (status)
            {
                case HistoricalWitnessStatus.Pending: return "尚未判定";
                case HistoricalWitnessStatus.Witnessed: return "完整见证";
                case HistoricalWitnessStatus.PartiallyWitnessed: return "部分见证";
                case HistoricalWitnessStatus.Missed: return "错过";
                default: return status.ToString();
            }
        }

        private static void SendLetter(string label, string text, string letterDefName)
        {
            LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail(letterDefName);
            if (letterDef == null)
            {
                Messages.Message(text, MessageTypeDefOf.NeutralEvent);
                return;
            }
            Find.LetterStack?.ReceiveLetter(label, text, letterDef, (LookTargets)null);
        }

        private static bool IsLivingPlayerColonist(Pawn pawn) => pawn != null && !pawn.Dead
            && pawn.Faction == Faction.OfPlayer && pawn.IsColonist;

        private static bool HolderContainsPlayerColonist(IThingHolder holder,
            HashSet<IThingHolder> visitedHolders, HashSet<Pawn> visitedPawns)
        {
            if (holder == null || !visitedHolders.Add(holder)) return false;
            ThingOwner heldThings = holder.GetDirectlyHeldThings();
            if (heldThings != null)
            {
                foreach (Thing thing in heldThings)
                {
                    if (thing is Pawn pawn)
                    {
                        if (visitedPawns.Add(pawn) && IsLivingPlayerColonist(pawn)) return true;
                    }
                    if (thing is IThingHolder child
                        && HolderContainsPlayerColonist(child, visitedHolders, visitedPawns)) return true;
                }
            }
            List<IThingHolder> childHolders = new List<IThingHolder>();
            holder.GetChildHolders(childHolders);
            foreach (IThingHolder child in childHolders)
                if (HolderContainsPlayerColonist(child, visitedHolders, visitedPawns)) return true;
            return false;
        }
    }
}
