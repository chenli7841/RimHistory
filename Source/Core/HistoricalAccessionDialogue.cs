using System;
using System.Collections.Generic;
using System.Linq;
using RimHistory.Core.DynamicPopulation;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalDialogueCueDef : Def
    {
        public string eventId = "HE_ZhengWuGongAccession";
        public string category = "Scripted";
        public string triggerType = "ScriptedPhase";
        public int scenePhase = -1;
        public int triggerTick;
        public string speakerRole = "Official";
        public string mealTier = "Any";
        public string timeOfDay = "Any";
        public string achievementKind;
        public string requiredTier;
        public int thresholdPercent;
        public int priority = 100;
        public int maxPerEvent = 1;
        public int cooldownTicks = 300;
        public int expirationTicks = 900;
        public bool recordInFinalReport = true;
        public bool recordInHistoricalLog = true;
        public bool allowSpeakerFallback = true;
        public List<string> texts = new List<string>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (!DefDatabase<HistoricalEventDef>.AllDefsListForReading.Any(item => item?.defName == eventId))
                yield return "eventId must reference a HistoricalEventDef.";
            if (string.IsNullOrWhiteSpace(triggerType)) yield return "triggerType is required.";
            if (texts == null || texts.Count == 0 || texts.All(string.IsNullOrWhiteSpace)) yield return "At least one text is required.";
            if (maxPerEvent < 1 || cooldownTicks < 0 || expirationTicks < 0) yield return "Playback limits cannot be negative.";
            if (timeOfDay != "Any" && timeOfDay != "Day" && timeOfDay != "Night") yield return "timeOfDay must be Any, Day, or Night.";
        }
    }

    public sealed class HistoricalDialogueRecord : IExposable
    {
        public int sequence;
        public string recordId;
        public string dialogueDefName;
        public string category;
        public string speakerPawnId;
        public string speakerDisplayName;
        public string speakerRole;
        public string text;
        public string triggerContext;
        public int scenePhase = -1;
        public int occurredTick = -1;
        public bool wasDisplayedOnMap;
        public bool recordInFinalReport;
        public string notDisplayedReason;

        public void ExposeData()
        {
            Scribe_Values.Look(ref sequence, "sequence", 0);
            Scribe_Values.Look(ref recordId, "recordId");
            Scribe_Values.Look(ref dialogueDefName, "dialogueDefName");
            Scribe_Values.Look(ref category, "category");
            Scribe_Values.Look(ref speakerPawnId, "speakerPawnId");
            Scribe_Values.Look(ref speakerDisplayName, "speakerDisplayName");
            Scribe_Values.Look(ref speakerRole, "speakerRole");
            Scribe_Values.Look(ref text, "text");
            Scribe_Values.Look(ref triggerContext, "triggerContext");
            Scribe_Values.Look(ref scenePhase, "scenePhase", -1);
            Scribe_Values.Look(ref occurredTick, "occurredTick", -1);
            Scribe_Values.Look(ref wasDisplayedOnMap, "wasDisplayedOnMap", false);
            Scribe_Values.Look(ref recordInFinalReport, "recordInFinalReport", false);
            Scribe_Values.Look(ref notDisplayedReason, "notDisplayedReason");
        }
    }

    public sealed class HistoricalPendingDialogueCue : IExposable
    {
        public string cueDefName;
        public string uniqueCueId;
        public string speakerPawnLoadId;
        public string context;
        public int expiresTick;
        public int queuedPhase = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref cueDefName, "cueDefName");
            Scribe_Values.Look(ref uniqueCueId, "uniqueCueId");
            Scribe_Values.Look(ref speakerPawnLoadId, "speakerPawnLoadId");
            Scribe_Values.Look(ref context, "context");
            Scribe_Values.Look(ref expiresTick, "expiresTick", -1);
            Scribe_Values.Look(ref queuedPhase, "queuedPhase", -1);
        }
    }

    public sealed class HistoricalAccessionDialogueState : IExposable
    {
        public List<string> playedCueIds = new List<string>();
        public List<string> housingFeedbackPawnIds = new List<string>();
        public List<string> dailyFoodFeedbackKeys = new List<string>();
        public List<string> triggerDeduplicationKeys = new List<string>();
        public List<HistoricalDialogueRecord> records = new List<HistoricalDialogueRecord>();
        public List<HistoricalPendingDialogueCue> pending = new List<HistoricalPendingDialogueCue>();
        public int lastSpeechTick = -999999;
        public int speechUntilTick = -1;
        public int lastSpeechPriority;
        public string lastSpeechSpeakerId;
        public int lastSpeechSpeakerTick = -999999;
        public int nextAmbientTick = -1;
        public int lastVillageFoodFeedbackTick = -999999;
        public int lastServiceTick = -1;
        public int seatedIndividualFeedbackCount;
        public int banquetIndividualFeedbackCount;
        public int housingMilestoneMask;
        public bool seatingOverallFeedbackPlayed;
        public bool banquetInvitationPlayed;
        public bool banquetOverallFeedbackPlayed;
        public bool successorBanquetFeedbackPlayed;
        public bool lightingFeedbackDecisionMade;
        public int observedScenePhase = -1;
        public string lastAmbientText;

        public void ExposeData()
        {
            Scribe_Collections.Look(ref playedCueIds, "playedCueIds", LookMode.Value);
            Scribe_Collections.Look(ref housingFeedbackPawnIds, "housingFeedbackPawnIds", LookMode.Value);
            Scribe_Collections.Look(ref dailyFoodFeedbackKeys, "dailyFoodFeedbackKeys", LookMode.Value);
            Scribe_Collections.Look(ref triggerDeduplicationKeys, "triggerDeduplicationKeys", LookMode.Value);
            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            Scribe_Collections.Look(ref pending, "pending", LookMode.Deep);
            Scribe_Values.Look(ref lastSpeechTick, "lastSpeechTick", -999999);
            Scribe_Values.Look(ref speechUntilTick, "speechUntilTick", -1);
            Scribe_Values.Look(ref lastSpeechPriority, "lastSpeechPriority", 0);
            Scribe_Values.Look(ref lastSpeechSpeakerId, "lastSpeechSpeakerId");
            Scribe_Values.Look(ref lastSpeechSpeakerTick, "lastSpeechSpeakerTick", -999999);
            Scribe_Values.Look(ref nextAmbientTick, "nextAmbientTick", -1);
            Scribe_Values.Look(ref lastVillageFoodFeedbackTick, "lastVillageFoodFeedbackTick", -999999);
            Scribe_Values.Look(ref lastServiceTick, "lastServiceTick", -1);
            Scribe_Values.Look(ref seatedIndividualFeedbackCount, "seatedIndividualFeedbackCount", 0);
            Scribe_Values.Look(ref banquetIndividualFeedbackCount, "banquetIndividualFeedbackCount", 0);
            Scribe_Values.Look(ref housingMilestoneMask, "housingMilestoneMask", 0);
            Scribe_Values.Look(ref seatingOverallFeedbackPlayed, "seatingOverallFeedbackPlayed", false);
            Scribe_Values.Look(ref banquetInvitationPlayed, "banquetInvitationPlayed", false);
            Scribe_Values.Look(ref banquetOverallFeedbackPlayed, "banquetOverallFeedbackPlayed", false);
            Scribe_Values.Look(ref successorBanquetFeedbackPlayed, "successorBanquetFeedbackPlayed", false);
            Scribe_Values.Look(ref lightingFeedbackDecisionMade, "lightingFeedbackDecisionMade", false);
            Scribe_Values.Look(ref observedScenePhase, "observedScenePhase", -1);
            Scribe_Values.Look(ref lastAmbientText, "lastAmbientText");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                playedCueIds = playedCueIds ?? new List<string>();
                housingFeedbackPawnIds = housingFeedbackPawnIds ?? new List<string>();
                dailyFoodFeedbackKeys = dailyFoodFeedbackKeys ?? new List<string>();
                triggerDeduplicationKeys = triggerDeduplicationKeys ?? new List<string>();
                records = (records ?? new List<HistoricalDialogueRecord>()).Where(item => item != null).OrderBy(item => item.sequence).ToList();
                pending = (pending ?? new List<HistoricalPendingDialogueCue>()).Where(item => item != null).Take(12).ToList();
            }
        }
    }

    public static class HistoricalAccessionDialogueService
    {
        public const string EventId = "HE_ZhengWuGongAccession";
        private const int MaxPending = 12;
        private const int BubbleLockTicks = 180;
        private static bool foodListenerRegistered;

        public static void EnsureFoodListener()
        {
            if (foodListenerRegistered) return;
            VillageFoodSupplyService.FoodConsumed += OnFoodConsumed;
            foodListenerRegistered = true;
        }

        public static void Tick(HistoricalEventInstance instance, HistoricalAccessionSceneDef scene,
            HistoricalAccessionSceneRuntime runtime, Map map)
        {
            if (instance?.eventId != EventId || scene == null || runtime == null || map == null || map.Disposed) return;
            EnsureFoodListener();
            HistoricalAccessionDialogueState state = State(instance);
            int now = Find.TickManager?.TicksGame ?? 0;
            if (state.observedScenePhase != runtime.phase)
            {
                // A save opened after this feature was added must not replay lines whose
                // cue point had already passed in the current scene phase.
                if (state.observedScenePhase < 0)
                {
                    foreach (HistoricalDialogueCueDef missed in DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                        .Where(item => item != null && item.eventId == EventId && item.triggerType == "ScriptedPhase"
                            && item.scenePhase == runtime.phase && item.triggerTick <= runtime.phaseTicks))
                        if (!state.playedCueIds.Contains(missed.defName)) state.playedCueIds.Add(missed.defName);
                }
                state.observedScenePhase = runtime.phase;
                state.lastServiceTick = -1;
            }
            if (state.lastServiceTick >= 0 && now - state.lastServiceTick < 30) return;
            state.lastServiceTick = now;
            if (runtime.privateConversation?.state == "Preparing" || runtime.privateConversation?.state == "Active") return;
            ProcessPending(instance, runtime, map, state, now);
            PlayDueScripted(instance, runtime, map, state, now);
            CheckActualSeating(instance, runtime, map, state, now);
            PlayCeremonyFeedback(instance, runtime, map, state, now);
            PlaySeatingSummary(instance, runtime, map, state, now);
            PlayAmbient(instance, runtime, map, state, now);
        }

        public static void OnScenePhaseEntered(HistoricalEventInstance instance, int phase)
        {
            if (instance?.eventId != EventId) return;
            HistoricalAccessionDialogueState state = State(instance);
            state.nextAmbientTick = (Find.TickManager?.TicksGame ?? 0) + Rand.RangeInclusive(300, 900);
            state.observedScenePhase = phase;
            state.lastServiceTick = -1;
        }

        public static bool PlayReceptionLine(HistoricalEventInstance instance, Pawn speaker, string text,
            string topicId, int lineIndex)
        {
            if (instance?.eventId != EventId || instance.accessionScene?.phase != 7
                || speaker == null || !CanSpeak(speaker, false) || string.IsNullOrWhiteSpace(text)) return false;
            HistoricalDialogueCueDef cue = DefDatabase<HistoricalDialogueCueDef>.GetNamedSilentFail("HCS004_ReceptionLine");
            if (cue == null) return false;
            HistoricalAccessionDialogueState state = State(instance);
            int now = Find.TickManager?.TicksGame ?? 0;
            string uniqueId = "HCS004:" + topicId + ":" + lineIndex;
            if (WasPlayedOrQueued(state, uniqueId)) return true;
            if (now < state.speechUntilTick || now - state.lastSpeechTick < cue.cooldownTicks) return false;
            bool displayed = DisplayEnabled(cue.category)
                && HistoricalCinematicManager.ShowNonBlockingSpeechBubble(speaker, text);
            string reason = !DisplayEnabled(cue.category) ? "DisplayDisabled" : !displayed ? "BubblePresentationFailed" : null;
            if (cue.recordInHistoricalLog)
                Record(instance, cue, speaker, text, "礼成交流主题 " + topicId, now, 7, displayed, reason);
            state.playedCueIds.Add(uniqueId);
            state.lastSpeechTick = now;
            state.speechUntilTick = now + BubbleLockTicks;
            state.lastSpeechPriority = cue.priority;
            state.lastSpeechSpeakerId = speaker.GetUniqueLoadID();
            state.lastSpeechSpeakerTick = now;
            return true;
        }

        public static bool PlayPrivateConversationLine(HistoricalEventInstance instance, Pawn speaker, string text,
            string topicId, int lineIndex, string contextSnapshot)
        {
            if (instance?.eventId != EventId || speaker == null || !CanSpeak(speaker, false) || text.NullOrEmpty()) return false;
            HistoricalAccessionDialogueState state = State(instance);
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now < state.speechUntilTick || now - state.lastSpeechTick < 240) return false;
            bool displayEnabled = DisplayEnabled("Dynamic");
            bool displayed = displayEnabled && HistoricalCinematicManager.ShowNonBlockingSpeechBubble(speaker, text);
            var cue = new HistoricalDialogueCueDef
            {
                defName = "HCS006_PrivateConversation",
                category = "PrivateConversation",
                speakerRole = speaker == instance.accessionScene?.successor ? "HistoricalCharacter" : "PrimaryColonist",
                recordInFinalReport = true,
                recordInHistoricalLog = true
            };
            Record(instance, cue, speaker, text, "私人历史对白 " + topicId + "；" + (contextSnapshot ?? string.Empty),
                now, instance.accessionScene?.phase ?? -1, displayed, displayed ? null : displayEnabled ? "BubblePresentationFailed" : "DisplayDisabled");
            state.lastSpeechTick = now;
            state.speechUntilTick = now + 180;
            state.lastSpeechPriority = 100;
            state.lastSpeechSpeakerId = speaker.GetUniqueLoadID();
            state.lastSpeechSpeakerTick = now;
            return true;
        }

        public static void OnHousingArrival(Pawn pawn, VillageHousingSubQuestRuntime task)
        {
            if (pawn?.Map == null || pawn.Dead || pawn.Downed
                || !CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident)
                || !resident.HasEverCompletedArrival || VillageHousingSubQuestService.TryGetArrivalTarget(pawn, resident, out _) == false)
                return;
            HistoricalEventInstance instance = InstanceForTile((int)pawn.Map.Tile);
            if (instance == null) return;
            HistoricalAccessionDialogueState state = State(instance);
            string pawnId = pawn.GetUniqueLoadID();
            if (state.housingFeedbackPawnIds.Contains(pawnId)) return;
            state.housingFeedbackPawnIds.Add(pawnId);
            HistoricalDialogueCueDef cue = FindCue("HousingArrival");
            if (cue != null) Request(instance, cue, pawn, "实际入住并获得有效睡眠设施", Find.TickManager?.TicksGame ?? 0, -1,
                cue.defName + ":" + pawnId);

            if (task == null || task.TargetPopulation <= 0) return;
            int percent = (int)Math.Floor(task.HousedVillagerCount * 100.0 / task.TargetPopulation);
            int[] milestones = { 1, 50, 100 };
            for (int i = 0; i < milestones.Length; i++)
            {
                int bit = 1 << i;
                if (percent < milestones[i] || (state.housingMilestoneMask & bit) != 0) continue;
                state.housingMilestoneMask |= bit;
                HistoricalDialogueCueDef milestone = DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                    .Where(def => def != null && def.eventId == EventId && def.triggerType == "HousingMilestone"
                        && def.thresholdPercent == milestones[i]).RandomElementWithFallback();
                if (milestone != null) Request(instance, milestone, pawn, "村民实际入住达到" + milestones[i] + "%", Find.TickManager?.TicksGame ?? 0, -1);
            }
        }

        private static void OnFoodConsumed(HistoricalFoodConsumptionRecord record)
        {
            try
            {
                if (record == null || record.ConsumptionContext != HistoricalFoodConsumptionContext.VillageDailyFood
                    || record.ConsumedUnitCount <= 0) return;
                CivilianSettlementState settlement = Find.World?.GetComponent<WorldComponent_DynamicPopulation>()
                    ?.GetBySettlementId(record.VillageId);
                HistoricalEventInstance instance = settlement == null ? null : InstanceForTile(settlement.TileId);
                if (instance == null) return;
                Map map = Find.Maps?.FirstOrDefault(item => item != null && !item.Disposed
                    && item.Tile.Valid && (int)item.Tile == instance.targetTileId);
                Pawn eater = map?.mapPawns?.AllPawnsSpawned?.FirstOrDefault(item => item?.thingIDNumber == record.PawnId);
                if (!CanSpeak(eater, false)) return;
                HistoricalAccessionDialogueState state = State(instance);
                int day = record.ConsumedTick / 60000;
                string pawnDayKey = record.ResidentId + "|" + day;
                string consumeKey = record.ResidentId + "|" + record.ConsumedTick + "|" + record.FoodDefName + "|" + record.ConsumedUnitCount;
                if (state.dailyFoodFeedbackKeys.Contains(pawnDayKey) || state.triggerDeduplicationKeys.Contains(consumeKey)
                    || record.ConsumedTick - state.lastVillageFoodFeedbackTick < 15000) return;
                state.triggerDeduplicationKeys.Add(consumeKey);
                Trim(state.triggerDeduplicationKeys, 256);
                HistoricalDialogueCueDef cue = FindCue("VillageDailyFood", MealTier(record.FoodDefName));
                if (cue == null) return;
                state.dailyFoodFeedbackKeys.Add(pawnDayKey);
                Trim(state.dailyFoodFeedbackKeys, 128);
                state.lastVillageFoodFeedbackTick = record.ConsumedTick;
                Request(instance, cue, eater, "村民实际消耗" + record.FoodDefName, record.ConsumedTick, -1,
                    cue.defName + ":" + pawnDayKey);
            }
            catch (Exception exception)
            {
                Log.Warning("[RimHistory][Dialogue] Daily food feedback failed safely: " + exception.GetBaseException().Message);
            }
        }

        public static void OnBanquetStarted(HistoricalEventInstance instance)
        {
            HistoricalDialogueCueDef cue = FindCue("BanquetStarted");
            if (instance == null || cue == null) return;
            HistoricalAccessionDialogueState state = State(instance);
            if (state.banquetInvitationPlayed) return;
            state.banquetInvitationPlayed = true;
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            Pawn speaker = ResolveSpeaker(instance, runtime, runtime?.successor?.Map, cue.speakerRole, null);
            Request(instance, cue, speaker, "宴席已开始且存在有效食物", Find.TickManager?.TicksGame ?? 0, runtime?.phase ?? -1);
        }

        public static void OnBanquetMealConsumed(HistoricalEventInstance instance, Pawn eater, HistoricalBanquetMealTier tier)
        {
            if (instance == null || eater == null) return;
            HistoricalAccessionDialogueState state = State(instance);
            if (state.banquetIndividualFeedbackCount >= 6) return;
            HistoricalDialogueCueDef cue = FindCue("BanquetMeal", tier.ToString());
            if (cue != null && Request(instance, cue, eater, "宴席实际消耗" + tier + "食物", Find.TickManager?.TicksGame ?? 0, -1,
                cue.defName + ":" + eater.GetUniqueLoadID()))
                state.banquetIndividualFeedbackCount++;
            if (eater == instance.accessionScene?.successor && !state.successorBanquetFeedbackPlayed)
            {
                HistoricalDialogueCueDef personal = FindCue("SuccessorBanquetMeal");
                if (personal != null && Request(instance, personal, eater, "郑武公实际享用宴席", Find.TickManager?.TicksGame ?? 0, -1,
                    personal.defName + ":" + eater.GetUniqueLoadID()))
                    state.successorBanquetFeedbackPlayed = true;
            }
            if (CivilianResidentIdentity.IsCivilianResident(eater))
            {
                HistoricalDialogueCueDef village = FindCue("ResidentBanquetMeal", tier.ToString());
                if (village != null) Request(instance, village, eater, "已入住村民实际享用宴席", Find.TickManager?.TicksGame ?? 0, -1,
                    village.defName + ":" + eater.GetUniqueLoadID());
            }
        }

        public static void OnBanquetCompleted(HistoricalEventInstance instance)
        {
            if (instance == null) return;
            HistoricalAccessionDialogueState state = State(instance);
            if (state.banquetOverallFeedbackPlayed) return;
            HistoricalBanquetSnapshot snapshot = HistoricalBanquetService.SnapshotFor(instance);
            if (snapshot == null || snapshot.eligibleParticipantCount <= 0) return;
            string trigger = snapshot.lavishMealServiceRatio >= 1f ? "BanquetAllLavish"
                : snapshot.servedParticipants >= snapshot.eligibleParticipantCount ? "BanquetAllServed" : "BanquetPartial";
            HistoricalDialogueCueDef cue = FindCue(trigger);
            state.banquetOverallFeedbackPlayed = true;
            HistoricalAccessionSceneRuntime runtime = instance.accessionScene;
            Pawn speaker = ResolveSpeaker(instance, runtime, runtime?.successor?.Map, cue?.speakerRole ?? "Host", null);
            if (cue != null) Request(instance, cue, speaker, "宴席最终实际消耗快照", Find.TickManager?.TicksGame ?? 0, runtime?.phase ?? -1);
        }

        public static void CaptureFinalReportRecords(HistoricalEventInstance instance, HistoricalEventFinalReport report)
        {
            if (instance?.dialogueState?.records == null || report == null) return;
            report.dialogueRecords = instance.dialogueState.records.Where(record => record != null && record.recordInFinalReport)
                .OrderBy(record => record.sequence).Select(CloneRecord).ToList();
        }

        private static void PlayDueScripted(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            foreach (HistoricalDialogueCueDef cue in DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                .Where(item => item != null && item.eventId == EventId && item.triggerType == "ScriptedPhase"
                    && item.scenePhase == runtime.phase && runtime.phaseTicks >= item.triggerTick)
                .OrderBy(item => item.triggerTick).ThenBy(item => item.defName, StringComparer.Ordinal))
            {
                string uniqueId = cue.defName;
                if (WasPlayedOrQueued(state, uniqueId)) continue;
                Pawn speaker = ResolveSpeaker(instance, runtime, map, cue.speakerRole, null);
                if (speaker == null && cue.allowSpeakerFallback)
                    speaker = ResolveFallbackSpeaker(runtime, map, cue.speakerRole);
                if (speaker == null && cue.speakerRole != "Narrator")
                {
                    MarkUnavailable(instance, cue, uniqueId, "SpeakerUnavailable", now, runtime.phase);
                    continue;
                }
                Request(instance, cue, speaker, "固定剧情阶段 " + runtime.phase, now, runtime.phase, uniqueId);
            }
        }

        private static void CheckActualSeating(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            if (runtime.phase != 2 || runtime.seating?.assignments == null || state.seatedIndividualFeedbackCount >= 3) return;
            HistoricalDialogueCueDef cue = FindCue("ParticipantSeated");
            if (cue == null) return;
            foreach (HistoricalCeremonySeatAssignment assignment in runtime.seating.assignments)
            {
                Pawn pawn = assignment?.pawn;
                if (pawn == null || !HistoricalCeremonySeatingService.IsActuallySeated(assignment, map)) continue;
                string key = cue.defName + ":" + pawn.GetUniqueLoadID();
                if (WasPlayedOrQueued(state, key)) continue;
                if (Request(instance, cue, pawn, "宾客已实际坐在座位上", now, runtime.phase, key))
                    state.seatedIndividualFeedbackCount++;
                if (state.seatedIndividualFeedbackCount >= 3) break;
            }
        }

        private static void PlayCeremonyFeedback(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            if (runtime.phase < 4 || instance.preparationAchievements?.snapshot?.result == null) return;
            HistoricalCeremonyPreparationResult result = instance.preparationAchievements.snapshot.result;
            foreach (HistoricalDialogueCueDef cue in DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                .Where(item => item != null && item.eventId == EventId && item.triggerType == "CeremonyFeedback"))
            {
                HistoricalAchievementTier tier = cue.achievementKind == "Floor" ? result.FloorTier
                    : cue.achievementKind == "Cleanliness" ? result.CleanlinessTier
                    : cue.achievementKind == "Lighting" ? result.LightingTier : HistoricalAchievementTier.NotEvaluated;
                if (tier == HistoricalAchievementTier.NotAchieved || tier == HistoricalAchievementTier.NotEvaluated
                    || !TierMatches(cue.requiredTier, tier)) continue;
                if (cue.achievementKind == "Lighting" && result.ActiveLightingBuildingCount <= 0) continue;
                if (cue.achievementKind == "Lighting")
                {
                    if (state.lightingFeedbackDecisionMade) continue;
                    bool currentlyLit = map.listerBuildings.allBuildingsColonist.Any(building =>
                        building?.TryGetComp<CompGlower>()?.Glows == true);
                    if (!currentlyLit) { state.lightingFeedbackDecisionMade = true; continue; }
                    if (!TimeMatches(cue.timeOfDay, map)) continue;
                    state.lightingFeedbackDecisionMade = true;
                }
                string uniqueId = cue.defName;
                if (WasPlayedOrQueued(state, uniqueId)) continue;
                Pawn speaker = ResolveSpeaker(instance, runtime, map, cue.speakerRole, null);
                if (speaker != null) Request(instance, cue, speaker, "正式仪式评价：" + cue.achievementKind + " " + tier, now, runtime.phase, uniqueId);
            }
        }

        private static void PlaySeatingSummary(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            if (runtime.phase < 4 || state.seatingOverallFeedbackPlayed) return;
            HistoricalCeremonySeatingSnapshot snapshot = runtime.seating?.snapshot;
            if (snapshot?.evaluationAvailable != true || snapshot.eligibleAudienceCount <= 0) return;
            if (snapshot.actualSeatedPawnCount < snapshot.eligibleAudienceCount) return;
            HistoricalDialogueCueDef cue = FindCue("SeatingAllSeated");
            state.seatingOverallFeedbackPlayed = true;
            Pawn speaker = ResolveSpeaker(instance, runtime, map, cue?.speakerRole ?? "Host", null);
            if (cue != null && speaker != null) Request(instance, cue, speaker, "正式观礼快照：所有人实际就座", now, runtime.phase);
        }

        private static void PlayAmbient(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            if (HistoricalCeremonyPerformanceService.IsRunning(instance)) return;
            if (runtime.phase < 0 || runtime.phase > 5 || runtime.phase == 3 || runtime.phase == 6) return;
            if (state.nextAmbientTick < 0) state.nextAmbientTick = now + Rand.RangeInclusive(300, 900);
            if (now < state.nextAmbientTick || now < state.speechUntilTick
                || now - state.lastSpeechTick < 300) return;
            state.nextAmbientTick = now + Rand.RangeInclusive(450, 1050);
            List<HistoricalDialogueCueDef> cues = DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                .Where(item => item != null && item.eventId == EventId && item.triggerType == "AmbientPhase"
                    && item.scenePhase == runtime.phase && !WasPlayedOrQueued(state, item.defName)
                    && TimeMatches(item.timeOfDay, map)
                    && state.records.Count(record => record.category == "Ambient") < item.maxPerEvent).ToList();
            if (cues.Count == 0) return;
            HistoricalDialogueCueDef cue = cues.RandomElement();
            Pawn speaker = ResolveSpeaker(instance, runtime, map, cue.speakerRole, null);
            if (speaker == null || !CanSpeak(speaker, false)) return;
            string text = PickText(cue, state);
            if (text == null) return;
            Emit(instance, cue, speaker, "环境对白", now, runtime.phase, cue.defName);
            state.lastAmbientText = text;
        }

        public static bool PlayPerformanceCue(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, string cueDefName, string stepId, string branchContext)
        {
            HistoricalDialogueCueDef cue = cueDefName.NullOrEmpty()
                ? null : DefDatabase<HistoricalDialogueCueDef>.GetNamedSilentFail(cueDefName);
            if (instance == null || runtime == null || cue == null)
            {
                Log.Warning("[RimHistory][HCS] Performance dialogue cue unavailable: " + (cueDefName ?? "<null>"));
                return true;
            }
            Pawn speaker = ResolveSpeaker(instance, runtime, map, cue.speakerRole, null);
            if (speaker == null && cue.allowSpeakerFallback)
                speaker = ResolveFallbackSpeaker(runtime, map, cue.speakerRole);
            if (speaker == null)
            {
                MarkUnavailable(instance, cue, "HCS003:" + stepId, "SpeakerUnavailable", Find.TickManager?.TicksGame ?? 0, runtime.phase);
                return true;
            }
            string uniqueId = "HCS003:" + stepId;
            if (WasPlayedOrQueued(State(instance), uniqueId)) return true;
            Request(instance, cue, speaker, "正式演出 " + stepId + (branchContext.NullOrEmpty() ? "" : " / " + branchContext),
                Find.TickManager?.TicksGame ?? 0, runtime.phase, uniqueId);
            return true;
        }

        private static bool Request(HistoricalEventInstance instance, HistoricalDialogueCueDef cue, Pawn speaker,
            string context, int now, int phase, string uniqueCueId = null)
        {
            if (instance == null || cue == null) return false;
            HistoricalAccessionDialogueState state = State(instance);
            string uniqueId = uniqueCueId ?? cue.defName;
            if (WasPlayedOrQueued(state, uniqueId) || CountForCue(state, cue.defName) >= cue.maxPerEvent) return false;
            if ((now < state.speechUntilTick && cue.priority < state.lastSpeechPriority)
                || now - state.lastSpeechTick < cue.cooldownTicks
                || cue.category != "Scripted" && speaker != null && speaker.GetUniqueLoadID() == state.lastSpeechSpeakerId
                    && now - state.lastSpeechSpeakerTick < 1250)
            {
                if (state.pending.Count >= MaxPending)
                {
                    MarkUnavailable(instance, cue, uniqueId, "QueueFull", now, phase);
                    return false;
                }
                state.pending.Add(new HistoricalPendingDialogueCue
                {
                    cueDefName = cue.defName,
                    uniqueCueId = uniqueId,
                    speakerPawnLoadId = speaker?.GetUniqueLoadID(),
                    context = context,
                    expiresTick = now + cue.expirationTicks,
                    queuedPhase = cue.category == "Scripted" && cue.triggerType != "HCS003Manual" ? phase : -1
                });
                return true;
            }
            return Emit(instance, cue, speaker, context, now, phase, uniqueId);
        }

        private static void ProcessPending(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, HistoricalAccessionDialogueState state, int now)
        {
            foreach (HistoricalPendingDialogueCue pending in state.pending.ToList())
            {
                HistoricalDialogueCueDef cue = DefDatabase<HistoricalDialogueCueDef>.GetNamedSilentFail(pending.cueDefName);
                if (cue == null || now > pending.expiresTick || cue.category == "Scripted"
                    && pending.queuedPhase >= 0 && pending.queuedPhase != runtime.phase)
                {
                    state.pending.Remove(pending);
                    if (cue != null) MarkUnavailable(instance, cue, pending.uniqueCueId, "ScenePhaseExpired", now, runtime.phase);
                    continue;
                }
                Pawn speaker = string.IsNullOrWhiteSpace(pending.speakerPawnLoadId) ? null : FindPawn(map, pending.speakerPawnLoadId);
                if (speaker == null && cue.allowSpeakerFallback)
                    speaker = ResolveSpeaker(instance, runtime, map, cue.speakerRole, null)
                        ?? ResolveFallbackSpeaker(runtime, map, cue.speakerRole);
                if (now < state.speechUntilTick || now - state.lastSpeechTick < cue.cooldownTicks
                    || cue.category != "Scripted" && speaker != null && speaker.GetUniqueLoadID() == state.lastSpeechSpeakerId
                        && now - state.lastSpeechSpeakerTick < 1250) continue;
                state.pending.Remove(pending);
                Emit(instance, cue, speaker, pending.context, now, runtime.phase, pending.uniqueCueId);
                break;
            }
        }

        private static bool Emit(HistoricalEventInstance instance, HistoricalDialogueCueDef cue, Pawn speaker,
            string context, int now, int phase, string uniqueId)
        {
            HistoricalAccessionDialogueState state = State(instance);
            string text = PickText(cue, state);
            if (text == null) return false;
            bool narrator = cue.speakerRole == "Narrator";
            bool validSpeaker = narrator || CanSpeak(speaker, cue.category == "Scripted");
            bool settingEnabled = DisplayEnabled(cue.category);
            bool displayed = validSpeaker && settingEnabled && !narrator;
            string reason = narrator ? "NarrationIsHistoryLog" : !validSpeaker ? "SpeakerUnavailable"
                : !settingEnabled ? "DisplayDisabled" : null;
            if (displayed && !HistoricalCinematicManager.ShowNonBlockingSpeechBubble(speaker, text))
            {
                displayed = false;
                reason = "BubblePresentationFailed";
            }
            if (cue.recordInHistoricalLog)
                Record(instance, cue, speaker, text, context, now, phase, displayed, reason);
            state.playedCueIds.Add(uniqueId);
            state.lastSpeechTick = now;
            state.speechUntilTick = now + BubbleLockTicks;
            state.lastSpeechPriority = cue.priority;
            state.lastSpeechSpeakerId = speaker?.GetUniqueLoadID();
            state.lastSpeechSpeakerTick = now;
            // The trigger was handled and logged even when the player disabled this category.
            // Callers use this result to advance persisted feedback counters.
            return true;
        }

        private static void MarkUnavailable(HistoricalEventInstance instance, HistoricalDialogueCueDef cue,
            string uniqueId, string reason, int now, int phase)
        {
            HistoricalAccessionDialogueState state = State(instance);
            if (state.playedCueIds.Contains(uniqueId)) return;
            state.playedCueIds.Add(uniqueId);
            if (cue.recordInHistoricalLog)
                Record(instance, cue, null, PickText(cue, state), "未显示：" + reason, now, phase, false, reason);
        }

        private static void Record(HistoricalEventInstance instance, HistoricalDialogueCueDef cue, Pawn speaker,
            string text, string context, int now, int phase, bool displayed, string reason)
        {
            HistoricalAccessionDialogueState state = State(instance);
            int sequence = state.records.Count == 0 ? 1 : state.records.Max(item => item.sequence) + 1;
            state.records.Add(new HistoricalDialogueRecord
            {
                sequence = sequence,
                recordId = instance.eventId + "@" + instance.scheduledTick + "/dialogue/" + sequence,
                dialogueDefName = cue?.defName,
                category = cue?.category ?? "Dynamic",
                speakerPawnId = speaker?.GetUniqueLoadID(),
                speakerDisplayName = speaker?.LabelShortCap.ToString() ?? (cue?.speakerRole == "Narrator" ? "旁白" : null),
                speakerRole = cue?.speakerRole,
                text = text,
                triggerContext = context,
                scenePhase = phase,
                occurredTick = now,
                wasDisplayedOnMap = displayed,
                recordInFinalReport = cue?.recordInFinalReport == true,
                notDisplayedReason = reason
            });
            while (state.records.Count > 256)
            {
                int removable = state.records.FindIndex(item => item != null
                    && item.category != "Scripted" && !item.recordInFinalReport);
                if (removable < 0) removable = 0;
                state.records.RemoveAt(removable);
            }
        }

        private static Pawn ResolveSpeaker(HistoricalEventInstance instance, HistoricalAccessionSceneRuntime runtime,
            Map map, string role, Pawn behaviorPawn)
        {
            if (role == "Narrator") return null;
            if (role == "BehaviorActor") return behaviorPawn;
            if (role == "Successor") return runtime.successor != null && !runtime.successor.Dead ? runtime.successor : null;
            if (role == "Host") return CanSpeak(runtime.host, true) ? runtime.host : null;
            if (role == "Guard") return runtime.guards?.Where(pawn => CanSpeak(pawn, true)).RandomElementWithFallback();
            if (role == "SeatedGuest") return runtime.seating?.assignments?.Where(item => HistoricalCeremonySeatingService.IsActuallySeated(item, map))
                .Select(item => item.pawn).Where(pawn => CanSpeak(pawn, false)).RandomElementWithFallback();
            if (role == "Villager") return (runtime?.crowd ?? new List<Pawn>())
                .Concat(map?.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                .Where(pawn => (CivilianResidentIdentity.IsCivilianResident(pawn) || runtime?.crowd?.Contains(pawn) == true)
                    && CanSpeak(pawn, false)).RandomElementWithFallback();
            if (role == "LocalResident") return (runtime?.residents ?? new List<Pawn>())
                .Where(pawn => CanSpeak(pawn, false)).RandomElementWithFallback();
            if (role == "BanquetGuest") return runtime.banquet?.participants?.Where(item => item?.state == HistoricalBanquetParticipantState.Served)
                .Select(item => item.pawn).Where(pawn => CanSpeak(pawn, false)).RandomElementWithFallback();
            if (role == "Official") return runtime.officials?.Where(pawn => CanSpeak(pawn, true)).RandomElementWithFallback()
                ?? (CanSpeak(runtime.host, true) ? runtime.host : null);
            if (role == "Elder" || role == "Minister") return runtime.officials?.Where(pawn => CanSpeak(pawn, true))
                .RandomElementWithFallback() ?? (CanSpeak(runtime.host, true) ? runtime.host : null);
            return behaviorPawn;
        }

        private static Pawn ResolveFallbackSpeaker(HistoricalAccessionSceneRuntime runtime, Map map, string requestedRole)
        {
            if (requestedRole == "Host") return CanSpeak(runtime?.host, true) ? runtime.host : null;
            if (requestedRole == "Guard") return runtime?.guards?.Where(pawn => CanSpeak(pawn, true)).RandomElementWithFallback();
            if (requestedRole == "Successor") return CanSpeak(runtime?.successor, true) ? runtime.successor : null;
            if (requestedRole == "Villager") return map?.mapPawns?.AllPawnsSpawned
                .Where(pawn => CivilianResidentIdentity.IsCivilianResident(pawn) && CanSpeak(pawn, false))
                .RandomElementWithFallback();
            if (requestedRole == "LocalResident") return runtime?.residents?.Where(pawn => CanSpeak(pawn, false)).RandomElementWithFallback();
            // Official/elder/minister roles may be represented by another assigned official,
            // then the host. Ordinary villagers are never promoted to formal speakers.
            return runtime?.officials?.Where(pawn => CanSpeak(pawn, true)).RandomElementWithFallback()
                ?? (CanSpeak(runtime?.host, true) ? runtime.host : null);
        }

        private static bool CanSpeak(Pawn pawn, bool allowBusy)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.Downed || !pawn.Spawned || pawn.Map == null
                || pawn.InMentalState || pawn.health?.capacities == null
                || pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.5f) return false;
            return allowBusy || pawn.CurJob?.def != JobDefOf.LayDown;
        }

        private static string PickText(HistoricalDialogueCueDef cue, HistoricalAccessionDialogueState state)
        {
            List<string> candidates = (cue?.texts ?? new List<string>()).Where(text => !string.IsNullOrWhiteSpace(text)
                && text != state.lastAmbientText).ToList();
            if (candidates.Count == 0) candidates = (cue?.texts ?? new List<string>()).Where(text => !string.IsNullOrWhiteSpace(text)).ToList();
            return candidates.Count == 0 ? null : candidates.RandomElement();
        }

        private static HistoricalDialogueCueDef FindCue(string triggerType, string mealTier = null) =>
            DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading.FirstOrDefault(cue => cue != null
                && cue.eventId == EventId && cue.triggerType == triggerType
                && (mealTier == null || cue.mealTier == "Any" || cue.mealTier == mealTier));

        private static bool TierMatches(string required, HistoricalAchievementTier tier) =>
            string.Equals(required, "Any", StringComparison.OrdinalIgnoreCase)
            || string.Equals(required, tier.ToString(), StringComparison.OrdinalIgnoreCase);

        private static bool TimeMatches(string timeOfDay, Map map)
        {
            if (string.IsNullOrWhiteSpace(timeOfDay) || timeOfDay == "Any" || map?.skyManager == null) return true;
            bool night = map.skyManager.CurSkyGlow < 0.25f;
            return timeOfDay == "Night" ? night : timeOfDay == "Day" ? !night : true;
        }

        private static string MealTier(string foodDefName) => foodDefName == "MealFine" ? "Fine"
            : foodDefName == "MealLavish" ? "Lavish" : "Ordinary";

        private static bool DisplayEnabled(string category)
        {
            RimHistorySettings settings = RimHistoryMod.CurrentSettings;
            return category == "Scripted" ? settings?.ShowFixedHistoricalDialogue != false
                : category == "Ambient" ? settings?.ShowHistoricalAmbientDialogue != false
                : settings?.ShowHistoricalDynamicDialogue != false;
        }

        private static HistoricalEventInstance InstanceForTile(int tile) => HistoricalEventManager.Current?.GetEvent(EventId) is HistoricalEventInstance instance
            && instance.targetTileId == tile ? instance : null;

        private static HistoricalAccessionDialogueState State(HistoricalEventInstance instance) =>
            instance.dialogueState ?? (instance.dialogueState = new HistoricalAccessionDialogueState());

        private static bool WasPlayedOrQueued(HistoricalAccessionDialogueState state, string uniqueId) =>
            state.playedCueIds.Contains(uniqueId) || state.pending.Any(item => item.uniqueCueId == uniqueId);

        private static int CountForCue(HistoricalAccessionDialogueState state, string defName) =>
            Math.Max(state.records.Count(item => item.dialogueDefName == defName),
                state.playedCueIds.Count(item => item == defName || item.StartsWith(defName + ":", StringComparison.Ordinal)))
            + state.pending.Count(item => item.cueDefName == defName);

        public static void TickCompletedFeedback(HistoricalEventInstance instance, Map map)
        {
            if (instance?.eventId != EventId || instance.state != HistoricalEventState.Completed
                || instance.accessionScene == null || map == null || map.Disposed) return;
            HistoricalAccessionDialogueState state = State(instance);
            int now = Find.TickManager?.TicksGame ?? 0;
            if (state.lastServiceTick >= 0 && now - state.lastServiceTick < 30) return;
            state.lastServiceTick = now;
            ProcessPending(instance, instance.accessionScene, map, state, now);
        }

        private static Pawn FindPawn(Map map, string loadId) => map?.mapPawns?.AllPawnsSpawned?
            .FirstOrDefault(pawn => pawn != null && pawn.GetUniqueLoadID() == loadId);

        private static void Trim(List<string> values, int maximum)
        {
            if (values != null && values.Count > maximum) values.RemoveRange(0, values.Count - maximum);
        }

        private static HistoricalDialogueRecord CloneRecord(HistoricalDialogueRecord source) => new HistoricalDialogueRecord
        {
            sequence = source.sequence, recordId = source.recordId, dialogueDefName = source.dialogueDefName,
            category = source.category, speakerPawnId = source.speakerPawnId,
            speakerDisplayName = source.speakerDisplayName, speakerRole = source.speakerRole,
            text = source.text, triggerContext = source.triggerContext, scenePhase = source.scenePhase,
            occurredTick = source.occurredTick, wasDisplayedOnMap = source.wasDisplayedOnMap,
            recordInFinalReport = source.recordInFinalReport, notDisplayedReason = source.notDisplayedReason
        };
    }
}
