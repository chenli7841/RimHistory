using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Provides unpowered one-way projectile protection around natural steam geysers.</summary>
    public sealed class PerpetualShieldMapComponent : MapComponent
    {
        public const float ShieldRadius = 25f;
        private const int CenterRefreshInterval = 2500;
        private readonly List<IntVec3> shieldCenters = new List<IntVec3>();
        private int nextCenterRefreshTick;

        public PerpetualShieldMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            RefreshCenters();
            nextCenterRefreshTick = Find.TickManager?.TicksGame + CenterRefreshInterval ?? CenterRefreshInterval;
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null || Find.TickManager.TicksGame < nextCenterRefreshTick) return;
            RefreshCenters();
            nextCenterRefreshTick = Find.TickManager.TicksGame + CenterRefreshInterval;
        }

        public override void MapComponentDraw()
        {
            base.MapComponentDraw();
            if (!IsMarked()) return;
            Color ringColor = new Color(0.35f, 0.85f, 1f, 0.72f);
            foreach (IntVec3 center in shieldCenters)
                GenDraw.DrawRadiusRing(center, ShieldRadius, ringColor);
        }

        public bool BlocksIncomingProjectile(Projectile projectile, Vector3 launchOrigin, IntVec3 impactCell)
        {
            if (!IsMarked() || projectile == null || shieldCenters.Count == 0) return false;
            if (IsInsideShield(launchOrigin)) return false;

            float protectedRadius = ShieldRadius;
            if (projectile is Projectile_Explosive && projectile.def?.projectile != null)
                protectedRadius += Mathf.Max(0f, projectile.def.projectile.explosionRadius);

            return IsInsideShield(impactCell.ToVector3Shifted(), protectedRadius);
        }

        private bool IsMarked()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsPerpetualShieldTile((int)map.Tile) == true;
        }

        private bool IsInsideShield(Vector3 point, float radius = ShieldRadius)
        {
            float radiusSquared = radius * radius;
            foreach (IntVec3 center in shieldCenters)
            {
                float dx = point.x - center.x;
                float dz = point.z - center.z;
                if (dx * dx + dz * dz <= radiusSquared) return true;
            }
            return false;
        }

        private void RefreshCenters()
        {
            shieldCenters.Clear();
            if (map?.listerThings?.AllThings == null) return;
            shieldCenters.AddRange(map.listerThings.AllThings
                .OfType<Building_SteamGeyser>()
                .Where(geyser => geyser.Spawned && !geyser.Destroyed)
                .Select(geyser => geyser.Position));
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(Projectile), "ImpactSomething")]
    internal static class PerpetualShieldProjectileImpactPatch
    {
        private static bool Prefix(Projectile __instance, Vector3 ___origin)
        {
            if (__instance?.Map == null) return true;
            PerpetualShieldMapComponent shield = __instance.Map.GetComponent<PerpetualShieldMapComponent>();
            if (shield?.BlocksIncomingProjectile(__instance, ___origin, __instance.Position) != true) return true;

            __instance.Destroy(DestroyMode.Vanish);
            return false;
        }
    }
}
