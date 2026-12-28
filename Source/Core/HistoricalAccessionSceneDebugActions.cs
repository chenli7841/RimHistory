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
    }
}
