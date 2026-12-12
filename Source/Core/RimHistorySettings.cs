using UnityEngine;
using Verse;

namespace RimHistory
{
    public sealed class RimHistorySettings : ModSettings
    {
        public bool EnableDebugLogging = false;
        public bool EnableDynamicPopulationSettlements = true;
        public float SettlementAreaMultiplier = 1f;
        public bool EnableDPSDebugLogging = false;
        public bool EnableDPSDebugOverlay = false;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref EnableDebugLogging, "EnableDebugLogging", false);
            Scribe_Values.Look(ref EnableDynamicPopulationSettlements, "EnableDynamicPopulationSettlements", true);
            Scribe_Values.Look(ref SettlementAreaMultiplier, "SettlementAreaMultiplier", 1f);
            Scribe_Values.Look(ref EnableDPSDebugLogging, "EnableDPSDebugLogging", false);
            Scribe_Values.Look(ref EnableDPSDebugOverlay, "EnableDPSDebugOverlay", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                SettlementAreaMultiplier = Mathf.Clamp(SettlementAreaMultiplier, 0.25f, 3f);
            base.ExposeData();
        }

        public void DoWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("Enable debug logging", ref EnableDebugLogging);
            listing.GapLine();
            listing.Label("民间聚落");
            listing.CheckboxLabeled("启用新聚落生成", ref EnableDynamicPopulationSettlements);
            listing.Label("新聚落面积倍率：" + SettlementAreaMultiplier.ToString("0.00"));
            SettlementAreaMultiplier = listing.Slider(SettlementAreaMultiplier, 0.25f, 3f);
            listing.CheckboxLabeled("DPS 调试日志", ref EnableDPSDebugLogging);
            listing.CheckboxLabeled("DPS 调试覆盖层（预留）", ref EnableDPSDebugOverlay);
            listing.End();
        }
    }
}
