using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimHistory.Core
{
    /// <summary>Periodically enrages a small group of wild animals on marked tiles.</summary>
    public sealed class PeriodicWildlifeRageMapComponent : MapComponent
    {
        private const int MinimumIntervalTicks = 3 * GenDate.TicksPerDay;
        private const int MaximumIntervalTicks = 6 * GenDate.TicksPerDay;
        private const int MaximumRageTicks = GenDate.TicksPerDay;
        private const int MinimumRagingAnimals = 1;
        private const int MaximumRagingAnimals = 5;
        private const int UpdateIntervalTicks = 60;

        private List<RagingWildAnimal> ragingAnimals = new List<RagingWildAnimal>();
        private int nextEventTick;
        private int nextUpdateTick;

        public PeriodicWildlifeRageMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            ragingAnimals = ragingAnimals ?? new List<RagingWildAnimal>();
            if (IsMarked() && nextEventTick <= 0)
                ScheduleNextEvent();
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked() || Find.TickManager == null || Find.TickManager.TicksGame < nextUpdateTick) return;
            nextUpdateTick = Find.TickManager.TicksGame + UpdateIntervalTicks;
            RemoveEndedRagers();

            if (Find.TickManager.TicksGame < nextEventTick) return;
            StartRageEvent();
            ScheduleNextEvent();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref ragingAnimals, "periodicWildlifeRageAnimals", LookMode.Deep);
            Scribe_Values.Look(ref nextEventTick, "periodicWildlifeRageNextEventTick", 0);
            Scribe_Values.Look(ref nextUpdateTick, "periodicWildlifeRageNextUpdateTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                ragingAnimals = ragingAnimals ?? new List<RagingWildAnimal>();
        }

        internal bool IsRaging(Pawn pawn) => pawn != null && ragingAnimals?.Any(item =>
            item != null && item.Pawn == pawn && item.EndTick > (Find.TickManager?.TicksGame ?? 0)
            && pawn.mindState?.mentalStateHandler?.CurStateDef == MentalStateDefOf.Manhunter) == true;

        internal Pawn FindWildlifeTarget(Pawn attacker)
        {
            if (attacker?.Map != map) return null;
            return (map.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                .Where(IsWildAnimal)
                .Where(target => target != attacker && attacker.CanReach(target, PathEndMode.Touch, Danger.Deadly))
                .OrderBy(target => attacker.Position.DistanceToSquared(target.Position))
                .FirstOrDefault();
        }

        internal void NotifyWildlifeKilled(Pawn killer, Pawn victim)
        {
            if (!IsRaging(killer) || !IsWildAnimal(victim) || victim == killer || victim.MapHeld != map) return;
            Corpse corpse = victim.Corpse;
            if (corpse != null)
            {
                // Wildlife killed by this event is fresh at the moment of death.
                // Explicitly preserve that timestamp and make the carcass
                // available for normal hauling, butchering and consumption.
                if (Find.TickManager != null) corpse.timeOfDeath = Find.TickManager.TicksGame;
                ForbidUtility.SetForbidden(corpse, false, false);
            }
            killer.mindState.mentalStateHandler.CurState?.RecoverFromState();
            ragingAnimals.RemoveAll(item => item == null || item.Pawn == killer);
            Log.Message("[RimHistory] Periodic Wildlife Rage ended after " + killer.LabelShort
                + " killed a wild animal on Tile " + (int)map.Tile + ".");
        }

        private bool IsMarked()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsPeriodicWildlifeRageTile((int)map.Tile) == true;
        }

        private static bool IsWildAnimal(Pawn pawn) => pawn != null && !pawn.Dead
            && pawn.RaceProps?.Animal == true && pawn.Faction == null;

        private void StartRageEvent()
        {
            List<Pawn> candidates = (map.mapPawns?.AllPawnsSpawned ?? Enumerable.Empty<Pawn>())
                .Where(IsWildAnimal)
                .Where(pawn => !ragingAnimals.Any(item => item?.Pawn == pawn))
                .ToList();
            if (candidates.Count == 0) return;

            float ratio = Rand.Range(0.10f, 0.20f);
            int desiredCount = Mathf.Clamp(Mathf.RoundToInt(candidates.Count * ratio),
                MinimumRagingAnimals, MaximumRagingAnimals);
            desiredCount = System.Math.Min(desiredCount, candidates.Count);
            int endTick = Find.TickManager.TicksGame + MaximumRageTicks;
            List<Pawn> started = new List<Pawn>();
            foreach (Pawn animal in candidates.InRandomOrder().Take(desiredCount))
            {
                if (animal.mindState?.mentalStateHandler?.TryStartMentalState(
                    MentalStateDefOf.Manhunter, "周期狂暴", true, true, false, null, true, false, false) != true)
                    continue;
                ragingAnimals.Add(new RagingWildAnimal { Pawn = animal, EndTick = endTick });
                started.Add(animal);
            }

            if (started.Count == 0) return;
            Messages.Message("周期狂暴：" + started.Count + "只野生动物开始攻击周围的野生动物。",
                MessageTypeDefOf.ThreatSmall);
            Log.Message("[RimHistory] Periodic Wildlife Rage started with " + started.Count
                + " animals on Tile " + (int)map.Tile + ".");
        }

        private void RemoveEndedRagers()
        {
            if (ragingAnimals == null) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            foreach (RagingWildAnimal item in ragingAnimals.ToList())
            {
                if (item?.Pawn == null || item.Pawn.Dead || item.EndTick <= now
                    || item.Pawn.mindState?.mentalStateHandler?.CurStateDef != MentalStateDefOf.Manhunter)
                {
                    if (item?.Pawn?.mindState?.mentalStateHandler?.CurStateDef == MentalStateDefOf.Manhunter
                        && item.EndTick <= now)
                        item.Pawn.mindState.mentalStateHandler.CurState?.RecoverFromState();
                    ragingAnimals.Remove(item);
                }
            }
        }

        private void ScheduleNextEvent()
        {
            nextEventTick = (Find.TickManager?.TicksGame ?? 0)
                + Rand.Range(MinimumIntervalTicks, MaximumIntervalTicks + 1);
        }
    }

    public sealed class RagingWildAnimal : IExposable
    {
        public Pawn Pawn;
        public int EndTick;

        public void ExposeData()
        {
            Scribe_References.Look(ref Pawn, "pawn");
            Scribe_Values.Look(ref EndTick, "endTick", 0);
        }
    }

    [HarmonyPatch(typeof(JobGiver_Manhunter), "FindPawnTarget")]
    internal static class PeriodicWildlifeRageTargetPatch
    {
        private static bool Prefix(Pawn pawn, ref Pawn __result)
        {
            PeriodicWildlifeRageMapComponent component = pawn?.Map?.GetComponent<PeriodicWildlifeRageMapComponent>();
            if (component?.IsRaging(pawn) != true) return true;
            __result = component.FindWildlifeTarget(pawn);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobGiver_Manhunter), "FindTurretTarget")]
    internal static class PeriodicWildlifeRageTurretTargetPatch
    {
        private static bool Prefix(Pawn pawn, ref Building __result)
        {
            PeriodicWildlifeRageMapComponent component = pawn?.Map?.GetComponent<PeriodicWildlifeRageMapComponent>();
            if (component?.IsRaging(pawn) != true) return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    internal static class PeriodicWildlifeRageKillPatch
    {
        private static void Postfix(Pawn __instance, System.Nullable<DamageInfo> dinfo)
        {
            Pawn killer = dinfo?.Instigator as Pawn;
            if (killer == null || __instance?.MapHeld == null) return;
            __instance.MapHeld.GetComponent<PeriodicWildlifeRageMapComponent>()
                ?.NotifyWildlifeKilled(killer, __instance);
        }
    }
}
