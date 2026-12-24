using System;
using System.Linq;
using HarmonyLib;
using Verse;

namespace RimHistory.Core
{
    internal static class PlagueLandUtility
    {
        [ThreadStatic]
        private static int mortarShellExplosionDepth;

        public static bool IsMortarShellExplosionActive => mortarShellExplosionDepth > 0;

        public static bool AppliesTo(Map map) => map != null && !map.IsPocketMap && map.Tile.Valid
            && Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsPlagueLandTile((int)map.Tile) == true;

        public static bool IsMortarShell(ThingDef projectile) =>
            projectile?.defName?.StartsWith("Bullet_Shell_", StringComparison.Ordinal) == true;

        public static void EnterMortarShellExplosion() => mortarShellExplosionDepth++;

        public static void ExitMortarShellExplosion()
        {
            if (mortarShellExplosionDepth > 0) mortarShellExplosionDepth--;
        }
    }

    /// <summary>Marks synchronous damage caused by an artillery shell explosion.</summary>
    [HarmonyPatch(typeof(GenExplosion), nameof(GenExplosion.DoExplosion))]
    internal static class PlagueLandMortarExplosionScopePatch
    {
        private static void Prefix(Map map, ThingDef projectile, out bool __state)
        {
            __state = PlagueLandUtility.IsMortarShell(projectile)
                && PlagueLandUtility.AppliesTo(map);
            if (__state) PlagueLandUtility.EnterMortarShellExplosion();
        }

        private static void Postfix(bool __state)
        {
            if (__state) PlagueLandUtility.ExitMortarShellExplosion();
        }
    }

    /// <summary>Applies an immediate wound infection after eligible mortar damage.</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    internal static class PlagueLandWoundInfectionPatch
    {
        private const float InfectionChance = 0.8f;

        private static void Postfix(Pawn __instance, DamageInfo dinfo)
        {
            Pawn pawn = __instance;
            if (!PlagueLandUtility.IsMortarShellExplosionActive || pawn == null || pawn.Dead
                || !PlagueLandUtility.AppliesTo(pawn.Map)
                || pawn.health?.hediffSet == null
                || pawn.health.hediffSet.BleedRateTotal <= 0f
                || !Rand.Chance(InfectionChance)) return;

            HediffDef infectionDef = DefDatabase<HediffDef>.GetNamedSilentFail("WoundInfection");
            if (infectionDef == null) return;

            Hediff_Injury bleedingWound = pawn.health.hediffSet.hediffs
                .OfType<Hediff_Injury>()
                .Where(injury => injury.BleedRate > 0f)
                .FirstOrDefault(injury => dinfo.HitPart != null && injury.Part == dinfo.HitPart)
                ?? pawn.health.hediffSet.hediffs.OfType<Hediff_Injury>()
                    .FirstOrDefault(injury => injury.BleedRate > 0f);
            BodyPartRecord part = bleedingWound?.Part ?? dinfo.HitPart;

            bool alreadyInfectedPart = pawn.health.hediffSet.hediffs.Any(hediff =>
                hediff.def == infectionDef && hediff.Part == part);
            if (alreadyInfectedPart) return;

            Hediff infection = HediffMaker.MakeHediff(infectionDef, pawn, part);
            pawn.health.AddHediff(infection, part);
        }
    }
}
