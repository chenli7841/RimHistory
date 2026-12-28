using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    public enum HistoricalBurialRank { Commander, FeudalLord, Royal }
    public enum HistoricalCeremonialBurialState { Available, AwaitingPlanPlacement, UnderConstruction, AwaitingBurial, Completed, Closed, Unavailable }

    public sealed class HistoricalCeremonialBurialProfileDef : Def
    {
        public HistoricalBurialRank burialRank;
        public HistoricalBuildingPlanDef buildingPlan;
        public int totalReputationReward;
        public int basicBurialReputation = 2;
        public bool allowBasicBurialFirst = true;
        public bool allowRelocation = true;
        public bool retainBattlefieldMap = true;
        public bool requireCeremony;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (buildingPlan == null) yield return "A ceremonial burial profile requires a HistoricalBuildingPlanDef.";
            if (totalReputationReward < 0 || basicBurialReputation < 0) yield return "Burial reputation values cannot be negative.";
        }
    }

    public sealed class HistoricalCeremonialBurialDef : Def
    {
        public string historicalCharacterId;
        public HistoricalCeremonialBurialProfileDef profile;
        public string taskTitle;
        public string taskDescription;
        public HistoricalBuildingPlanDef buildingPlanOverride;
        public int reputationRewardOverride = -1;
        public string achievementDefName;
        public string futureCeremonyDefName;
        public string detailTemplateId;

        public HistoricalBuildingPlanDef Plan => buildingPlanOverride ?? profile?.buildingPlan;
        public int TotalReward => reputationRewardOverride >= 0 ? reputationRewardOverride : profile?.totalReputationReward ?? 0;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (historicalCharacterId.NullOrEmpty()) yield return "historicalCharacterId is required.";
            else if (!DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.Any(character => character.uniqueId == historicalCharacterId))
                yield return "Unknown HistoricalCharacterDef uniqueId " + historicalCharacterId + ".";
            if (profile == null) yield return "A ceremonial burial profile is required.";
            if (Plan == null) yield return "A ceremonial burial plan or profile plan is required.";
            if (taskTitle.NullOrEmpty()) yield return "taskTitle is required.";
            HistoricalCharacterDef character = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                .FirstOrDefault(item => item.uniqueId == historicalCharacterId);
            if (character != null && profile != null && character.burialProfileId != profile.defName)
                yield return "HistoricalCharacterDef " + character.defName + " burialProfileId must match " + profile.defName + ".";
        }
    }

    public sealed class HistoricalCeremonialBurialTask : IExposable
    {
        public string taskId;
        public string defName;
        public string eventId;
        public string historicalCharacterId;
        public string characterNameSnapshot;
        public string eventLabelSnapshot;
        public string originalHistoricalStateId;
        public string battleInstanceId;
        public string planInstanceId;
        public string unavailableReason;
        public int tileId = -1;
        public int historicalYear;
        public int createdTick = -1;
        public int completedTick = -1;
        public HistoricalCeremonialBurialState state = HistoricalCeremonialBurialState.Available;
        public bool basicBurialContributionRecorded;
        public bool rewardSettled;
        public bool completionLetterSent;
        public bool achievementGranted;
        public bool debugTask;
        public bool hasEverCompleted;
        public Pawn targetPawn;
        public Corpse targetCorpse;
        public Pawn burialContributor;

        public void ExposeData()
        {
            Scribe_Values.Look(ref taskId, "taskId"); Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref eventId, "eventId"); Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref characterNameSnapshot, "characterNameSnapshot"); Scribe_Values.Look(ref eventLabelSnapshot, "eventLabelSnapshot");
            Scribe_Values.Look(ref originalHistoricalStateId, "originalHistoricalStateId"); Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref planInstanceId, "planInstanceId"); Scribe_Values.Look(ref tileId, "tileId", -1);
            Scribe_Values.Look(ref unavailableReason, "unavailableReason");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0); Scribe_Values.Look(ref createdTick, "createdTick", -1);
            Scribe_Values.Look(ref completedTick, "completedTick", -1); Scribe_Values.Look(ref state, "state", HistoricalCeremonialBurialState.Available);
            Scribe_Values.Look(ref basicBurialContributionRecorded, "basicBurialContributionRecorded");
            Scribe_Values.Look(ref rewardSettled, "rewardSettled"); Scribe_Values.Look(ref completionLetterSent, "completionLetterSent");
            Scribe_Values.Look(ref achievementGranted, "achievementGranted"); Scribe_Values.Look(ref debugTask, "debugTask");
            Scribe_Values.Look(ref hasEverCompleted, "hasEverCompleted");
            Scribe_References.Look(ref targetPawn, "targetPawn"); Scribe_References.Look(ref targetCorpse, "targetCorpse");
            Scribe_References.Look(ref burialContributor, "burialContributor");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && targetCorpse == null && targetPawn?.Corpse != null)
                targetCorpse = targetPawn.Corpse;
        }
    }

    public sealed class HistoricalCeremonialBurialRecord : IExposable
    {
        public string recordId;
        public string historicalCharacterId;
        public string historicalCharacterNameSnapshot;
        public string historicalTitleSnapshot;
        public string historicalCountrySnapshot;
        public string historicalEventId;
        public string battleInstanceId;
        public int historicalYear;
        public int historicalDeathYear;
        public string originalHistoricalStateId;
        public HistoricalBurialRank burialRank;
        public string profileDefName;
        public string buildingPlanDefName;
        public string buildingPlanInstanceId;
        public int worldTileId = -1;
        public int completedGameTick = -1;
        public int reputationAwarded;
        public string achievementDefName;
        public bool ceremonyPerformed;
        public bool eligibleForReward;
        public string mainSarcophagusQuality;
        public string mainSarcophagusStuff;
        public string mainSarcophagusStuffDefName;
        public string burialExecutorId;
        public string burialExecutorNameSnapshot;
        public int burialHistoricalYear;
        public bool formalBurialCompleted;
        public bool debugBurial;

        public void ExposeData()
        {
            Scribe_Values.Look(ref recordId, "recordId"); Scribe_Values.Look(ref historicalCharacterId, "historicalCharacterId");
            Scribe_Values.Look(ref historicalCharacterNameSnapshot, "historicalCharacterNameSnapshot");
            Scribe_Values.Look(ref historicalTitleSnapshot, "historicalTitleSnapshot");
            Scribe_Values.Look(ref historicalCountrySnapshot, "historicalCountrySnapshot");
            Scribe_Values.Look(ref historicalEventId, "historicalEventId"); Scribe_Values.Look(ref battleInstanceId, "battleInstanceId");
            Scribe_Values.Look(ref historicalYear, "historicalYear", 0); Scribe_Values.Look(ref originalHistoricalStateId, "originalHistoricalStateId");
            Scribe_Values.Look(ref historicalDeathYear, "historicalDeathYear", 0);
            Scribe_Values.Look(ref burialRank, "burialRank"); Scribe_Values.Look(ref profileDefName, "profileDefName");
            Scribe_Values.Look(ref buildingPlanDefName, "buildingPlanDefName"); Scribe_Values.Look(ref buildingPlanInstanceId, "buildingPlanInstanceId");
            Scribe_Values.Look(ref worldTileId, "worldTileId", -1); Scribe_Values.Look(ref completedGameTick, "completedGameTick", -1);
            Scribe_Values.Look(ref reputationAwarded, "reputationAwarded", 0); Scribe_Values.Look(ref achievementDefName, "achievementDefName");
            Scribe_Values.Look(ref ceremonyPerformed, "ceremonyPerformed"); Scribe_Values.Look(ref mainSarcophagusQuality, "mainSarcophagusQuality");
            Scribe_Values.Look(ref eligibleForReward, "eligibleForReward");
            Scribe_Values.Look(ref mainSarcophagusStuff, "mainSarcophagusStuff");
            Scribe_Values.Look(ref mainSarcophagusStuffDefName, "mainSarcophagusStuffDefName");
            Scribe_Values.Look(ref burialExecutorId, "burialExecutorId");
            Scribe_Values.Look(ref burialExecutorNameSnapshot, "burialExecutorNameSnapshot");
            Scribe_Values.Look(ref burialHistoricalYear, "burialHistoricalYear", 0);
            Scribe_Values.Look(ref formalBurialCompleted, "formalBurialCompleted", false);
            Scribe_Values.Look(ref debugBurial, "debugBurial", false);
        }
    }

    public sealed class WorldComponent_HistoricalCeremonialBurials : WorldComponent
    {
        public List<HistoricalCeremonialBurialRecord> records = new List<HistoricalCeremonialBurialRecord>();
        private int lastTick;
        public static WorldComponent_HistoricalCeremonialBurials Current => Find.World?.GetComponent<WorldComponent_HistoricalCeremonialBurials>();
        public WorldComponent_HistoricalCeremonialBurials(World world) : base(world) { }
        public override void ExposeData()
        {
            base.ExposeData(); Scribe_Collections.Look(ref records, "historicalCeremonialBurialRecords", LookMode.Deep);
            Scribe_Values.Look(ref lastTick, "historicalCeremonialBurialLastTick");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) records = records?.Where(item => item != null && !item.historicalCharacterId.NullOrEmpty()).GroupBy(item => item.historicalCharacterId).Select(group => group.First()).ToList() ?? new List<HistoricalCeremonialBurialRecord>();
        }
        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - lastTick < 600) return;
            lastTick = now;
            HistoricalCeremonialBurialService.Tick(HistoricalEventManager.Current);
        }
    }

    public static class HistoricalCeremonialBurialService
    {
        public static bool ShouldRetainMap(int tileId)
        {
            return (HistoricalEventManager.Current?.AllInstances ?? new List<HistoricalEventInstance>())
                .SelectMany(instance => instance?.ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>())
                .Any(task => task != null && task.tileId == tileId
                    && (task.state == HistoricalCeremonialBurialState.AwaitingPlanPlacement
                        || task.state == HistoricalCeremonialBurialState.UnderConstruction
                        || task.state == HistoricalCeremonialBurialState.AwaitingBurial)
                    && DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(task.defName)?.profile?.retainBattlefieldMap == true);
        }

        public static void Tick(HistoricalEventManager manager)
        {
            if (manager == null) return;
            foreach (HistoricalEventInstance instance in manager.AllInstances)
            {
                if (instance == null) continue;
                if (instance.state == HistoricalEventState.Completed) DiscoverTasks(instance);
                foreach (HistoricalCeremonialBurialTask task in instance.ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>())
                    TickTask(instance, task);
            }
        }

        private static void DiscoverTasks(HistoricalEventInstance instance)
        {
            if (instance.executionMode != HistoricalExecutionMode.LiveSimulation) return;
            foreach (HistoricalBattleParticipantRecord participant in instance.historicalBattleParticipants ?? new List<HistoricalBattleParticipantRecord>())
            {
                if (participant == null || !participant.hasDied || participant.pawn?.Dead != true || participant.pawn.Corpse == null
                    || !participant.eligibleForCeremonialBurial || participant.historicalCharacterId.NullOrEmpty()) continue;
                HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.historicalCharacterId == participant.historicalCharacterId);
                if (def == null || def.profile == null || def.Plan == null) continue;
                if (instance.ceremonialBurials.Any(item => item?.historicalCharacterId == participant.historicalCharacterId)) continue;
                if (WorldComponent_HistoricalCeremonialBurials.Current?.records.Any(item => item.historicalCharacterId == participant.historicalCharacterId) == true) continue;
                HistoricalCharacterDef character = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                    .FirstOrDefault(item => item.uniqueId == participant.historicalCharacterId);
                instance.ceremonialBurials.Add(new HistoricalCeremonialBurialTask
                {
                    taskId = "CeremonialBurial:" + participant.historicalCharacterId,
                    defName = def.defName, eventId = instance.eventId, historicalCharacterId = participant.historicalCharacterId,
                    characterNameSnapshot = participant.historicalDisplayName.NullOrEmpty() ? character?.displayName ?? participant.pawn.LabelShortCap : participant.historicalDisplayName,
                    eventLabelSnapshot = instance.Definition?.label, originalHistoricalStateId = participant.originalHistoricalStateId,
                    battleInstanceId = instance.eventId + ":" + instance.targetTileId, tileId = instance.targetTileId,
                    historicalYear = HistoricalCalendar.YearBceAt(instance.scheduledTick), createdTick = Find.TickManager?.TicksAbs ?? -1,
                    state = HistoricalCeremonialBurialState.Available, targetPawn = participant.pawn, targetCorpse = participant.pawn.Corpse
                });
                if (participant.hasCompletedBurial && !participant.firstBurialContributorId.NullOrEmpty())
                    WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalPersonBurial(instance, participant,
                        def.profile.basicBurialReputation, "CeremonialBurial:" + participant.historicalCharacterId);
            }
        }

        public static bool Accept(string taskId)
        {
            HistoricalCeremonialBurialTask task = FindTask(taskId);
            if (task == null || task.state != HistoricalCeremonialBurialState.Available || task.targetCorpse == null) return false;
            task.state = HistoricalCeremonialBurialState.AwaitingPlanPlacement;
            EnsurePlan(task);
            return true;
        }

        private static void EnsurePlan(HistoricalCeremonialBurialTask task)
        {
            if (task == null) return;
            Map map = Find.Maps?.FirstOrDefault(item => item?.Tile.Valid == true && (int)item.Tile == task.tileId);
            HistoricalBuildingPlanInstance oldPlan = task.planInstanceId.NullOrEmpty() ? null : HistoricalBuildingPlanService.Get(task.planInstanceId);
            if (oldPlan != null && (map == null || oldPlan.mapUniqueId == map.uniqueID)
                && oldPlan.state != HistoricalBuildingPlanState.Cancelled && oldPlan.state != HistoricalBuildingPlanState.Unavailable) return;
            if (oldPlan != null && map == null) return;
            if (oldPlan != null) HistoricalBuildingPlanService.CancelPlan(oldPlan.instanceId);
            task.planInstanceId = null;
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(task.defName);
            if (map == null || def?.Plan == null) return;
            HistoricalBuildingPlanInstance plan = HistoricalBuildingPlanService.CreatePlan(def.Plan, map, task.taskId, task.eventId);
            if (plan != null) task.planInstanceId = plan.instanceId;
        }

        public static bool BeginPlanPlacement(string taskId)
        {
            HistoricalCeremonialBurialTask task = FindTask(taskId);
            if (task == null || task.state is HistoricalCeremonialBurialState.Available or HistoricalCeremonialBurialState.Closed
                or HistoricalCeremonialBurialState.Completed or HistoricalCeremonialBurialState.Unavailable) return false;
            EnsurePlan(task);
            if (task.planInstanceId.NullOrEmpty()) return false;
            return HistoricalBuildingPlanService.BeginPlacement(task.planInstanceId);
        }

        public static bool PlaceMissingBlueprints(string taskId)
        {
            HistoricalCeremonialBurialTask task = FindTask(taskId);
            return task != null && !task.planInstanceId.NullOrEmpty() && HistoricalBuildingPlanService.PlaceMissingBlueprints(task.planInstanceId);
        }

        public static void Close(string taskId)
        {
            HistoricalCeremonialBurialTask task = FindTask(taskId);
            if (task == null || task.state == HistoricalCeremonialBurialState.Completed) return;
            task.state = HistoricalCeremonialBurialState.Closed;
        }

        public static bool Reopen(string taskId)
        {
            HistoricalCeremonialBurialTask task = FindTask(taskId);
            if (task == null || task.state != HistoricalCeremonialBurialState.Closed || task.targetCorpse == null) return false;
            task.state = HistoricalCeremonialBurialState.AwaitingPlanPlacement;
            return true;
        }

        public static void NotifyBasicBurial(HistoricalEventInstance instance, HistoricalBattleParticipantRecord participant,
            Corpse corpse, Pawn hauler, Building_CorpseCasket container)
        {
            if (instance == null || participant == null || corpse == null || hauler?.IsColonist != true || hauler.Faction?.IsPlayer != true
                || participant.historicalCharacterId.NullOrEmpty() || !participant.eligibleForCeremonialBurial) return;
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.AllDefsListForReading.FirstOrDefault(item => item.historicalCharacterId == participant.historicalCharacterId);
            if (def?.profile == null || !def.profile.allowBasicBurialFirst) return;
            HistoricalCeremonialBurialTask task = FindTask("CeremonialBurial:" + participant.historicalCharacterId);
            if (task != null)
            {
                task.targetCorpse = corpse;
                if (container is Building_Sarcophagus sarcophagus && MainSarcophagus(task) == sarcophagus)
                    task.burialContributor = hauler;
            }
            WorldComponent_HumanitarianLegacy.Current?.RegisterHistoricalPersonBurial(instance, participant, def.profile.basicBurialReputation, task?.taskId ?? ("BasicBurial:" + participant.historicalCharacterId));
        }

        public static HistoricalCeremonialBurialTask FindTask(string taskId) => HistoricalEventManager.Current?.AllInstances
            .SelectMany(instance => instance?.ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>())
            .FirstOrDefault(task => task?.taskId == taskId);

        public static HistoricalCeremonialBurialRecord RecordFor(string historicalCharacterId) =>
            WorldComponent_HistoricalCeremonialBurials.Current?.records.FirstOrDefault(record => record.historicalCharacterId == historicalCharacterId);

        public static List<HistoricalCeremonialBurialTask> TasksFor(HistoricalEventInstance instance) =>
            instance?.ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>();

        public static Building_Sarcophagus MainSarcophagus(HistoricalCeremonialBurialTask task)
        {
            if (task == null || task.planInstanceId.NullOrEmpty()) return null;
            return HistoricalBuildingPlanService.FindBuildingByRole(task.planInstanceId, "MainSarcophagus") as Building_Sarcophagus;
        }

        private static void TickTask(HistoricalEventInstance instance, HistoricalCeremonialBurialTask task)
        {
            if (task == null || task.state is HistoricalCeremonialBurialState.Completed or HistoricalCeremonialBurialState.Unavailable) return;
            if (task.targetCorpse == null || task.targetCorpse.Destroyed)
            {
                task.state = HistoricalCeremonialBurialState.Unavailable;
                task.unavailableReason = "真实历史人物遗体已经永久丢失，系统不会生成替代遗体。";
                Log.Warning("[RimHistory] Ceremonial burial " + task.taskId + " is unavailable because its real corpse no longer exists.");
                return;
            }
            if (task.state is HistoricalCeremonialBurialState.Available or HistoricalCeremonialBurialState.Closed) return;
            EnsurePlan(task);
            if (task.planInstanceId.NullOrEmpty()) return;
            HistoricalBuildingPlanProgress progress = HistoricalBuildingPlanService.GetProgress(task.planInstanceId);
            if (!progress.currentlyComplete) { task.state = HistoricalCeremonialBurialState.UnderConstruction; return; }
            task.state = HistoricalCeremonialBurialState.AwaitingBurial;
            Building_Sarcophagus casket = MainSarcophagus(task);
            if (casket == null || !casket.Spawned || casket.Corpse != task.targetCorpse) return;
            Complete(instance, task, casket);
        }

        private static void Complete(HistoricalEventInstance instance, HistoricalCeremonialBurialTask task, Building_Sarcophagus casket)
        {
            if (task.rewardSettled) return;
            HistoricalCeremonialBurialDef def = DefDatabase<HistoricalCeremonialBurialDef>.GetNamedSilentFail(task.defName);
            HistoricalCeremonialBurialProfileDef profile = def?.profile;
            if (def == null || profile == null) return;
            HistoricalBurialRank rank = profile.burialRank;
            HistoricalCharacterDef historicalCharacter = DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                .FirstOrDefault(character => character.uniqueId == task.historicalCharacterId);
            HistoricalBuildingPlanDef planDef = def.Plan;
            int award = WorldComponent_HumanitarianLegacy.Current?.RegisterCeremonialBurial(instance, task, def, rank, def.TotalReward) ?? 0;
            bool rewardEligible = HistoricalReliefUtility.ParticipantFor(task.targetPawn)?.playerResponsibleForDeath != true;
            task.rewardSettled = true; task.hasEverCompleted = true; task.completedTick = Find.TickManager?.TicksAbs ?? -1;
            task.state = HistoricalCeremonialBurialState.Completed;
            if (instance.finalReport != null && instance.finalReport.finalizedTick >= 0
                && task.completedTick > instance.finalReport.finalizedTick)
                HistoricalReportUpdateService.Record(instance, "ceremonial-burial:" + task.taskId,
                    "ceremonial:" + task.taskId, "历史人物礼葬完成",
                    task.characterNameSnapshot + " 已按礼制安葬。", task.completedTick);
            HistoricalCeremonialBurialRecord record = new HistoricalCeremonialBurialRecord
            {
                recordId = task.taskId, historicalCharacterId = task.historicalCharacterId,
                historicalCharacterNameSnapshot = task.characterNameSnapshot,
                historicalTitleSnapshot = historicalCharacter?.historicalTitle,
                historicalCountrySnapshot = task.originalHistoricalStateId,
                historicalEventId = task.eventId,
                battleInstanceId = task.battleInstanceId, historicalYear = task.historicalYear,
                historicalDeathYear = historicalCharacter?.historicalDeathYear ?? task.historicalYear,
                originalHistoricalStateId = task.originalHistoricalStateId, burialRank = rank,
                profileDefName = profile.defName, buildingPlanDefName = planDef?.defName, buildingPlanInstanceId = task.planInstanceId,
                worldTileId = task.tileId, completedGameTick = task.completedTick,
                reputationAwarded = WorldComponent_HumanitarianLegacy.Current?.HistoricalPersonBurialReputation(task.historicalCharacterId) ?? award,
                achievementDefName = def.achievementDefName, ceremonyPerformed = false, eligibleForReward = rewardEligible,
                mainSarcophagusQuality = casket.TryGetComp<CompQuality>()?.Quality.ToString(), mainSarcophagusStuff = casket.Stuff?.LabelCap,
                mainSarcophagusStuffDefName = casket.Stuff?.defName,
                burialExecutorId = task.burialContributor?.GetUniqueLoadID(), burialExecutorNameSnapshot = task.burialContributor?.LabelShortCap,
                burialHistoricalYear = HistoricalCalendar.YearBceAt(task.completedTick), formalBurialCompleted = true, debugBurial = task.debugTask
            };
            WorldComponent_HistoricalCeremonialBurials.Current?.records.Add(record);
            if (!task.debugTask)
                HistoricalMemorialLandmarkService.RegisterCompletedBurial(record,
                    HistoricalMemorialLandmarkService.SnapshotForCompletedBurial(record), task.burialContributor);
            if (rewardEligible && !def.achievementDefName.NullOrEmpty())
                WorldComponent_HumanitarianLegacy.Current?.UnlockCeremonialAchievement(def.achievementDefName, task.taskId, instance.eventId, task.historicalYear);
            CompleteCombination(instance);
            if (rewardEligible) GiveCeremonialThought(task, rank);
            if (!task.completionLetterSent)
            {
                task.completionLetterSent = true;
                if (!task.debugTask) SendCompletionLetter(task, def, award);
            }
        }

        private static void CompleteCombination(HistoricalEventInstance instance)
        {
            List<HistoricalCeremonialBurialRecord> lishan = WorldComponent_HistoricalCeremonialBurials.Current?.records
                .Where(record => record.historicalEventId == "HE_LishanBattle" && (record.historicalCharacterId == "historical.you.wang"
                    || record.historicalCharacterId == "historical.zheng.huan") && record.eligibleForReward).ToList() ?? new List<HistoricalCeremonialBurialRecord>();
            if (lishan.Count < 2) return;
            WorldComponent_HumanitarianLegacy.Current?.RegisterCeremonialCombination(instance, "CeremonialBurialCombination:LishanRoyalAndZheng", 40);
            WorldComponent_HumanitarianLegacy.Current?.UnlockCeremonialAchievement("HRS_Ceremonial_LishanFinalSong",
                "CeremonialBurialCombination:LishanRoyalAndZheng", instance.eventId, HistoricalCalendar.YearBceAt(instance.scheduledTick));
        }

        private static void GiveCeremonialThought(HistoricalCeremonialBurialTask task, HistoricalBurialRank rank)
        {
            Pawn pawn = task?.burialContributor;
            if (pawn?.needs?.mood?.thoughts?.memories == null || !pawn.IsColonist) return;
            List<Thought_Memory> existing = pawn.needs.mood.thoughts.memories.Memories
                .Where(memory => memory?.def?.defName != null && memory.def.defName.StartsWith("HRS_Ceremonial_", StringComparison.Ordinal)).ToList();
            int oldRank = existing.Select(memory => memory.def.defName == "HRS_Ceremonial_RoyalMood" ? 3
                : memory.def.defName == "HRS_Ceremonial_FeudalLordMood" ? 2 : 1).DefaultIfEmpty(0).Max();
            if (oldRank >= (int)rank + 1) return;
            foreach (Thought_Memory memory in existing) pawn.needs.mood.thoughts.memories.RemoveMemory(memory);
            string thoughtName = rank == HistoricalBurialRank.Royal ? "HRS_Ceremonial_RoyalMood"
                : rank == HistoricalBurialRank.FeudalLord ? "HRS_Ceremonial_FeudalLordMood" : "HRS_Ceremonial_CommanderMood";
            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtName);
            if (thought != null) pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
        }

        private static void SendCompletionLetter(HistoricalCeremonialBurialTask task, HistoricalCeremonialBurialDef def, int award)
        {
            Find.LetterStack?.ReceiveLetter(def.taskTitle ?? task.characterNameSnapshot,
                task.characterNameSnapshot + "的遗体已经被安葬于为其修建的陵寝之中。\n\n西周已经覆灭，历史仍将继续。\n\n你们给予了逝者最后的安息。\n\n本次礼葬贡献 " + award + "。",
                LetterDefOf.PositiveEvent, (LookTargets)null);
        }

        public static string StateLabel(HistoricalCeremonialBurialState state) => state switch
        {
            HistoricalCeremonialBurialState.Available => "可选礼葬",
            HistoricalCeremonialBurialState.AwaitingPlanPlacement => "等待放置陵寝图纸",
            HistoricalCeremonialBurialState.UnderConstruction => "陵寝施工中",
            HistoricalCeremonialBurialState.AwaitingBurial => "等待正式安葬",
            HistoricalCeremonialBurialState.Completed => "礼葬已完成",
            HistoricalCeremonialBurialState.Closed => "任务已关闭",
            _ => "无法继续"
        };

        public static string RankLabel(HistoricalBurialRank? rank) => rank switch
        {
            HistoricalBurialRank.Commander => "将领 / 重要官员",
            HistoricalBurialRank.FeudalLord => "诸侯",
            HistoricalBurialRank.Royal => "王室",
            _ => "未指定"
        };
    }

    [StaticConstructorOnStartup]
    internal static class HistoricalCeremonialBurialStartup
    {
        static HistoricalCeremonialBurialStartup()
        {
            HistoricalBuildingPlanService.OnHistoricalBuildingPlanCompleted += instance =>
            {
                HistoricalCeremonialBurialTask task = HistoricalCeremonialBurialService.FindTask(instance?.sourceTaskId);
                if (task != null && task.state != HistoricalCeremonialBurialState.Completed) task.state = HistoricalCeremonialBurialState.AwaitingBurial;
            };
        }
    }

    public static class HistoricalCeremonialBurialDebugActions
    {
        [DebugAction("HRS", "Preview ceremonial burial plan")]
        public static void PreviewPlan()
        {
            Map map = Find.CurrentMap;
            if (map == null) { Log.Warning("[RimHistory] Open the desired map before previewing a ceremonial burial plan."); return; }
            List<HistoricalCeremonialBurialDef> defs = DefDatabase<HistoricalCeremonialBurialDef>.AllDefsListForReading.ToList();
            Find.WindowStack.Add(new FloatMenu(defs.Select(def => new FloatMenuOption(def.taskTitle, () =>
            {
                HistoricalBuildingPlanInstance plan = HistoricalBuildingPlanService.CreatePlan(def.Plan, map, debugInstance: true);
                if (plan != null) HistoricalBuildingPlanService.BeginPlacement(plan.instanceId);
            })).ToList()));
        }

        [DebugAction("HRS", "Inspect ceremonial burials")]
        public static void Inspect()
        {
            foreach (HistoricalEventInstance instance in HistoricalEventManager.Current?.AllInstances ?? new List<HistoricalEventInstance>())
                foreach (HistoricalCeremonialBurialTask task in HistoricalCeremonialBurialService.TasksFor(instance))
                    Log.Message("[RimHistory] ceremonial task=" + task.taskId + " character=" + task.historicalCharacterId + " corpse="
                        + task.targetCorpse?.GetUniqueLoadID() + " state=" + task.state + " plan=" + task.planInstanceId + " tile=" + task.tileId
                        + " taskResponsibleForDeath=" + HistoricalReliefUtility.ParticipantFor(task.targetPawn)?.playerResponsibleForDeath);
            foreach (HistoricalCeremonialBurialTask task in (HistoricalEventManager.Current?.AllInstances ?? new List<HistoricalEventInstance>())
                .SelectMany(instance => instance?.ceremonialBurials ?? new List<HistoricalCeremonialBurialTask>()))
            {
                Building_Sarcophagus casket = HistoricalCeremonialBurialService.MainSarcophagus(task);
                Log.Message("[RimHistory] ceremonial casket task=" + task.taskId + " marker=" + HistoricalBuildingPlanService.Get(task.planInstanceId)?.markerThingId
                    + " casket=" + casket?.GetUniqueLoadID() + " quality=" + casket?.TryGetComp<CompQuality>()?.Quality
                    + " contents=" + casket?.Corpse?.GetUniqueLoadID());
            }
            foreach (HistoricalCeremonialBurialRecord record in WorldComponent_HistoricalCeremonialBurials.Current?.records ?? new List<HistoricalCeremonialBurialRecord>())
                Log.Message("[RimHistory] ceremonial record=" + record.recordId + " character=" + record.historicalCharacterId + " rank=" + record.burialRank
                    + " reputation=" + record.reputationAwarded + " plan=" + record.buildingPlanInstanceId + " tile=" + record.worldTileId);
        }
    }
}
