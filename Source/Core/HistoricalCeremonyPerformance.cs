using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalCeremonyPerformanceDef : Def
    {
        public string ceremonyDefName;
        public int maximumDurationTicks = 6500;
        public int hardDeadlineTicks = 6500;
        public bool suppressAmbientDialogue = true;
        public List<HistoricalCeremonyPerformanceAct> acts = new List<HistoricalCeremonyPerformanceAct>();
        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (ceremonyDefName.NullOrEmpty()) yield return "ceremonyDefName is required.";
            if (maximumDurationTicks < 1 || hardDeadlineTicks < 1) yield return "Performance deadlines must be positive.";
            if (acts == null || acts.Count == 0) yield return "At least one performance act is required.";
            if (acts != null)
            {
                foreach (HistoricalCeremonyPerformanceAct act in acts)
                {
                    if (act == null || act.actId.NullOrEmpty()) { yield return "Every performance act needs an actId."; continue; }
                    if (act.startOffsetTicks < 0 || act.durationTicks < 0) yield return "Performance act timing cannot be negative.";
                    foreach (HistoricalCeremonyPerformanceStep step in act.steps ?? new List<HistoricalCeremonyPerformanceStep>())
                    {
                        if (step == null || step.stepId.NullOrEmpty() || step.actionType.NullOrEmpty())
                            yield return "Every performance step needs a stepId and actionType.";
                        if (step != null && (step.offsetTicks < 0 || step.timeoutTicks < 0))
                            yield return "Performance step timing cannot be negative.";
                        if (step?.actionType == "SpeakDialogue" && step.dialogueCueDefName.NullOrEmpty())
                            yield return "SpeakDialogue steps require dialogueCueDefName.";
                    }
                }
                if (acts.Where(act => act != null && !act.actId.NullOrEmpty()).GroupBy(act => act.actId).Any(group => group.Count() > 1))
                    yield return "Performance actIds must be unique.";
                if (acts.SelectMany(act => act?.steps ?? new List<HistoricalCeremonyPerformanceStep>())
                    .Where(step => step != null && !step.stepId.NullOrEmpty()).GroupBy(step => step.stepId).Any(group => group.Count() > 1))
                    yield return "Performance stepIds must be unique.";
            }
        }
    }

    public sealed class HistoricalCeremonyPerformanceAct
    {
        public string actId;
        public string label;
        public string ceremonyPhaseId;
        public int startOffsetTicks;
        public int durationTicks;
        public List<HistoricalCeremonyPerformanceStep> steps = new List<HistoricalCeremonyPerformanceStep>();
    }

    public sealed class HistoricalCeremonyPerformanceStep
    {
        public string stepId;
        public string actionType;
        public string dialogueCueDefName;
        public string condition;
        public string targetPolicy;
        public int offsetTicks;
        public int timeoutTicks = 400;
    }

    public sealed class HistoricalCeremonyPerformanceRuntime : IExposable
    {
        public string performanceDefName;
        public int startedTick = -1;
        public int currentActIndex = -1;
        public string currentActId;
        public List<string> completedSteps = new List<string>();
        public List<string> completedActs = new List<string>();
        public List<string> milestones = new List<string>();
        public List<string> selectedBranches = new List<string>();
        public List<HistoricalCeremonyActionInstance> actionInstances = new List<HistoricalCeremonyActionInstance>();
        public string degradationReason;
        public bool completed;
        public bool processionStarted;
        public int processionStartedTick = -1;
        public int lastFollowerCommandTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref performanceDefName, "performanceDefName");
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref currentActIndex, "currentActIndex", -1);
            Scribe_Values.Look(ref currentActId, "currentActId");
            Scribe_Collections.Look(ref completedSteps, "completedSteps", LookMode.Value);
            Scribe_Collections.Look(ref completedActs, "completedActs", LookMode.Value);
            Scribe_Collections.Look(ref milestones, "milestones", LookMode.Value);
            Scribe_Collections.Look(ref selectedBranches, "selectedBranches", LookMode.Value);
            Scribe_Collections.Look(ref actionInstances, "actionInstances", LookMode.Deep);
            Scribe_Values.Look(ref degradationReason, "degradationReason");
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(ref processionStarted, "processionStarted", false);
            Scribe_Values.Look(ref processionStartedTick, "processionStartedTick", -1);
            Scribe_Values.Look(ref lastFollowerCommandTick, "lastFollowerCommandTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                completedSteps = completedSteps ?? new List<string>();
                completedActs = completedActs ?? new List<string>();
                milestones = milestones ?? new List<string>();
                selectedBranches = selectedBranches ?? new List<string>();
                actionInstances = (actionInstances ?? new List<HistoricalCeremonyActionInstance>())
                    .Where(item => item != null && !item.stepId.NullOrEmpty()).ToList();
            }
        }
    }

    public sealed class HistoricalCeremonyActionInstance : IExposable
    {
        public string actionInstanceId;
        public string ceremonyInstanceId;
        public string actId;
        public string stepId;
        public string actionType;
        public List<string> selectedParticipantIds = new List<string>();
        public int startedTick = -1;
        public int completedTick = -1;
        public int timeoutTick = -1;
        public string actionState = "Pending";
        public string actualResult;
        public string failureReason;

        public void ExposeData()
        {
            Scribe_Values.Look(ref actionInstanceId, "actionInstanceId");
            Scribe_Values.Look(ref ceremonyInstanceId, "ceremonyInstanceId");
            Scribe_Values.Look(ref actId, "actId");
            Scribe_Values.Look(ref stepId, "stepId");
            Scribe_Values.Look(ref actionType, "actionType");
            Scribe_Collections.Look(ref selectedParticipantIds, "selectedParticipantIds", LookMode.Value);
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1);
            Scribe_Values.Look(ref timeoutTick, "timeoutTick", -1);
            Scribe_Values.Look(ref actionState, "actionState");
            Scribe_Values.Look(ref actualResult, "actualResult");
            Scribe_Values.Look(ref failureReason, "failureReason");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) selectedParticipantIds = selectedParticipantIds ?? new List<string>();
        }
    }

    /// <summary>Runs the configured local performance while leaving historical event resolution to HCS-001.</summary>
    public static class HistoricalCeremonyPerformanceService
    {
        private const string EventId = "HE_ZhengWuGongAccession";
        private const string PerformanceDefName = "RH_ZW_AccessionPerformance";

        public static bool IsRunning(HistoricalEventInstance instance) =>
            instance?.accessionScene?.performance is HistoricalCeremonyPerformanceRuntime state
            && state.startedTick >= 0 && !state.completed;

        public static bool IsControlled(Pawn pawn)
        {
            if (pawn == null) return false;
            return HistoricalEventManager.Current?.AllInstances?.Any(instance => IsRunning(instance)
                && (instance.accessionScene.host == pawn || instance.accessionScene.successor == pawn
                    || instance.accessionScene.officials?.Contains(pawn) == true
                    || instance.accessionScene.royalClanMembers?.Contains(pawn) == true
                    || instance.accessionScene.guards?.Contains(pawn) == true
                    || instance.accessionScene.crowd?.Contains(pawn) == true
                    || instance.accessionScene.attendants?.Contains(pawn) == true
                    || instance.accessionScene.residents?.Contains(pawn) == true)) == true;
        }

        public static bool TryGetControlJob(Pawn pawn, out Job job)
        {
            job = null;
            if (pawn?.Spawned != true || pawn.Dead || pawn.Downed || pawn.InMentalState
                || HealthAIUtility.ShouldSeekMedicalRest(pawn)
                || pawn.needs?.food != null && pawn.needs.food.CurLevelPercentage < 0.10f
                || pawn.needs?.rest != null && pawn.needs.rest.CurLevelPercentage < 0.08f
                || CivilianLife.DangerAt(pawn.Map, pawn.Position) != CivilianDanger.Safe) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.AllInstances?.FirstOrDefault(item =>
                IsRunning(item) && (item.accessionScene.host == pawn || item.accessionScene.successor == pawn
                    || item.accessionScene.officials?.Contains(pawn) == true
                    || item.accessionScene.royalClanMembers?.Contains(pawn) == true
                    || item.accessionScene.guards?.Contains(pawn) == true
                    || item.accessionScene.crowd?.Contains(pawn) == true
                    || item.accessionScene.attendants?.Contains(pawn) == true
                    || item.accessionScene.residents?.Contains(pawn) == true));
            if (instance == null || instance.accessionScene.performance.processionStarted
                && (instance.accessionScene.successor == pawn || instance.accessionScene.attendants?.Contains(pawn) == true))
                return false;
            JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HistoricalCeremonySpatialAssignmentService.HoldJobDefName);
            if (holdDef == null) return false;
            HistoricalCeremonySeatAssignment assignment = instance.accessionScene.seating?.assignments
                ?.FirstOrDefault(item => item?.pawn == pawn && item.temporarilyStanding && item.temporaryStandingCell.IsValid);
            IntVec3 target = assignment?.temporaryStandingCell ?? pawn.Position;
            if (!target.InBounds(pawn.Map) || !target.Standable(pawn.Map)) target = pawn.Position;
            if (pawn.CurJob?.def == holdDef && pawn.CurJob.targetA.Cell == target) return false;
            job = JobMaker.MakeJob(holdDef, target);
            job.playerForced = true;
            return true;
        }

        public static void Tick(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, int now)
        {
            if (instance?.eventId != EventId || runtime == null || map == null || map.Disposed || !runtime.started) return;
            HistoricalCeremonyPerformanceDef definition = DefDatabase<HistoricalCeremonyPerformanceDef>.GetNamedSilentFail(PerformanceDefName);
            if (definition == null) return;
            HistoricalCeremonyPerformanceRuntime state = runtime.performance ?? (runtime.performance = new HistoricalCeremonyPerformanceRuntime());
            if (state.startedTick < 0)
            {
                state.performanceDefName = definition.defName;
                state.startedTick = now;
            }
            if (state.completed) return;
            int elapsed = Math.Max(0, now - state.startedTick);
            if (state.processionStarted && !AtMainPosition(runtime, map, scene) && now - state.lastFollowerCommandTick >= 60)
            {
                MaintainProcessionFollowers(runtime, map, state, now);
                state.lastFollowerCommandTick = now;
            }
            if (elapsed >= definition.hardDeadlineTicks)
            {
                state.degradationReason = "Formal performance reached its finite deadline.";
                HistoricalCeremonySeatingService.RestoreAudience(instance, map);
                Complete(instance, definition, state, now, true);
                return;
            }
            HistoricalCeremonyDef ceremonyDef = DefDatabase<HistoricalCeremonyDef>.GetNamedSilentFail(definition.ceremonyDefName);
            for (int actIndex = 0; actIndex < definition.acts.Count; actIndex++)
            {
                HistoricalCeremonyPerformanceAct act = definition.acts[actIndex];
                if (act == null || elapsed < act.startOffsetTicks) continue;
                if (state.currentActIndex != actIndex)
                {
                    state.currentActIndex = actIndex;
                    state.currentActId = act.actId;
                    if (act.actId == "ZW_Act03_Remembrance") SelectBranches(instance, runtime, state);
                    if (!act.ceremonyPhaseId.NullOrEmpty())
                        HistoricalCeremonyRuntimeService.EnterPhase(instance.ceremony, ceremonyDef,
                            act.ceremonyPhaseId, now, ParticipantCount(runtime));
                }
                foreach (HistoricalCeremonyPerformanceStep step in act.steps ?? new List<HistoricalCeremonyPerformanceStep>())
                {
                    if (step == null || elapsed < act.startOffsetTicks + step.offsetTicks) continue;
                    string key = act.actId + "/" + step.stepId;
                    if (state.completedSteps.Contains(key)) continue;
                    HistoricalCeremonyActionInstance action = EnsureAction(instance, runtime, state, act, step, key, now);
                    if (action.actionState == "Completed" || action.actionState == "CompletedWithFallback" || action.actionState == "Skipped")
                    {
                        state.completedSteps.Add(key);
                        continue;
                    }
                    if (!ConditionMatches(step.condition, instance, scene, runtime, map, state))
                    {
                        state.completedSteps.Add(key);
                        action.actionState = "Skipped";
                        action.completedTick = now;
                        action.actualResult = "Configured condition not met.";
                        continue;
                    }
                    if (!ExecuteStep(instance, scene, runtime, map, state, act, step, key, now))
                    {
                        action.actionState = "Waiting";
                        continue;
                    }
                    state.completedSteps.Add(key);
                    action.actionState = state.degradationReason.NullOrEmpty() ? "Completed" : "CompletedWithFallback";
                    action.completedTick = now;
                    action.actualResult = step.actionType == "PublishMilestone" ? step.stepId : step.actionType;
                    action.failureReason = state.degradationReason;
                }
                if (elapsed >= act.startOffsetTicks + act.durationTicks && !state.completedActs.Contains(act.actId))
                    state.completedActs.Add(act.actId);
            }
            if (elapsed >= definition.maximumDurationTicks) Complete(instance, definition, state, now, false);
        }

        private static HistoricalCeremonyActionInstance EnsureAction(HistoricalEventInstance instance,
            HistoricalAccessionSceneRuntime runtime, HistoricalCeremonyPerformanceRuntime state,
            HistoricalCeremonyPerformanceAct act, HistoricalCeremonyPerformanceStep step, string key, int now)
        {
            HistoricalCeremonyActionInstance action = state.actionInstances.FirstOrDefault(item => item.actionInstanceId == key);
            if (action != null) return action;
            action = new HistoricalCeremonyActionInstance
            {
                actionInstanceId = key,
                ceremonyInstanceId = instance?.ceremony?.ceremonyInstanceId ?? instance?.eventId,
                actId = act.actId,
                stepId = step.stepId,
                actionType = step.actionType,
                startedTick = now,
                timeoutTick = step.timeoutTicks > 0 ? now + step.timeoutTicks : -1,
                actionState = "Running",
                selectedParticipantIds = SelectParticipants(runtime, step.actionType).Where(pawn => pawn != null)
                    .Select(pawn => pawn.GetUniqueLoadID()).Where(id => !id.NullOrEmpty()).Distinct().ToList()
            };
            state.actionInstances.Add(action);
            return action;
        }

        private static IEnumerable<Pawn> SelectParticipants(HistoricalAccessionSceneRuntime runtime, string actionType)
        {
            if (actionType == "StandUp" || actionType == "FaceTarget" || actionType == "HoldPosition")
                return (runtime?.seating?.eligibleAudience ?? new List<Pawn>()).Concat(runtime?.officials ?? new List<Pawn>())
                    .Concat(runtime?.royalClanMembers ?? new List<Pawn>()).Concat(runtime?.crowd ?? new List<Pawn>())
                    .Concat(runtime?.residents ?? new List<Pawn>());
            if (actionType == "BeginProcession" || actionType == "WaitForProcession")
                return new[] { runtime?.successor }.Concat(runtime?.attendants ?? new List<Pawn>());
            if (actionType == "RestoreSeating") return (runtime?.seating?.eligibleAudience ?? new List<Pawn>());
            return Enumerable.Empty<Pawn>();
        }

        private static bool ExecuteStep(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, HistoricalCeremonyPerformanceRuntime state,
            HistoricalCeremonyPerformanceAct act, HistoricalCeremonyPerformanceStep step, string key, int now)
        {
            switch (step.actionType)
            {
                case "SpeakDialogue":
                    return HistoricalAccessionDialogueService.PlayPerformanceCue(instance, runtime, map,
                        step.dialogueCueDefName, key, step.condition);
                case "StandUp":
                    HistoricalCeremonySeatingService.StandAudience(instance, map);
                    FaceAudience(runtime, runtime.host ?? runtime.successor, false);
                    return true;
                case "FaceTarget":
                    FaceAudience(runtime, step.targetPolicy == "Entrance" ? ResolveMarker(map, scene.entrancePositionMarkerId)
                        : step.targetPolicy == "Principal" ? runtime.successor?.Position : ResolveMarker(map, scene.mainPositionMarkerId), true);
                    return true;
                case "BeginProcession":
                    state.processionStarted = BeginProcession(runtime, map, scene);
                    state.processionStartedTick = now;
                    return true;
                case "WaitForProcession":
                    if (AtMainPosition(runtime, map, scene))
                    {
                        AddMilestone(instance, state, "CeremonyPrincipalArrived", now);
                        return true;
                    }
                    if (state.processionStartedTick >= 0 && now - state.processionStartedTick >= step.timeoutTicks)
                    {
                        state.degradationReason = "Principal arrival timed out; the performance continued without claiming arrival.";
                        return true;
                    }
                    return false;
                case "PublishMilestone":
                    AddMilestone(instance, state, step.stepId, now);
                    return true;
                case "RestoreSeating":
                    HistoricalCeremonySeatingService.RestoreAudience(instance, map);
                    return true;
                case "CompletePerformance":
                    Complete(instance, DefDatabase<HistoricalCeremonyPerformanceDef>.GetNamedSilentFail(PerformanceDefName), state, now, false);
                    return true;
                case "Wait":
                case "HoldPosition":
                    return true;
                default:
                    state.degradationReason = "Unsupported performance action " + step.actionType;
                    return true;
            }
        }

        private static void SelectBranches(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            HistoricalCeremonyPerformanceRuntime state)
        {
            if (state.selectedBranches.Count > 0) return;
            HistoricalCeremonialBurialRecord burial = HistoricalCeremonialBurialService.RecordFor("historical.zheng.huan");
            HistoricalRemainsRecord remains = WorldComponent_HistoricalRemainsRegistry.Current?.ForInstance(instance, "historical.zheng.huan");
            bool actuallyBuried = burial?.formalBurialCompleted == true || remains?.trackingState == HistoricalRemainsState.Buried;
            bool recovered = remains != null && (remains.trackingState == HistoricalRemainsState.AtPlayerBase
                || remains.trackingState == HistoricalRemainsState.InPlayerTransfer
                || remains.milestones?.Any(item => item?.key == "RemainsRecovered") == true);
            state.selectedBranches.Add(actuallyBuried ? "HuanBuried" : recovered ? "HuanRecovered" : "HuanUnknown");
            if (instance.historicalBurial?.burialRecords?.Any(record => record != null && record.hasCompletedBurial
                && record.eligibleForBurialContribution && !record.isSpecialHistoricalPerson
                && record.historicalCharacterId != "historical.zheng.huan" && record.historicalCharacterId != "historical.you.wang") == true)
                state.selectedBranches.Add("OrdinarySoldiersBuried");
            List<Pawn> settledResidents = (runtime.residents ?? new List<Pawn>()).Where(pawn => pawn != null && pawn.Spawned && !pawn.Dead
                && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record) && record.HasEverCompletedArrival).ToList();
            if (settledResidents.Count > 0)
                state.selectedBranches.Add(settledResidents.Count >= 16
                    ? "VillageFull" : "VillagePartial");
            else state.selectedBranches.Add("VillageNone");
        }

        private static bool ConditionMatches(string condition, HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, HistoricalCeremonyPerformanceRuntime state)
        {
            if (condition.NullOrEmpty() || condition == "Always" || state.selectedBranches.Contains(condition)) return true;
            if (condition == "PrincipalArrived") return AtMainPosition(runtime, map, scene);
            if (condition == "VillagePresent") return state.selectedBranches.Contains("VillageFull")
                || state.selectedBranches.Contains("VillagePartial");
            return false;
        }

        private static void AddMilestone(HistoricalEventInstance instance, HistoricalCeremonyPerformanceRuntime state,
            string milestone, int now)
        {
            if (milestone.NullOrEmpty() || state.milestones.Contains(milestone)) return;
            state.milestones.Add(milestone);
            if (instance?.ceremony?.processedEventIds != null && !instance.ceremony.processedEventIds.Contains(milestone))
                instance.ceremony.processedEventIds.Add(milestone);
            HistoricalReportUpdateService.Record(instance, "HCS003:" + milestone, null,
                milestone == "ZW_AccessionProclaimed" ? "正式继位宣告已演出" : "正式礼仪里程碑",
                milestone + "（演出记录，不单独决定历史政治结果）", now);
        }

        private static bool BeginProcession(HistoricalAccessionSceneRuntime runtime, Map map, HistoricalAccessionSceneDef scene)
        {
            Pawn principal = runtime.successor;
            IntVec3 destination = ResolveMarker(map, scene.mainPositionMarkerId);
            if (!CanMove(principal, map) || !destination.IsValid || !principal.CanReach(destination, PathEndMode.OnCell, Danger.Some))
                return false;
            OrderSlowGoto(principal, destination);
            return true;
        }

        private static void MaintainProcessionFollowers(HistoricalAccessionSceneRuntime runtime, Map map,
            HistoricalCeremonyPerformanceRuntime state, int now)
        {
            List<IntVec3> route = runtime?.layout?.protectedRouteCells?.Where(cell => cell.InBounds(map) && cell.Standable(map)).ToList()
                ?? new List<IntVec3>();
            Pawn principal = runtime?.successor;
            if (route.Count < 5 || principal?.Spawned != true || principal.Map != map) return;
            int principalIndex = Enumerable.Range(0, route.Count)
                .OrderBy(index => route[index].DistanceToSquared(principal.Position)).FirstOrDefault();
            for (int i = 0; i < (runtime.attendants?.Count ?? 0); i++)
            {
                Pawn attendant = runtime.attendants[i];
                if (!CanMove(attendant, map) || principalIndex < 2 * (i + 1)) continue;
                int targetIndex = Math.Max(0, principalIndex - 2 * (i + 1));
                IntVec3 target = route[targetIndex];
                if (attendant.Position == target || !attendant.CanReach(target, PathEndMode.OnCell, Danger.Some)) continue;
                OrderSlowGoto(attendant, target);
            }
        }

        private static bool AtMainPosition(HistoricalAccessionSceneRuntime runtime, Map map, HistoricalAccessionSceneDef scene)
        {
            IntVec3 target = ResolveMarker(map, scene.mainPositionMarkerId);
            return runtime.successor?.Spawned == true && runtime.successor.Map == map && target.IsValid
                && (runtime.successor.Position == target || runtime.successor.Position.DistanceToSquared(target) <= 2);
        }

        private static void FaceAudience(HistoricalAccessionSceneRuntime runtime, IntVec3? target, bool includeGuards)
        {
            if (!target.HasValue || !target.Value.IsValid) return;
            FaceAudience(runtime, target.Value, includeGuards);
        }

        private static void FaceAudience(HistoricalAccessionSceneRuntime runtime, Pawn target, bool includeGuards)
        {
            if (target?.Spawned == true) FaceAudience(runtime, target.Position, includeGuards);
        }

        private static void FaceAudience(HistoricalAccessionSceneRuntime runtime, IntVec3 target, bool includeGuards)
        {
            IEnumerable<Pawn> pawns = (runtime.seating?.eligibleAudience ?? new List<Pawn>())
                .Concat(runtime.officials ?? new List<Pawn>()).Concat(runtime.royalClanMembers ?? new List<Pawn>())
                .Concat(runtime.crowd ?? new List<Pawn>()).Concat(runtime.residents ?? new List<Pawn>());
            if (includeGuards) pawns = pawns.Concat(runtime.guards ?? new List<Pawn>());
            foreach (Pawn pawn in pawns.Where(pawn => pawn?.Spawned == true && !pawn.Dead && !pawn.Downed).Distinct())
            {
                if (pawn.InMentalState || pawn.Position == target) continue;
                Rot4 direction = Rot4.FromAngleFlat((target.ToVector3Shifted() - pawn.DrawPos).AngleFlat());
                if (pawn.Rotation != direction) pawn.Rotation = direction;
            }
        }

        private static bool CanMove(Pawn pawn, Map map) => pawn?.Spawned == true && pawn.Map == map
            && !pawn.Dead && !pawn.Downed && !pawn.InMentalState && pawn.health?.capacities != null
            && pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) >= 0.5f
            && CivilianLife.DangerAt(map, pawn.Position) == CivilianDanger.Safe;

        private static void OrderSlowGoto(Pawn pawn, IntVec3 target)
        {
            if (pawn.CurJob?.def == JobDefOf.Goto && pawn.CurJob.targetA.Cell == target) return;
            Job job = JobMaker.MakeJob(JobDefOf.Goto, target);
            job.locomotionUrgency = LocomotionUrgency.Walk;
            job.playerForced = true;
            pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private static IntVec3 ResolveMarker(Map map, string markerId)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, markerId);
            if (marker?.Shape == "Point" && layouts.TryGetPointCell(map, markerId, out IntVec3 point) && point.InBounds(map)) return point;
            return marker?.Shape == "Zone" ? layouts.GetZoneCells(map, markerId).FirstOrDefault(cell => cell.InBounds(map) && cell.Standable(map)) : IntVec3.Invalid;
        }

        private static int ParticipantCount(HistoricalAccessionSceneRuntime runtime) =>
            (runtime.officials?.Count ?? 0) + (runtime.royalClanMembers?.Count ?? 0) + (runtime.crowd?.Count ?? 0)
            + (runtime.guards?.Count ?? 0) + (runtime.attendants?.Count ?? 0) + (runtime.residents?.Count ?? 0) + 2;

        private static void Complete(HistoricalEventInstance instance, HistoricalCeremonyPerformanceDef definition,
            HistoricalCeremonyPerformanceRuntime state, int now, bool fallback)
        {
            if (state.completed) return;
            state.completed = true;
            HistoricalCeremonySeatingService.RestoreAudience(instance, instance?.accessionScene?.successor?.Map);
            HistoricalCeremonyInstance ceremony = instance?.ceremony;
            HistoricalCeremonyDef ceremonyDef = definition == null ? null
                : DefDatabase<HistoricalCeremonyDef>.GetNamedSilentFail(definition.ceremonyDefName);
            if (ceremony != null && ceremonyDef != null)
                HistoricalCeremonyRuntimeService.EnterPhase(ceremony, ceremonyDef, "ZW_FormalClosing", now, 0);
            if (fallback && state.degradationReason.NullOrEmpty()) state.degradationReason = "Performance deadline reached.";
            AddMilestone(instance, state, "CeremonyFormalPerformanceCompleted", now);
        }
    }
}
