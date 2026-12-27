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
    }
}
