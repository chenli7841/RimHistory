using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalAccessionSceneDef : Def
    {
        public string eventId;
        public string successorUniqueId = "historical.zheng.wu";
        public string pawnKindDefName = "Villager";
        public string guardPawnKindDefName = "Tribal_Warrior";
        public string factionDefName = "Faction_Zheng";
        public string eventAreaMarkerId = "zw_accession_event_area";
        public string mainPositionMarkerId = "zw_accession_main_position";
        public string hostPositionMarkerId = "zw_accession_host_position";
        public string officialPositionsMarkerId = "zw_accession_official_positions";
        public string guardPositionsMarkerId = "zw_accession_guard_positions";
        public string crowdAreaMarkerId = "zw_accession_crowd_area";
        public string observationAreaMarkerId = "zw_accession_observation_area";
        public string entrancePositionMarkerId = "zw_accession_entrance_position";
        public string exitPositionMarkerId = "zw_accession_exit_position";
        public string assemblyPositionMarkerId = "zw_accession_assembly_position";
        public int witnessRadius = 35;
        public int officialCount = 3;
        public int guardCount = 3;
        public int crowdCount = 5;
        public int gatheringTicks = 2400;
        public int narrationTicks = 900;
        public int entranceTicks = 2400;
        public int acclamationTicks = 1800;
        public int closingTicks = 2400;
        public int dispersalTicks = 2400;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            else if (!DefDatabase<HistoricalEventDef>.AllDefsListForReading.Any(item => item.defName == eventId
                && item.eventType == "HistoricalMilestone" && item.milestoneSceneDefName == defName))
                yield return "eventId must reference a HistoricalMilestone that points to this scene def.";
            if (string.IsNullOrWhiteSpace(successorUniqueId)) yield return "successorUniqueId is required.";
            if (string.IsNullOrWhiteSpace(pawnKindDefName)) yield return "pawnKindDefName is required.";
            if (string.IsNullOrWhiteSpace(guardPawnKindDefName)) yield return "guardPawnKindDefName is required.";
            if (officialCount < 0 || guardCount < 0 || crowdCount < 0) yield return "Participant counts cannot be negative.";
            if (witnessRadius < 0) yield return "witnessRadius cannot be negative.";
            if (gatheringTicks < 0 || narrationTicks < 0 || entranceTicks < 0
                || acclamationTicks < 0 || closingTicks < 0 || dispersalTicks < 0)
                yield return "Scene durations cannot be negative.";
        }
    }

    public sealed class HistoricalAccessionSceneRuntime : IExposable
    {
        public bool started;
        public bool resultApplied;
        public bool witnessChecked;
        public bool sceneDegraded;
        public int phase;
        public int phaseTicks;
        public int lastTick = -1;
        public List<HistoricalTimelineEntry> timeline = new List<HistoricalTimelineEntry>();
        public string degradationReason;
        public List<Pawn> temporaryActors = new List<Pawn>();
        public List<Pawn> witnesses = new List<Pawn>();
        public Pawn successor;
        public Pawn host;
        public List<Pawn> officials = new List<Pawn>();
        public List<Pawn> guards = new List<Pawn>();
        public List<Pawn> crowd = new List<Pawn>();
        public HistoricalCeremonySeatingRuntime seating;
        public HistoricalBanquetRuntime banquet;

        public void ExposeData()
        {
            Scribe_Values.Look(ref started, "started", false);
            Scribe_Values.Look(ref resultApplied, "resultApplied", false);
            Scribe_Values.Look(ref witnessChecked, "witnessChecked", false);
            Scribe_Values.Look(ref sceneDegraded, "sceneDegraded", false);
            Scribe_Values.Look(ref phase, "phase", 0);
            Scribe_Values.Look(ref phaseTicks, "phaseTicks", 0);
            Scribe_Values.Look(ref lastTick, "lastTick", -1);
            Scribe_Collections.Look(ref timeline, "historicalTimeline", LookMode.Deep);
            Scribe_Values.Look(ref degradationReason, "degradationReason");
            Scribe_Collections.Look(ref temporaryActors, "temporaryActors", LookMode.Reference);
            Scribe_Collections.Look(ref witnesses, "witnesses", LookMode.Reference);
            Scribe_References.Look(ref successor, "successor");
            Scribe_References.Look(ref host, "host");
            Scribe_Collections.Look(ref officials, "officials", LookMode.Reference);
            Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
            Scribe_Collections.Look(ref crowd, "crowd", LookMode.Reference);
            Scribe_Deep.Look(ref seating, "seating");
            Scribe_Deep.Look(ref banquet, "banquet");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                temporaryActors = (temporaryActors ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                timeline = (timeline ?? new List<HistoricalTimelineEntry>()).Where(entry => entry != null)
                    .OrderBy(entry => entry.sequence).ToList();
                witnesses = (witnesses ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                officials = (officials ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                guards = (guards ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
                crowd = (crowd ?? new List<Pawn>()).Where(pawn => pawn != null).ToList();
            }
        }
    }

    internal static class HistoricalAccessionSceneController
    {
        private const string EventId = "HE_ZhengWuGongAccession";

        public static bool TryBegin(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalEventDef eventDef, long now)
        {
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(
                eventDef?.milestoneSceneDefName);
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance?.targetTileId);
            if (scene == null || map == null || !map.mapPawns.FreeColonists.Any(IsLivingPlayerColonist)) return false;

            instance.executionMode = HistoricalExecutionMode.LiveSimulation;
            instance.witnessStatus = HistoricalWitnessStatus.Pending;
            instance.witnessEligibilityEvaluated = true;
            instance.playerQualifiedAtStart = true;
            instance.accessionScene = instance.accessionScene ?? new HistoricalAccessionSceneRuntime();
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            if (runtime.started) return true;
            runtime.started = true;
            runtime.lastTick = Find.TickManager?.TicksGame ?? 0;
            try
            {
                SpawnParticipants(manager, instance, scene, map, runtime);
                runtime.phase = 0;
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 0, runtime.lastTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
                SendNotice("郑国旧邑人群渐渐聚集，臣属与护卫各自就位。");
                Log.Message("[RimHistory] Began the Zheng accession scene on Tile " + instance.targetTileId
                    + "; temporary crowd=" + runtime.temporaryActors.Count + ".");
                return true;
            }
            catch (Exception exception)
            {
                runtime.sceneDegraded = true;
                runtime.degradationReason = exception.GetBaseException().Message;
                foreach (Pawn pawn in runtime.temporaryActors.Where(pawn => pawn != null && pawn.Spawned).ToList())
                    pawn.ExitMap(false, Rot4.Invalid);
                if (runtime.successor != null && runtime.successor.Spawned)
                    runtime.successor.ExitMap(false, Rot4.Invalid);
                Log.Warning("[RimHistory] Zheng accession scene setup failed and will resolve historically: "
                    + runtime.degradationReason);
                manager.CompleteMilestone(instance, eventDef, now, HistoricalWitnessStatus.Missed);
                return true;
            }
        }

        public static void Tick(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalEventDef eventDef, long now)
        {
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            HistoricalAccessionSceneDef scene = DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(
                eventDef.milestoneSceneDefName);
            if (runtime != null && !runtime.started)
            {
                if (TryBegin(manager, instance, eventDef, now)) return;
                manager.CompleteMilestone(instance, eventDef, now, HistoricalWitnessStatus.Missed);
                return;
            }
            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (runtime == null || scene == null || map == null || map.Disposed)
            {
                if (runtime != null) runtime.sceneDegraded = true;
                manager.CompleteMilestone(instance, eventDef, now,
                    instance.firstHandRecordUnlocked ? HistoricalWitnessStatus.Witnessed
                        : runtime?.witnessChecked == true ? HistoricalWitnessStatus.PartiallyWitnessed
                        : HistoricalWitnessStatus.Missed);
                return;
            }

            int currentTick = Find.TickManager?.TicksGame ?? runtime.lastTick;
            int delta = runtime.lastTick < 0 ? 1 : Math.Max(0, currentTick - runtime.lastTick);
            runtime.lastTick = currentTick;
            runtime.phaseTicks += delta;
            HistoricalAccessionDialogueService.Tick(instance, scene, runtime, map);

            if (runtime.phase == 2 && runtime.seating != null && !runtime.seating.audienceInitialized
                && !runtime.seating.snapshotCaptured)
                HistoricalCeremonySeatingService.InitializeAudienceAndAssign(instance, map, scene, runtime);
            if (runtime.phase < 3)
                HistoricalCeremonySeatingService.ReconcileBeforeFormalStart(instance, map, scene, runtime);

            if (runtime.phase == 0 && runtime.phaseTicks >= scene.gatheringTicks)
            {
                SendNotice("桓公死于王室之难，郑人聚于旧邑，商议承继之事。此为场景叙述，并非史书原文。");
                runtime.phase = 1; runtime.phaseTicks = 0;
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 1, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 1 && runtime.phaseTicks >= scene.narrationTicks)
            {
                MoveToMarker(runtime.successor, map, scene.entrancePositionMarkerId, scene.eventAreaMarkerId);
                HistoricalCeremonySeatingService.InitializeAudienceAndAssign(instance, map, scene, runtime);
                runtime.phase = 2; runtime.phaseTicks = 0;
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 2, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 2 && runtime.phaseTicks >= scene.entranceTicks)
            {
                MoveToMarker(runtime.successor, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
                Face(runtime.host, runtime.successor);
                foreach (Pawn pawn in runtime.officials) Face(pawn, runtime.successor);
                HistoricalCeremonyPreparationService.CaptureSnapshot(instance, map);
                runtime.phase = 3; runtime.phaseTicks = 0;
                HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 3, currentTick);
                HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
            }
            else if (runtime.phase == 3)
            {
                int evaluationGraceTicks = HistoricalCeremonySeatingService.EvaluationGraceTicks(instance);
                if (!runtime.resultApplied && runtime.phaseTicks >= Math.Min(evaluationGraceTicks,
                    Math.Max(1, scene.acclamationTicks / 3)))
                {
                    HistoricalCeremonySeatingService.CaptureSnapshot(instance, map);
                    runtime.resultApplied = true;
                    RecordWitnesses(instance, scene, map, runtime);
                    SendNotice("郑人共立公子掘突为新君。后世称郑武公。\n\n主持臣属：国不可无主，请公子承继。\n公子掘突：当承先君之志，安集郑人。\n\n人物称谓与对白为场景演绎。"
                        , critical: true);
                    instance.resultApplied = true;
                    instance.historicalGoalAchieved = true;
                    EasternZhouHistoricalRulerPatch.RefreshCurrentHistoricalRulers();
                }
                if (runtime.phaseTicks >= scene.acclamationTicks)
                { runtime.phase = 4; runtime.phaseTicks = 0; HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 4, currentTick); HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase); }
            }
            else if (runtime.phase == 4 && runtime.phaseTicks >= scene.closingTicks)
            {
                SendNotice("即位仪式结束，庆典宴席开始。");
                HistoricalCeremonySeatingService.ReleaseAssignments(instance);
                bool banquetStarted = HistoricalBanquetService.TryStart(instance, scene, runtime, map);
                if (banquetStarted)
                {
                    HistoricalAccessionDialogueService.OnBanquetStarted(instance);
                    runtime.phase = 6;
                    runtime.phaseTicks = 0;
                    HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 6, currentTick);
                    HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
                }
                else BeginDispersal(instance, scene, runtime, map);
            }
            else if (runtime.phase == 6 && HistoricalBanquetService.Tick(instance, scene, runtime, map))
            {
                HistoricalAccessionDialogueService.OnBanquetCompleted(instance);
                SendNotice("即位宴席结束，臣属、护卫与来观郑人陆续散去。");
                BeginDispersal(instance, scene, runtime, map);
            }
            else if (runtime.phase == 5 && runtime.phaseTicks >= scene.dispersalTicks)
            {
                foreach (Pawn pawn in runtime.temporaryActors.Concat(new[] { runtime.successor })
                    .Where(pawn => pawn != null && pawn.Spawned && pawn.Map == map).Distinct().ToList())
                    pawn.ExitMap(false, Rot4.Invalid);
                HistoricalWitnessStatus witness = instance.firstHandRecordUnlocked
                    ? HistoricalWitnessStatus.Witnessed
                    : runtime.witnessChecked ? HistoricalWitnessStatus.PartiallyWitnessed
                    : HistoricalWitnessStatus.Missed;
                manager.CompleteMilestone(instance, eventDef, now, witness);
            }
        }

        private static void BeginDispersal(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map)
        {
            if (runtime.phase == 5) return;
            HistoricalBanquetService.ReleaseControls(instance);
            MoveManyToMarker(runtime.temporaryActors, map, scene.exitPositionMarkerId, scene.eventAreaMarkerId);
            MoveToMarker(runtime.successor, map, scene.exitPositionMarkerId, scene.eventAreaMarkerId);
            runtime.phase = 5;
            runtime.phaseTicks = 0;
            HistoricalEventTimelineService.RecordScenePhase(instance, runtime, 5, Find.TickManager?.TicksGame ?? runtime.lastTick);
            HistoricalAccessionDialogueService.OnScenePhaseEntered(instance, runtime.phase);
        }

        private static void SpawnParticipants(HistoricalEventManager manager, HistoricalEventInstance instance,
            HistoricalAccessionSceneDef scene, Map map, HistoricalAccessionSceneRuntime runtime)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.pawnKindDefName)
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Villager");
            PawnKindDef guardKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(scene.guardPawnKindDefName)
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Tribal_Warrior");
            Faction faction = Find.FactionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item?.def?.defName == scene.factionDefName);
            if (kind == null || guardKind == null || faction == null)
                throw new InvalidOperationException("A configured pawn kind or the Zheng faction is unavailable.");
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            IntVec3 assembly = ResolveCell(templates, map, scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
            if (!assembly.IsValid) assembly = FindSafeCell(map, map.Center);
            if (!assembly.IsValid) throw new InvalidOperationException("No safe cell is available for the accession scene.");

            bool hasExistingIdentity = manager.TryGetHistoricalCharacter(scene.successorUniqueId, out Pawn existing);
            if (!hasExistingIdentity && manager.HasGeneratedHistoricalCharacter(scene.successorUniqueId))
                throw new InvalidOperationException("The established successor identity exists but its pawn reference is unavailable; refusing to create a duplicate.");
            if (!hasExistingIdentity)
            {
                Pawn successor = GenerateParticipant(kind, faction, map, 26f, "姬掘突");
                IntVec3 start = ResolveCell(templates, map, scene.assemblyPositionMarkerId, scene.eventAreaMarkerId);
                GenSpawn.Spawn(successor, start.IsValid ? start : assembly, map);
                runtime.successor = successor;
                instance.historicalCharacters = instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>();
                instance.historicalCharacters.Add(new HistoricalCharacterRuntime
                    { uniqueId = scene.successorUniqueId, pawn = successor });
                faction.leader = successor;
            }
            else
            {
                if (existing == null || existing.Destroyed)
                    throw new InvalidOperationException("The existing successor pawn is unavailable; refusing to create a duplicate.");
                runtime.successor = existing;
                if (!existing.Spawned) GenSpawn.Spawn(existing, assembly, map);
                faction.leader = existing;
            }

            runtime.host = SpawnTemporary(kind, faction, map, assembly, "郑国臣属", runtime);
            runtime.officials = SpawnMany(kind, faction, map, scene.officialCount, assembly, "郑国臣属", runtime);
            runtime.guards = SpawnMany(guardKind, faction, map, scene.guardCount, assembly, "郑国护卫", runtime);
            runtime.crowd = SpawnMany(kind, faction, map, scene.crowdCount, assembly, "郑人", runtime);
            runtime.temporaryActors = new[] { runtime.host }.Concat(runtime.officials)
                .Concat(runtime.guards).Concat(runtime.crowd).Where(pawn => pawn != null).ToList();
            MoveToMarker(runtime.host, map, scene.hostPositionMarkerId, scene.eventAreaMarkerId);
            MoveManyToMarker(runtime.officials, map, scene.officialPositionsMarkerId, scene.eventAreaMarkerId);
            MoveManyToMarker(runtime.guards, map, scene.guardPositionsMarkerId, scene.eventAreaMarkerId);
            MoveManyToMarker(runtime.crowd, map, scene.crowdAreaMarkerId, scene.eventAreaMarkerId);
        }

        private static List<Pawn> SpawnMany(PawnKindDef kind, Faction faction, Map map, int count,
            IntVec3 cell, string name, HistoricalAccessionSceneRuntime runtime)
        {
            List<Pawn> result = new List<Pawn>();
            for (int i = 0; i < count; i++) result.Add(SpawnTemporary(kind, faction, map, cell, name, runtime));
            return result;
        }

        private static Pawn SpawnTemporary(PawnKindDef kind, Faction faction, Map map, IntVec3 cell,
            string name, HistoricalAccessionSceneRuntime runtime)
        {
            Pawn pawn = GenerateParticipant(kind, faction, map, null, name);
            IntVec3 safe = FindSafeCell(map, cell);
            if (!safe.IsValid) throw new InvalidOperationException("No free spawn cell was found near the accession stage.");
            GenSpawn.Spawn(pawn, safe, map);
            runtime.temporaryActors.Add(pawn);
            return pawn;
        }

        private static Pawn GenerateParticipant(PawnKindDef kind, Faction faction, Map map,
            float? age, string name)
        {
            PawnGenerationRequest request = new PawnGenerationRequest(kind, faction,
                PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true,
                canGeneratePawnRelations: false,
                forceNoIdeo: true,
                fixedBiologicalAge: age,
                fixedChronologicalAge: age,
                fixedGender: Gender.Male);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) throw new InvalidOperationException("PawnGenerator returned no accession participant.");
            if (!string.IsNullOrWhiteSpace(name)) pawn.Name = new NameSingle(name, false);
            return pawn;
        }

        private static void MoveManyToMarker(IEnumerable<Pawn> pawns, Map map, string preferred, string fallback)
        {
            List<IntVec3> cells = ResolveCells(Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map,
                preferred, fallback).Where(cell => cell.InBounds(map) && cell.Standable(map)).ToList();
            int index = 0;
            foreach (Pawn pawn in pawns ?? Enumerable.Empty<Pawn>())
                if (pawn != null && pawn.Spawned && cells.Count > 0)
                    Move(pawn, map, cells[index++ % cells.Count]);
        }

        private static void MoveToMarker(Pawn pawn, Map map, string preferred, string fallback)
        {
            if (pawn == null || !pawn.Spawned) return;
            IntVec3 destination = ResolveCell(Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>(), map,
                preferred, fallback);
            if (destination.IsValid) Move(pawn, map, destination);
        }

        private static void Move(Pawn pawn, Map map, IntVec3 cell)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map != map || !cell.InBounds(map) || !cell.Standable(map)) return;
            pawn.jobs?.StopAll(false, true);
            pawn.pather?.StopDead();
            pawn.jobs?.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
        }

        private static void Face(Pawn actor, Pawn target)
        {
            if (actor == null || target == null || !actor.Spawned || !target.Spawned) return;
            actor.jobs?.StopAll(false, true);
            actor.pather?.StopDead();
            actor.Rotation = Rot4.FromAngleFlat((target.DrawPos - actor.DrawPos).AngleFlat());
        }

        private static void RecordWitnesses(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            Map map, HistoricalAccessionSceneRuntime runtime)
        {
            if (runtime.witnessChecked) return;
            runtime.witnessChecked = true;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> area = ResolveCells(templates, map, scene.observationAreaMarkerId, scene.eventAreaMarkerId);
            IntVec3 center = ResolveCell(templates, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
            int witnessRadiusSquared = Math.Max(0, scene.witnessRadius) * Math.Max(0, scene.witnessRadius);
            foreach (Pawn pawn in map.mapPawns.FreeColonists.Where(IsLivingPlayerColonist))
            {
                bool inArea = area.Count > 0 && area.Contains(pawn.Position);
                bool nearby = center.IsValid && pawn.Position.DistanceToSquared(center) <= witnessRadiusSquared;
                if (inArea || nearby) runtime.witnesses.Add(pawn);
            }
            if (runtime.witnesses.Count > 0)
            {
                instance.historicalWitnesses = runtime.witnesses.Distinct().ToList();
                instance.firstHandRecordUnlocked = true;
                instance.witnessStatus = HistoricalWitnessStatus.Witnessed;
            }
            else instance.witnessStatus = HistoricalWitnessStatus.PartiallyWitnessed;
        }

        public static void GetWitnessReadiness(Map map, HistoricalAccessionSceneDef scene,
            out int eligibleCount, out bool locationDataAvailable)
        {
            eligibleCount = 0;
            locationDataAvailable = false;
            if (map == null || map.Disposed || scene == null) return;
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> area = ResolveCells(templates, map, scene.observationAreaMarkerId, scene.eventAreaMarkerId);
            IntVec3 center = ResolveCell(templates, map, scene.mainPositionMarkerId, scene.eventAreaMarkerId);
            locationDataAvailable = area.Count > 0 || center.IsValid;
            if (!locationDataAvailable) return;
            int radiusSquared = Math.Max(0, scene.witnessRadius) * Math.Max(0, scene.witnessRadius);
            foreach (Pawn pawn in map.mapPawns.FreeColonists.Where(IsLivingPlayerColonist))
            {
                bool inArea = area.Count > 0 && area.Contains(pawn.Position);
                bool nearby = center.IsValid && pawn.Position.DistanceToSquared(center) <= radiusSquared;
                if (inArea || nearby) eligibleCount++;
            }
        }

        private static IntVec3 ResolveCell(EasternZhouLocalTerrainLayoutWorldComponent templates,
            Map map, string markerId, string fallbackMarkerId)
        {
            List<IntVec3> cells = ResolveCells(templates, map, markerId, fallbackMarkerId);
            return cells.Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null)
                .OrderBy(cell => cell.GetFirstThing<Pawn>(map) == null ? 0 : 1)
                .ThenBy(cell => cell.DistanceToSquared(map.Center)).FirstOrDefault();
        }

        private static List<IntVec3> ResolveCells(EasternZhouLocalTerrainLayoutWorldComponent templates,
            Map map, string markerId, string fallbackMarkerId)
        {
            if (templates != null && map != null && !string.IsNullOrWhiteSpace(markerId))
            {
                EasternZhouBattleMarker marker = templates.GetMarkerById(map, markerId);
                if (marker?.Shape == "Point" && templates.TryGetPointCell(map, markerId, out IntVec3 point))
                    return new List<IntVec3> { point };
                if (marker?.Shape == "Zone")
                {
                    List<IntVec3> cells = templates.GetZoneCells(map, markerId);
                    if (cells.Count > 0) return cells;
                }
            }
            if (templates != null && map != null && !string.IsNullOrWhiteSpace(fallbackMarkerId))
            {
                List<IntVec3> fallback = templates.GetZoneCells(map, fallbackMarkerId);
                if (fallback.Count > 0) return fallback;
            }
            return map?.AllCells.Where(cell => cell.InBounds(map) && cell.Standable(map)
                && cell.GetEdifice(map) == null).ToList() ?? new List<IntVec3>();
        }

        private static IntVec3 FindSafeCell(Map map, IntVec3 center) => map?.AllCells
            .Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                && cell.GetFirstThing<Pawn>(map) == null && cell.DistanceToSquared(center) <= 100)
            .OrderBy(cell => cell.DistanceToSquared(center)).FirstOrDefault() ?? IntVec3.Invalid;

        private static bool IsLivingPlayerColonist(Pawn pawn) => pawn != null && !pawn.Dead
            && !pawn.Destroyed && pawn.Faction == Faction.OfPlayer && pawn.IsColonist && pawn.Spawned;

        private static void SendNotice(string text, bool critical = false) =>
            Messages.Message(text, critical ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent, false);
    }
}
