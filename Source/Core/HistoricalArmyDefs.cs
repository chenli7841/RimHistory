using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Static roster and map-marker configuration for one historical force.</summary>
    public sealed class HistoricalArmyDef : Def
    {
        public string armyId;
        public string eventId;
        public string originalHistoricalStateId;
        public FactionDef factionDef;
        public bool useExistingWorldFaction;
        public string spawnZoneMarkerId;
        public string exitZoneMarkerId;
        public string cinematicLeaderActorId;
        public string cinematicEnvoyActorId;
        public string cinematicEnvoyDisplayName;
        public string mainBattleGroupId;
        public string reserveBattleGroupId;
        public string secondaryReserveBattleGroupId;
        public List<HistoricalArmyPawnGroup> pawnGroups = new List<HistoricalArmyPawnGroup>();
        public bool reinforcementsEnabled;
        public string reinforcementSpawnZoneMarkerId;
        public int reinforcementTriggerBelow;
        public int reinforcementMinBatchSize;
        public int reinforcementMaxBatchSize;
        public int reinforcementCooldownTicks;
        public int reinforcementLimit = -1;
        public int maximumActiveCombatants;
        public List<HistoricalReinforcementGroup> reinforcementPawnGroups =
            new List<HistoricalReinforcementGroup>();

        public int ConfiguredPawnCount => (pawnGroups ?? new List<HistoricalArmyPawnGroup>())
            .Where(group => group != null).Sum(group => group.count);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(armyId)) yield return "armyId is required.";
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (factionDef == null) yield return "factionDef is required.";
            if (string.IsNullOrWhiteSpace(spawnZoneMarkerId)) yield return "spawnZoneMarkerId is required.";
            if (string.IsNullOrWhiteSpace(exitZoneMarkerId)) yield return "exitZoneMarkerId is required.";
            if (pawnGroups == null || pawnGroups.Count == 0) yield return "At least one pawn group is required.";
            if (reinforcementsEnabled)
            {
                if (string.IsNullOrWhiteSpace(reinforcementSpawnZoneMarkerId))
                    yield return "reinforcementSpawnZoneMarkerId is required when reinforcements are enabled.";
                if (reinforcementTriggerBelow < 1) yield return "reinforcementTriggerBelow must be positive.";
                if (reinforcementMinBatchSize < 1 || reinforcementMaxBatchSize < reinforcementMinBatchSize)
                    yield return "Reinforcement batch sizes are invalid.";
                if (reinforcementCooldownTicks < 1) yield return "reinforcementCooldownTicks must be positive.";
                if (reinforcementLimit < -1) yield return "reinforcementLimit must be -1 (unlimited) or nonnegative.";
                if (maximumActiveCombatants < 1) yield return "maximumActiveCombatants must be positive.";
                if (reinforcementPawnGroups == null || reinforcementPawnGroups.Count == 0)
                    yield return "At least one reinforcement pawn group is required.";
                foreach (HistoricalReinforcementGroup group in reinforcementPawnGroups
                    ?? new List<HistoricalReinforcementGroup>())
                {
                    if (group == null) { yield return "reinforcementPawnGroups cannot contain null entries."; continue; }
                    if (group.pawnKindDef == null) yield return "Every reinforcement group requires pawnKindDef.";
                    if (group.weight < 1) yield return "Reinforcement group weight must be positive.";
                    foreach (HistoricalGearEntry gear in group.equipment ?? new List<HistoricalGearEntry>())
                        foreach (string error in gear?.ConfigErrors()
                            ?? new[] { "Reinforcement equipment entry cannot be null." })
                            yield return error;
                }
            }
            foreach (HistoricalArmyPawnGroup group in pawnGroups ?? new List<HistoricalArmyPawnGroup>())
            {
                if (group == null) { yield return "pawnGroups cannot contain null entries."; continue; }
                if (group.pawnKindDef == null) yield return "Every pawn group requires pawnKindDef.";
                if (group.count < 0) yield return "Pawn group count cannot be negative.";
                foreach (HistoricalGearEntry gear in group.equipment ?? new List<HistoricalGearEntry>())
                    foreach (string error in gear?.ConfigErrors() ?? new[] { "Equipment entry cannot be null." })
                        yield return error;
            }
        }
    }

    public sealed class HistoricalReinforcementGroup
    {
        public PawnKindDef pawnKindDef;
        public string profileDef;
        public string displayName;
        public int weight;
        public List<HistoricalGearEntry> equipment = new List<HistoricalGearEntry>();
    }

    public sealed class HistoricalArmyPawnGroup
    {
        public string roleId;
        public string battleGroupId;
        public string originalHistoricalStateId;
        public string profileDef;
        public string displayName;
        public PawnKindDef pawnKindDef;
        public int count;
        public List<HistoricalGearEntry> equipment = new List<HistoricalGearEntry>();
    }

    /// <summary>One-time vanilla pawn skill, trait, and equipment-quality configuration.</summary>
    public sealed class HistoricalSoldierProfileDef : Def
    {
        public int meleeMin;
        public int meleeMax = 20;
        public int shootingMin;
        public int shootingMax = 20;
        public List<HistoricalTraitEntry> forcedTraits = new List<HistoricalTraitEntry>();
        public List<HistoricalTraitEntry> randomTraits = new List<HistoricalTraitEntry>();
        public List<TraitDef> clearTraits = new List<TraitDef>();
        public List<TraitDef> forbiddenTraits = new List<TraitDef>();
        public int randomTraitCountMin;
        public int randomTraitCountMax;
        public QualityCategory weaponQualityMin = QualityCategory.Normal;
        public QualityCategory weaponQualityMax = QualityCategory.Normal;
        public QualityCategory armorQualityMin = QualityCategory.Normal;
        public QualityCategory armorQualityMax = QualityCategory.Normal;
        public float bodyArmorChance = 1f;
        public float helmetChance = 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (meleeMin < 0 || meleeMax > 20 || meleeMax < meleeMin) yield return "Invalid melee skill range.";
            if (shootingMin < 0 || shootingMax > 20 || shootingMax < shootingMin) yield return "Invalid shooting skill range.";
            if (randomTraitCountMin < 0 || randomTraitCountMax < randomTraitCountMin
                || randomTraitCountMax > (randomTraits?.Count ?? 0)) yield return "Invalid random trait count range.";
            if (bodyArmorChance < 0f || bodyArmorChance > 1f) yield return "bodyArmorChance must be in [0,1].";
            if (helmetChance < 0f || helmetChance > 1f) yield return "helmetChance must be in [0,1].";
            if (weaponQualityMax < weaponQualityMin || armorQualityMax < armorQualityMin)
                yield return "Equipment quality ranges must be ordered.";
            foreach (HistoricalTraitEntry trait in (forcedTraits ?? new List<HistoricalTraitEntry>())
                .Concat(randomTraits ?? new List<HistoricalTraitEntry>()))
                if (trait?.traitDef == null) yield return "Profile trait entries require traitDef.";
        }
    }

    /// <summary>Loadout entry applied after PawnGenerator creates an unequipped pawn.</summary>
    public sealed class HistoricalGearEntry
    {
        public ThingDef thingDef;
        public ThingDef stuffDef;
        public string slot;

        public IEnumerable<string> ConfigErrors()
        {
            if (thingDef == null) yield return "thingDef is required for equipment.";
            if (slot != "Weapon" && slot != "Apparel") yield return "slot must be Weapon or Apparel.";
            if (thingDef != null && slot == "Weapon" && !thingDef.IsWeapon)
                yield return "Weapon slot requires a weapon ThingDef.";
            if (thingDef != null && slot == "Apparel" && !thingDef.IsApparel)
                yield return "Apparel slot requires an apparel ThingDef.";
            if (stuffDef != null && thingDef != null && !thingDef.MadeFromStuff)
                yield return "stuffDef can only be set for equipment made from stuff.";
        }
    }

    /// <summary>Fixed identity and optional biography/loadout for a unique historical person.</summary>
    public sealed class HistoricalCharacterDef : Def
    {
        public string eventId;
        public string uniqueId;
        public string armyId;
        public string fullName;
        public Gender gender = Gender.None;
        public float biologicalAge = 35f;
        public FactionDef factionDef;
        public PawnKindDef pawnKindDef;
        public string spawnMarkerId;
        public string cinematicActorId;
        public string displayName;
        public string historicalTitle;
        public string defaultPortraitPath;
        public string profileDef;
        public List<HistoricalCharacterPortraitVariant> portraitVariants = new List<HistoricalCharacterPortraitVariant>();
        public bool spawnAtRearOfArmy;
        public bool eligibleForHumanitarianRelief = true;
        public bool allowRemainsRecovery;
        public bool requiresActualBattleDeath;
        public string originalHistoricalStateId;
        public int historicalDeathYear;
        public string successorUniqueId;
        public bool isImportantHistoricalPerson;
        public string labelPolicy = "Important";
        public string labelRank;
        public UnityEngine.Color labelColor = UnityEngine.Color.white;
        public bool hasLabelColor;
        public bool eligibleForCeremonialBurial;
        public string burialRank;
        public string burialProfileId;
        public List<HistoricalSkillEntry> skills = new List<HistoricalSkillEntry>();
        public List<HistoricalTraitEntry> traits = new List<HistoricalTraitEntry>();
        public List<HistoricalGearEntry> equipment = new List<HistoricalGearEntry>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(eventId)) yield return "eventId is required.";
            if (string.IsNullOrWhiteSpace(uniqueId)) yield return "uniqueId is required.";
            else if (DefDatabase<HistoricalCharacterDef>.AllDefsListForReading
                .Count(character => character.uniqueId == uniqueId) > 1)
                yield return "uniqueId must be globally unique.";
            if (string.IsNullOrWhiteSpace(armyId)) yield return "armyId is required.";
            if (string.IsNullOrWhiteSpace(fullName)) yield return "fullName is required.";
            if (biologicalAge < 0f) yield return "biologicalAge cannot be negative.";
            if (factionDef == null) yield return "factionDef is required.";
            if (pawnKindDef == null) yield return "pawnKindDef is required.";
            if (string.IsNullOrWhiteSpace(spawnMarkerId)) yield return "spawnMarkerId is required.";
            if (portraitVariants != null && portraitVariants.Where(variant => variant != null
                    && !string.IsNullOrWhiteSpace(variant.id))
                .GroupBy(variant => variant.id, System.StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Count() > 1))
                yield return "Portrait variant ids must be unique within a historical character.";
            foreach (HistoricalCharacterPortraitVariant variant in portraitVariants ?? new List<HistoricalCharacterPortraitVariant>())
                if (variant != null && string.IsNullOrWhiteSpace(variant.id))
                    yield return "Every portrait variant requires an id.";
            foreach (HistoricalGearEntry gear in equipment ?? new List<HistoricalGearEntry>())
                foreach (string error in gear?.ConfigErrors() ?? new[] { "Equipment entry cannot be null." })
                    yield return error;
        }
    }

    public sealed class HistoricalCharacterPortraitVariant
    {
        public string id;
        public string texturePath;
    }

    public sealed class HistoricalSkillEntry
    {
        public SkillDef skillDef;
        public int level;
        public Passion passion;
    }

    public sealed class HistoricalTraitEntry
    {
        public TraitDef traitDef;
        public int degree;
    }
}
