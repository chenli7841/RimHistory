using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class BeastResponseUtility
    {
        private const string PulserDefName = "PsychicAnimalPulser";

        public static bool AppliesTo(Pawn user, Thing artifact)
        {
            Map map = user?.Map;
            return artifact?.def?.defName == PulserDefName && map != null && !map.IsPocketMap
                && map.Tile.Valid && Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                    ?.IsBeastResponseTile((int)map.Tile) == true;
        }

        public static void SpawnAdditionalBeasts(Pawn user)
        {
            Map map = user?.Map;
            if (map == null) return;

            int animalHandlingLevel = user.skills?.GetSkill(SkillDefOf.Animals)?.Level ?? 0;
            int count = Math.Min(45, 5 + animalHandlingLevel * 2);
            PawnKindDef[] kinds = DefDatabase<PawnKindDef>.AllDefsListForReading
                .Where(kind => kind?.race?.race?.Animal == true && kind.race.race.predator
                    && kind.combatPower > 0f)
                .ToArray();
            if (kinds.Length == 0)
            {
                Log.Error("[RimHistory] Beast Response could not find any predator PawnKindDefs.");
                return;
            }

            HediffDef plague = DefDatabase<HediffDef>.GetNamedSilentFail("Plague");
            int spawned = 0;
            for (int index = 0; index < count; index++)
            {
                PawnKindDef kind = kinds.RandomElement();
                Pawn animal = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind, null, PawnGenerationContext.NonPlayer, map.Tile));
                if (animal == null) continue;

                if (plague != null)
                {
                    Hediff plagueHediff = animal.health?.hediffSet?.GetFirstHediffOfDef(plague);
                    if (plagueHediff != null) animal.health.RemoveHediff(plagueHediff);
                }

                IntVec3 spawnCell = CellFinder.RandomSpawnCellForPawnNear(user.Position, map, 20);
                if (!spawnCell.IsValid || !spawnCell.InBounds(map))
                    spawnCell = CellFinder.RandomSpawnCellForPawnNear(map.Center, map, 20);
                if (!spawnCell.IsValid || !spawnCell.InBounds(map))
                {
                    animal.Destroy(DestroyMode.Vanish);
                    continue;
                }

                GenSpawn.Spawn(animal, spawnCell, map);
                animal.mindState?.mentalStateHandler?.TryStartMentalState(
                    MentalStateDefOf.Manhunter, "万兽响应之地", true, true, false, null, true, false, false);
                spawned++;
            }

            Log.Message("[RimHistory] Beast Response spawned " + spawned
                + " additional adult manhunters on Tile " + (int)map.Tile + ".");
        }
    }

    /// <summary>Runs once for the used artifact, so the bonus is independent of target count.</summary>
    [HarmonyPatch(typeof(CompUseEffect_Artifact), "DoEffect")]
    internal static class BeastResponseAnimalPulserPatch
    {
        private static void Postfix(CompUseEffect_Artifact __instance, Pawn usedBy)
        {
            if (BeastResponseUtility.AppliesTo(usedBy, __instance?.parent))
                BeastResponseUtility.SpawnAdditionalBeasts(usedBy);
        }
    }
}
