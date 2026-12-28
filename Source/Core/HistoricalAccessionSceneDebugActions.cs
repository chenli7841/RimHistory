using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using Verse;

namespace RimHistory.Core
{
    public static class HistoricalAccessionSceneDebugActions
    {
        [DebugAction("RimHistory", "Start Zheng Wugong accession on this tile")]
        public static void StartZhengAccession()
        {
            if (HistoricalEventManager.Current?.DebugStartMilestoneOnCurrentMap("HE_ZhengWuGongAccession") != true)
                Log.Warning("[RimHistory] The Zheng accession event must still be scheduled and its configured tile must be loaded.");
        }

        [DebugAction("RimHistory", "Print Zheng accession finalization status")]
        public static void PrintFinalizationStatus()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent("HE_ZhengWuGongAccession");
            if (instance == null)
            {
                Log.Warning("[RimHistory] Zheng accession event instance is unavailable.");
                return;
            }
            HistoricalEventFinalReport report = instance.finalReport;
            Log.Message("[RimHistory][Finalization] event=" + instance.eventId
                + " state=" + instance.state + " outcome=" + (instance.historicalGoalAchieved || instance.resultApplied)
                + " witness=" + instance.witnessStatus
                + " scene=" + (instance.accessionScene?.started == true ? "started" : "not-generated")
                + " phase=" + (instance.accessionScene?.phase ?? -1)
                + " villageTask=" + (DynamicPopulation.VillageHousingSubQuestService.ProjectFor(instance)?.HousingSubQuest?.Status.ToString() ?? "missing")
                + " prep=" + (instance.preparationAchievements?.lifecycle.ToString() ?? "missing")
                + " seating=" + (instance.accessionScene?.seating?.snapshot == null ? "pending/missing" : "saved")
                + " banquet=" + (instance.accessionScene?.banquet?.snapshot == null ? "pending/missing" : "saved")
                + " report=" + (report != null) + " notification=" + instance.resultNotificationSent);
            if (report == null)
            {
                Log.Message("[RimHistory][Finalization] report pending: event must complete after witness and ceremony evaluations are finalized.");
                return;
            }
            Log.Message("[RimHistory][FinalReport] id=" + report.eventInstanceId + " finalized=" + report.finalizedTick
                + " reason=" + report.finalizationReason + " achievements=" + report.achievements.Count
                + " gold=" + report.GoldCount + " silver=" + report.SilverCount + " bronze=" + report.BronzeCount
                + " not-achieved=" + report.NotAchievedCount + " not-evaluated=" + report.NotEvaluatedCount
                + " village=" + report.villageSnapshotAvailable + " residents=" + report.actualResidents
                + "/" + report.plannedResidents);
            foreach (HistoricalAchievementReportResult achievement in report.achievements)
                Log.Message("[RimHistory][FinalReport] " + achievement.achievementId + " " + achievement.state
                    + " version=" + achievement.evaluationVersion + " evaluatedTick=" + achievement.evaluatedTick
                    + (achievement.unavailableReason.NullOrEmpty() ? string.Empty : " reason=" + achievement.unavailableReason));
        }

        [DebugAction("RimHistory", "Inspect Zheng accession dialogue state")]
        public static void InspectDialogueState()
        {
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetEvent(HistoricalAccessionDialogueService.EventId);
            HistoricalAccessionDialogueState state = instance?.dialogueState;
            if (state == null)
            {
                Log.Warning("[RimHistory][Dialogue] Zheng accession event or dialogue state is unavailable.");
                return;
            }
            Log.Message("[RimHistory][Dialogue] phase=" + (instance.accessionScene?.phase ?? -1)
                + " phaseTicks=" + (instance.accessionScene?.phaseTicks ?? 0)
                + " queued=" + state.pending.Count + " playedIds=" + state.playedCueIds.Count
                + " records=" + state.records.Count + " housing=" + state.housingFeedbackPawnIds.Count
                + " housingMilestones=" + state.housingMilestoneMask
                + " foodFeedback=" + state.dailyFoodFeedbackKeys.Count
                + " seating=" + state.seatedIndividualFeedbackCount
                + " banquet=" + state.banquetIndividualFeedbackCount
                + " lastSpeechTick=" + state.lastSpeechTick + " nextAmbientTick=" + state.nextAmbientTick);
            foreach (HistoricalPendingDialogueCue pending in state.pending)
                Log.Message("[RimHistory][Dialogue][Queued] cue=" + pending.cueDefName + " unique=" + pending.uniqueCueId
                    + " expires=" + pending.expiresTick + " context=" + pending.context);
            foreach (HistoricalDialogueRecord record in state.records.OrderBy(item => item.sequence))
                Log.Message("[RimHistory][Dialogue][Record] #" + record.sequence + " " + record.dialogueDefName
                    + " speaker=" + (record.speakerDisplayName ?? "unknown") + " shown=" + record.wasDisplayedOnMap
                    + " reason=" + (record.notDisplayedReason ?? "-") + " text=" + record.text);
        }

        [DebugAction("RimHistory", "Validate Zheng accession dialogue definitions")]
        public static void ValidateDialogueDefinitions()
        {
            List<string> errors = DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                .Where(item => item != null && item.eventId == HistoricalAccessionDialogueService.EventId)
                .SelectMany(item => item.ConfigErrors().Select(error => item.defName + ": " + error)).ToList();
            if (errors.Count == 0)
                Log.Message("[RimHistory][Dialogue] Validated " + DefDatabase<HistoricalDialogueCueDef>.AllDefsListForReading
                    .Count(item => item?.eventId == HistoricalAccessionDialogueService.EventId) + " Zheng accession dialogue cues. No errors.");
            else foreach (string error in errors) Log.Error("[RimHistory][Dialogue] " + error);
        }
    }
}
