using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Transient display data for one line. The map target always remains the actual speaker.</summary>
    internal sealed class HistoricalDialoguePresentation
    {
        public Pawn actualSpeakerPawn;
        public string representedCharacterId;
        public string displayName;
        public string displayTitle;
        public string factionLabel;
        public string representationNote;
        public Texture portraitTexture;
        public string portraitSource;
        public Pawn cinematicTargetPawn;
        public bool isRepresentativeDialogue;
    }

    /// <summary>Resolves optional historical portraits while retaining the actual Pawn for cinematic actions.</summary>
    internal static class HistoricalPortraitResolver
    {
        private static readonly Dictionary<string, Texture> TextureCache = new Dictionary<string, Texture>();
        private static readonly HashSet<string> MissingTexturePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static HistoricalDialoguePresentation Resolve(HistoricalCinematicInstance instance,
            HistoricalDialogueLine line, Pawn actualSpeakerPawn)
        {
            HistoricalCinematicManager manager = HistoricalCinematicManager.Current;
            HistoricalCharacterDef represented = FindCharacter(line?.representedCharacterId);
            HistoricalCharacterDef speakerCharacter = FindCharacter(line?.speakerActorId);
            Pawn representedPawn = !string.IsNullOrWhiteSpace(line?.representedActorId)
                ? manager?.GetActor(instance, line.representedActorId)?.pawn
                : represented == null ? null : manager?.GetActor(instance, represented.cinematicActorId)?.pawn;

            string representedId = represented?.uniqueId ?? line?.representedCharacterId;
            bool sameCharacter = represented != null && speakerCharacter != null
                && string.Equals(represented.uniqueId, speakerCharacter.uniqueId, StringComparison.OrdinalIgnoreCase);
            if (represented == null && !string.IsNullOrWhiteSpace(line?.representedActorId))
                sameCharacter = string.Equals(line.representedActorId, line.speakerActorId, StringComparison.Ordinal);
            else if (represented == null && !string.IsNullOrWhiteSpace(line?.representedCharacterId))
                sameCharacter = string.Equals(line.representedCharacterId, line.speakerActorId, StringComparison.OrdinalIgnoreCase);
            bool representative = !string.IsNullOrWhiteSpace(representedId) && !sameCharacter;

            Texture portrait = null;
            string source = null;
            if (TryLoad(line?.portraitPath, out portrait)) source = "ExplicitOverride";
            if (portrait == null && represented != null
                && TryCharacterPortrait(represented, line?.portraitVariant, out portrait))
                source = HasVariant(represented, line?.portraitVariant) ? "RepresentedCharacterVariant" : "RepresentedCharacterDefault";
            if (portrait == null && representedPawn != null)
            {
                portrait = PawnPortrait(representedPawn);
                if (portrait != null) source = "RepresentedPawn";
            }
            if (portrait == null && speakerCharacter != null
                && TryCharacterPortrait(speakerCharacter, line?.portraitVariant, out portrait))
                source = HasVariant(speakerCharacter, line?.portraitVariant) ? "SpeakerCharacterVariant" : "SpeakerCharacterDefault";
            if (portrait == null && actualSpeakerPawn != null)
            {
                portrait = PawnPortrait(actualSpeakerPawn);
                if (portrait != null) source = "SpeakerPawn";
            }

            string displayName = !string.IsNullOrWhiteSpace(line?.speakerNameOverride)
                ? line.speakerNameOverride
                : represented != null && !string.IsNullOrWhiteSpace(represented.displayName)
                    ? represented.displayName
                    : speakerCharacter != null && !string.IsNullOrWhiteSpace(speakerCharacter.displayName)
                        ? speakerCharacter.displayName : actualSpeakerPawn?.LabelShortCap;
            string displayTitle = !string.IsNullOrWhiteSpace(line?.speakerTitle)
                ? line.speakerTitle : represented?.historicalTitle ?? speakerCharacter?.historicalTitle;
            string note = line?.representationNote;
            if (representative && source == "SpeakerPawn" && actualSpeakerPawn != null)
                note = JoinNote(note, "当前头像为实际发言者：" + actualSpeakerPawn.LabelShortCap);

            return new HistoricalDialoguePresentation
            {
                actualSpeakerPawn = actualSpeakerPawn,
                representedCharacterId = representedId,
                displayName = displayName,
                displayTitle = displayTitle,
                factionLabel = line?.speakerFactionLabel ?? actualSpeakerPawn?.Faction?.Name,
                representationNote = note,
                portraitTexture = portrait,
                portraitSource = source ?? (portrait == null ? "None" : "Placeholder"),
                cinematicTargetPawn = actualSpeakerPawn,
                isRepresentativeDialogue = representative
            };
        }

        private static HistoricalCharacterDef FindCharacter(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            return DefDatabase<HistoricalCharacterDef>.AllDefsListForReading.FirstOrDefault(character =>
                string.Equals(character.uniqueId, id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(character.cinematicActorId, id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(character.defName, id, StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryCharacterPortrait(HistoricalCharacterDef character, string variantId, out Texture texture)
        {
            texture = null;
            if (character == null) return false;
            HistoricalCharacterPortraitVariant variant = !string.IsNullOrWhiteSpace(variantId)
                ? character.portraitVariants?.FirstOrDefault(item => item != null
                    && string.Equals(item.id, variantId, StringComparison.OrdinalIgnoreCase)) : null;
            if (variant != null && TryLoad(variant.texturePath, out texture)) return true;
            return TryLoad(character.defaultPortraitPath, out texture);
        }

        private static bool HasVariant(HistoricalCharacterDef character, string variantId) =>
            !string.IsNullOrWhiteSpace(variantId) && character?.portraitVariants?.Any(item => item != null
                && string.Equals(item.id, variantId, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(item.texturePath)) == true;

        private static bool TryLoad(string path, out Texture texture)
        {
            texture = null;
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (TextureCache.TryGetValue(path, out texture)) return texture != null;
            texture = ContentFinder<Texture2D>.Get(path, false);
            TextureCache[path] = texture;
            if (texture == null && MissingTexturePaths.Add(path))
                Log.Warning("[RimHistory] Historical portrait texture was not found: " + path);
            return texture != null;
        }

        private static Texture PawnPortrait(Pawn pawn)
        {
            if (pawn == null) return null;
            return PortraitsCache.Get(pawn, new Vector2(140f, 150f), Rot4.South);
        }

        private static string JoinNote(string first, string second) => string.IsNullOrWhiteSpace(first)
            ? second : first + " · " + second;
    }
}
