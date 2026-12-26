using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Data-driven, linear pre-battle or historical-character performance.</summary>
    public sealed class HistoricalCinematicDef : Def
    {
        public string eventId;
        public string phase = "PreBattle";
        public List<HistoricalCinematicStage> stages = new List<HistoricalCinematicStage>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (phase != "PreBattle" && phase != "Epilogue") yield return "phase must be PreBattle or Epilogue.";
            if (!DefDatabase<HistoricalEventDef>.AllDefsListForReading.Any(def => def.defName == eventId))
                yield return "eventId does not reference a HistoricalEventDef.";
            if (stages == null || stages.Count == 0) yield return "at least one stage is required.";
            foreach (HistoricalCinematicStage stage in stages ?? new List<HistoricalCinematicStage>())
                if (stage == null || string.IsNullOrWhiteSpace(stage.type))
                    yield return "each stage requires a type.";
        }
    }

    public sealed class HistoricalCinematicStage
    {
        public string stageId;
        public string type;
        public string groupId;
        public string actorId;
        public string targetActorId;
        public string direction;
        public string areaMarkerId;
        public string targetMarker;
        public string towardMarkerId;
        public int targetX = -1;
        public int targetZ = -1;
        public int durationTicks;
        public int timeoutTicks = 3600;
        public string dialogueDef;
        public string requiredHistoricalCharacterId;
        public string playbackMode;
        public bool? pauseGame;
        public bool allowPreviousPage = true;
        public bool allowPlaybackModeSwitch = true;
        public bool allowReadingSpeedChange = true;
        public bool restorePreviousTimeSpeed = true;
        public bool refocusCameraWhenReviewing;
        public string text;
        public string title;
        public string textKey;
        public string speechBubbleText;
        public string zoomPreset = "Medium";
        public float transitionSeconds = 1.25f;
        public bool waitForCompletion = true;
        public bool autoFocusSpeaker;
        public string speakerZoomPreset = "Medium";
        public float cameraTransitionSeconds = 1f;
        public List<string> groupIds = new List<string>();
        public List<string> markerIds = new List<string>();
        public int paddingCells = 8;
        public string subtitle;
        public string dateText;
        public string locationText;
        public float durationSeconds = 4f;
        public float fadeInSeconds = 0.5f;
        public float fadeOutSeconds = 0.5f;
        public float targetOpacity = 1f;
        public bool letterboxEnabled;
        public string soundDef;
        public string playMode = "Camera";
        public string musicId;
        public bool loop = true;
        public float volumeMultiplier = 1f;
        public bool holdOnArrival = true;
        public bool releaseAll;
        public List<string> excludedGroupIds = new List<string>();
        public List<string> excludedActorIds = new List<string>();
        public List<string> actorIds = new List<string>();
        public List<HistoricalCinematicMoveOrder> orders = new List<HistoricalCinematicMoveOrder>();
    }

    public sealed class HistoricalCinematicMoveOrder
    {
        public string groupId;
        public string pointMarkerId;
        public int radiusCells;
        public string areaMarkerId;
        public string actorId;
        public string targetMarker;
        public string towardMarkerId;
        public int minX = -1;
        public int maxX = -1;
        public int minZ = -1;
        public int maxZ = -1;
    }
}
