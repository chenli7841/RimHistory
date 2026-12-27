using System.Collections.Generic;
using Verse;

namespace RimHistory.Core
{
    public sealed class HistoricalEventDef : Def
    {
        public string scenarioName;
        public int historicalYear;
        public int dayOfYear = 1;
        public int hourOfDay;
        public string locationId;
        public string eventType;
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
        public string outcomeDescription;
        public List<int> reminderDays = new List<int> { 15, 5, 1 };

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(scenarioName)) yield return "scenarioName is required.";
            if (historicalYear <= 0) yield return "historicalYear must be a positive BCE year.";
            if (dayOfYear < 1 || dayOfYear > HistoricalCalendar.DaysPerYear)
                yield return "dayOfYear must be within 1.." + HistoricalCalendar.DaysPerYear + ".";
            if (hourOfDay < 0 || hourOfDay >= HistoricalCalendar.HoursPerDay)
                yield return "hourOfDay must be within 0..23.";
            if (string.IsNullOrWhiteSpace(locationId)) yield return "locationId is required.";
            if (string.IsNullOrWhiteSpace(eventType)) yield return "eventType is required.";
            if (eventType != "HistoricalBattle" && eventType != "HistoricalMilestone")
                yield return "Unsupported historical event type '" + eventType + "'.";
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
