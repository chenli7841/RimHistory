using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Creates the configured live-event roster once and stores pawn references on the event instance.</summary>
    internal static class HistoricalArmyGenerator
    {
        private static readonly HashSet<string> MissingQualityWarnings = new HashSet<string>();
        public static bool TryGenerate(HistoricalEventInstance instance, HistoricalEventDef eventDef,
            out string error)
        {
            error = null;
            if (instance == null || eventDef == null)
            {
                error = "event or event instance is missing.";
                return false;
            }
            if (instance.combatantsGenerated) return true;
            if (eventDef.armies == null || eventDef.armies.Count == 0)
            {
                error = "the event has no configured armies.";
                return false;
            }

            Map map = Find.Maps?.FirstOrDefault(candidate => candidate != null && !candidate.IsPocketMap
                && candidate.Tile.Valid && (int)candidate.Tile == instance.targetTileId);
            if (map == null)
            {
                error = "the event map is not loaded.";
                return false;
            }
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (templates == null)
            {
                error = "tile-template marker data is unavailable.";
                return false;
            }

            EasternZhouBattleMarker observationZone = templates.GetRequiredMarker(map,
                eventDef.observationZoneMarkerId, "ObservationZone", "Zone");
            if (observationZone == null)
            {
                error = "the event's ObservationZone marker is missing or invalid.";
                return false;
            }

            HashSet<IntVec3> reservedCells = new HashSet<IntVec3>();
            Dictionary<HistoricalArmyDef, List<IntVec3>> spawnCellsByArmy =
                new Dictionary<HistoricalArmyDef, List<IntVec3>>();
            Dictionary<HistoricalCharacterDef, IntVec3> characterCells =
                new Dictionary<HistoricalCharacterDef, IntVec3>();
            foreach (HistoricalArmyDef army in eventDef.armies)
            {
                if (army == null || army.eventId != eventDef.defName || army.factionDef == null)
                {
                    error = "an army definition is missing or belongs to a different event.";
                    return false;
                }
                if (eventDef.armies.Count(candidate => candidate != null && candidate.armyId == army.armyId) != 1)
                {
                    error = "armyId '" + army.armyId + "' is duplicated in the event configuration.";
                    return false;
                }

                EasternZhouBattleMarker spawnMarker = templates.GetRequiredMarker(map,
                    army.spawnZoneMarkerId, "ArmySpawnZone", "Zone");
                EasternZhouBattleMarker exitMarker = templates.GetRequiredMarker(map,
                    army.exitZoneMarkerId, "ArmyExitZone", "Zone");
                if (spawnMarker == null || exitMarker == null)
                {
                    error = "army '" + army.armyId + "' is missing its spawn or exit marker.";
                    return false;
                }

                int requestedCount = army.ConfiguredPawnCount;
                List<IntVec3> cells = templates.GetZoneCells(map, spawnMarker.Id)
                    .Where(cell => IsSafeSpawnCell(map, cell, templates, eventDef.observationZoneMarkerId)
                        && !reservedCells.Contains(cell))
                    .ToList();
                if (cells.Count < requestedCount)
                {
                    error = "army '" + army.armyId + "' needs " + requestedCount
                        + " usable spawn cells, but marker '" + spawnMarker.Id + "' has " + cells.Count + ".";
                    return false;
                }
                Shuffle(cells);
                cells = cells.Take(requestedCount).ToList();
                foreach (IntVec3 cell in cells) reservedCells.Add(cell);
                spawnCellsByArmy.Add(army, cells);
            }

            foreach (HistoricalCharacterDef character in eventDef.historicalCharacters
                ?? new List<HistoricalCharacterDef>())
            {
                if (character == null || character.eventId != eventDef.defName
                    || string.IsNullOrWhiteSpace(character.uniqueId) || string.IsNullOrWhiteSpace(character.fullName)
                    || character.factionDef == null || character.pawnKindDef == null
                    || !eventDef.armies.Any(army => army != null && army.armyId == character.armyId))
                {
                    error = "a historical character definition is incomplete or references an unknown army.";
                    return false;
                }
                if ((eventDef.historicalCharacters ?? new List<HistoricalCharacterDef>())
                    .Count(candidate => candidate != null && candidate.uniqueId == character.uniqueId) != 1
                    || HistoricalEventManager.Current?.HasGeneratedHistoricalCharacter(character.uniqueId) == true)
                {
                    error = "historical character ID '" + character.uniqueId + "' is duplicated or was already generated.";
                    return false;
                }
                EasternZhouBattleMarker marker = templates.GetRequiredMarker(map,
                    character.spawnMarkerId, "HistoricalCharacterSpawn", "Point");
                if (marker == null || !templates.TryGetPointCell(map, marker.Id, out IntVec3 center))
                {
                    error = "historical character '" + character.uniqueId + "' has no valid spawn marker.";
                    return false;
                }
                IntVec3 cell = FindSafeCellNear(map, center, templates,
                    eventDef.observationZoneMarkerId, reservedCells);
                if (!cell.IsValid)
                {
                    error = "no safe spawn cell is available near historical character marker '" + marker.Id + "'.";
                    return false;
                }
                if (character.spawnAtRearOfArmy)
                {
                    HistoricalArmyDef ownArmy = eventDef.armies.First(army => army.armyId == character.armyId);
                    List<IntVec3> ownArmyCells = spawnCellsByArmy[ownArmy];
                    List<IntVec3> ownZoneCells = templates.GetZoneCells(map, ownArmy.spawnZoneMarkerId);
                    List<IntVec3> opposingCells = eventDef.armies
                        .Where(army => army != null && army.armyId != character.armyId)
                        .SelectMany(army => templates.GetZoneCells(map, army.spawnZoneMarkerId))
                        .ToList();
                    IntVec3 rearCell = FindRearCell(map, ownZoneCells, ownArmyCells, opposingCells,
                        center, templates, eventDef.observationZoneMarkerId, reservedCells);
                    if (rearCell.IsValid)
                    {
                        int occupiedArmyCell = ownArmyCells.IndexOf(rearCell);
                        if (occupiedArmyCell >= 0)
                        {
                            ownArmyCells[occupiedArmyCell] = cell;
                            reservedCells.Remove(rearCell);
                            reservedCells.Add(cell);
                        }
                        cell = rearCell;
                    }
                }
                reservedCells.Add(cell);
                characterCells.Add(character, cell);
            }

            Dictionary<string, Faction> factionByArmy = new Dictionary<string, Faction>();
            Dictionary<string, HistoricalArmyRuntime> runtimeByArmy = new Dictionary<string, HistoricalArmyRuntime>();
            Dictionary<string, Pawn> commanderByArmy = new Dictionary<string, Pawn>();
            List<Pawn> spawnedPawns = new List<Pawn>();
            instance.historicalCharacters = instance.historicalCharacters ?? new List<HistoricalCharacterRuntime>();
            try
            {
                foreach (HistoricalArmyDef army in eventDef.armies)
                {
                    Faction faction = ResolveFaction(army, map);
                    if (faction == null)
                        throw new InvalidOperationException("could not resolve faction '" + army.factionDef.defName + "'.");
                    factionByArmy.Add(army.armyId, faction);
                    runtimeByArmy.Add(army.armyId, new HistoricalArmyRuntime
                    {
                        armyId = army.armyId,
                        faction = faction,
                        exitZoneMarkerId = army.exitZoneMarkerId
                    });
                }

                foreach (HistoricalArmyDef army in eventDef.armies)
                {
                    Faction faction = factionByArmy[army.armyId];
                    HistoricalArmyRuntime runtime = runtimeByArmy[army.armyId];
                    List<IntVec3> cells = spawnCellsByArmy[army];
                    int cellIndex = 0;
                    foreach (HistoricalArmyPawnGroup group in army.pawnGroups ?? new List<HistoricalArmyPawnGroup>())
                    {
                        if (group == null || group.count < 0 || group.pawnKindDef == null)
                            throw new InvalidOperationException("army '" + army.armyId + "' has an invalid pawn group.");
                        for (int i = 0; i < group.count; i++)
                        {
                            Pawn pawn = GeneratePawn(group.pawnKindDef, faction, map, null, Gender.Male,
                                group.displayName,
                                group.equipment, ResolveProfile(group.profileDef));
                            Spawn(pawn, cells[cellIndex++], map);
                            runtime.members.Add(pawn);
                            HistoricalReliefUtility.RegisterParticipant(instance, pawn,
                                group.originalHistoricalStateId,
                                instance.eventId + ":" + army.armyId);
                            if (!string.IsNullOrWhiteSpace(army.reserveBattleGroupId)
                                && group.battleGroupId == army.reserveBattleGroupId)
                                runtime.reserveMembers.Add(pawn);
                            if (!string.IsNullOrWhiteSpace(army.secondaryReserveBattleGroupId)
                                && group.battleGroupId == army.secondaryReserveBattleGroupId)
                                runtime.secondaryReserveMembers.Add(pawn);
                            spawnedPawns.Add(pawn);
                            if (group.roleId == "Commander") commanderByArmy[army.armyId] = pawn;
                        }
                    }
                }

                foreach (KeyValuePair<string, Pawn> commander in commanderByArmy)
                    if (runtimeByArmy[commander.Key].faction != null)
                        runtimeByArmy[commander.Key].faction.leader = commander.Value;

                foreach (HistoricalCharacterDef character in eventDef.historicalCharacters
                    ?? new List<HistoricalCharacterDef>())
                {
                    if (!ValidateCharacter(character, eventDef, runtimeByArmy, out error))
                        throw new InvalidOperationException(error);
                    if (instance.historicalCharacters?.Any(record => record?.uniqueId == character.uniqueId) == true
                        || HistoricalEventManager.Current?.HasGeneratedHistoricalCharacter(character.uniqueId) == true)
                        throw new InvalidOperationException("historical character '" + character.uniqueId
                            + "' has already been generated.");

                    HistoricalArmyDef army = eventDef.armies.First(candidate => candidate.armyId == character.armyId);
                    Faction faction = army.factionDef == character.factionDef
                        ? factionByArmy[army.armyId]
                        : ResolveCharacterFaction(character, map);
                    if (faction == null)
                        throw new InvalidOperationException("could not resolve character faction for '"
                            + character.uniqueId + "'.");
                    Pawn pawn = GeneratePawn(character.pawnKindDef, faction, map,
                        character.biologicalAge, character.gender,
                        character.displayName.NullOrEmpty() ? character.fullName : character.displayName,
                        character.equipment,
                        ResolveProfile(character.profileDef));
                    ApplyBiography(pawn, character);
                    Spawn(pawn, characterCells[character], map);
                    spawnedPawns.Add(pawn);
                    runtimeByArmy[character.armyId].members.Add(pawn);
                    instance.historicalCharacters.Add(new HistoricalCharacterRuntime
                    {
                        uniqueId = character.uniqueId,
                        pawn = pawn
                    });
                    if (character.factionDef == faction.def)
                        faction.leader = pawn;
                }

                instance.armies = eventDef.armies.Select(army => runtimeByArmy[army.armyId]).ToList();
                foreach (HistoricalArmyRuntime army in instance.armies)
                {
                    if (army.faction != null) RegisterFaction(instance, army.faction);
                    foreach (Pawn pawn in army.members) RegisterPawn(instance, pawn);
                }
                instance.battlePhasesEligible = DefDatabase<HistoricalBattlePhaseDef>.AllDefsListForReading
                    .Any(phase => phase.eventId == eventDef.defName);
                instance.battlePhase = new HistoricalBattlePhaseRuntime();
                instance.combatantsGenerated = true;
                Log.Message("[RimHistory] Generated " + spawnedPawns.Count + " historical combatant(s) for event '"
                    + eventDef.defName + "' on Tile " + instance.targetTileId + ".");
                return true;
            }
            catch (Exception exception)
            {
                foreach (Pawn pawn in spawnedPawns.Where(pawn => pawn != null && !pawn.Destroyed).ToList())
                    pawn.Destroy(DestroyMode.Vanish);
                instance.historicalCharacters?.RemoveAll(character => character?.pawn == null
                    || character.pawn.Destroyed);
                instance.armies = new List<HistoricalArmyRuntime>();
                instance.historicalArmyPawns?.RemoveAll(pawn => pawn == null || pawn.Destroyed);
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        private static bool ValidateCharacter(HistoricalCharacterDef character, HistoricalEventDef eventDef,
            Dictionary<string, HistoricalArmyRuntime> runtimeByArmy, out string error)
        {
            error = null;
            if (character == null || character.eventId != eventDef.defName
                || string.IsNullOrWhiteSpace(character.uniqueId) || character.pawnKindDef == null
                || character.factionDef == null || string.IsNullOrWhiteSpace(character.fullName))
            {
                error = "a historical character definition is incomplete or belongs to a different event.";
                return false;
            }
            if (!runtimeByArmy.ContainsKey(character.armyId))
            {
                error = "historical character '" + character.uniqueId + "' references unknown army '"
                    + character.armyId + "'.";
                return false;
            }
            if ((eventDef.historicalCharacters ?? new List<HistoricalCharacterDef>())
                .Count(candidate => candidate != null && candidate.uniqueId == character.uniqueId) != 1)
            {
                error = "historical character ID '" + character.uniqueId + "' is duplicated in the event.";
                return false;
            }
            return true;
        }

        private static Faction ResolveFaction(HistoricalArmyDef army, Map map)
        {
            FactionManager manager = Find.World?.factionManager;
            if (manager == null) return null;
            if (army.useExistingWorldFaction)
                return manager.AllFactionsListForReading.FirstOrDefault(faction => faction?.def == army.factionDef);

            Faction factionForEvent = FactionGenerator.NewGeneratedFactionWithRelations(
                map.Tile.Layer, army.factionDef, new List<FactionRelation>(), true);
            if (factionForEvent != null)
            {
                factionForEvent.Name = army.label;
                manager.Add(factionForEvent);
            }
            return factionForEvent;
        }

        private static Faction ResolveCharacterFaction(HistoricalCharacterDef character, Map map)
        {
            FactionManager manager = Find.World?.factionManager;
            Faction faction = manager?.AllFactionsListForReading
                .FirstOrDefault(candidate => candidate?.def == character.factionDef);
            if (faction != null) return faction;
            Faction generated = FactionGenerator.NewGeneratedFactionWithRelations(
                map.Tile.Layer, character.factionDef, new List<FactionRelation>(), true);
            if (generated != null) manager?.Add(generated);
            return generated;
        }

        internal static Pawn GeneratePawn(PawnKindDef pawnKind, Faction faction, Map map,
            float? age, Gender? gender, string name, List<HistoricalGearEntry> equipment,
            HistoricalSoldierProfileDef profile = null)
        {
            PawnGenerationRequest request = new PawnGenerationRequest(pawnKind, faction,
                PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true,
                canGeneratePawnRelations: false,
                forceNoIdeo: true,
                forceNoGear: true,
                dontGiveWeapon: true,
                fixedBiologicalAge: age,
                fixedChronologicalAge: age,
                fixedGender: gender);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) throw new InvalidOperationException("PawnGenerator returned no pawn for " + pawnKind.defName + ".");
            if (!string.IsNullOrWhiteSpace(name)) pawn.Name = new NameSingle(name, false);
            if (profile != null) ApplyProfile(pawn, profile);
            ApplyEquipment(pawn, equipment, profile);
            return pawn;
        }

        private static HistoricalSoldierProfileDef ResolveProfile(string defName)
        {
            if (string.IsNullOrWhiteSpace(defName)) return null;
            HistoricalSoldierProfileDef profile = DefDatabase<HistoricalSoldierProfileDef>.GetNamedSilentFail(defName);
            if (profile == null) Log.Warning("[RimHistory] Historical soldier profile '" + defName + "' was not found. Default pawn generation will be used.");
            return profile;
        }

        private static void ApplyProfile(Pawn pawn, HistoricalSoldierProfileDef profile)
        {
            if (pawn?.skills != null)
            {
                pawn.skills.GetSkill(SkillDefOf.Melee).Level = Rand.Range(profile.meleeMin, profile.meleeMax + 1);
                pawn.skills.GetSkill(SkillDefOf.Shooting).Level = Rand.Range(profile.shootingMin, profile.shootingMax + 1);
            }
            if (pawn?.story?.traits == null) return;
            TraitDef wimp = DefDatabase<TraitDef>.GetNamedSilentFail("Wimp");
            List<TraitDef> forbidden = (profile.forbiddenTraits ?? new List<TraitDef>()).ToList();
            if (wimp != null && !forbidden.Contains(wimp)) forbidden.Add(wimp);
            foreach (Trait existing in pawn.story.traits.allTraits.ToList())
                if (forbidden.Contains(existing.def) || (profile.clearTraits ?? new List<TraitDef>()).Contains(existing.def))
                    pawn.story.traits.RemoveTrait(existing);
            List<Trait> forced = (profile.forcedTraits ?? new List<HistoricalTraitEntry>())
                .Where(entry => entry?.traitDef != null)
                .Select(entry => new Trait(entry.traitDef, entry.degree, true)).ToList();
            foreach (Trait trait in forced) RemoveConflictingTraits(pawn, trait.def);
            foreach (Trait trait in forced)
                if (!pawn.story.traits.allTraits.Any(existing => existing.def == trait.def))
                    pawn.story.traits.GainTrait(trait, false);

            List<HistoricalTraitEntry> candidates = (profile.randomTraits ?? new List<HistoricalTraitEntry>())
                .Where(entry => entry?.traitDef != null
                    && !(profile.forbiddenTraits ?? new List<TraitDef>()).Contains(entry.traitDef)
                    && !pawn.story.traits.allTraits.Any(existing => existing.def == entry.traitDef)
                    && !forced.Any(existing => TraitsConflict(existing.def, entry.traitDef)))
                .OrderBy(_ => Rand.Value).ToList();
            int wanted = profile.randomTraitCountMax <= profile.randomTraitCountMin
                ? profile.randomTraitCountMin : Rand.Range(profile.randomTraitCountMin, profile.randomTraitCountMax + 1);
            int added = 0;
            foreach (HistoricalTraitEntry entry in candidates)
            {
                if (added >= wanted) break;
                if (pawn.story.traits.allTraits.Any(existing => TraitsConflict(existing.def, entry.traitDef))) continue;
                pawn.story.traits.GainTrait(new Trait(entry.traitDef, entry.degree, true), false);
                added++;
            }
        }

        private static void RemoveConflictingTraits(Pawn pawn, TraitDef traitDef)
        {
            foreach (Trait existing in pawn.story.traits.allTraits.ToList())
                if (existing.def == traitDef || TraitsConflict(existing.def, traitDef))
                    pawn.story.traits.RemoveTrait(existing);
        }

        private static bool TraitsConflict(TraitDef first, TraitDef second) => first != null && second != null
            && ((first.conflictingTraits != null && first.conflictingTraits.Contains(second))
                || (second.conflictingTraits != null && second.conflictingTraits.Contains(first)));

        private static void ApplyBiography(Pawn pawn, HistoricalCharacterDef character)
        {
            foreach (HistoricalSkillEntry skill in character.skills ?? new List<HistoricalSkillEntry>())
            {
                if (skill?.skillDef == null || pawn.skills?.GetSkill(skill.skillDef) == null) continue;
                SkillRecord record = pawn.skills.GetSkill(skill.skillDef);
                record.Level = Math.Max(0, Math.Min(20, skill.level));
                record.passion = skill.passion;
            }
            foreach (HistoricalTraitEntry trait in character.traits ?? new List<HistoricalTraitEntry>())
                if (trait?.traitDef != null && pawn.story?.traits != null)
                    pawn.story.traits.GainTrait(new Trait(trait.traitDef, trait.degree, true), false);
        }

        internal static bool TryGenerateReinforcements(HistoricalEventInstance instance,
            HistoricalEventDef eventDef, HistoricalArmyDef armyDef, HistoricalArmyRuntime runtime,
            Map map, int count, out string error)
        {
            error = null;
            if (instance == null || eventDef == null || armyDef == null || runtime == null || map == null
                || count < 1 || armyDef.reinforcementPawnGroups == null
                || armyDef.reinforcementPawnGroups.Count == 0)
            {
                error = "reinforcement configuration or request is invalid.";
                return false;
            }

            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker marker = templates?.GetRequiredMarker(map,
                armyDef.reinforcementSpawnZoneMarkerId, "ReinforcementSpawnZone", "Zone");
            if (templates == null || marker == null)
            {
                error = "the reinforcement spawn marker is missing or invalid.";
                return false;
            }

            List<IntVec3> cells = templates.GetZoneCells(map, marker.Id)
                .Where(cell => IsSafeSpawnCell(map, cell, templates, eventDef.observationZoneMarkerId))
                .ToList();
            Shuffle(cells);
            if (cells.Count < count)
            {
                error = "reinforcement marker '" + marker.Id + "' has only " + cells.Count
                    + " usable cells for " + count + " pawns.";
                return false;
            }

            List<HistoricalReinforcementGroup> groups = armyDef.reinforcementPawnGroups;
            int totalWeight = groups.Where(group => group?.pawnKindDef != null && group.weight > 0)
                .Sum(group => group.weight);
            if (totalWeight <= 0)
            {
                error = "reinforcement groups have no valid positive weight.";
                return false;
            }
            int[] allocations = new int[groups.Count];
            List<KeyValuePair<int, double>> remainders = new List<KeyValuePair<int, double>>();
            int allocated = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                HistoricalReinforcementGroup group = groups[i];
                if (group?.pawnKindDef == null || group.weight <= 0) continue;
                double exact = (double)count * group.weight / totalWeight;
                allocations[i] = (int)Math.Floor(exact);
                allocated += allocations[i];
                remainders.Add(new KeyValuePair<int, double>(i, exact - allocations[i]));
            }
            foreach (KeyValuePair<int, double> remainder in remainders.OrderByDescending(item => item.Value)
                .Take(count - allocated)) allocations[remainder.Key]++;

            List<Pawn> batch = new List<Pawn>();
            try
            {
                int cellIndex = 0;
                for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++)
                {
                    HistoricalReinforcementGroup group = groups[groupIndex];
                    for (int i = 0; i < allocations[groupIndex]; i++)
                    {
                        Pawn pawn = GeneratePawn(group.pawnKindDef, runtime.faction, map,
                            null, Gender.Male, group.displayName, group.equipment, ResolveProfile(group.profileDef));
                        batch.Add(pawn);
                        Spawn(pawn, cells[cellIndex++], map);
                    }
                }
                foreach (Pawn pawn in batch)
                {
                    runtime.members.Add(pawn);
                    RegisterPawn(instance, pawn);
                }
                return true;
            }
            catch (Exception exception)
            {
                foreach (Pawn pawn in batch.Where(pawn => pawn != null && !pawn.Destroyed).ToList())
                    pawn.Destroy(DestroyMode.Vanish);
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        internal static void ApplyEquipment(Pawn pawn, List<HistoricalGearEntry> equipment,
            HistoricalSoldierProfileDef profile = null)
        {
            foreach (HistoricalGearEntry entry in equipment ?? new List<HistoricalGearEntry>())
            {
                if (entry?.thingDef == null) continue;
                ThingDef stuff = entry.stuffDef;
                if (stuff == null && entry.thingDef.MadeFromStuff)
                    stuff = GenStuff.DefaultStuffFor(entry.thingDef);
                Thing thing = ThingMaker.MakeThing(entry.thingDef, stuff);
                bool isHelmet = entry.slot == "Apparel" && entry.thingDef.apparel?.bodyPartGroups?
                    .Any(group => group?.defName?.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0) == true;
                if (profile != null && entry.slot == "Apparel"
                    && Rand.Value > (isHelmet ? profile.helmetChance : profile.bodyArmorChance))
                {
                    thing.Destroy(DestroyMode.Vanish);
                    continue;
                }
                CompQuality quality = thing.TryGetComp<CompQuality>();
                if (profile != null && quality != null)
                {
                    QualityCategory min = entry.slot == "Weapon" ? profile.weaponQualityMin : profile.armorQualityMin;
                    QualityCategory max = entry.slot == "Weapon" ? profile.weaponQualityMax : profile.armorQualityMax;
                    quality.SetQuality((QualityCategory)Rand.Range((int)min, (int)max + 1), ArtGenerationContext.Outsider);
                }
                else if (profile != null && MissingQualityWarnings.Add(entry.thingDef.defName))
                    Log.Warning("[RimHistory] Historical gear '" + entry.thingDef.defName
                        + "' has no CompQuality. Its original quality behavior was kept.");
                if (entry.slot == "Weapon")
                {
                    if (!(thing is ThingWithComps weapon) || pawn.equipment == null)
                        throw new InvalidOperationException("Could not equip weapon " + entry.thingDef.defName + ".");
                    pawn.equipment.AddEquipment(weapon);
                }
                else if (entry.slot == "Apparel")
                {
                    if (!(thing is Apparel apparel) || pawn.apparel == null)
                        throw new InvalidOperationException("Could not equip apparel " + entry.thingDef.defName + ".");
                    pawn.apparel.Wear(apparel, false, false);
                }
                else
                    throw new InvalidOperationException("Unsupported equipment slot '" + entry.slot + "'.");
            }
        }

        internal static bool IsSafeSpawnCell(Map map, IntVec3 cell,
            EasternZhouLocalTerrainLayoutWorldComponent templates, string observationZoneId)
        {
            if (!cell.InBounds(map) || !cell.Standable(map)
                || cell.GetEdifice(map) != null
                || templates.IsCellInMarkerZone(map, observationZoneId, cell)) return false;
            return !map.thingGrid.ThingsListAt(cell).Any(thing => thing is Pawn
                || thing.def.passability == Traversability.Impassable);
        }

        private static IntVec3 FindSafeCellNear(Map map, IntVec3 center,
            EasternZhouLocalTerrainLayoutWorldComponent templates, string observationZoneId,
            HashSet<IntVec3> reservedCells) => map.AllCells
                .Where(cell => cell.DistanceToSquared(center) <= 144
                    && !reservedCells.Contains(cell)
                    && IsSafeSpawnCell(map, cell, templates, observationZoneId))
                .OrderBy(cell => cell.DistanceToSquared(center))
                .DefaultIfEmpty(IntVec3.Invalid).First();

        private static IntVec3 FindRearCell(Map map, List<IntVec3> ownZoneCells,
            List<IntVec3> ownArmyCells, List<IntVec3> opposingCells, IntVec3 markerCell,
            EasternZhouLocalTerrainLayoutWorldComponent templates, string observationZoneId,
            HashSet<IntVec3> reservedCells) => (ownZoneCells ?? new List<IntVec3>())
                .Where(cell => IsSafeSpawnCell(map, cell, templates, observationZoneId)
                    && (!reservedCells.Contains(cell) || ownArmyCells.Contains(cell)))
                .OrderByDescending(cell => opposingCells != null && opposingCells.Count > 0
                    ? opposingCells.Average(opponent => cell.DistanceToSquared(opponent))
                    : cell.DistanceToSquared(markerCell))
                .ThenByDescending(cell => cell.DistanceToSquared(markerCell))
                .DefaultIfEmpty(IntVec3.Invalid).First();

        internal static void Shuffle<T>(IList<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int swap = Rand.Range(0, i + 1);
                T current = items[i];
                items[i] = items[swap];
                items[swap] = current;
            }
        }

        internal static void Spawn(Pawn pawn, IntVec3 cell, Map map)
        {
            if (pawn == null || !cell.InBounds(map) || !cell.Standable(map))
                throw new InvalidOperationException("A historical pawn could not be placed on a valid standable cell.");
            GenSpawn.Spawn(pawn, cell, map, WipeMode.Vanish);
            if (!pawn.Spawned || pawn.Map != map)
                throw new InvalidOperationException("A historical pawn did not spawn on the event map.");
        }

        internal static void RegisterFaction(HistoricalEventInstance instance, Faction faction)
        {
            instance.historicalArmyFactions = instance.historicalArmyFactions ?? new List<Faction>();
            if (!instance.historicalArmyFactions.Contains(faction))
                instance.historicalArmyFactions.Add(faction);
        }

        internal static void RegisterPawn(HistoricalEventInstance instance, Pawn pawn)
        {
            instance.historicalArmyPawns = instance.historicalArmyPawns ?? new List<Pawn>();
            if (!instance.historicalArmyPawns.Contains(pawn))
                instance.historicalArmyPawns.Add(pawn);
            HistoricalReliefUtility.RegisterParticipant(instance, pawn);
            HistoricalEnvironmentalProtectionUtility.RegisterPawn(instance, pawn);
            HistoricalEventManager.Current?.RegisterHistoricalPopulationPawn(pawn);
        }

        internal static void RegisterPawn(HistoricalEventInstance instance, Pawn pawn,
            string displayName, string labelPolicy = "Default")
        {
            RegisterPawn(instance, pawn);
            HistoricalReliefUtility.SetPresentation(instance, pawn, displayName, labelPolicy);
        }
    }
}
