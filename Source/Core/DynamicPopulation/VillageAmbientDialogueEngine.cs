using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimHistory.Core;
using UnityEngine;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum VillageDialogueCategory
    {
        DailyLife, NeighborConversation, Household, SpouseConversation, Morning, Midday, EveningGathering,
        ReturningHome, Sleeping, Food, Weather, Temperature, Housing, Furniture, Recreation, Reading, Art,
        Plants, Toys, Music, Television, Nature, Maintenance, Refueling, Cleaning, Repair, MedicalCare,
        Recovery, FirstExperience, HistoricalDiscussion
    }

    public enum VillageDialogueTriggerType
    {
        Ambient, SchedulePhaseEntered, ActivityStarted, ActivityMeaningfulUse, ActivityCompleted,
        ActivityInterrupted, FacilityFirstUsed, MealConsumed, WeatherChanged, ShelterEntered,
        MaintenanceCompleted, MedicalCareCompleted, HouseholdInteraction, HistoricalEventOccurred
    }

    public enum VillageDialoguePresentationType { Monologue, DirectedStatement, TwoPersonConversation, SmallGroupConversation, SharedActivityComment }
    public enum VillageDialogueSpeakerRole { Initiator, Recipient, Spouse, ParticipantA, ParticipantB, ParticipantC, Performer, Listener, Patient, Caregiver }

    public sealed class VillageDialogueLine
    {
        public VillageDialogueSpeakerRole speakerRole = VillageDialogueSpeakerRole.Initiator;
        public string textKey;
        public string fallbackText;
        public int delayBeforeTicks;
        public int displayDurationTicks = 150;
        public bool requirePreviousLineDisplayed = true;
        public List<string> requiredContextTags = new List<string>();
        public bool requireRecipientAvailable;
        public bool requireSpeakerAvailable = true;
        public bool requireOriginalActivityStillRunning;
        public bool requireFacilityStillOperational;
        public bool abortConversationIfInvalid = true;
    }

    public sealed class VillageDialogueDef : Def
    {
        public bool enabled = true;
        public VillageDialogueCategory category = VillageDialogueCategory.DailyLife;
        public List<VillageDialogueTriggerType> triggerTypes = new List<VillageDialogueTriggerType>();
        public VillageDialoguePresentationType presentationType = VillageDialoguePresentationType.Monologue;
        public List<string> requiredDlc = new List<string>();
        public List<VillageFacilityActivityType> requiredActivityTypes = new List<VillageFacilityActivityType>();
        public List<string> requiredBehaviorDefs = new List<string>();
        public List<string> requiredFacilityDefs = new List<string>();
        public List<string> requiredContextTags = new List<string>();
        public List<string> excludedContextTags = new List<string>();
        public List<VillageLifePhase> allowedSchedulePhases = new List<VillageLifePhase>();
        public List<string> allowedFunctionalAreas = new List<string>();
        public List<VillageLifeWeatherState> allowedWeatherStates = new List<VillageLifeWeatherState>();
        public int minimumParticipants = 1;
        public int maximumParticipants = 1;
        public int minimumActualFacilityParticipants;
        public string requiredRelationship;
        public string requiredLifestylePreference;
        public int requiredFacilityQuality = -1;
        public int maximumFacilityQuality = -1;
        public List<string> requiredFacilityStuff = new List<string>();
        public List<string> requiredMealTypes = new List<string>();
        public List<string> requiredHistoricalEventIds = new List<string>();
        public List<string> requiredHistoricalKnowledge = new List<string>();
        public bool requireActualFacilityUsage;
        public bool requireCurrentFacilityOperation;
        public bool requireFirstUseByResident;
        public bool requireFirstUseByVillage;
        public bool requireFirstBehaviorUseByResident;
        public bool requireFirstBehaviorUseByVillage;
        public bool requireSameHousehold;
        public bool requireSpouse;
        public bool requireDifferentSpousePreference;
        public float baseWeight = 1f;
        public float triggerProbability = 1f;
        public int residentCooldownTicks = 6000;
        public int dialogueCooldownTicks = 12000;
        public int villageCooldownTicks = 6000;
        public int categoryCooldownTicks = 3000;
        public int eventExpirationTicks = 1200;
        public int priority = 20;
        public bool allowDuringHistoricalEvent;
        public bool oncePerResident;
        public bool oncePerVillage;
        public List<VillageDialogueLine> lines = new List<VillageDialogueLine>();

        public bool DlcAvailable => requiredDlc == null || requiredDlc.Count == 0
            || requiredDlc.All(id => LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(mod.PackageIdPlayerFacing, id, StringComparison.OrdinalIgnoreCase)));

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (triggerTypes == null || triggerTypes.Count == 0) yield return "At least one triggerTypes entry is required.";
            if (lines == null || lines.Count == 0) yield return "At least one dialogue line is required.";
            if (minimumParticipants < 1 || maximumParticipants < minimumParticipants || maximumParticipants > 3)
                yield return "Dialogue participant limits must be between one and three.";
            if (minimumActualFacilityParticipants < 0 || minimumActualFacilityParticipants > 3)
                yield return "minimumActualFacilityParticipants must be between zero and three.";
            if (baseWeight < 0f || triggerProbability < 0f || triggerProbability > 1f
                || residentCooldownTicks < 0 || dialogueCooldownTicks < 0 || villageCooldownTicks < 0
                || categoryCooldownTicks < 0 || eventExpirationTicks < 1)
                yield return "Dialogue weights, probabilities, and cooldowns are invalid.";
            if (presentationType == VillageDialoguePresentationType.TwoPersonConversation && maximumParticipants < 2)
                yield return "TwoPersonConversation requires maximumParticipants of at least two.";
            if (presentationType == VillageDialoguePresentationType.SmallGroupConversation && maximumParticipants < 3)
                yield return "SmallGroupConversation requires maximumParticipants of at least three.";
            if (!requiredLifestylePreference.NullOrEmpty()
                && DefDatabase<VillageLifestylePreferenceDef>.GetNamedSilentFail(requiredLifestylePreference) == null)
                yield return "Unknown required lifestyle preference " + requiredLifestylePreference + ".";
            if (DlcAvailable && lines != null)
                foreach (VillageDialogueLine line in lines)
                    if (line == null || (line.fallbackText.NullOrEmpty() && line.textKey.NullOrEmpty()))
                        yield return "Every dialogue line requires textKey or fallbackText.";
        }
    }

    public sealed class VillageDialogueTriggerEvent
    {
        public string EventId;
        public string VillageId;
        public string ResidentId;
        public string HouseholdId;
        public VillageDialogueTriggerType TriggerType;
        public string SourceSystem;
        public string SourceEventId;
        public int CreatedTick;
        public int ExpirationTick;
        public int Priority;
        public List<string> ContextTags = new List<string>();
        public string ActivityType;
        public string BehaviorDefName;
        public int FacilityThingId = -1;
        public string FacilityDefName;
        public int FacilityQuality = -1;
        public string FacilityStuff;
        public string MealDefName;
        public FoodPreferability? MealQuality;
        public string FunctionalAreaId;
        public VillageLifePhase? SchedulePhase;
        public VillageLifeWeatherState? WeatherState;
        public string HistoricalEventId;
        public List<string> ParticipantResidentIds = new List<string>();
        public bool IsFirstUseByResident;
        public bool IsFirstUseByVillage;
        public bool IsFirstBehaviorUseByResident;
        public bool IsFirstBehaviorUseByVillage;
        public bool ActualUse;
    }

    public sealed class VillageDialoguePlaybackRecord : IExposable
    {
        public string VillageId;
        public string ResidentId;
        public string DialogueDefName;
        public VillageDialogueCategory Category;
        public int LastPlayedTick;
        public int PlayCount;
        public bool OncePerResidentConsumed;
        public bool OncePerVillageConsumed;
        public void ExposeData()
        {
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref ResidentId, "residentId");
            Scribe_Values.Look(ref DialogueDefName, "dialogueDefName");
            Scribe_Values.Look(ref Category, "category", VillageDialogueCategory.DailyLife);
            Scribe_Values.Look(ref LastPlayedTick, "lastPlayedTick", 0);
            Scribe_Values.Look(ref PlayCount, "playCount", 0);
            Scribe_Values.Look(ref OncePerResidentConsumed, "oncePerResidentConsumed", false);
            Scribe_Values.Look(ref OncePerVillageConsumed, "oncePerVillageConsumed", false);
        }
    }

    public sealed class VillageDialogueKnownEventRecord : IExposable
    {
        public string VillageId;
        public string HistoricalEventId;
        public int LearnedTick;
        public void ExposeData()
        {
            Scribe_Values.Look(ref VillageId, "villageId");
            Scribe_Values.Look(ref HistoricalEventId, "historicalEventId");
            Scribe_Values.Look(ref LearnedTick, "learnedTick", 0);
        }
    }

    internal sealed class VillageDialogueSession
    {
        public string SessionId;
        public VillageDialogueDef Definition;
        public VillageDialogueTriggerEvent Trigger;
        public List<string> ParticipantResidentIds = new List<string>();
        public int CurrentLine;
        public int NextLineTick;
        public int ExpirationTick;
        public int DisplayedLineCount;
        public string EndReason;
    }

    public sealed class MapComponent_VillageAmbientDialogueScheduler : MapComponent
    {
        private List<VillageDialoguePlaybackRecord> playbackRecords = new List<VillageDialoguePlaybackRecord>();
        private List<VillageDialogueKnownEventRecord> knownEvents = new List<VillageDialogueKnownEventRecord>();
        private readonly List<VillageDialogueTriggerEvent> pending = new List<VillageDialogueTriggerEvent>();
        private readonly List<VillageDialogueSession> sessions = new List<VillageDialogueSession>();
        private readonly List<int> visibleBubbleUntilTicks = new List<int>();
        private int nextAmbientEvaluationTick;
        private int nextHistoricalKnowledgeScanTick;
        private int resumeAfterTick;
        private int currentBudgetDay = -1;
        private int startedToday;
        private int linesDisplayedToday;
        private readonly List<string> recentDialogueNames = new List<string>();

        public MapComponent_VillageAmbientDialogueScheduler(Map map) : base(map) { }
        public IReadOnlyList<VillageDialogueTriggerEvent> PendingEvents => pending;
        internal IReadOnlyList<VillageDialogueSession> Sessions => sessions;
        public IReadOnlyList<VillageDialoguePlaybackRecord> PlaybackRecords => playbackRecords;
        public int StartedToday => startedToday;
        public int LinesDisplayedToday => linesDisplayedToday;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref playbackRecords, "villageDialoguePlaybackRecords", LookMode.Deep);
            Scribe_Collections.Look(ref knownEvents, "villageDialogueKnownHistoricalEvents", LookMode.Deep);
            Scribe_Values.Look(ref currentBudgetDay, "villageDialogueBudgetDay", -1);
            Scribe_Values.Look(ref startedToday, "villageDialogueStartedToday", 0);
            Scribe_Values.Look(ref linesDisplayedToday, "villageDialogueLinesDisplayedToday", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                playbackRecords = playbackRecords ?? new List<VillageDialoguePlaybackRecord>();
                knownEvents = knownEvents ?? new List<VillageDialogueKnownEventRecord>();
                pending.Clear();
                sessions.Clear();
                visibleBubbleUntilTicks.Clear();
                nextAmbientEvaluationTick = 0;
                resumeAfterTick = (Find.TickManager?.TicksGame ?? 0) + 900;
            }
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            pending.Clear();
            sessions.Clear();
            visibleBubbleUntilTicks.Clear();
            nextAmbientEvaluationTick = (Find.TickManager?.TicksGame ?? 0) + 450;
            resumeAfterTick = (Find.TickManager?.TicksGame ?? 0) + 900;
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (map == null || map.Disposed || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            RollBudgetDay(now);
            visibleBubbleUntilTicks.RemoveAll(tick => tick <= now);
            if (RimHistoryMod.CurrentSettings?.EnableVillageAmbientDialogue == false)
            {
                pending.Clear();
                sessions.Clear();
                return;
            }
            if (HistoricalCinematicManager.HasActiveCinematicOnMap(map))
            {
                sessions.Clear();
                pending.Clear();
                resumeAfterTick = now + 900;
                return;
            }
            if (now < resumeAfterTick) return;
            if (now >= nextHistoricalKnowledgeScanTick)
            {
                nextHistoricalKnowledgeScanTick = now + 2500;
                long knowledgeScanStartedAt = VillagePerformanceDiagnostics.Begin();
                SyncCompletedHistoricalKnowledge(now);
                VillagePerformanceDiagnostics.Report("VillageDialogue.SyncKnowledge", map, knowledgeScanStartedAt);
            }
            AdvanceSessions(now);
            if (now >= nextAmbientEvaluationTick)
            {
                nextAmbientEvaluationTick = now + AmbientIntervalTicks();
                long ambientStartedAt = VillagePerformanceDiagnostics.Begin();
                EvaluateAmbient(now);
                VillagePerformanceDiagnostics.Report("VillageDialogue.EvaluateAmbient", map, ambientStartedAt);
            }
            if (pending.Count > 0)
            {
                long pendingStartedAt = VillagePerformanceDiagnostics.Begin();
                ProcessPending(now);
                VillagePerformanceDiagnostics.Report("VillageDialogue.ProcessPending", map, pendingStartedAt);
            }
        }

        public void Enqueue(VillageDialogueTriggerEvent trigger)
        {
            if (trigger == null || trigger.VillageId.NullOrEmpty() || map == null || map.Disposed) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            pending.RemoveAll(item => item == null || item.ExpirationTick <= now);
            if (!trigger.SourceEventId.NullOrEmpty() && pending.Any(item => item.SourceEventId == trigger.SourceEventId
                && item.ResidentId == trigger.ResidentId && item.TriggerType == trigger.TriggerType)) return;
            if (pending.Count >= 16)
            {
                VillageDialogueTriggerEvent replace = pending.Where(item => item.TriggerType == VillageDialogueTriggerType.Ambient)
                    .OrderBy(item => item.Priority).FirstOrDefault();
                if (replace == null && trigger.Priority <= pending.Min(item => item.Priority)) return;
                if (replace != null) pending.Remove(replace); else pending.Remove(pending.OrderBy(item => item.Priority).First());
            }
            pending.Add(trigger);
        }

        public bool HasHistoricalKnowledge(string villageId, string eventId) => knownEvents.Any(item => item != null
            && item.VillageId == villageId && item.HistoricalEventId == eventId);

        public bool GrantHistoricalKnowledge(string villageId, string eventId)
        {
            if (villageId.NullOrEmpty() || eventId.NullOrEmpty()) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(eventId);
            if (instance?.state != HistoricalEventState.Completed) return false;
            if (HasHistoricalKnowledge(villageId, eventId)) return true;
            knownEvents.Add(new VillageDialogueKnownEventRecord { VillageId = villageId,
                HistoricalEventId = eventId, LearnedTick = Find.TickManager?.TicksGame ?? 0 });
            Enqueue(new VillageDialogueTriggerEvent { EventId = Guid.NewGuid().ToString("N"), VillageId = villageId,
                TriggerType = VillageDialogueTriggerType.HistoricalEventOccurred, HistoricalEventId = eventId,
                SourceSystem = "HistoricalKnowledge", CreatedTick = Find.TickManager?.TicksGame ?? 0,
                ExpirationTick = (Find.TickManager?.TicksGame ?? 0) + 6000, Priority = 25,
                ContextTags = new List<string> { "history-known" } });
            return true;
        }

        private void SyncCompletedHistoricalKnowledge(int now)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (project == null || !project.Enabled || !project.HasEverActivated) return;
            foreach (VillageDialogueDef dialogue in DefDatabase<VillageDialogueDef>.AllDefsListForReading)
            {
                if (dialogue?.requiredHistoricalEventIds == null) continue;
                foreach (string eventId in dialogue.requiredHistoricalEventIds.Where(id => !id.NullOrEmpty()).Distinct())
                {
                    if (HasHistoricalKnowledge(project.VillageId, eventId)) continue;
                    HistoricalEventInstance historicalEvent = HistoricalEventManager.Current?.GetEvent(eventId);
                    if (historicalEvent?.state == HistoricalEventState.Completed && (int)map.Tile == historicalEvent.targetTileId)
                        GrantHistoricalKnowledge(project.VillageId, eventId);
                }
            }
        }

        private void RollBudgetDay(int now)
        {
            int day = map == null ? now / 60000 : GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map);
            if (day == currentBudgetDay) return;
            currentBudgetDay = day;
            startedToday = 0;
            linesDisplayedToday = 0;
        }

        private int AmbientIntervalTicks()
        {
            int frequency = Mathf.Clamp(RimHistoryMod.CurrentSettings?.VillageDialogueFrequency ?? 2, 1, 3);
            int[] intervals = { 7500, 4500, 3000 };
            return intervals[frequency - 1];
        }

        private int DailyBudget()
        {
            int frequency = Mathf.Clamp(RimHistoryMod.CurrentSettings?.VillageDialogueFrequency ?? 2, 1, 3);
            int[] budgets = { 2, 4, 6 };
            return budgets[frequency - 1];
        }

        private void EvaluateAmbient(int now)
        {
            if (startedToday >= DailyBudget() || sessions.Count >= 2) return;
            if (IsHighSpeed() && !Rand.Chance(0.25f)) return;
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            if (project == null || !project.Enabled || !project.HasEverActivated) return;
            foreach (Pawn pawn in CivilianResidentGenerator.GetSpawnedResidents(map, project.VillageId)
                .Where(IsLegalSpeaker).InRandomOrder().Take(2))
            {
                if (!Rand.Chance(0.25f * FrequencyMultiplier())) continue;
                var contextTags = new List<string> { "ambient" };
                string functionalAreaId = CurrentAreaId(pawn);
                VillageLifePhase phase = CivilianLife.CurrentPhase(pawn,
                    CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord resident) ? resident : null);
                contextTags.Add("phase:" + phase);
                if (pawn.CurJob?.def?.defName == "HRW_VillageFacilitySit"
                    || pawn.CurJob?.def?.defName == "HRW_CivilianActivity" && pawn.CurJob.count == (int)CivilianActivity.Resting)
                    contextTags.Add("activity:resting");
                if (pawn.CurJob?.def?.defName == "HRW_CivilianActivity"
                    && pawn.CurJob.count == (int)CivilianActivity.Walking) contextTags.Add("activity:walking");
                if (pawn.CurJob?.def?.defName.NullOrEmpty() == false) contextTags.Add("job:" + pawn.CurJob.def.defName);
                if (map.roofGrid.Roofed(pawn.Position)) contextTags.Add("place:indoors"); else contextTags.Add("place:outdoors");
                TerrainDef standingTerrain = map.terrainGrid.TerrainAt(pawn.Position);
                if (standingTerrain?.tags?.Contains("FineFloor") == true)
                {
                    contextTags.Add("fine-floor");
                    if (!standingTerrain.defName.NullOrEmpty()) contextTags.Add("fine-floor:" + standingTerrain.defName);
                }
                if (pawn.needs?.rest?.CurLevelPercentage < 0.35f) contextTags.Add("need:rest-low");
                if (pawn.health?.hediffSet?.hediffs?.Any(hediff => hediff is Hediff_Injury && !hediff.IsPermanent()) == true)
                    contextTags.Add("health:injured");
                if (pawn.health?.hediffSet?.hediffs?.Any(hediff => hediff.def?.isBad == true && !(hediff is Hediff_Injury)) == true)
                    contextTags.Add("health:ailment");
                try
                {
                    float temperature = GenTemperature.GetTemperatureForCell(pawn.Position, map);
                    if (temperature <= 5f) contextTags.Add("temperature:cold");
                    if (temperature >= 30f) contextTags.Add("temperature:hot");
                    if (temperature >= 15f && temperature <= 26f) contextTags.Add("temperature:comfortable");
                }
                catch { }
                WeatherDef weather = map.weatherManager?.curWeather;
                if (weather != null)
                {
                    if (weather.rainRate > 0.05f) contextTags.Add("weather:rain");
                    if (weather.snowRate > 0.05f) contextTags.Add("weather:snow");
                    if (weather.rainRate <= 0.05f && weather.snowRate <= 0.05f) contextTags.Add("weather:clear");
                }
                if (!functionalAreaId.NullOrEmpty() && CivilianResidentGenerator.GetSpawnedResidents(map, project.VillageId)
                    .Count(other => other != pawn && IsLegalSpeaker(other) && CurrentAreaId(other) == functionalAreaId
                        && other.Position.DistanceTo(pawn.Position) <= 8 && SameVisibleSpace(pawn, other)) >= 2)
                    contextTags.Add("gathering:three-or-more");
                Pawn musician;
                Thing liveInstrument = FindNearbyLiveInstrument(pawn, project.VillageId, out musician);
                if (liveInstrument != null) contextTags.Add("music-listening");
                var ambientTrigger = new VillageDialogueTriggerEvent { EventId = Guid.NewGuid().ToString("N"), VillageId = project.VillageId,
                    ResidentId = resident?.ResidentId, TriggerType = VillageDialogueTriggerType.Ambient,
                    SourceSystem = "Ambient", CreatedTick = now, ExpirationTick = now + 600,
                    Priority = 10, ContextTags = contextTags,
                    SchedulePhase = CivilianLife.CurrentPhase(pawn, resident), WeatherState = AmbientWeather(pawn),
                    FunctionalAreaId = functionalAreaId };
                if (liveInstrument != null && musician != null
                    && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(musician, out CivilianResidentRecord performerRecord))
                {
                    ambientTrigger.ActivityType = VillageFacilityActivityType.MusicListening.ToString();
                    ambientTrigger.BehaviorDefName = "HRW_VFB_MusicalInstrument";
                    ambientTrigger.FacilityThingId = liveInstrument.thingIDNumber;
                    ambientTrigger.FacilityDefName = liveInstrument.def.defName;
                    ambientTrigger.ParticipantResidentIds = new List<string> { resident?.ResidentId, performerRecord.ResidentId }
                        .Where(id => !id.NullOrEmpty()).Distinct().ToList();
                    ambientTrigger.ActualUse = true;
                }
                Enqueue(ambientTrigger);
            }
        }

        private Thing FindNearbyLiveInstrument(Pawn listener, string villageId, out Pawn musician)
        {
            musician = null;
            if (listener?.Spawned != true) return null;
            foreach (Pawn candidate in CivilianResidentGenerator.GetSpawnedResidents(map, villageId))
            {
                if (candidate == listener || !IsLegalSpeaker(candidate) || candidate.CurJob?.def?.defName != "Play_MusicalInstrument"
                    || candidate.Position.DistanceTo(listener.Position) > 8 || !SameVisibleSpace(listener, candidate)) continue;
                Thing instrument = candidate.CurJob.targetA.Thing;
                if (instrument?.Spawned != true || instrument.Destroyed || instrument.Map != map
                    || !new[] { "Harp", "Harpsichord", "Piano" }.Contains(instrument.def?.defName)) continue;
                MapComponent_VillageFacilityBehaviorIndex facilityIndex = map.GetComponent<MapComponent_VillageFacilityBehaviorIndex>();
                facilityIndex?.EnsureFresh();
                if (facilityIndex?.Facilities.Any(record => record != null && record.VillageId == villageId
                    && record.FacilityThingId == instrument.thingIDNumber
                    && record.SupportedBehaviorDefs.Any(behavior => behavior?.defName == "HRW_VFB_MusicalInstrument")) != true) continue;
                musician = candidate;
                return instrument;
            }
            return null;
        }

        private void ProcessPending(int now)
        {
            if (pending.Count == 0 || startedToday >= DailyBudget() || sessions.Count >= 2 || visibleBubbleUntilTicks.Count >= 2) return;
            pending.RemoveAll(item => item == null || item.ExpirationTick <= now);
            foreach (VillageDialogueTriggerEvent trigger in pending.OrderByDescending(item => item.Priority).Take(4).ToList())
            {
                List<Pawn> residents = CivilianResidentGenerator.GetSpawnedResidents(map, trigger.VillageId).Where(IsLegalSpeaker).ToList();
                Pawn initiator = trigger.ResidentId.NullOrEmpty()
                    ? residents.InRandomOrder().FirstOrDefault()
                    : residents.FirstOrDefault(pawn => HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident)
                        && resident.ResidentId == trigger.ResidentId);
                if (initiator == null) { pending.Remove(trigger); continue; }
                VillageDialogueContext context = BuildContext(initiator, trigger, now);
                List<(VillageDialogueDef Def, float Weight)> candidates = VillageDialogueDialogueIndex.ForTrigger(trigger.TriggerType)
                    .Where(def => Matches(def, context, trigger, initiator))
                    .Select(def => (Def: def, Weight: def.baseWeight * Math.Max(0.01f, def.priority / 20f)
                        * VillageLifestylePreferenceService.DialogueMultiplier(
                            HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(initiator, out CivilianResidentRecord preferenceRecord)
                                ? preferenceRecord : null, trigger)))
                    .Where(candidate => candidate.Weight > 0f && Rand.Chance(candidate.Def.triggerProbability * FrequencyMultiplier()))
                    .ToList();
                VillageDialogueDef selected = WeightedPick(candidates);
                pending.Remove(trigger);
                if (selected == null) continue;
                List<Pawn> participants = SelectParticipants(selected, initiator, trigger.VillageId, trigger);
                if (participants.Count < selected.minimumParticipants) continue;
                if (selected.presentationType != VillageDialoguePresentationType.Monologue
                    && RimHistoryMod.CurrentSettings?.EnableVillageMultiLineConversation == false) continue;
                if (StartSession(selected, trigger, participants, now)) return;
            }
        }

        private bool Matches(VillageDialogueDef def, VillageDialogueContext context,
            VillageDialogueTriggerEvent trigger, Pawn initiator)
        {
            if (def == null || !def.enabled || !def.DlcAvailable || def.lines == null || def.lines.Count == 0
                || def.allowedSchedulePhases.Count > 0 && !def.allowedSchedulePhases.Contains(context.CurrentSchedulePhase)
                || def.allowedWeatherStates.Count > 0 && !def.allowedWeatherStates.Contains(context.CurrentWeatherState)
                || def.requiredContextTags.Any(tag => !context.Tags.Contains(tag))
                || def.excludedContextTags.Any(tag => context.Tags.Contains(tag))
                || def.requireActualFacilityUsage && !trigger.ActualUse
                || def.requireFirstUseByResident && !trigger.IsFirstUseByResident
                || def.requireFirstUseByVillage && !trigger.IsFirstUseByVillage
                || def.requireFirstBehaviorUseByResident && !trigger.IsFirstBehaviorUseByResident
                || def.requireFirstBehaviorUseByVillage && !trigger.IsFirstBehaviorUseByVillage
                || def.minimumActualFacilityParticipants > 0
                    && (trigger.ParticipantResidentIds?.Distinct().Count() ?? 0) < def.minimumActualFacilityParticipants
                || def.requiredActivityTypes.Count > 0 && !def.requiredActivityTypes.Any(type => trigger.ActivityType == type.ToString())
                || def.requiredBehaviorDefs.Count > 0 && !def.requiredBehaviorDefs.Contains(trigger.BehaviorDefName)
                || def.requiredFacilityDefs.Count > 0 && !def.requiredFacilityDefs.Contains(trigger.FacilityDefName)
                || def.allowedFunctionalAreas.Count > 0 && !def.allowedFunctionalAreas.Contains(
                    trigger.FunctionalAreaId.NullOrEmpty() ? context.CurrentFunctionalAreaId : trigger.FunctionalAreaId)
                || def.requiredFacilityQuality >= 0 && trigger.FacilityQuality < def.requiredFacilityQuality
                || def.maximumFacilityQuality >= 0 && trigger.FacilityQuality > def.maximumFacilityQuality
                || def.requiredFacilityStuff.Count > 0 && !def.requiredFacilityStuff.Contains(trigger.FacilityStuff)
                || def.requiredMealTypes.Count > 0 && !def.requiredMealTypes.Contains(trigger.MealDefName)
                || trigger.CreatedTick > 0 && Find.TickManager.TicksGame - trigger.CreatedTick > def.eventExpirationTicks
                || def.requiredHistoricalKnowledge.Any(id => !HasHistoricalKnowledge(trigger.VillageId, id))
                || def.requiredHistoricalEventIds.Any(id => !HasHistoricalKnowledge(trigger.VillageId, id))) return false;
            if (!def.requiredLifestylePreference.NullOrEmpty()
                && (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(initiator, out CivilianResidentRecord preferenceResident)
                    || !VillageLifestylePreferenceService.HasPreference(preferenceResident, def.requiredLifestylePreference))) return false;
            if (HasPlaybackCooldown(def, trigger, context.CurrentGameTick)) return false;
            if (def.requireCurrentFacilityOperation && trigger.FacilityThingId >= 0)
            {
                Thing facility = map.listerThings.AllThings.FirstOrDefault(item => item.thingIDNumber == trigger.FacilityThingId);
                if (facility?.Spawned != true || facility.Destroyed) return false;
                VillageFacilityBehaviorDef behavior = DefDatabase<VillageFacilityBehaviorDef>.GetNamedSilentFail(trigger.BehaviorDefName);
                if (behavior?.requiresPower == true && facility.TryGetComp<CompPowerTrader>()?.PowerOn != true) return false;
                if (behavior?.requiresFuel == true && facility.TryGetComp<CompRefuelable>()?.HasFuel != true) return false;
                if (trigger.ActivityType == VillageFacilityActivityType.MusicListening.ToString()
                    && !map.mapPawns.AllPawnsSpawned.Any(pawn => IsLegalSpeaker(pawn)
                        && pawn.CurJob?.def?.defName == "Play_MusicalInstrument"
                        && pawn.CurJob.targetA.Thing == facility)) return false;
            }
            if (def.requireSameHousehold && !context.SameHousehold) return false;
            if (def.requireDifferentSpousePreference
                && !VillageLifestylePreferenceService.HasDifferentActualSpousePreferences(initiator, trigger)) return false;
            if (def.requireSpouse || string.Equals(def.requiredRelationship, "Spouse", StringComparison.OrdinalIgnoreCase))
                return context.HasSpouseNearby;
            return true;
        }

        private bool HasPlaybackCooldown(VillageDialogueDef def, VillageDialogueTriggerEvent trigger, int now)
        {
            VillageDialoguePlaybackRecord residentRecord = playbackRecords.Where(item => item != null
                && item.VillageId == trigger.VillageId && item.ResidentId == trigger.ResidentId
                && item.DialogueDefName == def.defName).OrderByDescending(item => item.LastPlayedTick).FirstOrDefault();
            VillageDialoguePlaybackRecord villageRecord = playbackRecords.Where(item => item != null
                && item.VillageId == trigger.VillageId && item.DialogueDefName == def.defName)
                .OrderByDescending(item => item.LastPlayedTick).FirstOrDefault();
            if (def.oncePerResident && residentRecord?.OncePerResidentConsumed == true) return true;
            if (def.oncePerVillage && villageRecord?.OncePerVillageConsumed == true) return true;
            if (residentRecord != null && now - residentRecord.LastPlayedTick < def.residentCooldownTicks) return true;
            if (villageRecord != null && now - villageRecord.LastPlayedTick < def.villageCooldownTicks) return true;
            if (playbackRecords.Any(item => item != null && item.VillageId == trigger.VillageId
                && item.DialogueDefName == def.defName && now - item.LastPlayedTick < def.dialogueCooldownTicks)) return true;
            if (playbackRecords.Any(item => item != null && item.VillageId == trigger.VillageId
                && item.ResidentId == trigger.ResidentId && item.Category == def.category
                && now - item.LastPlayedTick < def.categoryCooldownTicks)) return true;
            return false;
        }

        private List<Pawn> SelectParticipants(VillageDialogueDef def, Pawn initiator, string villageId,
            VillageDialogueTriggerEvent trigger = null)
        {
            var result = new List<Pawn> { initiator };
            if (def.maximumParticipants <= 1 || def.presentationType == VillageDialoguePresentationType.Monologue) return result;
            int radius = def.presentationType == VillageDialoguePresentationType.SmallGroupConversation ? 8 : 6;
            Pawn spouse = null;
            if (def.requireSpouse || string.Equals(def.requiredRelationship, "Spouse", StringComparison.OrdinalIgnoreCase))
                spouse = FindSpouse(initiator, villageId, radius);
            IEnumerable<Pawn> actualParticipants = (trigger?.ParticipantResidentIds ?? new List<string>())
                .Where(id => !id.NullOrEmpty()).Distinct().Select(FindResidentPawn)
                .Where(pawn => pawn != null && pawn != initiator && IsLegalSpeaker(pawn)
                    && pawn.Position.DistanceTo(initiator.Position) <= radius && SameVisibleSpace(initiator, pawn));
            IEnumerable<Pawn> nearby = spouse != null ? new[] { spouse } : actualParticipants.Concat(
                CivilianResidentGenerator.GetSpawnedResidents(map, villageId)
                    .Where(pawn => pawn != initiator && IsLegalSpeaker(pawn) && pawn.Position.DistanceTo(initiator.Position) <= radius
                        && SameVisibleSpace(initiator, pawn)).OrderBy(pawn => pawn.Position.DistanceToSquared(initiator.Position)));
            foreach (Pawn pawn in nearby)
            {
                if (result.Count >= def.maximumParticipants) break;
                if (result.All(item => item != pawn)) result.Add(pawn);
            }
            return result;
        }

        private bool StartSession(VillageDialogueDef def, VillageDialogueTriggerEvent trigger, List<Pawn> participants, int now)
        {
            if (sessions.Count >= 2 || visibleBubbleUntilTicks.Count >= 2 || def.lines.Count == 0) return false;
            var participantIds = new List<string>();
            foreach (Pawn participant in participants)
                if (HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(participant, out CivilianResidentRecord record))
                    participantIds.Add(record.ResidentId);
            if (participantIds.Count < def.minimumParticipants) return false;
            sessions.Add(new VillageDialogueSession { SessionId = Guid.NewGuid().ToString("N"), Definition = def,
                Trigger = trigger, ParticipantResidentIds = participantIds, CurrentLine = 0, NextLineTick = now,
                ExpirationTick = now + Math.Max(900, def.lines.Sum(line => (line?.delayBeforeTicks ?? 0) + 240) + 600) });
            startedToday++;
            return true;
        }

        private void AdvanceSessions(int now)
        {
            foreach (VillageDialogueSession session in sessions.ToList())
            {
                if (session == null || session.Definition == null || now >= session.ExpirationTick)
                { sessions.Remove(session); continue; }
                if (session.CurrentLine >= session.Definition.lines.Count) { sessions.Remove(session); continue; }
                if (now < session.NextLineTick || visibleBubbleUntilTicks.Count >= 2) continue;
                if (IsHighSpeed() && session.Definition.priority < 25) { sessions.Remove(session); continue; }
                List<Pawn> participants = session.ParticipantResidentIds.Select(FindResidentPawn).ToList();
                if (participants.Count != session.ParticipantResidentIds.Count || participants.Any(pawn => !IsLegalSpeaker(pawn)))
                { session.EndReason = "ParticipantUnavailable"; sessions.Remove(session); continue; }
                int conversationRadius = session.Definition.presentationType == VillageDialoguePresentationType.SmallGroupConversation ? 8 : 6;
                if (participants.Skip(1).Any(pawn => pawn.Position.DistanceTo(participants[0].Position) > conversationRadius
                    || !SameVisibleSpace(participants[0], pawn)))
                { session.EndReason = "ParticipantsNoLongerTogether"; sessions.Remove(session); continue; }
                VillageDialogueLine line = session.Definition.lines[session.CurrentLine];
                if (line == null) { sessions.Remove(session); continue; }
                Pawn speaker = ResolveSpeaker(line.speakerRole, participants);
                if (speaker == null || !line.requiredContextTags.All(session.Trigger.ContextTags.Contains))
                { session.EndReason = "RoleOrContextUnavailable"; sessions.Remove(session); continue; }
                if (line.requireOriginalActivityStillRunning && !OriginalActivityRunning(speaker, session.Trigger))
                { session.EndReason = "ActivityEnded"; sessions.Remove(session); continue; }
                if (line.requireFacilityStillOperational && !FacilityStillOperational(session.Trigger))
                { session.EndReason = "FacilityUnavailable"; sessions.Remove(session); continue; }
                string text = ResolveText(line);
                if (text.NullOrEmpty() || !HistoricalCinematicManager.ShowNonBlockingSpeechBubble(speaker, text))
                { session.EndReason = "BubbleRejected"; sessions.Remove(session); continue; }
                int bubbleEnd = now + Math.Max(90, line.displayDurationTicks);
                visibleBubbleUntilTicks.Add(bubbleEnd);
                session.DisplayedLineCount++;
                linesDisplayedToday++;
                if (session.DisplayedLineCount == 1) CommitPlayback(session, participants, now);
                session.CurrentLine++;
                session.NextLineTick = now + Math.Max(120, line.delayBeforeTicks + line.displayDurationTicks);
            }
        }

        private void CommitPlayback(VillageDialogueSession session, List<Pawn> participants, int now)
        {
            VillageDialogueDef def = session.Definition;
            CivilianResidentRecord resident = FindResidentRecord(session.Trigger.VillageId, session.Trigger.ResidentId);
            string residentId = def.oncePerVillage ? null : resident?.ResidentId;
            VillageDialoguePlaybackRecord record = playbackRecords.FirstOrDefault(item => item != null
                && item.VillageId == session.Trigger.VillageId && item.ResidentId == residentId && item.DialogueDefName == def.defName);
            if (record == null)
            {
                record = new VillageDialoguePlaybackRecord { VillageId = session.Trigger.VillageId,
                    ResidentId = residentId, DialogueDefName = def.defName, Category = def.category };
                playbackRecords.Add(record);
            }
            record.LastPlayedTick = now;
            record.PlayCount++;
            record.OncePerResidentConsumed |= def.oncePerResident;
            record.OncePerVillageConsumed |= def.oncePerVillage;
            if (playbackRecords.Count > 512) playbackRecords.RemoveAt(0);
            recentDialogueNames.Add(def.defName);
            if (recentDialogueNames.Count > 20) recentDialogueNames.RemoveAt(0);
        }

        private VillageDialogueContext BuildContext(Pawn pawn, VillageDialogueTriggerEvent trigger, int now)
        {
            HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident);
            string area = trigger.FunctionalAreaId;
            if (area.NullOrEmpty()) area = CurrentAreaId(pawn);
            Pawn spouse = FindSpouse(pawn, trigger.VillageId, 8);
            CivilianResidentRecord spouseRecord = null;
            if (spouse != null) HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(spouse, out spouseRecord);
            return new VillageDialogueContext { VillageId = trigger.VillageId, ResidentId = resident?.ResidentId,
                HouseholdId = resident?.HouseholdId, Trigger = trigger, LocalHour = GenLocalDate.HourFloat(map),
                CurrentGameTick = now, CurrentSchedulePhase = trigger.SchedulePhase ?? CivilianLife.CurrentPhase(pawn, resident),
                CurrentWeatherState = trigger.WeatherState ?? AmbientWeather(pawn), CurrentFunctionalAreaId = area,
                IsIndoors = map.roofGrid.Roofed(pawn.Position), IsHistoricalEventControlled = HistoricalCinematicManager.HasActiveCinematicOnMap(map),
                IsEmergency = CivilianLife.DangerAt(map, pawn.Position) == CivilianDanger.Emergency,
                SpouseResidentId = spouseRecord?.ResidentId, HasSpouseNearby = spouse != null,
                SameHousehold = spouse != null && resident?.HouseholdId == spouseRecord?.HouseholdId,
                Tags = new HashSet<string>(trigger.ContextTags ?? new List<string>(), StringComparer.OrdinalIgnoreCase) };
        }

        private Pawn FindSpouse(Pawn pawn, string villageId, int radius)
        {
            return CivilianResidentGenerator.GetSpawnedResidents(map, villageId).FirstOrDefault(other => other != pawn
                && other.Position.DistanceTo(pawn.Position) <= radius && IsLegalSpeaker(other) && SameVisibleSpace(pawn, other)
                && pawn.relations?.DirectRelationExists(PawnRelationDefOf.Spouse, other) == true);
        }

        private static Pawn ResolveSpeaker(VillageDialogueSpeakerRole role, List<Pawn> participants)
        {
            if (participants == null || participants.Count == 0) return null;
            switch (role)
            {
                case VillageDialogueSpeakerRole.Recipient: return participants.ElementAtOrDefault(1);
                case VillageDialogueSpeakerRole.Spouse:
                case VillageDialogueSpeakerRole.ParticipantB: return participants.ElementAtOrDefault(1);
                case VillageDialogueSpeakerRole.ParticipantC: return participants.ElementAtOrDefault(2);
                case VillageDialogueSpeakerRole.Performer: return participants.FirstOrDefault();
                case VillageDialogueSpeakerRole.Listener: return participants.ElementAtOrDefault(1);
                case VillageDialogueSpeakerRole.Patient: return participants.ElementAtOrDefault(1) ?? participants.FirstOrDefault();
                case VillageDialogueSpeakerRole.Caregiver: return participants.FirstOrDefault();
                default: return participants.FirstOrDefault();
            }
        }

        private static string ResolveText(VillageDialogueLine line)
        {
            if (!line.textKey.NullOrEmpty())
            {
                string translated = line.textKey.Translate().ToString();
                if (!translated.NullOrEmpty() && translated != line.textKey) return translated;
            }
            return line.fallbackText;
        }

        private static bool IsLegalSpeaker(Pawn pawn) => pawn?.Spawned == true && !pawn.Destroyed && !pawn.Dead
            && !pawn.Downed && !pawn.InMentalState && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out _)
            && !HistoricalCinematicManager.IsControlled(pawn) && !HistoricalCeremonySeatingService.IsControlled(pawn)
            && !HistoricalCeremonyPerformanceService.IsControlled(pawn)
            && !HistoricalCeremonyReceptionService.IsControlled(pawn)
            && pawn.Awake() && pawn.CurJob?.def != JobDefOf.LayDown
            && !HealthAIUtility.ShouldSeekMedicalRest(pawn) && CivilianLife.DangerAt(pawn.Map, pawn.Position) == CivilianDanger.Safe;

        private bool SameVisibleSpace(Pawn first, Pawn second)
        {
            if (first?.Map != map || second?.Map != map || map.roofGrid.Roofed(first.Position) != map.roofGrid.Roofed(second.Position)) return false;
            if (first.Position.DistanceTo(second.Position) > 8) return false;
            return GenSight.LineOfSight(first.Position, second.Position, map);
        }

        private Pawn FindResidentPawn(string residentId) => CivilianResidentGenerator.GetSpawnedResidents(map,
            VillageConstructionService.GetProject(map)?.VillageId).FirstOrDefault(pawn =>
                HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                && record.ResidentId == residentId);

        private CivilianResidentRecord FindResidentRecord(string villageId, string residentId) =>
            CivilianResidentGenerator.GetSpawnedResidents(map, villageId).Select(pawn =>
                HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record) ? record : null)
                .FirstOrDefault(record => record?.ResidentId == residentId);

        private string CurrentAreaId(Pawn pawn)
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            foreach (VillageFunctionalAreaRecord area in project?.FunctionalAreas ?? new List<VillageFunctionalAreaRecord>())
                if (area != null && HistoricalVillageBlueprintService.GetAreaCells(project, map, area.AreaId).Contains(pawn.Position)) return area.AreaId;
            return HistoricalVillageBlueprintService.IsActivityCell(map, project, pawn.Position) ? "VillageActivityArea" : null;
        }

        private bool OriginalActivityRunning(Pawn pawn, VillageDialogueTriggerEvent trigger)
        {
            if (trigger == null || trigger.BehaviorDefName.NullOrEmpty()) return false;
            VillageFacilityBehaviorDef behavior = DefDatabase<VillageFacilityBehaviorDef>.GetNamedSilentFail(trigger.BehaviorDefName);
            return behavior != null && pawn.CurJob?.def?.defName == behavior.vanillaJobDef;
        }

        private bool FacilityStillOperational(VillageDialogueTriggerEvent trigger)
        {
            Thing facility = trigger?.FacilityThingId < 0 ? null : map.listerThings.AllThings.FirstOrDefault(item => item.thingIDNumber == trigger.FacilityThingId);
            if (facility?.Spawned != true || facility.Destroyed) return false;
            VillageFacilityBehaviorDef behavior = DefDatabase<VillageFacilityBehaviorDef>.GetNamedSilentFail(trigger.BehaviorDefName);
            return behavior?.requiresPower != true || facility.TryGetComp<CompPowerTrader>()?.PowerOn == true;
        }

        private static VillageLifeWeatherState AmbientWeather(Pawn pawn) => CivilianLife.ShouldSeekIndoorShelter(pawn)
            ? VillageLifeWeatherState.SeekIndoorShelter : VillageLifeWeatherState.Clear;

        private static VillageDialogueDef WeightedPick(List<(VillageDialogueDef Def, float Weight)> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            float total = candidates.Sum(item => item.Weight);
            if (total <= 0f) return null;
            float roll = Rand.Value * total;
            foreach (var candidate in candidates)
            {
                roll -= candidate.Weight;
                if (roll <= 0f) return candidate.Def;
            }
            return candidates[candidates.Count - 1].Def;
        }

        private float FrequencyMultiplier() => Mathf.Clamp(RimHistoryMod.CurrentSettings?.VillageDialogueFrequency ?? 2, 1, 3) * 0.5f;
        private static bool IsHighSpeed() => Find.TickManager?.CurTimeSpeed == TimeSpeed.Superfast || Find.TickManager?.CurTimeSpeed == TimeSpeed.Ultrafast;

        internal void DebugSummary()
        {
            VillageConstructionProject project = VillageConstructionService.GetProject(map);
            Log.Message("[RimHistory][VLS-007] village=" + (project?.VillageId ?? "<none>")
                + " enabled=" + (RimHistoryMod.CurrentSettings?.EnableVillageAmbientDialogue != false)
                + " frequency=" + (RimHistoryMod.CurrentSettings?.VillageDialogueFrequency ?? 2)
                + " budget=" + startedToday + "/" + DailyBudget() + " linesToday=" + linesDisplayedToday
                + " pending=" + pending.Count + " sessions=" + sessions.Count
                + " visibleBubbles=" + visibleBubbleUntilTicks.Count
                + " cinematicSuppressed=" + HistoricalCinematicManager.HasActiveCinematicOnMap(map)
                + " recent=" + string.Join(",", recentDialogueNames));
        }

        internal void DebugResident(Pawn pawn)
        {
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident))
            { Log.Message("[RimHistory][VLS-007] Select a registered village resident."); return; }
            Log.Message("[RimHistory][VLS-007] resident=" + resident.ResidentId + " household=" + resident.HouseholdId
                + " phase=" + CivilianLife.CurrentPhase(pawn, resident) + " weather=" + AmbientWeather(pawn)
                + " area=" + CurrentAreaId(pawn) + " job=" + (pawn.CurJob?.def?.defName ?? "<none>")
                + " pending=" + pending.Count + " cooldownRecords=" + playbackRecords.Count);
        }

        internal void DebugSession()
        {
            foreach (VillageDialogueSession session in sessions)
                Log.Message("[RimHistory][VLS-007] session=" + session.SessionId + " def=" + session.Definition?.defName
                    + " participants=" + string.Join(",", session.ParticipantResidentIds) + " line=" + session.CurrentLine
                    + "/" + session.Definition?.lines.Count + " next=" + session.NextLineTick + " expires=" + session.ExpirationTick
                    + " reason=" + (session.EndReason ?? "playing"));
        }

        internal void DebugTestDialogue(Pawn pawn, VillageDialogueDef def, bool playIfValid)
        {
            if (!IsLegalSpeaker(pawn) || def == null
                || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord resident))
            {
                Log.Message("[RimHistory][VLS-007] Select a legal village resident and a dialogue Def.");
                return;
            }
            int now = Find.TickManager?.TicksGame ?? 0;
            VillageDialogueTriggerEvent trigger = pending.Where(item => item != null && item.ResidentId == resident.ResidentId
                    && def.triggerTypes.Contains(item.TriggerType) && item.ExpirationTick > now)
                .OrderByDescending(item => item.Priority).FirstOrDefault();
            if (trigger == null && def.triggerTypes.Contains(VillageDialogueTriggerType.Ambient))
            {
                var tags = new List<string> { "ambient", "phase:" + CivilianLife.CurrentPhase(pawn, resident) };
                if (pawn.CurJob?.def?.defName == "HRW_CivilianActivity" && pawn.CurJob.count == (int)CivilianActivity.Resting)
                    tags.Add("activity:resting");
                trigger = new VillageDialogueTriggerEvent { EventId = Guid.NewGuid().ToString("N"), VillageId = resident.SettlementId,
                    ResidentId = resident.ResidentId, TriggerType = VillageDialogueTriggerType.Ambient, SourceSystem = "DebugCurrentState",
                    CreatedTick = now, ExpirationTick = now + 600, Priority = 10, ContextTags = tags,
                    SchedulePhase = CivilianLife.CurrentPhase(pawn, resident), WeatherState = AmbientWeather(pawn),
                    FunctionalAreaId = CurrentAreaId(pawn) };
            }
            if (trigger == null)
            {
                Log.Message("[RimHistory][VLS-007] no live trigger matches " + def.defName + " for " + resident.ResidentId + ".");
                return;
            }
            VillageDialogueContext context = BuildContext(pawn, trigger, now);
            bool matches = Matches(def, context, trigger, pawn);
            List<Pawn> participants = matches ? SelectParticipants(def, pawn, trigger.VillageId, trigger) : new List<Pawn>();
            if (matches && participants.Count < def.minimumParticipants) matches = false;
            Log.Message("[RimHistory][VLS-007] " + (playIfValid ? "PlayIfValid" : "ValidateOnly") + " " + def.defName
                + " for " + resident.ResidentId + " => " + (matches ? "valid" : "filtered or unavailable") + ".");
            if (!playIfValid || !matches) return;
            if (def.presentationType != VillageDialoguePresentationType.Monologue
                && RimHistoryMod.CurrentSettings?.EnableVillageMultiLineConversation == false)
            { Log.Message("[RimHistory][VLS-007] continuous dialogue is disabled."); return; }
            Log.Message(StartSession(def, trigger, participants, now)
                ? "[RimHistory][VLS-007] Test session started with live conditions."
                : "[RimHistory][VLS-007] Test session could not start because a session or bubble limit was reached.");
        }

        internal static void QueueFor(Map map, VillageDialogueTriggerEvent trigger) =>
            map?.GetComponent<MapComponent_VillageAmbientDialogueScheduler>()?.Enqueue(trigger);
    }

    public sealed class VillageDialogueContext
    {
        public string VillageId;
        public string ResidentId;
        public string HouseholdId;
        public VillageDialogueTriggerEvent Trigger;
        public float LocalHour;
        public int CurrentGameTick;
        public VillageLifePhase CurrentSchedulePhase;
        public VillageLifeWeatherState CurrentWeatherState;
        public string CurrentFunctionalAreaId;
        public bool IsIndoors;
        public bool IsHistoricalEventControlled;
        public bool IsEmergency;
        public string SpouseResidentId;
        public bool HasSpouseNearby;
        public bool SameHousehold;
        public HashSet<string> Tags = new HashSet<string>();
    }

    internal static class VillageDialogueDialogueIndex
    {
        private static readonly Dictionary<VillageDialogueTriggerType, List<VillageDialogueDef>> byTrigger =
            DefDatabase<VillageDialogueDef>.AllDefsListForReading.Where(def => def != null && def.enabled)
                .SelectMany(def => def.triggerTypes.Select(trigger => new { trigger, def }))
                .GroupBy(item => item.trigger).ToDictionary(group => group.Key, group => group.Select(item => item.def).ToList());
        public static IEnumerable<VillageDialogueDef> ForTrigger(VillageDialogueTriggerType trigger) =>
            byTrigger.TryGetValue(trigger, out List<VillageDialogueDef> defs) ? defs : Enumerable.Empty<VillageDialogueDef>();
        public static IEnumerable<VillageDialogueDef> All => byTrigger.Values.SelectMany(list => list).Distinct();
    }

    public static class VillageAmbientDialogueService
    {
        public static void OnFacilityUsed(Map map, VillageFacilityUsageEventArgs args)
        {
            if (map == null || args == null) return;
            bool completed = string.Equals(args.EndReason, "Completed", StringComparison.OrdinalIgnoreCase);
            List<Pawn> participants = (args.ParticipantResidentIds ?? new List<string>())
                .Select(id => CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId)
                    .FirstOrDefault(pawn => HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                        && record.ResidentId == id)).Where(pawn => pawn != null).Distinct().ToList();
            bool actualSpousePair = participants.Any(first => participants.Any(second => first != second
                && VillageLifestylePreferenceService.IsActualRegisteredSpouse(first, second, out _, out _)));
            bool shared = completed && args.ActualUseTicks > 0 && actualSpousePair
                && args.ActivityType != VillageFacilityActivityType.Sleeping;
            if (shared)
            {
                string sharedKind = args.ActivityType == VillageFacilityActivityType.Resting
                    || args.ActivityType == VillageFacilityActivityType.FiresideRest ? "SharedRest" : "SharedRecreation";
                VillageLifestylePreferenceService.RecordHouseholdActivity(args.VillageId, args.HouseholdId, sharedKind, args.EventTick);
            }
            bool firstBehaviorUse = args.IsFirstUseOfBehaviorByResident || args.IsFirstUseOfBehaviorByVillage;
            var tags = new List<string>(args.ContextTags ?? new List<string>())
            { "facility", "activity:" + args.ActivityType, completed ? "activity-completed" : "activity-interrupted" };
            if (shared) tags.Add("spouse-shared-activity");
            if (args.IsFirstUseByResident) tags.Add("first-use-facility-resident");
            if (args.IsFirstUseByVillage) tags.Add("first-use-facility-village");
            if (args.IsFirstUseOfBehaviorByResident) tags.Add("first-use-behavior-resident");
            if (args.IsFirstUseOfBehaviorByVillage) tags.Add("first-use-behavior-village");
            var trigger = new VillageDialogueTriggerEvent { EventId = Guid.NewGuid().ToString("N"), VillageId = args.VillageId,
                ResidentId = args.ResidentId, HouseholdId = args.HouseholdId, TriggerType = firstBehaviorUse
                    ? VillageDialogueTriggerType.ActivityMeaningfulUse : completed ? VillageDialogueTriggerType.ActivityCompleted
                    : VillageDialogueTriggerType.ActivityInterrupted,
                SourceSystem = "VLS-006", SourceEventId = args.EventId, CreatedTick = args.EventTick,
                ExpirationTick = args.EventTick + (firstBehaviorUse ? 3600 : 1800),
                Priority = args.IsFirstUseOfBehaviorByVillage ? 30 : args.IsFirstUseOfBehaviorByResident ? 25 : 20,
                ContextTags = tags, ActivityType = args.ActivityType.ToString(), BehaviorDefName = args.BehaviorDefName,
                ParticipantResidentIds = new List<string>(args.ParticipantResidentIds ?? new List<string>()),
                FacilityThingId = args.FacilityThingId, FacilityDefName = args.FacilityDefName,
                FacilityQuality = args.FacilityQuality, FacilityStuff = args.FacilityStuff, FunctionalAreaId = args.FunctionalAreaId,
                IsFirstUseByResident = args.IsFirstUseByResident, IsFirstUseByVillage = args.IsFirstUseByVillage,
                IsFirstBehaviorUseByResident = args.IsFirstUseOfBehaviorByResident,
                IsFirstBehaviorUseByVillage = args.IsFirstUseOfBehaviorByVillage, ActualUse = true };
            MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, trigger);
            if (firstBehaviorUse)
            {
                var firstUse = new VillageDialogueTriggerEvent { EventId = Guid.NewGuid().ToString("N"), VillageId = args.VillageId,
                    ResidentId = args.ResidentId, TriggerType = VillageDialogueTriggerType.FacilityFirstUsed,
                    SourceSystem = "VLS-006", SourceEventId = args.EventId + ":first", CreatedTick = args.EventTick,
                    ExpirationTick = args.EventTick + 3600, Priority = args.IsFirstUseOfBehaviorByVillage ? 30 : 25,
                    ContextTags = tags, ActivityType = args.ActivityType.ToString(), BehaviorDefName = args.BehaviorDefName,
                    ParticipantResidentIds = new List<string>(args.ParticipantResidentIds ?? new List<string>()),
                    FacilityThingId = args.FacilityThingId, FacilityDefName = args.FacilityDefName,
                    FacilityQuality = args.FacilityQuality, FacilityStuff = args.FacilityStuff, FunctionalAreaId = args.FunctionalAreaId,
                    IsFirstBehaviorUseByResident = args.IsFirstUseOfBehaviorByResident,
                    IsFirstBehaviorUseByVillage = args.IsFirstUseOfBehaviorByVillage, ActualUse = true };
                MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, firstUse);
            }
        }

        public static void OnMealCompleted(Map map, VillageMealEventArgs args)
        {
            if (map == null || args?.Pawn == null) return;
            bool sharedMeal = TryRecordSharedMeal(map, args, out List<string> spouseParticipants, out string householdId);
            FoodPreferability quality = args.Quality ?? FoodPreferability.MealAwful;
            string qualityTag = quality >= FoodPreferability.MealLavish ? "meal-lavish"
                : quality >= FoodPreferability.MealFine ? "meal-fine" : "meal-simple";
            MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, new VillageDialogueTriggerEvent
            {
                EventId = Guid.NewGuid().ToString("N"), VillageId = args.VillageId, ResidentId = args.ResidentId,
                TriggerType = VillageDialogueTriggerType.MealConsumed, SourceSystem = "VLS-002", SourceEventId = args.SessionId,
                CreatedTick = args.Tick, ExpirationTick = args.Tick + 1800, Priority = 20,
                ContextTags = sharedMeal
                    ? new List<string> { "meal", qualityTag, "meal-source:" + args.Source, "spouse-shared-meal" }
                    : new List<string> { "meal", qualityTag, "meal-source:" + args.Source },
                ParticipantResidentIds = spouseParticipants ?? new List<string>(),
                HouseholdId = householdId,
                MealDefName = args.FoodDefName, MealQuality = args.Quality
            });
        }

        private static bool TryRecordSharedMeal(Map map, VillageMealEventArgs args, out List<string> participants, out string householdId)
        {
            participants = new List<string>();
            householdId = null;
            if (!HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(args.Pawn, out CivilianResidentRecord resident)
                || args.DiningCellIndex < 0) return false;
            resident.LastVlsMealCompletedTick = args.Tick;
            resident.LastVlsMealDiningCellIndex = args.DiningCellIndex;
            Pawn spouse = CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId).FirstOrDefault(candidate => candidate != args.Pawn
                && VillageLifestylePreferenceService.IsActualRegisteredSpouse(args.Pawn, candidate, out _, out _));
            if (spouse == null || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(spouse, out CivilianResidentRecord spouseRecord)
                || args.Tick - spouseRecord.LastVlsMealCompletedTick < 0 || args.Tick - spouseRecord.LastVlsMealCompletedTick > 2500
                || spouseRecord.LastVlsMealDiningCellIndex < 0) return false;
            IntVec3 firstCell = map.cellIndices.IndexToCell(args.DiningCellIndex);
            IntVec3 secondCell = map.cellIndices.IndexToCell(spouseRecord.LastVlsMealDiningCellIndex);
            if (!firstCell.InBounds(map) || !secondCell.InBounds(map)
                || !VillageMealService.ShareDiningTable(map, firstCell, secondCell)) return false;
            if (resident.LastVlsSharedMealPartnerId == spouseRecord.ResidentId
                && spouseRecord.LastVlsSharedMealPartnerId == resident.ResidentId
                && Math.Abs(args.Tick - resident.LastVlsSharedMealTick) < 2500) return false;
            resident.LastVlsSharedMealPartnerId = spouseRecord.ResidentId;
            spouseRecord.LastVlsSharedMealPartnerId = resident.ResidentId;
            resident.LastVlsSharedMealTick = spouseRecord.LastVlsSharedMealTick = args.Tick;
            householdId = resident.HouseholdId;
            participants.Add(resident.ResidentId);
            participants.Add(spouseRecord.ResidentId);
            VillageLifestylePreferenceService.RecordHouseholdActivity(args.VillageId, householdId, "SharedMeal", args.Tick);
            return true;
        }

        public static void OnLifeEvent(Map map, VillageLifeEventArgs args)
        {
            if (map == null || args?.Resident == null) return;
            if (args.Kind == VillageLifeEventKind.WeatherShelterEntered)
            {
                MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, new VillageDialogueTriggerEvent
                { EventId = Guid.NewGuid().ToString("N"), VillageId = args.Resident.SettlementId, ResidentId = args.Resident.ResidentId,
                    TriggerType = VillageDialogueTriggerType.ShelterEntered, SourceSystem = "VLS-001",
                    CreatedTick = args.Tick, ExpirationTick = args.Tick + 600, Priority = 15,
                    ContextTags = new List<string> { "shelter", "weather" }, SchedulePhase = args.Phase,
                    WeatherState = VillageLifeWeatherState.SeekIndoorShelter });
                return;
            }
            if (args.Kind != VillageLifeEventKind.ActivityCompleted || args.ActivityType == null
                || (args.ActivityType != "Walking" && args.ActivityType != "Resting" && args.ActivityType != "ReturningHome")
                || args.Pawn?.Spawned != true || !CivilianResidentIdentity.IsInsideOwnSettlement(args.Pawn, args.Pawn.Position)) return;
            CivilianResidentRecord resident = args.Resident;
            resident.LastVlsCompletedLifeActivity = args.ActivityType;
            resident.LastVlsCompletedLifeActivityTick = args.Tick;
            resident.LastVlsCompletedLifeActivityCellIndex = map.cellIndices.CellToIndex(args.Pawn.Position);
            Pawn spouse = CivilianResidentGenerator.GetSpawnedResidents(map, resident.SettlementId).FirstOrDefault(candidate =>
                candidate != args.Pawn && VillageLifestylePreferenceService.IsActualRegisteredSpouse(args.Pawn, candidate, out _, out _)
                && HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(candidate, out CivilianResidentRecord partner)
                && partner.LastVlsCompletedLifeActivity == args.ActivityType
                && args.Tick - partner.LastVlsCompletedLifeActivityTick >= 0
                && args.Tick - partner.LastVlsCompletedLifeActivityTick <= (args.ActivityType == "Walking" ? 2500 : 1200)
                && candidate.Position.DistanceTo(args.Pawn.Position) <= 5
                && (args.ActivityType != "Walking" || CivilianLife.IsInsideActivityArea(candidate,
                    VillageConstructionService.GetProject(map), candidate.Position))
                && (args.ActivityType != "ReturningHome" || partner.AssignedResidentialAreaId == resident.AssignedResidentialAreaId));
            if (spouse == null || !HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(spouse, out CivilianResidentRecord spouseRecord)
                || args.Tick - resident.LastVlsSharedLifeActivityTick < 1200
                || args.Tick - spouseRecord.LastVlsSharedLifeActivityTick < 1200) return;
            resident.LastVlsSharedLifeActivityTick = spouseRecord.LastVlsSharedLifeActivityTick = args.Tick;
            string sharedKind = args.ActivityType == "Walking" ? "SharedWalk"
                : args.ActivityType == "ReturningHome" ? "ReturningHomeTogether" : "SharedRest";
            string tag = args.ActivityType == "Walking" ? "spouse-shared-walk"
                : args.ActivityType == "ReturningHome" ? "spouse-returned-home" : "spouse-shared-rest";
            VillageLifestylePreferenceService.RecordHouseholdActivity(resident.SettlementId, resident.HouseholdId, sharedKind, args.Tick);
            MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, new VillageDialogueTriggerEvent
            { EventId = Guid.NewGuid().ToString("N"), VillageId = resident.SettlementId, ResidentId = resident.ResidentId,
                HouseholdId = resident.HouseholdId, TriggerType = VillageDialogueTriggerType.HouseholdInteraction,
                SourceSystem = "VLS-010", SourceEventId = args.ActivityType + ":" + args.Tick, CreatedTick = args.Tick,
                ExpirationTick = args.Tick + 1500, Priority = 22, ContextTags = new List<string> { "spouse-shared-activity", tag },
                ActivityType = args.ActivityType, ParticipantResidentIds = new List<string> { resident.ResidentId, spouseRecord.ResidentId }, ActualUse = true });
        }

        public static void OnFuelEvent(Map map, VillageFuelEventArgs args)
        {
            if (map == null || args == null || args.Kind != VillageFuelEventKind.VillageResidentCompletedRefueling) return;
            MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, new VillageDialogueTriggerEvent
            { EventId = Guid.NewGuid().ToString("N"), VillageId = args.VillageId, ResidentId = args.ResidentId,
                TriggerType = VillageDialogueTriggerType.MaintenanceCompleted, SourceSystem = "VLS-003",
                SourceEventId = args.EventTick + ":" + args.FacilityThingId, CreatedTick = args.EventTick,
                ExpirationTick = args.EventTick + 900, Priority = 20,
                ContextTags = new List<string> { "maintenance", "refueling", "fuel-added" },
                FacilityThingId = args.FacilityThingId, FacilityDefName = args.FacilityDefName,
                FunctionalAreaId = args.FunctionalAreaId, ActualUse = args.FuelAdded > 0f });
        }

        public static void OnMaintenanceEvent(Map map, VillageMaintenanceEventArgs args)
        {
            if (map == null || args == null) return;
            bool care = args.Kind == VillageMaintenanceEventKind.VillageResidentCompletedNursing;
            bool visit = args.Kind == VillageMaintenanceEventKind.VillageResidentVisitedPatient;
            bool recovered = args.Kind == VillageMaintenanceEventKind.VillageResidentRecovered;
            bool completed = care || visit || recovered || args.Kind == VillageMaintenanceEventKind.VillageResidentCompletedCleaning
                || args.Kind == VillageMaintenanceEventKind.VillageResidentCompletedRepair;
            string residentId = care ? args.CaregiverResidentId : recovered ? args.PatientResidentId : args.ResidentId;
            if (!completed || residentId.NullOrEmpty()) return;
            var contextTags = new List<string> { care || recovered ? "medical" : "maintenance",
                recovered ? "recovered" : care ? "care-completed" : args.Kind.ToString() };
            if (care && args.IsSpouseCare) contextTags.Add("spouse-care");
            bool spouseVisit = false;
            if (visit && !args.PatientResidentId.NullOrEmpty())
            {
                Pawn visitor = CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId).FirstOrDefault(pawn =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                    && record.ResidentId == args.ResidentId);
                Pawn patient = CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId).FirstOrDefault(pawn =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                    && record.ResidentId == args.PatientResidentId);
                if (VillageLifestylePreferenceService.IsActualRegisteredSpouse(visitor, patient,
                    out CivilianResidentRecord visitorRecord, out _))
                {
                    spouseVisit = true;
                    contextTags.Add("spouse-visit");
                    VillageLifestylePreferenceService.RecordHouseholdActivity(args.VillageId, visitorRecord.HouseholdId,
                        "SpouseVisit", args.EventTick);
                }
            }
            if (care && args.IsSpouseCare)
            {
                Pawn caregiver = CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId).FirstOrDefault(pawn =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                    && record.ResidentId == args.CaregiverResidentId);
                Pawn patient = CivilianResidentGenerator.GetSpawnedResidents(map, args.VillageId).FirstOrDefault(pawn =>
                    HistoricalVillageSocialPolicyService.IsRegisteredHistoricalVillager(pawn, out CivilianResidentRecord record)
                    && record.ResidentId == args.PatientResidentId);
                if (VillageLifestylePreferenceService.IsActualRegisteredSpouse(caregiver, patient,
                    out CivilianResidentRecord caregiverRecord, out _))
                    VillageLifestylePreferenceService.RecordHouseholdActivity(args.VillageId, caregiverRecord.HouseholdId, "SpouseCare", args.EventTick);
            }
            MapComponent_VillageAmbientDialogueScheduler.QueueFor(map, new VillageDialogueTriggerEvent
            { EventId = Guid.NewGuid().ToString("N"), VillageId = args.VillageId, ResidentId = residentId,
                TriggerType = care || recovered ? VillageDialogueTriggerType.MedicalCareCompleted
                    : spouseVisit ? VillageDialogueTriggerType.HouseholdInteraction : VillageDialogueTriggerType.MaintenanceCompleted,
                SourceSystem = "VLS-004", SourceEventId = args.EventTick + ":" + args.Kind, CreatedTick = args.EventTick,
                ExpirationTick = args.EventTick + 1200, Priority = care ? 25 : 15,
                ContextTags = contextTags,
                ParticipantResidentIds = care ? new List<string> { args.CaregiverResidentId, args.PatientResidentId }
                    .Where(id => !id.NullOrEmpty()).Distinct().ToList()
                    : spouseVisit ? new List<string> { args.ResidentId, args.PatientResidentId }
                        .Where(id => !id.NullOrEmpty()).Distinct().ToList() : new List<string>(),
                FacilityThingId = args.FacilityThingId, FacilityDefName = args.FacilityDefName,
                FunctionalAreaId = args.FunctionalAreaId, ActualUse = true });
        }
    }

    [StaticConstructorOnStartup]
    internal static class VillageAmbientDialogueEventBridge
    {
        static VillageAmbientDialogueEventBridge()
        {
            VillageMealService.MealCompleted += OnMeal;
            VillageLifeBehaviorRegistry.EventRaised += OnLife;
            VillageFuelMaintenanceService.FuelEventRaised += OnFuel;
            VillageMaintenanceService.EventRaised += OnMaintenance;
        }
        private static void OnMeal(object sender, VillageMealEventArgs args) =>
            VillageAmbientDialogueService.OnMealCompleted(args?.Pawn?.Map, args);
        private static void OnLife(object sender, VillageLifeEventArgs args) =>
            VillageAmbientDialogueService.OnLifeEvent(args?.Pawn?.Map, args);
        private static void OnFuel(object sender, VillageFuelEventArgs args)
        {
            Map map = Find.Maps.FirstOrDefault(item => VillageConstructionService.GetProject(item)?.VillageId == args?.VillageId);
            VillageAmbientDialogueService.OnFuelEvent(map, args);
        }
        private static void OnMaintenance(object sender, VillageMaintenanceEventArgs args)
        {
            Map map = Find.Maps.FirstOrDefault(item => VillageConstructionService.GetProject(item)?.VillageId == args?.VillageId);
            VillageAmbientDialogueService.OnMaintenanceEvent(map, args);
        }
    }

    internal static class VillageAmbientDialogueDebugActions
    {
        [DebugAction("VLS", "Inspect village dialogue", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectVillageDialogue() => Find.CurrentMap?.GetComponent<MapComponent_VillageAmbientDialogueScheduler>()?.DebugSummary();

        [DebugAction("VLS", "Inspect resident dialogue context", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectResidentDialogueContext()
        {
            if (Find.Selector?.SingleSelectedThing is Pawn pawn)
                Find.CurrentMap?.GetComponent<MapComponent_VillageAmbientDialogueScheduler>()?.DebugResident(pawn);
            else Log.Message("Select a village resident.");
        }

        [DebugAction("VLS", "Inspect dialogue sessions", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectDialogueSessions() => Find.CurrentMap?.GetComponent<MapComponent_VillageAmbientDialogueScheduler>()?.DebugSession();

        [DebugAction("VLS", "Validate village dialogue Defs", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ValidateDialogueDefs()
        {
            int errors = 0;
            foreach (VillageDialogueDef def in DefDatabase<VillageDialogueDef>.AllDefsListForReading)
                foreach (string error in def.ConfigErrors()) { errors++; Log.Error("[RimHistory][VLS-007] " + def.defName + ": " + error); }
                        string[] migratedBasicNames = { "RH_VillageDialogue_HallRest_001", "RH_VillageDialogue_Morning_001",
                "RH_VillageDialogue_EveningGathering_001", "RH_VillageDialogue_SimpleMeal_001", "RH_VillageDialogue_FineMeal_001",
                "RH_VillageDialogue_LavishMeal_001", "RH_VillageDialogue_RainShelter_001", "RH_VillageDialogue_Refuel_001",
                "RH_VillageDialogue_Chess_001", "RH_VillageDialogue_Sleep_001", "RH_VillageDialogue_CoupleCare_001",
                "RH_VillageDialogue_Cleaning_001", "RH_VillageDialogue_Repair_001", "RH_VillageDialogue_ThreePersonGathering_001" };
            var basicDefs = DefDatabase<VillageDialogueDef>.AllDefsListForReading.Where(def =>
                def.defName.StartsWith("RH_VD_Basic_", StringComparison.Ordinal) || migratedBasicNames.Contains(def.defName)).ToList();
            int duplicateLines = basicDefs.SelectMany(def => def.lines ?? new List<VillageDialogueLine>())
                .Select(line => line.fallbackText?.Trim()).Where(text => !text.NullOrEmpty())
                .GroupBy(text => text, StringComparer.OrdinalIgnoreCase).Count(group => group.Count() > 1);
            Log.Message("[RimHistory][VLS-008] Basic dialogue Defs=" + basicDefs.Count + " (target 300), exact duplicate fallback lines=" + duplicateLines + ".");
            foreach (string category in new[] { "Routine", "Neighbor", "Meal", "Weather", "Housing", "Recreation", "Maintenance", "Health", "Household" })
            {
                int count = basicDefs.Count(def => def.defName.StartsWith("RH_VD_Basic_" + category + "_", StringComparison.Ordinal));
                count += category == "Routine" ? 3 : category == "Neighbor" ? 1 : category == "Meal" ? 3
                    : category == "Weather" ? 1 : category == "Housing" ? 1 : category == "Recreation" ? 1
                    : category == "Maintenance" ? 3 : category == "Health" ? 1 : 0;
                Log.Message("[RimHistory][VLS-008] " + category + "=" + count + ".");
            }
            string[] migratedExtendedNames = { "RH_VillageDialogue_Plant_001", "RH_VillageDialogue_Art_001",
                "RH_VillageDialogue_Reading_001", "RH_VillageDialogue_FirstTelevision_001",
                "RH_VillageDialogue_Television_001", "RH_VillageDialogue_Music_001" };
            List<VillageDialogueDef> extendedDefs = DefDatabase<VillageDialogueDef>.AllDefsListForReading
                .Where(def => def.defName.StartsWith("RH_VLS009_", StringComparison.Ordinal)
                    || migratedExtendedNames.Contains(def.defName)).ToList();
            int extendedDuplicates = extendedDefs.SelectMany(def => def.lines ?? new List<VillageDialogueLine>())
                .Select(line => line.fallbackText?.Trim()).Where(text => !text.NullOrEmpty())
                .GroupBy(text => text, StringComparer.OrdinalIgnoreCase).Count(group => group.Count() > 1);
            Log.Message("[RimHistory][VLS-009] Extended facility dialogue Defs=" + extendedDefs.Count
                + " (target 280), duplicate fallback lines=" + extendedDuplicates + ".");
            Log.Message("[RimHistory][VLS-007] Validated " + DefDatabase<VillageDialogueDef>.AllDefsListForReading.Count
                + " dialogue Defs. Errors=" + errors + ".");
        }

        [DebugAction("VLS", "Test dialogue - ValidateOnly", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void TestDialogueValidateOnly() => SelectTestDialogue(playIfValid: false);

        [DebugAction("VLS", "Test dialogue - PlayIfValid", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void TestDialoguePlayIfValid() => SelectTestDialogue(playIfValid: true);

        private static void SelectTestDialogue(bool playIfValid)
        {
            if (!(Find.Selector?.SingleSelectedThing is Pawn pawn))
            { Log.Message("Select a village resident before testing a dialogue."); return; }
            List<FloatMenuOption> options = DefDatabase<VillageDialogueDef>.AllDefsListForReading
                .OrderBy(def => def.defName).Select(def => new FloatMenuOption(def.defName,
                    () => Find.CurrentMap?.GetComponent<MapComponent_VillageAmbientDialogueScheduler>()
                        ?.DebugTestDialogue(pawn, def, playIfValid))).ToList();
            if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}


