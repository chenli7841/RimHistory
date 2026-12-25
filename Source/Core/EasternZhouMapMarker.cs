using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>A standalone fallback marker for Eastern Zhou map locations.</summary>
    public sealed class EasternZhouMapMarker : WorldObject
    {
        private string historicalLocationId;
        private string historicalLabel;
        private string historicalDescription;
        private Color markerColor = Color.white;
        private bool hasMarkerColor;

        public override string Label => string.IsNullOrWhiteSpace(historicalLabel) ? base.Label : historicalLabel;
        public override string LabelShort => Label;
        public override bool HasName => !string.IsNullOrWhiteSpace(historicalLabel) || base.HasName;
        public override Color ExpandingIconColor => hasMarkerColor ? markerColor : base.ExpandingIconColor;

        public string HistoricalLocationId => historicalLocationId;

        public void Configure(string locationId, string label, string description, Color? color)
        {
            historicalLocationId = locationId;
            historicalLabel = label;
            historicalDescription = description;
            hasMarkerColor = color.HasValue;
            markerColor = color ?? Color.white;
        }

        public override string GetDescription() => string.IsNullOrWhiteSpace(historicalDescription)
            ? base.GetDescription()
            : historicalDescription;

        public override string GetInspectString()
        {
            string baseString = base.GetInspectString();
            return string.IsNullOrWhiteSpace(historicalDescription) ? baseString
                : string.IsNullOrWhiteSpace(baseString) ? historicalDescription
                : baseString + "\n" + historicalDescription;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref historicalLocationId, "historicalLocationId");
            Scribe_Values.Look(ref historicalLabel, "historicalLabel");
            Scribe_Values.Look(ref historicalDescription, "historicalDescription");
            Scribe_Values.Look(ref markerColor, "markerColor", Color.white);
            Scribe_Values.Look(ref hasMarkerColor, "hasMarkerColor", false);
        }
    }
}
