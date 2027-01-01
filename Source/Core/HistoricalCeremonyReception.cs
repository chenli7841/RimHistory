using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    public sealed class HistoricalReceptionDialogueLine
    {
        public string speakerRole;
        public string text;
    }

    public sealed class HistoricalReceptionTopicDef : Def
    {
        public List<string> requiredRoleBindings = new List<string>();
        public List<string> optionalRoleBindings = new List<string>();
        public List<HistoricalReceptionDialogueLine> dialogueLines = new List<HistoricalReceptionDialogueLine>();
        public int earliestStartOffsetTicks;
        public int latestStartOffsetTicks = 5000;
        public int maximumSetupTicks = 600;
        public bool requiresVillage;
        public bool requiresArtwork;
        public bool requiresFirelight;
        public bool oncePerCeremony = true;
        public bool important = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (dialogueLines == null || dialogueLines.Count == 0)
                yield return "Reception topics require at least one dialogue line.";
            if (requiredRoleBindings == null || requiredRoleBindings.Count == 0)
                yield return "Reception topics require at least one role binding.";
            if (requiresArtwork && requiresFirelight)
                yield return "A reception topic cannot require both an artwork and a firelight target.";
            if (earliestStartOffsetTicks < 0 || latestStartOffsetTicks < earliestStartOffsetTicks || maximumSetupTicks < 0)
                yield return "Reception topic timing is invalid.";
            foreach (HistoricalReceptionDialogueLine line in dialogueLines ?? new List<HistoricalReceptionDialogueLine>())
                if (line == null || string.IsNullOrWhiteSpace(line.speakerRole) || string.IsNullOrWhiteSpace(line.text))
                    yield return "Every reception dialogue line requires a speaker role and text.";
        }
    }

    public sealed class HistoricalReceptionActivityGroup : IExposable
    {
        public string groupId;
        public string topicDefName;
        public List<Pawn> participants = new List<Pawn>();
        public List<IntVec3> targetCells = new List<IntVec3>();
        public Thing presentationTarget;
        public string presentationKind;
        public int startedTick = -1;
        public int nextLineIndex;
        public int nextLineTick = -1;
        public bool started;
        public bool completed;

        public void ExposeData()
        {
            Scribe_Values.Look(ref groupId, "groupId");
            Scribe_Values.Look(ref topicDefName, "topicDefName");
            Scribe_Collections.Look(ref participants, "participants", LookMode.Reference);
            Scribe_Collections.Look(ref targetCells, "targetCells", LookMode.Value);
            Scribe_References.Look(ref presentationTarget, "presentationTarget");
            Scribe_Values.Look(ref presentationKind, "presentationKind");
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref nextLineIndex, "nextLineIndex", 0);
            Scribe_Values.Look(ref nextLineTick, "nextLineTick", -1);
            Scribe_Values.Look(ref started, "started", false);
            Scribe_Values.Look(ref completed, "completed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                participants = (participants ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                targetCells = targetCells ?? new List<IntVec3>();
            }
        }
    }

    public sealed class HistoricalCeremonyReceptionRuntime : IExposable
    {
        public int startedTick = -1;
        public int durationTicks = 5000;
        public int lastServiceTick = -1;
        public int subphase;
        public int nextTopicTick;
        public bool closingAnnouncementPlayed;
        public bool ended;
        public bool eveningMode;
        public string currentTopicId;
        public List<string> completedTopicIds = new List<string>();
        public List<HistoricalReceptionActivityGroup> groups = new List<HistoricalReceptionActivityGroup>();
        public List<Pawn> participants = new List<Pawn>();
        public List<Pawn> dutyGuards = new List<Pawn>();
        public List<Pawn> restingGuards = new List<Pawn>();
        public List<Pawn> pendingDutyGuards = new List<Pawn>();
        public int nextGuardRotationTick;
        public bool guardRotationPending;
        public int guardRotationStartedTick;

        public void ExposeData()
        {
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref durationTicks, "durationTicks", 5000);
            Scribe_Values.Look(ref lastServiceTick, "lastServiceTick", -1);
            Scribe_Values.Look(ref subphase, "subphase", 0);
            Scribe_Values.Look(ref nextTopicTick, "nextTopicTick", 0);
            Scribe_Values.Look(ref closingAnnouncementPlayed, "closingAnnouncementPlayed", false);
            Scribe_Values.Look(ref ended, "ended", false);
            Scribe_Values.Look(ref eveningMode, "eveningMode", false);
            Scribe_Values.Look(ref currentTopicId, "currentTopicId");
            Scribe_Collections.Look(ref completedTopicIds, "completedTopicIds", LookMode.Value);
            Scribe_Collections.Look(ref groups, "groups", LookMode.Deep);
            Scribe_Collections.Look(ref participants, "participants", LookMode.Reference);
            Scribe_Collections.Look(ref dutyGuards, "dutyGuards", LookMode.Reference);
            Scribe_Collections.Look(ref restingGuards, "restingGuards", LookMode.Reference);
            Scribe_Collections.Look(ref pendingDutyGuards, "pendingDutyGuards", LookMode.Reference);
            Scribe_Values.Look(ref nextGuardRotationTick, "nextGuardRotationTick", 0);
            Scribe_Values.Look(ref guardRotationPending, "guardRotationPending", false);
            Scribe_Values.Look(ref guardRotationStartedTick, "guardRotationStartedTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                completedTopicIds = completedTopicIds ?? new List<string>();
                groups = (groups ?? new List<HistoricalReceptionActivityGroup>()).Where(group => group != null).ToList();
                participants = (participants ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                dutyGuards = (dutyGuards ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                restingGuards = (restingGuards ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
                pendingDutyGuards = (pendingDutyGuards ?? new List<Pawn>()).Where(pawn => pawn != null).Distinct().ToList();
            }
        }
    }

    public static class HistoricalCeremonyReceptionService
    {
        private const string EventId = "HE_ZhengWuGongAccession";
        private const string HoldJobDefName = "HR_HistoricalCeremonyHoldFormation";
        private static readonly string[] RoleNames = { "Successor", "Host", "Official", "RoyalClanMember", "Guard", "Crowd", "LocalResident" };

        public static void Begin(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, int now)
        {
            if (instance?.eventId != EventId || runtime == null || map == null) return;
            if (runtime.reception?.startedTick >= 0 && !runtime.reception.ended) return;
            var reception = new HistoricalCeremonyReceptionRuntime
            {
                startedTick = now,
                durationTicks = Math.Max(0, runtime.phaseDurationOverrideTicks >= 0
                    ? runtime.phaseDurationOverrideTicks : scene.socialReceptionTicks),
                lastServiceTick = -1,
                nextTopicTick = 300,
                nextGuardRotationTick = now + Rand.RangeInclusive(1500, 1875)
            };
            reception.participants = ParticipantPawns(runtime).Where(pawn => IsAvailable(pawn, map)).ToList();
            reception.dutyGuards = runtime.guards.Where(pawn => IsAvailable(pawn, map)).Take(4).ToList();
            reception.restingGuards = runtime.guards.Where(pawn => IsAvailable(pawn, map) && !reception.dutyGuards.Contains(pawn)).ToList();
            runtime.reception = reception;
            DistributeGuests(instance, scene, runtime, map, reception, now);
            AssignGuardGroups(scene, map, reception);
            Log.Message("[RimHistory][HCS004] Reception began on tile " + instance.targetTileId
                + "; participants=" + reception.participants.Count + ", on-duty guards=" + reception.dutyGuards.Count + ".");
        }

        public static void BeginEvening(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, int now)
        {
            Begin(instance, scene, runtime, map, now);
            if (runtime?.reception != null)
            {
                runtime.reception.eveningMode = true;
                runtime.reception.closingAnnouncementPlayed = true;
            }
        }

        public static void Tick(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, int now)
        {
            HistoricalCeremonyReceptionRuntime reception = runtime?.reception;
            if (instance?.eventId != EventId || runtime == null || map == null || map.Disposed
                || runtime.phase != 7 && !(runtime.phase == 8 && runtime.reception?.eveningMode == true))
                return;
            if (reception == null || reception.startedTick < 0) Begin(instance, scene, runtime, map, now);
            reception = runtime.reception;
            if (reception == null || reception.ended) return;
            if (reception.lastServiceTick >= 0 && now - reception.lastServiceTick < 120) return;
            reception.lastServiceTick = now;
            int elapsed = Math.Max(0, now - reception.startedTick);
            int duration = Math.Max(1, reception.durationTicks);
            reception.subphase = elapsed < duration * 0.125f ? 0 : elapsed < duration * 0.75f ? 1
                : elapsed < duration * 0.875f ? 2 : 3;
            bool privateConversationActive = runtime.privateConversation?.state == "Preparing"
                || runtime.privateConversation?.state == "Active";
            if (!privateConversationActive) TickActiveTopic(instance, runtime, map, reception, now);
            if (!privateConversationActive && reception.currentTopicId.NullOrEmpty()
                && elapsed >= reception.nextTopicTick && elapsed < duration * 0.85f)
                TryStartTopic(instance, scene, runtime, map, reception, elapsed, now);
            if (!privateConversationActive && runtime.phase == 7 && reception.subphase == 3 && !reception.closingAnnouncementPlayed)
            {
                reception.closingAnnouncementPlayed = true;
                Pawn speaker = runtime.host != null && IsAvailable(runtime.host, map) ? runtime.host : runtime.successor;
                HistoricalAccessionDialogueService.PlayReceptionLine(instance, speaker,
                    "诸位，天色渐晚，请稍作准备，待会儿共进晚食。", "ZW_Reception_BanquetNotice", 0);
            }
            TickGuardRotation(scene, runtime, map, reception, now);
            if (!privateConversationActive && elapsed % 1200 < 120)
                StartAmbientConversation(instance, scene, runtime, map, reception, now, elapsed);
        }

        public static void End(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime, Map map, int now)
        {
            HistoricalCeremonyReceptionRuntime reception = runtime?.reception;
            if (reception == null || reception.ended) return;
            foreach (HistoricalReceptionActivityGroup group in reception.groups)
                ReleaseGroup(group);
            reception.groups.Clear();
            reception.ended = true;
            reception.currentTopicId = null;
            reception.pendingDutyGuards.Clear();
            reception.guardRotationPending = false;
            Log.Message("[RimHistory][HCS004] Reception ended; temporary social groups and hold jobs released.");
        }

        public static bool IsControlled(Pawn pawn)
        {
            if (pawn == null) return false;
            return HistoricalEventManager.Current?.AllInstances?.Any(instance => (instance?.accessionScene?.phase == 7
                || instance?.accessionScene?.phase == 8 && instance.accessionScene.reception?.eveningMode == true)
                && instance.accessionScene.reception?.ended == false
                && instance.accessionScene.reception.participants?.Contains(pawn) == true) == true;
        }

        public static bool TryGetControlJob(Pawn pawn, out Job job)
        {
            job = null;
            if (!IsControlled(pawn) || pawn?.Spawned != true || pawn.Dead || pawn.Downed || pawn.InMentalState
                || HealthAIUtility.ShouldSeekMedicalRest(pawn) || CivilianLife.DangerAt(pawn.Map, pawn.Position) != CivilianDanger.Safe
                || pawn.needs?.food != null && pawn.needs.food.CurLevelPercentage < 0.15f
                || pawn.needs?.rest != null && pawn.needs.rest.CurLevelPercentage < 0.15f) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current.AllInstances.First(item =>
                (item?.accessionScene?.phase == 7 || item?.accessionScene?.phase == 8 && item.accessionScene.reception?.eveningMode == true)
                && item.accessionScene.reception?.participants?.Contains(pawn) == true);
            HistoricalReceptionActivityGroup group = instance.accessionScene.reception.groups.FirstOrDefault(item =>
                !item.completed && item.participants.Contains(pawn));
            if (group == null) return false;
            int index = group.participants.IndexOf(pawn);
            if (index < 0 || index >= group.targetCells.Count || !group.targetCells[index].InBounds(pawn.Map)) return false;
            JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HoldJobDefName);
            if (holdDef == null) return false;
            job = JobMaker.MakeJob(holdDef, group.targetCells[index]);
            job.playerForced = true;
            return true;
        }

        private static void DistributeGuests(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, HistoricalCeremonyReceptionRuntime reception, int now)
        {
            List<IntVec3> general = ResolveCells(map, scene, false);
            if (general.Count < 2) return;
            var plans = new List<(string id, string topic, List<Pawn> pawns, List<IntVec3> cells)>();
            AddPlan("principal", null, new[] { runtime.successor, runtime.host }.Concat(runtime.officials.Take(2)).ToList(),
                ResolveCells(map, scene, true), plans);
            AddPlan("clan", null, runtime.royalClanMembers.Take(4).ToList(), general, plans);
            AddPlan("ordinary-a", null, runtime.crowd.Take(3).ToList(), general, plans);
            AddPlan("ordinary-b", null, runtime.crowd.Skip(3).Take(3).ToList(), general, plans);
            var alreadyAssigned = new HashSet<Pawn>(plans.SelectMany(plan => plan.pawns));
            AddBatches("officials", runtime.officials.Skip(2), alreadyAssigned, general, plans);
            AddBatches("clan", runtime.royalClanMembers.Skip(4), alreadyAssigned, general, plans);
            AddBatches("guests", runtime.crowd.Skip(6), alreadyAssigned, general, plans);
            AddBatches("attendants", runtime.attendants, alreadyAssigned, general, plans);
            AddBatches("residents", runtime.residents, alreadyAssigned, general, plans);
            foreach ((string id, string topic, List<Pawn> pawns, List<IntVec3> cells) plan in plans)
            {
                if (plan.pawns.Count < 1) continue;
                List<IntVec3> targets = SelectCells(plan.cells, plan.pawns.Count, map, plan.pawns[0].Position);
                if (targets.Count != plan.pawns.Count) continue;
                var group = new HistoricalReceptionActivityGroup
                {
                    groupId = "HCS004:" + plan.id,
                    topicDefName = plan.topic,
                    participants = plan.pawns,
                    targetCells = targets,
                    startedTick = now,
                    nextLineTick = now + 300,
                    started = true
                };
                reception.groups.Add(group);
                for (int i = 0; i < plan.pawns.Count; i++) IssueHold(plan.pawns[i], targets[i]);
            }
        }

        private static void AddPlan(string id, string topic, List<Pawn> pawns, List<IntVec3> cells,
            List<(string id, string topic, List<Pawn> pawns, List<IntVec3> cells)> plans)
        {
            List<Pawn> available = pawns.Where(pawn => pawn != null).Distinct().Take(4).ToList();
            if (available.Count >= 1 && cells != null && cells.Count >= available.Count)
                plans.Add((id, topic, available, cells));
        }

        private static void AddBatches(string prefix, IEnumerable<Pawn> source, HashSet<Pawn> alreadyAssigned,
            List<IntVec3> cells, List<(string id, string topic, List<Pawn> pawns, List<IntVec3> cells)> plans)
        {
            List<Pawn> available = (source ?? Enumerable.Empty<Pawn>()).Where(pawn => pawn != null && !alreadyAssigned.Contains(pawn)).ToList();
            for (int offset = 0, batch = 0; offset < available.Count; offset += 3, batch++)
            {
                List<Pawn> group = available.Skip(offset).Take(Math.Min(3, available.Count - offset)).ToList();
                AddPlan(prefix + "-" + batch, null, group, cells, plans);
                if (plans.Count > 0 && plans[plans.Count - 1].id == prefix + "-" + batch)
                    foreach (Pawn pawn in group) alreadyAssigned.Add(pawn);
            }
        }

        private static void TryStartTopic(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, HistoricalCeremonyReceptionRuntime reception, int elapsed, int now)
        {
            HistoricalReceptionTopicDef topic = DefDatabase<HistoricalReceptionTopicDef>.AllDefsListForReading
                .Where(def => def != null && elapsed >= def.earliestStartOffsetTicks && elapsed <= def.latestStartOffsetTicks
                    && (!def.oncePerCeremony || !reception.completedTopicIds.Contains(def.defName))
                    && (!def.requiresVillage || runtime.residents.Any(pawn => IsAvailable(pawn, map)))
                    && (!def.requiresArtwork || FindAccessibleArtwork(map, ResolveCells(map, scene, false), elapsed > 3200) != null)
                    && (!def.requiresFirelight || reception.eveningMode && FindActiveFirelight(map, ResolveCells(map, scene, false)) != null)
                    && (def.requiredRoleBindings ?? new List<string>()).All(role => RolePawns(role, runtime, map).Any()))
                .OrderByDescending(def => def.important).ThenBy(def => def.earliestStartOffsetTicks).FirstOrDefault();
            if (topic == null) { reception.nextTopicTick = elapsed + 300; return; }
            List<Pawn> members = new List<Pawn>();
            foreach (string role in topic.requiredRoleBindings.Concat(topic.optionalRoleBindings ?? new List<string>()).Distinct())
            {
                Pawn pawn = RolePawns(role, runtime, map).FirstOrDefault(candidate => !members.Contains(candidate));
                if (pawn != null) members.Add(pawn);
            }
            members = members.Take(4).ToList();
            if (members.Count < 2) { reception.completedTopicIds.Add(topic.defName); reception.nextTopicTick = elapsed + 240; return; }
            List<IntVec3> cells = ResolveCells(map, scene, topic.requiredRoleBindings.Contains("Successor"));
            Thing presentationTarget = topic.requiresArtwork ? FindAccessibleArtwork(map, cells, elapsed > 3200)
                : topic.requiresFirelight ? FindActiveFirelight(map, cells) : null;
            List<IntVec3> presentationCells = presentationTarget == null ? cells : FeatureAdjacentCells(map, presentationTarget, cells);
            List<IntVec3> targets = SelectCells(presentationCells, members.Count, map,
                presentationTarget?.Position ?? members[0].Position);
            if (targets.Count != members.Count) { reception.completedTopicIds.Add(topic.defName); reception.nextTopicTick = elapsed + 240; return; }
            var group = new HistoricalReceptionActivityGroup
            {
                groupId = "HCS004:topic:" + topic.defName,
                topicDefName = topic.defName,
                participants = members,
                targetCells = targets,
                presentationTarget = presentationTarget,
                presentationKind = topic.requiresArtwork ? "Artwork" : topic.requiresFirelight ? "Firelight" : null,
                startedTick = now,
                nextLineTick = now + Math.Max(120, topic.maximumSetupTicks),
                started = true
            };
            reception.groups.Add(group);
            reception.currentTopicId = topic.defName;
            reception.nextTopicTick = elapsed + 1000;
            for (int i = 0; i < members.Count; i++) IssueHold(members[i], targets[i]);
        }

        private static void TickActiveTopic(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalCeremonyReceptionRuntime reception, int now)
        {
            if (reception.currentTopicId.NullOrEmpty()) return;
            HistoricalReceptionActivityGroup group = reception.groups.FirstOrDefault(item => item.groupId == "HCS004:topic:" + reception.currentTopicId);
            HistoricalReceptionTopicDef topic = DefDatabase<HistoricalReceptionTopicDef>.GetNamedSilentFail(reception.currentTopicId);
            if (group == null || topic == null) { reception.currentTopicId = null; return; }
            if (group.participants.Any(pawn => pawn == null || !IsAvailable(pawn, map)))
            {
                CompleteTopic(instance, reception, group, topic.defName, "参加者不可用");
                return;
            }
            if (!group.presentationKind.NullOrEmpty() && (group.presentationTarget == null
                || group.presentationTarget.Destroyed || group.presentationTarget.Map != map
                || group.presentationKind == "Firelight" && !IsActiveLight(group.presentationTarget)))
            {
                CompleteTopic(instance, reception, group, topic.defName, "表现设施失效");
                return;
            }
            bool assembled = group.participants.Select((pawn, index) => pawn.Position.DistanceToSquared(group.targetCells[index]) <= 4).All(value => value);
            if (!assembled)
            {
                if (now - group.startedTick > topic.maximumSetupTicks)
                CompleteTopic(instance, reception, group, topic.defName, "集合超时");
                return;
            }
            if (now < group.nextLineTick) return;
            if (group.nextLineIndex >= topic.dialogueLines.Count)
            {
                CompleteTopic(instance, reception, group, topic.defName, "主题完成");
                return;
            }
            HistoricalReceptionDialogueLine line = topic.dialogueLines[group.nextLineIndex];
            Pawn speaker = RolePawns(line.speakerRole, runtime, map).FirstOrDefault(group.participants.Contains);
            if (speaker == null)
            {
                CompleteTopic(instance, reception, group, topic.defName, "说话者不可用");
                return;
            }
            if (!HistoricalAccessionDialogueService.PlayReceptionLine(instance, speaker, line.text, topic.defName, group.nextLineIndex)) return;
            group.nextLineIndex++;
            group.nextLineTick = now + 180;
            if (group.nextLineIndex >= topic.dialogueLines.Count)
                CompleteTopic(instance, reception, group, topic.defName, "主题完成");
        }

        private static void CompleteTopic(HistoricalEventInstance instance, HistoricalCeremonyReceptionRuntime reception,
            HistoricalReceptionActivityGroup group, string topicId, string reason)
        {
            if (!reception.completedTopicIds.Contains(topicId)) reception.completedTopicIds.Add(topicId);
            if (reason == "主题完成" && group?.presentationTarget != null)
            {
                if (group.presentationKind == "Artwork")
                    HistoricalPreparationPresentationService.RecordArtworkAppreciation(instance, group.presentationTarget);
                else if (group.presentationKind == "Firelight")
                    HistoricalPreparationPresentationService.RecordFirelitConversation(instance);
            }
            ReleaseGroup(group);
            reception.groups.Remove(group);
            reception.currentTopicId = null;
            Log.Message("[RimHistory][HCS004] Reception topic " + topicId + " ended: " + reason + ".");
        }

        private static void StartAmbientConversation(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map, HistoricalCeremonyReceptionRuntime reception, int now, int elapsed)
        {
            if (reception.subphase >= 3 || reception.currentTopicId != null) return;
            string key = "ZW_Reception_Ordinary_" + (elapsed / 1200);
            if (reception.completedTopicIds.Contains(key)) return;
            List<Pawn> pool = runtime.crowd.Concat(runtime.royalClanMembers).Concat(runtime.officials)
                .Concat(runtime.residents).Where(pawn => IsAvailable(pawn, map) && IsInReceptionArea(pawn.Position, map, scene))
                .Distinct().ToList();
            Pawn first = pool.FirstOrDefault();
            if (first == null) return;
            Pawn second = pool.Where(pawn => pawn != first && pawn.Position.DistanceToSquared(first.Position) <= 100)
                .FirstOrDefault();
            if (second == null) return;
            bool village = runtime.residents.Contains(first) || runtime.residents.Contains(second);
            string text = village ? "礼毕之后，能在此处歇息片刻，倒也安稳。" : "今日难得相聚，且趁此时再叙几句。";
            if (HistoricalAccessionDialogueService.PlayReceptionLine(instance, first, text, key, 0))
                reception.completedTopicIds.Add(key);
        }

        private static void TickGuardRotation(HistoricalAccessionSceneDef scene, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalCeremonyReceptionRuntime reception, int now)
        {
            if (reception.dutyGuards.Count == 0 || reception.restingGuards.Count == 0) return;
            List<IntVec3> posts = ResolveGuardPosts(map, scene);
            if (posts.Count == 0) return;
            if (!reception.guardRotationPending && now >= reception.nextGuardRotationTick)
            {
                reception.pendingDutyGuards = reception.restingGuards.Where(pawn => IsAvailable(pawn, map)).Take(reception.dutyGuards.Count).ToList();
                if (reception.pendingDutyGuards.Count == 0) { reception.nextGuardRotationTick = now + 600; return; }
                reception.guardRotationPending = true;
                reception.guardRotationStartedTick = now;
                for (int i = 0; i < reception.pendingDutyGuards.Count; i++) IssueHold(reception.pendingDutyGuards[i], posts[i % posts.Count]);
            }
            if (!reception.guardRotationPending) return;
            bool arrived = reception.pendingDutyGuards.All(pawn => posts.Any(cell => pawn.Position.DistanceToSquared(cell) <= 4));
            if (arrived)
            {
                foreach (Pawn old in reception.dutyGuards.ToList())
                {
                    reception.restingGuards.Remove(old);
                    reception.restingGuards.Add(old);
                    ReleasePawn(old);
                }
                foreach (Pawn next in reception.pendingDutyGuards.ToList()) reception.restingGuards.Remove(next);
                reception.dutyGuards = reception.pendingDutyGuards.ToList();
                reception.pendingDutyGuards.Clear();
                reception.guardRotationPending = false;
                reception.nextGuardRotationTick = now + Rand.RangeInclusive(1500, 1875);
                AssignGuardGroups(scene, map, reception);
            }
            else if (now - reception.guardRotationStartedTick > 450)
            {
                foreach (Pawn pending in reception.pendingDutyGuards) ReleasePawn(pending);
                reception.pendingDutyGuards.Clear();
                reception.guardRotationPending = false;
                reception.nextGuardRotationTick = now + 600;
            }
        }

        private static List<Pawn> RolePawns(string role, HistoricalAccessionSceneRuntime runtime, Map map)
        {
            IEnumerable<Pawn> pawns = role switch
            {
                "Successor" => new[] { runtime.successor },
                "Host" => new[] { runtime.host },
                "Official" => runtime.officials,
                "RoyalClanMember" => runtime.royalClanMembers,
                "Guard" => runtime.guards,
                "Crowd" => runtime.crowd,
                "LocalResident" => runtime.residents,
                _ => Enumerable.Empty<Pawn>()
            };
            return pawns.Where(pawn => IsAvailable(pawn, map)).ToList();
        }

        private static List<Pawn> ParticipantPawns(HistoricalAccessionSceneRuntime runtime) =>
            new[] { runtime.successor, runtime.host }.Concat(runtime.officials).Concat(runtime.royalClanMembers)
                .Concat(runtime.guards).Concat(runtime.crowd).Concat(runtime.attendants).Concat(runtime.residents)
                .Where(pawn => pawn != null).Distinct().ToList();

        private static List<IntVec3> ResolveCells(Map map, HistoricalAccessionSceneDef scene, bool principal)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            List<IntVec3> cells = new List<IntVec3>();
            string[] ids = principal
                ? new[] { scene.principalReceptionAreaMarkerId, scene.officialPositionsMarkerId, scene.observationAreaMarkerId, scene.crowdAreaMarkerId }
                : new[] { scene.receptionAreaMarkerId, scene.crowdAreaMarkerId, scene.observationAreaMarkerId };
            foreach (string id in ids)
            {
                EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, id);
                if (marker?.Shape == "Point" && layouts.TryGetPointCell(map, id, out IntVec3 point)) cells.Add(point);
                else if (marker?.Shape == "Zone") cells.AddRange(layouts.GetZoneCells(map, id));
            }
            if (cells.Count == 0)
                cells.AddRange(layouts?.GetZoneCells(map, scene.eventAreaMarkerId) ?? new List<IntVec3>());
            HashSet<IntVec3> privateVillageCells = new HashSet<IntVec3>(layouts?.GetZoneCells(map, "zw_village_housing_area")
                ?? new List<IntVec3>());
            IntVec3 center = layouts != null && layouts.TryGetPointCell(map, scene.mainPositionMarkerId, out IntVec3 main) ? main : map.Center;
            return cells.Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                    && cell.DistanceToSquared(center) <= 2500 && !privateVillageCells.Contains(cell)
                    && CivilianLife.DangerAt(map, cell) == CivilianDanger.Safe)
                .Distinct().ToList();
        }

        private static List<IntVec3> ResolveGuardPosts(Map map, HistoricalAccessionSceneDef scene)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, scene.guardPositionsMarkerId);
            List<IntVec3> cells = marker?.Shape == "Zone" ? layouts.GetZoneCells(map, scene.guardPositionsMarkerId)
                : marker?.Shape == "Point" && layouts.TryGetPointCell(map, scene.guardPositionsMarkerId, out IntVec3 point)
                    ? new List<IntVec3> { point } : new List<IntVec3>();
            return cells.Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                && CivilianLife.DangerAt(map, cell) == CivilianDanger.Safe).Distinct().Take(4).ToList();
        }

        private static void AssignGuardGroups(HistoricalAccessionSceneDef scene, Map map,
            HistoricalCeremonyReceptionRuntime reception)
        {
            List<IntVec3> posts = ResolveGuardPosts(map, scene);
            List<IntVec3> restCells = ResolveGuardRestCells(map, scene);
            ReplaceGuardGroup(reception, "guard-duty", reception.dutyGuards, posts, map);
            ReplaceGuardGroup(reception, "guard-rest", reception.restingGuards,
                SelectCells(restCells, reception.restingGuards.Count, map, map.Center), map);
        }

        private static List<IntVec3> ResolveGuardRestCells(Map map, HistoricalAccessionSceneDef scene)
        {
            EasternZhouLocalTerrainLayoutWorldComponent layouts = Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = layouts?.GetMarkerById(map, scene.guardRestAreaMarkerId);
            List<IntVec3> cells = marker?.Shape == "Zone" ? layouts.GetZoneCells(map, scene.guardRestAreaMarkerId)
                : marker?.Shape == "Point" && layouts.TryGetPointCell(map, scene.guardRestAreaMarkerId, out IntVec3 point)
                    ? new List<IntVec3> { point } : ResolveCells(map, scene, false);
            return cells.Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                && CivilianLife.DangerAt(map, cell) == CivilianDanger.Safe).Distinct().ToList();
        }

        private static void ReplaceGuardGroup(HistoricalCeremonyReceptionRuntime reception, string id,
            List<Pawn> pawns, List<IntVec3> cells, Map map)
        {
            HistoricalReceptionActivityGroup previous = reception.groups.FirstOrDefault(group => group.groupId == "HCS004:" + id);
            if (previous != null) reception.groups.Remove(previous);
            List<Pawn> active = pawns.Where(pawn => IsAvailable(pawn, map)).ToList();
            if (active.Count == 0 || cells == null || cells.Count == 0) return;
            var group = new HistoricalReceptionActivityGroup
            {
                groupId = "HCS004:" + id,
                participants = active,
                targetCells = active.Select((pawn, index) => cells[index % cells.Count]).ToList(),
                startedTick = Find.TickManager?.TicksGame ?? 0,
                started = true
            };
            reception.groups.Add(group);
            for (int i = 0; i < active.Count; i++) IssueHold(active[i], group.targetCells[i]);
        }

        private static List<IntVec3> SelectCells(List<IntVec3> cells, int count, Map map, IntVec3 center)
        {
            var selected = new List<IntVec3>();
            foreach (IntVec3 cell in cells.Where(cell => cell.DistanceToSquared(center) <= 225)
                .OrderBy(cell => LocalFilthPenalty(cell, map))
                .ThenByDescending(cell => map.glowGrid?.GroundGlowAt(cell) ?? 0f)
                .ThenBy(cell => cell.DistanceToSquared(center)).ThenBy(cell => cell.z).ThenBy(cell => cell.x))
            {
                if (selected.Any(other => other.DistanceToSquared(cell) < 4)) continue;
                if (cell.GetFirstThing<Pawn>(map) != null) continue;
                selected.Add(cell);
                if (selected.Count >= count) break;
            }
            return selected;
        }

        private static int LocalFilthPenalty(IntVec3 cell, Map map) => cell.GetThingList(map)
            .Count(thing => thing is Filth || thing is Corpse);

        private static Thing FindAccessibleArtwork(Map map, List<IntVec3> allowedCells, bool preferFine)
        {
            if (map == null || allowedCells == null || allowedCells.Count == 0) return null;
            HashSet<IntVec3> allowed = new HashSet<IntVec3>(allowedCells);
            return allowedCells.SelectMany(cell => cell.GetThingList(map)).OfType<Building>()
                .Where(building => !building.Destroyed && building.Spawned && building.TryGetComp<CompArt>() != null
                    && GenRadial.RadialCellsAround(building.Position, 2.5f, true)
                        .Any(adjacent => adjacent.InBounds(map) && adjacent.Standable(map) && allowed.Contains(adjacent)
                            && CivilianLife.DangerAt(map, adjacent) == CivilianDanger.Safe))
                .Distinct().OrderByDescending(building => preferFine ? building.TryGetComp<CompQuality>()?.Quality ?? QualityCategory.Awful
                    : QualityCategory.Normal).ThenBy(building => building.Position.DistanceToSquared(map.Center)).FirstOrDefault();
        }

        private static Thing FindActiveFirelight(Map map, List<IntVec3> allowedCells)
        {
            if (map == null || allowedCells == null || allowedCells.Count == 0) return null;
            HashSet<IntVec3> allowed = new HashSet<IntVec3>(allowedCells);
            return allowedCells.SelectMany(cell => cell.GetThingList(map)).OfType<Building>()
                .Where(building => !building.Destroyed && (building.def.defName == "Brazier" || building.def.defName == "Campfire")
                    && IsActiveLight(building) && FeatureAdjacentCells(map, building, allowedCells).Count >= 2)
                .Distinct().OrderBy(building => building.Position.DistanceToSquared(map.Center)).FirstOrDefault();
        }

        private static bool IsActiveLight(Thing thing)
        {
            if (thing == null || thing.Destroyed || !thing.Spawned) return false;
            CompRefuelable fuel = thing.TryGetComp<CompRefuelable>();
            if (fuel != null && !fuel.HasFuel) return false;
            CompFlickable flickable = thing.TryGetComp<CompFlickable>();
            if (flickable != null && !flickable.SwitchIsOn) return false;
            CompPowerTrader power = thing.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn) return false;
            CompGlower glower = thing.TryGetComp<CompGlower>();
            return glower?.Glows == true;
        }

        private static List<IntVec3> FeatureAdjacentCells(Map map, Thing feature, List<IntVec3> allowedCells)
        {
            if (map == null || feature == null) return new List<IntVec3>();
            HashSet<IntVec3> allowed = new HashSet<IntVec3>(allowedCells ?? new List<IntVec3>());
            return GenRadial.RadialCellsAround(feature.Position, 3f, true)
                .Where(cell => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null
                    && allowed.Contains(cell) && CivilianLife.DangerAt(map, cell) == CivilianDanger.Safe
                    && feature.Position.DistanceToSquared(cell) > 0).Distinct().ToList();
        }

        private static bool IsInReceptionArea(IntVec3 cell, Map map, HistoricalAccessionSceneDef scene) =>
            ResolveCells(map, scene, false).Contains(cell);

        private static bool IsAvailable(Pawn pawn, Map map) => pawn?.Spawned == true && pawn.Map == map && !pawn.Destroyed
            && !pawn.Dead && !pawn.Downed && !pawn.InMentalState && !HealthAIUtility.ShouldSeekMedicalRest(pawn)
            && CivilianLife.DangerAt(map, pawn.Position) == CivilianDanger.Safe
            && (pawn.needs?.food == null || pawn.needs.food.CurLevelPercentage >= 0.15f)
            && (pawn.needs?.rest == null || pawn.needs.rest.CurLevelPercentage >= 0.15f);

        private static void IssueHold(Pawn pawn, IntVec3 cell)
        {
            JobDef holdDef = DefDatabase<JobDef>.GetNamedSilentFail(HoldJobDefName);
            if (pawn?.Spawned != true || holdDef == null || !cell.InBounds(pawn.Map)) return;
            if (pawn.CurJob?.GetCachedDriver(pawn) is JobDriver_HistoricalCeremonyHoldFormation
                && pawn.CurJob.targetA.Cell == cell) return;
            Job job = JobMaker.MakeJob(holdDef, cell);
            job.playerForced = true;
            pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private static void ReleasePawn(Pawn pawn)
        {
            if (pawn?.Spawned == true && pawn.CurJob?.GetCachedDriver(pawn) is JobDriver_HistoricalCeremonyHoldFormation)
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private static void ReleaseGroup(HistoricalReceptionActivityGroup group)
        {
            foreach (Pawn pawn in group?.participants ?? new List<Pawn>()) ReleasePawn(pawn);
            if (group != null) group.completed = true;
        }
    }
}
