using System.Linq;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.Sound;

namespace RimHistory.Core
{
    public static class HistoricalCinematicDebugActions
    {
        private static HistoricalEventInstance ActiveBattle => Find.CurrentMap?.Tile.Valid == true
            ? HistoricalEventManager.Current?.GetLiveEventForTile((int)Find.CurrentMap.Tile) : null;

        [DebugAction("HCE", "Inspect historical battle phase")]
        public static void InspectBattlePhase() => Log.Message("[RimHistory] "
            + HistoricalBattlePhaseController.Inspect(ActiveBattle));

        [DebugAction("HCE", "Release royal bodyguards")]
        public static void ReleaseRoyalBodyguards()
        {
            if (!HistoricalBattlePhaseController.ReleaseReserveFromDevMode(ActiveBattle))
                Log.Warning("[RimHistory] No active HCE-005 reserve could be released.");
        }

        [DebugAction("HCE", "Release protected commander")]
        public static void ReleaseProtectedCommander()
        {
            if (!HistoricalBattlePhaseController.ReleaseCommanderFromDevMode(ActiveBattle))
                Log.Warning("[RimHistory] No active HCE-005 commander could be released.");
        }

        [DebugAction("HCE", "Reset historical battle control")]
        public static void ResetHistoricalBattleControl()
        {
            if (!HistoricalBattlePhaseController.ResetFromDevMode(ActiveBattle))
                Log.Warning("[RimHistory] No active HCE-005 battle control was reset.");
        }

        [DebugAction("HCE", "Trigger battle phase narration preview")]
        public static void TriggerBattlePhaseNarration()
        {
            if (!HistoricalBattlePhaseController.TriggerNarrationFromDevMode(ActiveBattle, "BodyguardsEngaged"))
                Log.Warning("[RimHistory] No battle phase narration is configured for preview.");
        }

        [DebugAction("HCE", "Preview Zheng and King You dialogue")]
        public static void PreviewZhengInternalDialogue() =>
            PreviewDialogue("HCE_Lishan_KingYou_DukeHuan_InternalDialogue", "Zheng internal dialogue");

        [DebugAction("HCE", "Spawn Duke Huan preview pawn")]
        public static void SpawnDukeHuanPreviewPawn()
        {
            Map map = Find.CurrentMap;
            HistoricalCharacterDef character = DefDatabase<HistoricalCharacterDef>.GetNamedSilentFail("HR_Lishan_DukeHuanOfZheng");
            Faction faction = Find.FactionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item?.def == character?.factionDef);
            if (map == null || character?.pawnKindDef == null || faction == null)
            {
                Log.Warning("[RimHistory] Zheng Huan preview needs a loaded map and Royal faction.");
                return;
            }
            IntVec3 origin = Find.Selector?.SingleSelectedThing?.Position ?? map.Center;
            IntVec3 cell = map.AllCells.Where(candidate => candidate.Standable(map)
                    && candidate.GetEdifice(map) == null && candidate.GetFirstThing<Pawn>(map) == null)
                .OrderBy(candidate => candidate.DistanceToSquared(origin)).FirstOrDefault();
            if (!cell.IsValid) { Log.Warning("[RimHistory] No cell is available for the Zheng Huan preview."); return; }
            try
            {
                HistoricalSoldierProfileDef profile = DefDatabase<HistoricalSoldierProfileDef>
                    .GetNamedSilentFail(character.profileDef);
                Pawn pawn = HistoricalArmyGenerator.GeneratePawn(character.pawnKindDef, faction, map,
                    character.biologicalAge, character.gender, character.fullName, character.equipment, profile);
                GenSpawn.Spawn(pawn, cell, map);
                Log.Message("[RimHistory] Spawned an unregistered Zheng Huan preview. It is excluded from event and relief records.");
            }
            catch (System.Exception exception)
            {
                Log.Warning("[RimHistory] Zheng Huan preview failed: " + exception.GetBaseException().Message);
            }
        }

        [DebugAction("HCE", "Inspect selected historical burial identity")]
        public static void InspectSelectedHistoricalBurialIdentity()
        {
            Corpse corpse = Find.Selector?.SingleSelectedThing as Corpse;
            if (!HistoricalReliefUtility.TryGetHistoricalBurialIdentity(corpse, out HistoricalBurialIdentity identity))
            {
                Log.Message("[RimHistory] The selected thing has no important historical burial identity.");
                return;
            }
            Log.Message("[RimHistory] Burial identity character=" + identity.historicalCharacterId
                + " event=" + identity.historicalEventId + " state=" + identity.originalHistoricalStateId
                + " rank=" + identity.burialRank + " profile=" + identity.burialProfileId
                + " eligible=" + identity.eligibleForCeremonialBurial
                + " actuallyDied=" + identity.pawnActuallyDied);
        }

        [DebugAction("HCE", "Spawn Royal Huben profile preview")]
        public static void SpawnRoyalHubenProfilePreview()
        {
            Map map = Find.CurrentMap;
            HistoricalArmyDef armyDef = DefDatabase<HistoricalArmyDef>.AllDefsListForReading
                .FirstOrDefault(def => def.eventId == "HE_LishanBattle" && def.armyId == "lishan_zhou");
            HistoricalArmyPawnGroup group = armyDef?.pawnGroups?.FirstOrDefault(item => item?.profileDef == "RoyalHubenElite");
            Faction faction = Find.FactionManager?.AllFactionsListForReading
                .FirstOrDefault(item => item?.def == armyDef?.factionDef);
            if (map == null || group?.pawnKindDef == null || faction == null)
            {
                Log.Warning("[RimHistory] Royal Huben preview needs a loaded map and existing Royal faction.");
                return;
            }
            IntVec3 origin = Find.Selector?.SingleSelectedThing?.Position ?? map.Center;
            IntVec3 cell = map.AllCells.Where(candidate => candidate.InBounds(map) && candidate.Standable(map)
                    && candidate.GetEdifice(map) == null && candidate.GetFirstThing<Pawn>(map) == null)
                .OrderBy(candidate => candidate.DistanceToSquared(origin)).FirstOrDefault();
            if (!cell.IsValid) { Log.Warning("[RimHistory] No cell is available for the profile preview pawn."); return; }
            try
            {
                Pawn pawn = HistoricalArmyGenerator.GeneratePawn(group.pawnKindDef, faction, map,
                    null, Gender.Male, null, group.equipment, DefDatabase<HistoricalSoldierProfileDef>.GetNamedSilentFail(group.profileDef));
                GenSpawn.Spawn(pawn, cell, map);
                Log.Message("[RimHistory] Spawned an unregistered Royal Huben profile preview at " + cell + ". Remove it after inspection.");
            }
            catch (System.Exception exception)
            {
                Log.Warning("[RimHistory] Profile preview failed: " + exception.GetBaseException().Message);
            }
        }

        [DebugAction("HCE", "Inspect selected pawn profile")]
        public static void InspectSelectedPawnProfile()
        {
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (pawn == null) { Log.Message("[RimHistory] Select a pawn to inspect its generated skills, traits, and gear quality."); return; }
            string traits = pawn.story?.traits?.allTraits == null ? "none"
                : string.Join(", ", pawn.story.traits.allTraits.Select(trait => trait.Label));
            string gear = string.Join(", ", pawn.equipment?.AllEquipmentListForReading
                .Concat(pawn.apparel?.WornApparel ?? Enumerable.Empty<Apparel>())
                .Select(thing => thing.LabelShort + "=" + (thing.TryGetComp<CompQuality>()?.Quality.ToString() ?? "no quality"))
                ?? Enumerable.Empty<string>());
            Log.Message("[RimHistory] " + pawn.LabelShort + " Melee=" + pawn.skills?.GetSkill(SkillDefOf.Melee)?.Level
                + " Shooting=" + pawn.skills?.GetSkill(SkillDefOf.Shooting)?.Level + " traits=" + traits + " gear=" + gear);
        }

        [DebugAction("HCE", "Inspect historical environmental protection")]
        public static void InspectHistoricalEnvironmentalProtection()
        {
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            Log.Message("[RimHistory] " + HistoricalEnvironmentalProtectionUtility.Inspect(pawn));
        }

        [DebugAction("HCE", "Inspect event environmental protection")]
        public static void InspectEventEnvironmentalProtection()
        {
            HistoricalEventInstance instance = ActiveBattle;
            if (instance == null)
            {
                Log.Message("[RimHistory] No active historical event is associated with this map.");
                return;
            }
            List<Pawn> registered = (instance.historicalArmyPawns ?? new List<Pawn>())
                .Concat((instance.armies ?? new List<HistoricalArmyRuntime>())
                    .Where(army => army != null).SelectMany(army => army.members ?? new List<Pawn>()))
                .Where(pawn => pawn != null).Distinct().ToList();
            int protectedCount = registered.Count(pawn => HistoricalEnvironmentalProtectionUtility.TryGetProtectionDef(
                pawn, out HistoricalEnvironmentalProtectionDef _));
            Log.Message("[RimHistory] Event=" + instance.eventId + " registered=" + registered.Count
                + " protected=" + protectedCount + " unprotected=" + (registered.Count - protectedCount)
                + " dead=" + registered.Count(pawn => pawn.Dead) + " protectionDef="
                + (instance.Definition?.environmentalProtectionDef?.defName ?? "default fallback"));
        }

        [DebugAction("HCE", "Preview Lishan historical dialogue")]
        public static void PreviewLishanDialogue()
        {
            PreviewDialogue("HCE_Lishan_PreBattleDialogue", "dialogue");
        }

        [DebugAction("HCE", "Preview Lishan Prologue")]
        public static void PreviewLishanPrologue() => PreviewSection("prologue-wide-shot", "西周的黄昏",
            "HCE_Lishan_PrologueNarration", "prologue");

        [DebugAction("HCE", "Preview Lishan Army Entrance")]
        public static void PreviewLishanArmyEntrance() => PreviewSection("army-arrival-wide-shot", "大军抵达",
            "HCE_Lishan_ArmyArrivalNarration", "army entrance");

        [DebugAction("HCE", "Preview Lishan Battle Start")]
        public static void PreviewLishanBattleStart() => PreviewSection("battlefield-wide-before-battle", "战争前夕",
            "HCE_Lishan_BattleDeclaration", "battle start");

        [DebugAction("HCE", "Preview Lishan Epilogue")]
        public static void PreviewLishanEpilogue() => PreviewSection("epilogue-battlefield-shot", "西周覆灭",
            "HCE_Lishan_EpilogueNarration", "epilogue");

        private static void PreviewSection(string stageId, string title, string dialogueDefName, string label)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager == null) return;
            if (!manager.TryStartCinematicPresentationPreview("HCE_Lishan_PreBattle", stageId,
                    title, out string presentationError)
                && stageId != "epilogue-battlefield-shot")
                Log.Warning("[RimHistory] Could not preview Lishan " + label + " camera: " + presentationError);
            if (stageId == "epilogue-battlefield-shot"
                && !manager.TryStartCinematicPresentationPreview("HCE_Lishan_Epilogue", stageId,
                    title, out presentationError))
                Log.Warning("[RimHistory] Could not preview Lishan " + label + " camera: " + presentationError);
            PreviewDialogue(dialogueDefName, label);
        }

        private static void PreviewDialogue(string defName, string label)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartDialoguePreview(defName, out string error))
                Log.Warning("[RimHistory] Could not preview Lishan " + label + ": " + error);
        }

        [DebugAction("HCE", "Inspect dialogue state")]
        public static void InspectDialogueState()
        {
            HistoricalCinematicInstance instance = HistoricalCinematicManager.Current?.ActiveDialogueInstance;
            HistoricalDialoguePlayback playback = instance?.dialoguePlayback;
            if (playback == null) { Log.Message("[RimHistory] No active dialogue."); return; }
            Log.Message("[RimHistory] Dialogue=" + playback.dialogueDefName + " line="
                + (playback.currentLineIndex + 1) + "/" + playback.LineCount + " speaker="
                + playback.CurrentLine?.speakerActorId + " state=" + playback.state + " auto="
                + playback.autoAdvance + " paused=" + playback.dialoguePaused + " remaining="
                + playback.remainingHoldTime.ToString("0.0") + "s.");
        }

        [DebugAction("HCE", "Inspect historical dialogue pause state")]
        public static void InspectDialoguePauseState()
        {
            HistoricalCinematicInstance instance = HistoricalCinematicManager.Current?.ActiveDialogueInstance;
            HistoricalDialoguePlayback playback = instance?.dialoguePlayback;
            if (playback == null) { Log.Message("[RimHistory] No active dialogue pause state."); return; }
            Log.Message("[RimHistory] DialogueInstance=" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(playback)
                + " CinematicInstance=" + instance.eventId + " dialogue=" + playback.dialogueDefName
                + " mode=" + playback.PlaybackMode + " readingLine=" + (playback.currentLineIndex + 1)
                + " highestReached=" + (playback.highestReachedLineIndex + 1)
                + " highestCompleted=" + (playback.highestCompletedLineIndex + 1)
                + " speed=" + playback.readingSpeedMultiplier.ToString("0.##") + "x"
                + " gameSpeed=" + (Find.TickManager?.CurTimeSpeed.ToString() ?? "unavailable")
                + " previousSpeed=" + playback.previousTimeSpeed + " pauseRequested=" + playback.pauseRequested
                + " pauseOwned=" + playback.pauseOwnedByDialogue + " wasAlreadyPaused=" + playback.wasPausedBeforeDialogue
                + " autoAdvancePaused=" + playback.autoAdvancePaused + " completed=" + playback.dialogueCompleted + ".");
        }

        [DebugAction("HCE", "Release historical dialogue pause")]
        public static void ReleaseHistoricalDialoguePause()
        {
            HistoricalDialoguePlayback playback = HistoricalCinematicManager.Current?.ActiveDialogueInstance?.dialoguePlayback;
            if (playback == null)
            {
                Log.Message("[RimHistory] No historical dialogue currently owns or requests a pause.");
                return;
            }
            HistoricalDialoguePauseController.EmergencyRelease(playback);
            Log.Warning("[RimHistory] Released the historical dialogue pause and switched the active dialogue to continuous playback.");
        }

        [DebugAction("HCE", "Advance dialogue line")]
        public static void AdvanceDialogueLine() =>
            HistoricalCinematicManager.Current?.ActiveDialogueInstance?.dialoguePlayback?.RevealOrAdvance();

        [DebugAction("HCE", "Toggle dialogue speech bubbles")]
        public static void ToggleDialogueSpeechBubbles() => HistoricalCinematicManager.Current?.ToggleSpeechBubbles();

        [DebugAction("HCE", "Inspect active cinematic")]
        public static void InspectActiveCinematic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance == null)
            {
                Log.Message("[RimHistory] No active HCE instance.");
                return;
            }
            HistoricalCinematicDef def = DefDatabase<HistoricalCinematicDef>.GetNamedSilentFail(instance.cinematicDefName);
            string stage = def?.stages != null && instance.currentStageIndex >= 0
                && instance.currentStageIndex < def.stages.Count ? def.stages[instance.currentStageIndex].type : "Complete";
            Log.Message("[RimHistory] HCE " + instance.cinematicDefName + " event=" + instance.eventId
                + " state=" + instance.state + " stage=" + stage + " elapsed=" + instance.stageElapsedTicks
                + " actors=" + instance.actors.Count + " held=" + instance.actors.Count(actor => actor.holding)
                + " moving=" + instance.actors.Count(actor => actor.pawn?.pather?.Moving == true) + ".");
        }

        [DebugAction("HCE", "Complete current cinematic stage")]
        public static void CompleteCurrentStage()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance != null) manager.CompleteCurrentStage(instance);
        }

        [DebugAction("HCE", "Release all cinematic actors")]
        public static void ReleaseAllActors()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            foreach (HistoricalCinematicInstance instance in manager?.ActiveInstances.ToList()
                ?? Enumerable.Empty<HistoricalCinematicInstance>())
                manager.ReleaseAllActors(instance);
        }

        [DebugAction("HCE", "Abort active cinematic")]
        public static void AbortActiveCinematic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCinematicInstance instance = manager?.ActiveInstances.FirstOrDefault();
            if (instance != null) manager.AbortForEvent(instance.eventId, "aborted from Dev Mode");
        }

        [DebugAction("HCE", "Preview cinematic title and camera")]
        public static void PreviewCinematicPresentation()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartPresentationPreview(out string error))
                Log.Warning("[RimHistory] Presentation preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera focus on selected pawn")]
        public static void PreviewCameraFocus()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (manager != null && !manager.TryStartCameraPreview(pawn, "Close", false, out string error))
                Log.Warning("[RimHistory] Camera focus preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera follow selected pawn")]
        public static void PreviewCameraFollow()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            Pawn pawn = Find.Selector?.SingleSelectedThing as Pawn;
            if (manager != null && !manager.TryStartCameraPreview(pawn, "Medium", true, out string error))
                Log.Warning("[RimHistory] Camera follow preview failed: " + error);
        }

        [DebugAction("HCE", "Preview camera zoom Close")]
        public static void PreviewCameraZoomClose() => PreviewZoom("Close");
        [DebugAction("HCE", "Preview camera zoom Medium")]
        public static void PreviewCameraZoomMedium() => PreviewZoom("Medium");
        [DebugAction("HCE", "Preview camera zoom Wide")]
        public static void PreviewCameraZoomWide() => PreviewZoom("Wide");
        [DebugAction("HCE", "Preview camera zoom Overview")]
        public static void PreviewCameraZoomOverview() => PreviewZoom("Overview");

        private static void PreviewZoom(string preset)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartZoomPreview(preset, out string error))
                Log.Warning("[RimHistory] Camera zoom preview failed: " + error);
        }

        [DebugAction("HCE", "Play historical test sound")]
        public static void PlayHistoricalTestSound()
        {
            SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail("MechanoidsWakeUp");
            if (sound == null) { Log.Warning("[RimHistory] Vanilla test SoundDef MechanoidsWakeUp was not found."); return; }
            SoundStarter.PlayOneShotOnCamera(sound, Find.CurrentMap);
        }

        [DebugAction("HCE", "Play historical test music")]
        public static void PlayHistoricalTestMusic()
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            if (manager != null && !manager.TryStartMusicPreview(out string error))
                Log.Warning("[RimHistory] Music preview failed: " + error);
        }

        [DebugAction("HCE", "Stop all historical presentation")]
        public static void StopAllHistoricalPresentation() => HistoricalCinematicManager.Current?.ResetPresentation();

        [DebugAction("HCE", "Toggle cinematic letterbox")]
        public static void ToggleCinematicLetterbox() => HistoricalCinematicManager.Current?.TogglePresentationLetterbox();

        [DebugAction("HCE", "Reset cinematic presentation")]
        public static void ResetCinematicPresentation() => HistoricalCinematicManager.Current?.ResetPresentation();
    }
}
