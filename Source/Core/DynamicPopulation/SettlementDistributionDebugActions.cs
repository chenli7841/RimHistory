using System;
using System.Globalization;
using LudeonTK;
using RimWorld;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    /// <summary>On-demand diagnostics only; never scans world tiles or changes saved decisions.</summary>
    public static class SettlementDistributionDebugActions
    {
        [DebugAction("DPS", "Log selected tile settlement distribution")]
        public static void LogSelectedTileDistribution()
        {
            if (Find.WorldSelector == null || !Find.WorldSelector.SelectedTile.Valid)
            {
                Log.Warning("[HistoricalRimWorld][DPS] Select a world tile first.");
                return;
            }
            int tileId = (int)Find.WorldSelector.SelectedTile;
            float elapsedYears = HistoricalWorldIntegration.ElapsedTicks / (float)HistoricalCalendar.TicksPerYear;
            LogTileReport(tileId, elapsedYears);
        }

        [DebugAction("DPS", "Preview selected tile at game start")]
        public static void PreviewSelectedTileAtGameStart() => LogSelectedTileAtOffset(0f);

        [DebugAction("DPS", "Preview selected tile +10 years")]
        public static void PreviewSelectedTilePlus10Years() => LogSelectedTileAtOffset(10f);

        [DebugAction("DPS", "Preview selected tile +20 years")]
        public static void PreviewSelectedTilePlus20Years() => LogSelectedTileAtOffset(20f);

        [DebugAction("DPS", "Preview selected tile +40 years")]
        public static void PreviewSelectedTilePlus40Years() => LogSelectedTileAtOffset(40f);

        public static string GetTileReport(int tileId, float elapsedYears)
        {
            SettlementDistributionPreview preview = SettlementDistributionService.Preview(tileId, elapsedYears);
            TileHabitabilityResult result = preview.Habitability;
            if (result?.Geography == null)
                return "[HistoricalRimWorld][DPS] Tile " + tileId + ": geography unavailable.";

            SettlementFoundingTimeResult founding = preview.FoundingTime;
            return "[HistoricalRimWorld][DPS] Tile " + tileId
                + "\nBiome: " + (result.Geography.BiomeDefName ?? "<none>")
                + "\nHilliness: " + result.Geography.Hilliness
                + "\nRiver: " + (result.Geography.HasRiver == true
                    ? string.Join(", ", result.Geography.RiverDefNames ?? Array.Empty<string>()) : "none")
                + "\nFeature: " + (result.Geography.FeatureDefName ?? "<none>")
                + "\nLandmark: " + (result.Geography.LandmarkDefName ?? "<none>")
                + "\nMutators: " + string.Join(", ", result.Geography.MutatorDefNames ?? Array.Empty<string>())
                + "\nRegion: " + (result.Geography.HistoricalRegionId ?? "<unmapped>")
                + "\nEligibility: " + (result.IsEligible ? "Eligible" : "Excluded: " + result.ExclusionReason)
                + "\nHabitability: base " + F(result.BaseScore) + ", biome " + Signed(result.BiomeModifier)
                + ", hilliness " + Signed(result.HillinessModifier) + ", water " + Signed(result.WaterModifier)
                + ", feature " + Signed(result.FeatureModifier) + ", landmark " + Signed(result.LandmarkModifier)
                + ", mutator " + Signed(result.MutatorModifier) + ", regional " + Signed(result.RegionalModifier)
                + ", total " + F(result.HabitabilityScore)
                + "\nHabitat: " + (result.HabitatDefName ?? "<none>")
                + "\nElapsed years: " + F(elapsedYears)
                + "; probability: " + P(preview.Probability)
                + "; threshold: " + P(preview.Threshold)
                + "; candidate: " + (preview.WouldHaveSettlement ? "HasSettlement" : "NoSettlement")
                + "; size: " + (preview.SettlementDefName ?? "<none>")
                + "; stored size: " + (preview.PersistentSettlementDefName ?? "<none>")
                + "\nFounding time: " + founding?.Kind
                + (founding?.HistoricalYearBce.HasValue == true ? "; historical year BCE: " + founding.HistoricalYearBce : string.Empty)
                + "\nPersistent decision: " + preview.PersistentDecision;
        }

        public static void LogTileReport(int tileId, float elapsedYears) =>
            Log.Message(GetTileReport(tileId, elapsedYears));

        public static void LogCommonPreviews(int tileId)
        {
            float now = HistoricalWorldIntegration.ElapsedTicks / (float)HistoricalCalendar.TicksPerYear;
            LogTileReport(tileId, now);
            LogTileReport(tileId, 0f);
            LogTileReport(tileId, now + 10f);
            LogTileReport(tileId, now + 20f);
            LogTileReport(tileId, now + 40f);
        }

        private static void LogSelectedTileAtOffset(float offset)
        {
            if (Find.WorldSelector == null || !Find.WorldSelector.SelectedTile.Valid)
            {
                Log.Warning("[HistoricalRimWorld][DPS] Select a world tile first.");
                return;
            }
            int tileId = (int)Find.WorldSelector.SelectedTile;
            float elapsedYears = HistoricalWorldIntegration.ElapsedTicks / (float)HistoricalCalendar.TicksPerYear;
            LogTileReport(tileId, offset == 0f ? 0f : elapsedYears + offset);
        }

        private static string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Signed(float value) => (value >= 0f ? "+" : string.Empty) + F(value);
        private static string P(float value) => (value * 100f).ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }
}
