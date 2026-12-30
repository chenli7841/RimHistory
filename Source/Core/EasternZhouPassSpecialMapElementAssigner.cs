using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    internal static class EasternZhouPassSpecialMapElementAssigner
    {
        private static readonly string[] ElementIds =
        {
            "PsychicSerenity",
            "RestfulSanctuary",
            "WildlifeSanctuary",
            "MineralizedForest",
            "RareFaunaHabitat",
            "PerpetualShield",
            "EternalTornado",
            "MeteorConvergence",
            "PsychicSanctuary",
            "AbnormalLunarEclipse",
            "EnlightenedLand",
            "PeriodicWildlifeRage",
            "LandOfDevotion",
            "EnduringKnowledge",
            "WindDriedLand",
            "ExplosiveLand",
            "ChargeResonance",
            "BeastResponse",
            "PlagueLand",
            "MechRelic"
        };

        public static void Assign(World world, int tileId, string locationId, int requestedCount = 0)
        {
            EasternZhouLocalTerrainLayoutWorldComponent component =
                world?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            if (component == null || tileId < 0) return;

            List<string> remaining = ElementIds.Where(elementId => !HasElement(component, tileId, elementId)).ToList();
            int alreadyAssigned = ElementIds.Length - remaining.Count;
            System.Random random = new System.Random(StableSeed(world.info?.seedString, tileId, locationId));
            int targetCount = requestedCount > 0
                ? System.Math.Min(requestedCount, ElementIds.Length)
                : random.Next(2, 5);
            int additionsNeeded = System.Math.Max(0, targetCount - alreadyAssigned);
            List<string> selected = new List<string>(additionsNeeded);
            for (int index = 0; index < additionsNeeded && remaining.Count > 0; index++)
            {
                int selectedIndex = random.Next(remaining.Count);
                string elementId = remaining[selectedIndex];
                remaining.RemoveAt(selectedIndex);
                AddElement(component, tileId, elementId);
                selected.Add(elementId);
            }

            if (selected.Count > 0)
                Log.Message("[RimHistory] Randomly assigned " + string.Join(", ", selected)
                    + " to overlay Tile " + tileId + " (" + (alreadyAssigned + selected.Count)
                    + " special map element(s) total).");
        }

        private static bool HasElement(EasternZhouLocalTerrainLayoutWorldComponent component,
            int tileId, string elementId)
        {
            switch (elementId)
            {
                case "PsychicSerenity": return component.IsPsychicSerenityTile(tileId);
                case "RestfulSanctuary": return component.IsRestfulSanctuaryTile(tileId);
                case "WildlifeSanctuary": return component.IsWildlifeSanctuaryTile(tileId);
                case "MineralizedForest": return component.IsMineralizedForestTile(tileId);
                case "RareFaunaHabitat": return component.IsRareFaunaHabitatTile(tileId);
                case "PerpetualShield": return component.IsPerpetualShieldTile(tileId);
                case "EternalTornado": return component.IsEternalTornadoTile(tileId);
                case "MeteorConvergence": return component.IsMeteorConvergenceTile(tileId);
                case "PsychicSanctuary": return component.IsPsychicSanctuaryTile(tileId);
                case "AbnormalLunarEclipse": return component.IsAbnormalLunarEclipseTile(tileId);
                case "EnlightenedLand": return component.IsEnlightenedLandTile(tileId);
                case "PeriodicWildlifeRage": return component.IsPeriodicWildlifeRageTile(tileId);
                case "LandOfDevotion": return component.IsLandOfDevotionTile(tileId);
                case "EnduringKnowledge": return component.IsEnduringKnowledgeTile(tileId);
                case "WindDriedLand": return component.IsWindDriedLandTile(tileId);
                case "ExplosiveLand": return component.IsExplosiveLandTile(tileId);
                case "ChargeResonance": return component.IsChargeResonanceTile(tileId);
                case "BeastResponse": return component.IsBeastResponseTile(tileId);
                case "PlagueLand": return component.IsPlagueLandTile(tileId);
                case "MechRelic": return component.IsMechRelicTile(tileId);
                default: return false;
            }
        }

        private static void AddElement(EasternZhouLocalTerrainLayoutWorldComponent component,
            int tileId, string elementId)
        {
            switch (elementId)
            {
                case "PsychicSerenity": component.AddPsychicSerenityTiles(new[] { tileId }); break;
                case "RestfulSanctuary": component.AddRestfulSanctuaryTiles(new[] { tileId }); break;
                case "WildlifeSanctuary": component.AddWildlifeSanctuaryTiles(new[] { tileId }); break;
                case "MineralizedForest": component.AddMineralizedForestTiles(new[] { tileId }); break;
                case "RareFaunaHabitat": component.AddRareFaunaHabitatTiles(new[] { tileId }); break;
                case "PerpetualShield": component.AddPerpetualShieldTiles(new[] { tileId }); break;
                case "EternalTornado": component.AddEternalTornadoTiles(new[] { tileId }); break;
                case "MeteorConvergence": component.AddMeteorConvergenceTiles(new[] { tileId }); break;
                case "PsychicSanctuary": component.AddPsychicSanctuaryTiles(new[] { tileId }); break;
                case "AbnormalLunarEclipse": component.AddAbnormalLunarEclipseTiles(new[] { tileId }); break;
                case "EnlightenedLand": component.AddEnlightenedLandTiles(new[] { tileId }); break;
                case "PeriodicWildlifeRage": component.AddPeriodicWildlifeRageTiles(new[] { tileId }); break;
                case "LandOfDevotion": component.AddLandOfDevotionTiles(new[] { tileId }); break;
                case "EnduringKnowledge": component.AddEnduringKnowledgeTiles(new[] { tileId }); break;
                case "WindDriedLand": component.AddWindDriedLandTiles(new[] { tileId }); break;
                case "ExplosiveLand": component.AddExplosiveLandTiles(new[] { tileId }); break;
                case "ChargeResonance": component.AddChargeResonanceTiles(new[] { tileId }); break;
                case "BeastResponse": component.AddBeastResponseTiles(new[] { tileId }); break;
                case "PlagueLand": component.AddPlagueLandTiles(new[] { tileId }); break;
                case "MechRelic": component.AddMechRelicTiles(new[] { tileId }); break;
            }
        }

        private static int StableSeed(string worldSeed, int tileId, string locationId)
        {
            unchecked
            {
                uint hash = 2166136261;
                string source = (worldSeed ?? string.Empty) + "|HR_MOUNTAIN_PASS_ELEMENTS|"
                    + tileId + "|" + (locationId ?? string.Empty);
                foreach (byte value in Encoding.UTF8.GetBytes(source))
                {
                    hash ^= value;
                    hash *= 16777619;
                }
                return (int)hash;
            }
        }
    }
}
