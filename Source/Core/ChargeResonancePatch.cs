using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimHistory.Core
{
    internal static class ChargeResonanceUtility
    {
        private static readonly HashSet<string> WeaponDefNames = new HashSet<string>
        {
            "Gun_ChargeRifle",
            "Gun_ChargeLance",
            "Gun_SniperRifle"
        };

        public static bool AppliesTo(Map map) => map != null && !map.IsPocketMap && map.Tile.Valid
            && Find.World?.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsChargeResonanceTile((int)map.Tile) == true;

        public static bool IsAffectedWeapon(ThingDef weapon) =>
            weapon != null && WeaponDefNames.Contains(weapon.defName);

        public static bool IsEMPStunnableTarget(Thing target)
        {
            Pawn pawn = target as Pawn;
            return pawn?.RaceProps?.IsMechanoid == true || target is Building_TurretGun;
        }
    }

    /// <summary>Adds an EMP hit alongside the normal impact of the three specified weapons.</summary>
    [HarmonyPatch(typeof(Projectile), "Impact", new[] { typeof(Thing), typeof(bool) })]
    internal static class ChargeResonanceProjectileImpactPatch
    {
        private static void Postfix(Projectile __instance, Thing __0)
        {
            if (__instance == null || __0 == null || __0.Destroyed || !__0.Spawned
                || !ChargeResonanceUtility.AppliesTo(__instance.Map)
                || !ChargeResonanceUtility.IsAffectedWeapon(__instance.EquipmentDef)
                || !ChargeResonanceUtility.IsEMPStunnableTarget(__0)) return;

            DamageDef emp = DamageDefOf.EMP;
            __0.TakeDamage(new DamageInfo(emp, emp.defaultDamage, 0f, -1f,
                __instance.Launcher, null, __instance.EquipmentDef,
                DamageInfo.SourceCategory.ThingOrUnknown, __0));
        }
    }

    /// <summary>Reduces the remaining EMP adaptation interval to one fifth on marked tiles.</summary>
    [HarmonyPatch(typeof(StunHandler), nameof(StunHandler.Notify_DamageApplied))]
    internal static class ChargeResonanceEmpAdaptationPatch
    {
        private static void Postfix(StunHandler __instance, DamageInfo dinfo,
            Dictionary<DamageDef, int> ___adaptationTicksLeft)
        {
            if (dinfo.Def != DamageDefOf.EMP || __instance?.parent == null
                || !ChargeResonanceUtility.IsEMPStunnableTarget(__instance.parent)
                || !ChargeResonanceUtility.AppliesTo(__instance.parent.Map)
                || ___adaptationTicksLeft == null
                || !___adaptationTicksLeft.TryGetValue(dinfo.Def, out int ticksLeft)) return;

            ___adaptationTicksLeft[dinfo.Def] = System.Math.Max(1, (int)(ticksLeft * 0.2f));
        }
    }
}
