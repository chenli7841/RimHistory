using HarmonyLib;
using Verse;

namespace RimHistory.Core
{
    internal static class ExplosiveLandUtility
    {
        public const float PowerCellExplosionRadius = 9.9f;
        public const int PowerCellExplosionDamage = 50;

        public static bool IsEnhancedSource(Thing instigator, ThingDef weapon, ThingDef projectile)
        {
            string weaponName = weapon?.defName;
            string projectileName = projectile?.defName;
            string instigatorName = instigator?.def?.defName;
            return projectileName == "Bullet_Shell_HighExplosive"
                || weaponName == "Shell_HighExplosive"
                || weaponName == "TrapIED_HighExplosive"
                || instigatorName == "TrapIED_HighExplosive"
                || weaponName == "Drone_Hunter"
                || instigatorName == "Drone_Hunter";
        }

        public static bool AppliesTo(Map map, IntVec3 center)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsExplosiveLandTile((int)map.Tile) == true;
        }
    }

    /// <summary>Matches the marked explosive types to the unstable mech power cell blast.</summary>
    [HarmonyPatch(typeof(GenExplosion), nameof(GenExplosion.DoExplosion))]
    internal static class ExplosiveLandExplosionPatch
    {
        private static void Prefix(IntVec3 center, Map map, ref float radius, DamageDef damType,
            Thing instigator, ref int damAmount, ThingDef weapon, ThingDef projectile)
        {
            if (!ExplosiveLandUtility.AppliesTo(map, center)
                || !ExplosiveLandUtility.IsEnhancedSource(instigator, weapon, projectile)) return;

            radius = ExplosiveLandUtility.PowerCellExplosionRadius;
            damAmount = ExplosiveLandUtility.PowerCellExplosionDamage;
        }
    }
}
