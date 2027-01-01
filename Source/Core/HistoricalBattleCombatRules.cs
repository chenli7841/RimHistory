using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Map-scoped combat rules for the currently active historical battle.</summary>
    public static class HistoricalBattleCombatRules
    {
        private static readonly ConditionalWeakTable<Building, HistoricalBuildingAttackTarget> BuildingTargets =
            new ConditionalWeakTable<Building, HistoricalBuildingAttackTarget>();

        public static bool IsActiveBattleMap(Map map) => GetActiveBattle(map) != null;

        public static bool IsHistoricalArmyPawn(Pawn pawn) =>
            pawn != null && HistoricalEventManager.Current?.IsHistoricalMilitaryPawn(pawn) == true;

        /// <summary>Query for historical army AI: player buildings outside the witness zone are valid targets.</summary>
        public static bool CanTargetPlayerBuilding(Thing target, Faction attackingFaction)
        {
            if (!(target is Building building) || target is HistoricalObservationBeacon
                || target.Faction != Faction.OfPlayer || !building.def.destroyable) return false;
            HistoricalEventInstance instance = GetActiveBattle(building.Map);
            return IsRegisteredArmy(instance, attackingFaction)
                && IsOutsideObservationZone(building, instance);
        }

        private static bool CanHistoricalAttackerTargetBuilding(Thing attacker, Thing target)
        {
            if (!(target is Building building) || target is HistoricalObservationBeacon
                || target.Faction != Faction.OfPlayer || !building.def.destroyable) return false;
            HistoricalEventInstance instance = GetActiveBattle(building.Map);
            return IsHistoricalAttacker(attacker, building.Map)
                && ReferenceEquals(instance, GetActiveBattle(attacker.Map))
                && IsOutsideObservationZone(building, instance);
        }

        private static bool IsOutsideObservationZone(Building building, HistoricalEventInstance instance)
        {
            EasternZhouLocalTerrainLayoutWorldComponent templates = Find.World?
                .GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>();
            EasternZhouBattleMarker zone = templates?.GetMarkerById(building.Map,
                instance?.Definition?.observationZoneMarkerId);
            return instance != null && zone != null && zone.Shape == "Zone"
                && !templates.IsCellInMarkerZone(building.Map, zone.Id, building.Position);
        }

        /// <summary>Query for later battle modules before issuing an attack against a player-owned facility.</summary>
        public static bool CanPlayerAttackTarget(Thing target, Thing attacker)
        {
            if (target == null || attacker?.Faction != Faction.OfPlayer) return true;
            if (target is Pawn pawn && (IsHistoricalArmyPawn(pawn) || IsProtectedAccessionPawn(pawn))) return false;
            return true;
        }

        private static bool IsProtectedAccessionPawn(Pawn pawn)
        {
            if (pawn?.Map == null || pawn.Map.IsPocketMap || !pawn.Map.Tile.Valid
                || !HistoricalPopulationController.IsHistoricalPawn(pawn)) return false;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetLiveEventForTile((int)pawn.Map.Tile);
            return instance?.eventId == "HE_ZhengWuGongAccession"
                && instance.accessionScene?.started == true
                && !instance.accessionScene.resultApplied;
        }

        private static HistoricalEventInstance GetActiveBattle(Map map)
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid) return null;
            HistoricalEventInstance instance = HistoricalEventManager.Current?.GetLiveEventForTile((int)map.Tile);
            return instance?.Definition?.eventType == "HistoricalBattle" ? instance : null;
        }

        private static bool IsRegisteredArmy(HistoricalEventInstance instance, Faction faction) =>
            instance != null && faction != null
            && instance.historicalArmyFactions?.Contains(faction) == true;

        private static bool IsHistoricalAttacker(Thing attacker, Map map)
        {
            HistoricalEventInstance instance = GetActiveBattle(map);
            if (instance == null || attacker == null || attacker.Map != map) return false;
            if (attacker is Pawn pawn && instance.historicalArmyPawns?.Contains(pawn) == true) return true;
            return IsRegisteredArmy(instance, attacker.Faction);
        }

        private static bool OpposingHistoricalArmyPair(Thing a, Thing b)
        {
            if (a == null || b == null || a.Map == null || a.Map != b.Map) return false;
            if (b is Pawn protectedTarget && HistoricalBattlePhaseController.IsProtectedTargetForFaction(protectedTarget, a.Faction)) return false;
            if (a is Pawn reverseProtectedTarget && HistoricalBattlePhaseController.IsProtectedTargetForFaction(reverseProtectedTarget, b.Faction)) return false;
            HistoricalEventInstance instance = GetActiveBattle(a.Map);
            return instance != null && IsHistoricalAttacker(a, a.Map) && IsHistoricalAttacker(b, b.Map)
                && IsRegisteredArmy(instance, a.Faction) && IsRegisteredArmy(instance, b.Faction)
                && a.Faction != b.Faction;
        }

        private static bool OpposingHistoricalFaction(Thing target, Faction faction)
        {
            if (!(target is Pawn pawn) || faction == null || pawn.Map == null) return false;
            if (HistoricalBattlePhaseController.IsProtectedTargetForFaction(pawn, faction)) return false;
            HistoricalEventInstance instance = GetActiveBattle(pawn.Map);
            return instance != null && pawn.Faction != faction
                && IsRegisteredArmy(instance, pawn.Faction) && IsRegisteredArmy(instance, faction);
        }

        private static bool IsMovementObstacle(Building building) =>
            building.def.passability == Traversability.Impassable
            || (building is Building_Door door && !door.Open);

        private static IAttackTarget FindPlayerBuildingTarget(IAttackTargetSearcher searcher,
            TargetScanFlags flags, Predicate<Thing> validator, float maxDist, IntVec3 locus,
            float maxTravelRadiusFromLocus, bool canBashDoors, bool canBashFences)
        {
            Thing attacker = searcher?.Thing;
            Map map = attacker?.Map;
            if (attacker == null || map == null || !IsRegisteredHistoricalAttacker(attacker, map)) return null;

            float maxDistanceSquared = maxDist <= 0f ? float.PositiveInfinity : maxDist * maxDist;
            float locusRadiusSquared = !locus.IsValid || maxTravelRadiusFromLocus <= 0f
                ? float.PositiveInfinity : maxTravelRadiusFromLocus * maxTravelRadiusFromLocus;

            return map.listerThings.AllThings.OfType<Building>()
                .Where(building => IsMovementObstacle(building)
                    && CanHistoricalAttackerTargetBuilding(attacker, building)
                    && building.Position.DistanceToSquared(attacker.Position) <= maxDistanceSquared
                    && (!locus.IsValid || building.Position.DistanceToSquared(locus) <= locusRadiusSquared)
                    && (!(flags.HasFlag(TargetScanFlags.NeedReachable) && attacker is Pawn pawn)
                        || map.reachability.CanReach(attacker.Position, building, PathEndMode.Touch,
                            TraverseParms.For(pawn, Danger.Deadly, TraverseMode.ByPawn, canBashDoors,
                                false, canBashFences, false)))
                    && (validator == null || validator(building)))
                .OrderBy(building => building.Position.DistanceToSquared(attacker.Position))
                .Select(building => (IAttackTarget)BuildingTargets.GetValue(building,
                    value => new HistoricalBuildingAttackTarget(value)))
                .FirstOrDefault();
        }

        private static bool IsRegisteredHistoricalAttacker(Thing attacker, Map map)
        {
            HistoricalEventInstance instance = GetActiveBattle(map);
            if (instance == null || attacker == null || attacker.Map != map) return false;
            if (attacker is Pawn pawn && instance.historicalArmyPawns?.Contains(pawn) == true) return true;
            return IsRegisteredArmy(instance, attacker.Faction);
        }

        private static bool HostileTargetPair(Thing a, Thing b) =>
            CanHistoricalAttackerTargetBuilding(a, b)
            || CanHistoricalAttackerTargetBuilding(b, a)
            || OpposingHistoricalArmyPair(a, b);

        private static bool IsDisabledPlayerAttackFacility(Thing thing) =>
            thing != null && thing.Faction == Faction.OfPlayer && thing is Building building
            && (building is Building_Turret || building.GetComp<CompTurretGun>() != null)
            && IsActiveBattleMap(building.Map);

        private sealed class HistoricalBuildingAttackTarget : IAttackTarget
        {
            private readonly Building building;

            public HistoricalBuildingAttackTarget(Building building) => this.building = building;

            public Thing Thing => building == null || building.Destroyed ? null : building;
            public LocalTargetInfo TargetCurrentlyAimingAt => Thing == null
                ? LocalTargetInfo.Invalid : new LocalTargetInfo(Thing);
            public float TargetPriorityFactor => 1f;
            public string GetUniqueLoadID() => building == null ? "HistoricalBuildingTarget_null"
                : building.GetUniqueLoadID() + "_HistoricalBuildingTarget";

            public bool ThreatDisabled(IAttackTargetSearcher disabledFor) =>
                building == null || !CanHistoricalAttackerTargetBuilding(disabledFor?.Thing, building);
        }

        [HarmonyPatch(typeof(GenHostility), "HostileTo", new Type[] { typeof(Thing), typeof(Thing) })]
        private static class HistoricalBuildingHostilityPatch
        {
            private static void Postfix(Thing a, Thing b, ref bool __result)
            {
                if (b is Pawn protectedTarget && HistoricalBattlePhaseController.IsProtectedTargetForFaction(protectedTarget, a?.Faction))
                {
                    __result = false;
                    return;
                }
                if (a is Pawn reverseProtected && HistoricalBattlePhaseController.IsProtectedTargetForFaction(reverseProtected, b?.Faction))
                {
                    __result = false;
                    return;
                }
                if (!__result && HostileTargetPair(a, b)) __result = true;
            }
        }

        [HarmonyPatch(typeof(GenHostility), "HostileTo", new Type[] { typeof(Thing), typeof(Faction) })]
        private static class HistoricalBuildingFactionHostilityPatch
        {
            private static void Postfix(Thing t, Faction fac, ref bool __result)
            {
                if (!__result && CanTargetPlayerBuilding(t, fac)) __result = true;
                if (!__result && OpposingHistoricalFaction(t, fac)) __result = true;
            }
        }

        [HarmonyPatch(typeof(GenHostility), "IsActiveThreatTo",
            new Type[] { typeof(IAttackTarget), typeof(Faction), typeof(bool), typeof(bool) })]
        private static class HistoricalBuildingActiveThreatPatch
        {
            private static void Postfix(IAttackTarget target, Faction faction, ref bool __result)
            {
                if (target?.Thing is Pawn protectedPawn
                    && HistoricalBattlePhaseController.IsProtectedTargetForFaction(protectedPawn, faction))
                {
                    __result = false;
                    return;
                }
                if (!__result && target != null && CanTargetPlayerBuilding(target.Thing, faction))
                    __result = true;
                if (!__result && target != null && OpposingHistoricalFaction(target.Thing, faction))
                    __result = true;
            }
        }

        [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestAttackTarget))]
        private static class HistoricalBuildingBestTargetPatch
        {
            private static void Postfix(object[] __args, ref IAttackTarget __result)
            {
                if (__result != null || __args.Length < 11) return;
                __result = FindPlayerBuildingTarget(
                    __args[0] as IAttackTargetSearcher,
                    (TargetScanFlags)__args[1],
                    __args[2] as Predicate<Thing>,
                    (float)__args[4],
                    (IntVec3)__args[5],
                    (float)__args[6],
                    (bool)__args[7],
                    (bool)__args[9]);
            }
        }

        [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestShootTargetFromCurrentPosition))]
        private static class HistoricalBuildingBestShootTargetPatch
        {
            private static void Postfix(object[] __args, ref IAttackTarget __result)
            {
                if (__result != null || __args.Length < 5) return;
                __result = FindPlayerBuildingTarget(
                    __args[0] as IAttackTargetSearcher,
                    (TargetScanFlags)__args[1],
                    __args[2] as Predicate<Thing>,
                    (float)__args[4],
                    IntVec3.Invalid,
                    0f,
                    false,
                    false);
            }
        }

        [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.IsAutoTargetable))]
        private static class HistoricalBuildingAutoTargetablePatch
        {
            private static void Postfix(IAttackTarget target, ref bool __result)
            {
                if (!__result && target is HistoricalBuildingAttackTarget adapter
                    && adapter.Thing != null && IsActiveBattleMap(adapter.Thing.Map)) __result = true;
                if (!__result && target?.Thing is Pawn pawn && IsHistoricalArmyPawn(pawn)) __result = true;
            }
        }

        [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.IsPotentialThreat))]
        private static class HistoricalBuildingPotentialThreatPatch
        {
            private static void Postfix(IAttackTarget target, ref bool __result)
            {
                if (!__result && target is HistoricalBuildingAttackTarget adapter
                    && adapter.Thing != null && IsActiveBattleMap(adapter.Thing.Map)) __result = true;
                if (!__result && target?.Thing is Pawn pawn && IsHistoricalArmyPawn(pawn)) __result = true;
            }
        }

        [HarmonyPatch(typeof(Verb), "CanHitTarget")]
        private static class HistoricalPlayerAttackCanTargetPatch
        {
            private static bool Prefix(Verb __instance, LocalTargetInfo targ, ref bool __result)
            {
                if (!CanPlayerAttackTarget(targ.Thing, __instance.Caster)) return Deny(ref __result);
                if (IsDisabledPlayerAttackFacility(__instance.Caster)) return Deny(ref __result);
                return true;
            }
        }

        [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestAttackTarget))]
        private static class HistoricalPlayerAttackTargetSearchPatch
        {
            private static void Prefix(object[] __args, ref Predicate<Thing> validator)
            {
                Thing attacker = __args?.OfType<IAttackTargetSearcher>().FirstOrDefault()?.Thing;
                if (attacker?.Faction != Faction.OfPlayer) return;
                Predicate<Thing> previous = validator;
                validator = target => CanPlayerAttackTarget(target, attacker)
                    && (previous == null || previous(target));
            }
        }

        [HarmonyPatch]
        private static class HistoricalPlayerAttackCastPatch
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Verb)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(method => method.Name == "TryStartCastOn"
                    && method.GetParameters().Length > 0
                    && method.GetParameters()[0].ParameterType == typeof(LocalTargetInfo));

            private static bool Prefix(Verb __instance, object[] __args, ref bool __result)
            {
                LocalTargetInfo target = __args.OfType<LocalTargetInfo>().FirstOrDefault();
                if (!CanPlayerAttackTarget(target.Thing, __instance.Caster)) return Deny(ref __result);
                if (IsDisabledPlayerAttackFacility(__instance.Caster)) return Deny(ref __result);
                return true;
            }
        }

        [HarmonyPatch(typeof(Building_TurretGun), "TryStartShootSomething")]
        private static class HistoricalPlayerTurretFirePatch
        {
            private static bool Prefix(Building_TurretGun __instance) =>
                !IsDisabledPlayerAttackFacility(__instance);
        }

        [HarmonyPatch(typeof(Building_TurretGun), "OrderAttack")]
        private static class HistoricalPlayerTurretOrderPatch
        {
            private static bool Prefix(Building_TurretGun __instance) =>
                !IsDisabledPlayerAttackFacility(__instance);
        }

        [HarmonyPatch(typeof(Building_Trap), "Spring")]
        private static class HistoricalPlayerTrapPatch
        {
            private static bool Prefix(Building_Trap __instance, Pawn p) =>
                !(__instance.Faction == Faction.OfPlayer
                    && (IsHistoricalArmyPawn(p) || IsProtectedAccessionPawn(p)));
        }

        [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
        private static class HistoricalPlayerDamagePatch
        {
            private static bool Prefix(Thing __instance, DamageInfo dinfo,
                ref DamageWorker.DamageResult __result)
            {
                if (!(__instance is Pawn target) || !(IsHistoricalArmyPawn(target) || IsProtectedAccessionPawn(target))
                    || dinfo.Instigator?.Faction != Faction.OfPlayer) return true;
                __result = default(DamageWorker.DamageResult);
                return false;
            }
        }

        [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
        private static class HistoricalBattleDamageRecordPatch
        {
            private static void Postfix(Thing __instance, DamageInfo dinfo) =>
                HistoricalBattleController.RecordCombatInteraction(__instance, dinfo);
        }

        private static bool Deny(ref bool result)
        {
            result = false;
            return false;
        }
    }
}
