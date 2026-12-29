using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalSourceEntry
    {
        public string sourceTitle;
        public string sourceSection;
        public string description;
    }

    public sealed class HistoricalEventDef : Def
    {
        public string scenarioName;
        public int historicalYear;
        public int dayOfYear = 1;
        public int hourOfDay;
        public int eventOrder;
        public int skipWorldStateChangesAfterBceYear;
        public string locationId;
        public string locationLabel;
        public string eventType;
        public string presentationType;
        public string notificationText;
        public string milestoneSceneDefName;
        public string observationBeaconMarkerId;
        public string observationZoneMarkerId;
        public string observationExitGateMarkerId;
        public HistoricalEnvironmentalProtectionDef environmentalProtectionDef;
        public HistoricalReliefDef humanitarianReliefDef;
        public HistoricalBurialDef humanitarianBurialDef;
        public List<HistoricalArmyDef> armies = new List<HistoricalArmyDef>();
        public List<HistoricalCharacterDef> historicalCharacters = new List<HistoricalCharacterDef>();
        public List<HistoricalVictoryCondition> victoryConditions = new List<HistoricalVictoryCondition>();
        public List<HistoricalWorldStateChange> worldStateChanges = new List<HistoricalWorldStateChange>();
        public string outcomeDescription;
        public string detailTemplateId;
        public string detailBackgroundSummary;
        public string detailBackgroundText;
        public string detailBackgroundCompletedText;
        public string detailHistoricalSignificance;
        public List<HistoricalSourceEntry> detailHistoricalSources = new List<HistoricalSourceEntry>();
        public string detailDramatizationNotes;
        public string detailHistoricalDateNote;
        public string detailHistoricalLocationNote;
        public string detailCountdownPrefix;
        public int detailImminentThresholdTicks = 7500;
        public string detailEventTypeLabel;
        public string detailParticipationHint;
        public string detailOptionalParticipationText;
        public string detailPhasePreparing;
        public string detailPhaseImminent;
        public string detailPhaseInProgress;
        public string detailPhasePostEvent;
        public string detailPhaseCompleted;
        public string detailNarrativeUpcomingText;
        public string detailNarrativeCompletedText;
        public string detailWorldStateChangeNote;
        public List<int> reminderDays = new List<int> { 15, 5, 1 };

        public bool IsNarrativePresentation => presentationType == "Narrative"
            || (string.IsNullOrWhiteSpace(presentationType) && eventType == "HistoricalNarrative");

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(scenarioName)) yield return "scenarioName is required.";
            if (historicalYear <= 0) yield return "historicalYear must be a positive BCE year.";
            if (dayOfYear < 1 || dayOfYear > HistoricalCalendar.DaysPerYear)
                yield return "dayOfYear must be within 1.." + HistoricalCalendar.DaysPerYear + ".";
            if (hourOfDay < 0 || hourOfDay >= HistoricalCalendar.HoursPerDay)
                yield return "hourOfDay must be within 0..23.";
            if (detailImminentThresholdTicks < 0)
                yield return "detailImminentThresholdTicks cannot be negative.";
            if (skipWorldStateChangesAfterBceYear < 0)
                yield return "skipWorldStateChangesAfterBceYear cannot be negative.";
            if (string.IsNullOrWhiteSpace(locationId) && string.IsNullOrWhiteSpace(locationLabel))
                yield return "locationId or locationLabel is required.";
            if (string.IsNullOrWhiteSpace(eventType)) yield return "eventType is required.";
            if (!string.IsNullOrWhiteSpace(detailTemplateId)
                && DefDatabase<HistoricalDetailTemplateDef>.GetNamedSilentFail(detailTemplateId) == null)
                yield return "detailTemplateId references missing HistoricalDetailTemplateDef '" + detailTemplateId + "'.";
            if (eventType != "HistoricalBattle" && eventType != "HistoricalMilestone"
                && eventType != "HistoricalNarrative")
                yield return "Unsupported historical event type '" + eventType + "'.";
            if (!string.IsNullOrWhiteSpace(presentationType)
                && presentationType != "Narrative" && presentationType != "OnSite")
                yield return "presentationType must be Narrative or OnSite.";
            if (eventType == "HistoricalBattle" && presentationType == "Narrative")
                yield return "HistoricalBattle cannot use the Narrative presentation type.";
            if (eventType == "HistoricalNarrative" && presentationType == "OnSite")
                yield return "HistoricalNarrative must use the Narrative presentation type.";
            if (IsNarrativePresentation && string.IsNullOrWhiteSpace(notificationText))
                yield return "Narrative events require notificationText.";
            if (eventType == "HistoricalBattle" && string.IsNullOrWhiteSpace(observationBeaconMarkerId))
                yield return "HistoricalBattle requires observationBeaconMarkerId.";
            if (eventType == "HistoricalBattle" && string.IsNullOrWhiteSpace(observationZoneMarkerId))
                yield return "HistoricalBattle requires observationZoneMarkerId.";
            if (eventType == "HistoricalBattle" && (armies == null || armies.Count == 0))
                yield return "HistoricalBattle requires at least one historical army.";
            foreach (HistoricalArmyDef army in armies ?? new List<HistoricalArmyDef>())
                if (army != null && army.eventId != defName)
                    yield return "Army " + army.defName + " has eventId '" + army.eventId
                        + "' instead of '" + defName + "'.";
            foreach (HistoricalArmyDef army in armies ?? new List<HistoricalArmyDef>())
                if (army != null && (armies ?? new List<HistoricalArmyDef>())
                    .Count(candidate => candidate != null && candidate.armyId == army.armyId) > 1)
                    yield return "armyId '" + army.armyId + "' is duplicated.";
            foreach (HistoricalCharacterDef character in historicalCharacters ?? new List<HistoricalCharacterDef>())
            {
                if (character != null && character.eventId != defName)
                    yield return "Historical character " + character.defName + " has eventId '"
                        + character.eventId + "' instead of '" + defName + "'.";
                if (character != null && !(armies ?? new List<HistoricalArmyDef>())
                    .Any(army => army != null && army.armyId == character.armyId))
                    yield return "Historical character " + character.defName + " references unknown armyId '"
                        + character.armyId + "'.";
            }
            if (eventType == "HistoricalBattle" && (victoryConditions == null || victoryConditions.Count == 0))
                yield return "HistoricalBattle requires at least one victory condition.";
            if (!string.IsNullOrWhiteSpace(milestoneSceneDefName)
                && eventType != "HistoricalMilestone")
                yield return "milestoneSceneDefName can only be used by HistoricalMilestone events.";
            if (!string.IsNullOrWhiteSpace(milestoneSceneDefName)
                && DefDatabase<HistoricalAccessionSceneDef>.GetNamedSilentFail(milestoneSceneDefName) == null)
                yield return "milestoneSceneDefName does not reference a HistoricalAccessionSceneDef.";
            foreach (HistoricalVictoryCondition condition in victoryConditions ?? new List<HistoricalVictoryCondition>())
            {
                if (condition == null) { yield return "victoryConditions cannot contain null entries."; continue; }
                if (condition.type != "HistoricalCharacterDeath")
                    yield return "Unsupported historical victory condition type '" + condition.type + "'.";
                if (condition.type == "HistoricalCharacterDeath"
                    && !DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.Any(character =>
                        character.uniqueId == condition.historicalCharacterId && character.eventId == defName))
                    yield return "HistoricalCharacterDeath target '" + condition.historicalCharacterId
                        + "' is not configured for this event.";
            }
            foreach (HistoricalWorldStateChange change in worldStateChanges ?? new List<HistoricalWorldStateChange>())
            {
                if (change == null || string.IsNullOrWhiteSpace(change.changeId) || string.IsNullOrWhiteSpace(change.type))
                { yield return "Every worldStateChanges entry requires a stable changeId and type."; continue; }
                if (change.type == "AddTitleClaim")
                {
                    if (string.IsNullOrWhiteSpace(change.claimId) || string.IsNullOrWhiteSpace(change.personId)
                        || string.IsNullOrWhiteSpace(change.nationId) || string.IsNullOrWhiteSpace(change.titleId))
                        yield return "AddTitleClaim requires claimId, personId, nationId, and titleId.";
                    else if (!DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading.Any(person => person.uniqueId == change.personId))
                        yield return "AddTitleClaim references unknown narrative personId '" + change.personId + "'.";
                }
                else if (change.type == "EndTitleClaim" && string.IsNullOrWhiteSpace(change.claimId))
                    yield return "EndTitleClaim requires claimId.";
                else if ((change.type == "SetPoliticalState" || change.type == "EndPoliticalState")
                    && string.IsNullOrWhiteSpace(change.politicalStateId))
                    yield return change.type + " requires politicalStateId.";
                else if (change.type == "SetPoliticalState")
                {
                    if (string.IsNullOrWhiteSpace(change.politicalStateType) || string.IsNullOrWhiteSpace(change.nationId)
                        || change.personIds == null || change.personIds.Count == 0)
                        yield return "SetPoliticalState requires a state type, nationId, and personIds.";
                    foreach (string personId in change.personIds ?? new List<string>())
                        if (!DefDatabase<HistoricalNarrativePersonDef>.AllDefsListForReading.Any(person => person.uniqueId == personId))
                            yield return "SetPoliticalState references unknown narrative personId '" + personId + "'.";
                }
                else if (change.type != "AddTitleClaim" && change.type != "EndTitleClaim"
                    && change.type != "SetPoliticalState" && change.type != "EndPoliticalState")
                    yield return "Unsupported historical world-state change type '" + change.type + "'.";
            }
            if ((worldStateChanges ?? new List<HistoricalWorldStateChange>()).Where(change => change != null)
                .GroupBy(change => change.changeId, System.StringComparer.Ordinal).Any(group => group.Count() > 1))
                yield return "worldStateChanges changeId values must be unique within an event.";
            if (string.IsNullOrWhiteSpace(outcomeDescription)) yield return "outcomeDescription is required.";
            foreach (int days in reminderDays ?? new List<int>())
                if (days < 0) yield return "reminderDays cannot contain negative values.";
        }
    }

    public sealed class HistoricalVictoryCondition
    {
        public string type;
        public string historicalCharacterId;
    }

    public enum HistoricalEventState
    {
        Scheduled,
        Active,
        Resolving,
        Completed
    }

    public enum HistoricalWitnessStatus
    {
        Pending,
        Witnessed,
        PartiallyWitnessed,
        Missed,
        NotApplicable
    }

    public enum HistoricalExecutionMode
    {
        None,
        LiveSimulation,
        AbstractResolution
    }
}
