using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimHistory.Core.DynamicPopulation
{
    public sealed class CivilianDemographyDef : Def
    {
        public PawnKindDef pawnKind;
        public List<int> ageWeights;
        public int maleWeight = 50;
        public int femaleWeight = 50;
        public ThingDef adultApparel;
        public ThingDef childApparel;
        public List<string> surnames;
        public List<string> givenNames;

        internal bool Usable => pawnKind != null && adultApparel != null
            && (!ModsConfig.BiotechActive || childApparel != null)
            && ageWeights?.Count == 5 && ageWeights.All(w => w >= 0)
            && ageWeights.Skip(ModsConfig.BiotechActive ? 0 : 2).Sum() > 0
            && maleWeight >= 0 && femaleWeight >= 0 && maleWeight + femaleWeight > 0
            && surnames?.Count > 0 && givenNames?.Count > 0;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (!Usable) yield return "Invalid civilian pawn kind, demographic weights, clothing or name pools.";
        }
    }

    public static class CivilianResidentGenerator
    {
        private static readonly int[] MinAge = { 5, 13, 18, 35, 55 };
        private static readonly int[] MaxAge = { 12, 17, 34, 54, 75 };

        public static IEnumerable<Pawn> GetSpawnedResidents(Map map, string settlementId) =>
            map == null || string.IsNullOrEmpty(settlementId) ? Enumerable.Empty<Pawn>()
                : map.mapPawns.AllPawnsSpawned.Where(pawn =>
                    CivilianResidentIdentity.TryGetResidentSettlementId(pawn, out string id) && id == settlementId);

        public static CivilianResidentRoleDef GetResidentRole(Pawn pawn) =>
            CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record)
                && !string.IsNullOrEmpty(record.RoleDefName)
                ? DefDatabase<CivilianResidentRoleDef>.GetNamedSilentFail(record.RoleDefName) : null;

        public static SettlementFacilityRecord GetAssignedBed(Pawn pawn) =>
            CivilianResidentIdentity.TryGetResidentSettlement(pawn, out _)
                && CivilianResidentIdentity.TryGetResidentRecord(pawn, out CivilianResidentRecord record)
                && !string.IsNullOrEmpty(record.BedFacilityId)
                ? SettlementFacilityRegistry.TryGetFacility(pawn.Map, record.BedFacilityId) : null;

        public static void Generate(Map map)
        {
            var component = map.GetComponent<MapComponent_ProtectedSettlement>();
            CivilianSettlementState state = component?.SettlementState;
            if (state == null || component.ProtectedArea == null || state.ResidentGenerationVersion != 0
                || state.Residents.Count != 0 || RimHistoryMod.CurrentSettings?.EnableCivilianResidents != true) return;
            var config = DefDatabase<CivilianDemographyDef>.GetNamedSilentFail("HRW_DefaultCivilianDemography");
            Faction faction = config?.Usable == true ? CivilianFactionService.GetCivilianFaction() : null;
            if (faction == null)
            {
                Log.Warning("[RimHistory][DPS] Residents skipped for " + state.SettlementId + ": civilian faction or demographic configuration unavailable.");
                return;
            }

            var beds = SettlementFacilityRegistry.GetFacilities(map, SettlementFacilityType.Bed);
            var facilities = SettlementFacilityRegistry.GetFacilities(map);
            int target = Math.Min(beds.Count, Math.Max(0, UnityEngine.Mathf.RoundToInt(
                state.ResidentCount * RimHistoryMod.CurrentSettings.CivilianPopulationMultiplier)));
            state.ResidentGenerationVersion = 1;
            var area = component.ProtectedArea;
            var roleDefs = DefDatabase<CivilianResidentRoleDef>.AllDefsListForReading;
            for (int i = 0; i < target; i++)
            {
                int seed = unchecked(state.GenerationSeed * 397 ^ (i + 1) * 486187739);
                var random = new System.Random(seed);
                var bed = beds[i];
                IntVec3 anchor = map.cellIndices.IndexToCell(bed.CellIndex);
                IntVec3 cell = GenRadial.RadialCellsAround(anchor, 8f, true)
                    .Where(c => c.InBounds(map) && area.Contains(c) && c.Standable(map)
                        && map.edificeGrid[c] == null && c.GetFirstPawn(map) == null)
                    .DefaultIfEmpty(IntVec3.Invalid).First();
                if (!cell.InBounds(map) || !area.Contains(cell) || !cell.Standable(map)
                    || map.edificeGrid[cell] != null || cell.GetFirstPawn(map) != null) continue;

                int firstBand = ModsConfig.BiotechActive && RimHistoryMod.CurrentSettings.EnableCivilianChildren ? 0 : 2;
                int lastBand = RimHistoryMod.CurrentSettings.EnableCivilianElders ? 4 : 3;
                int ageWeight = config.ageWeights.Skip(firstBand).Take(lastBand - firstBand + 1).Sum();
                if (ageWeight == 0) break;
                int roll = random.Next(ageWeight);
                int band = firstBand;
                while (roll >= config.ageWeights[band]) roll -= config.ageWeights[band++];
                int age = random.Next(MinAge[band], MaxAge[band] + 1);
                Gender gender = random.Next(config.maleWeight + config.femaleWeight) < config.maleWeight
                    ? Gender.Male : Gender.Female;
                string name = config.surnames[random.Next(config.surnames.Count)]
                    + config.givenNames[random.Next(config.givenNames.Count)];
                if (state.Residents.Any(r => r.Name == name))
                    name += config.givenNames[random.Next(config.givenNames.Count)];
                int occupation = random.Next(100);
                string role = age < 18 ? "Child" : age >= 55 ? "Elder"
                    : occupation < 55 && facilities.Any(f => f.FacilityType == SettlementFacilityType.FarmingSpot) ? "Farmer"
                    : occupation >= 55 && occupation < 70 && facilities.Any(f => f.FacilityType == SettlementFacilityType.WorkshopSpot) ? "Craftsman"
                    : occupation >= 70 && occupation < 90 ? "Household" : "Civilian";

                Rand.PushState(seed);
                Pawn pawn = null;
                try
                {
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(config.pawnKind, faction,
                        PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                        canGeneratePawnRelations: false, allowAddictions: false, allowPregnant: false,
                        forceNoIdeo: true, forceNoBackstory: true, forceNoGear: true, dontGiveWeapon: true,
                        forceBaselinerChance: 1f, fixedBiologicalAge: age, fixedChronologicalAge: age,
                        fixedGender: gender));
                    if (pawn == null || pawn.Dead || pawn.Downed || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving))
                        continue;
                    foreach (Hediff condition in pawn.health.hediffSet.hediffs.Where(h => h.def.chronic).ToArray())
                        pawn.health.RemoveHediff(condition);
                    pawn.Name = new NameSingle(name, false);
                    ThingDef clothing = pawn.DevelopmentalStage == DevelopmentalStage.Child ? config.childApparel : config.adultApparel;
                    if (clothing != null && pawn.apparel != null && ApparelUtility.HasPartsToWear(pawn, clothing))
                        pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(clothing,
                            clothing.MadeFromStuff ? GenStuff.DefaultStuffFor(clothing) : null), false);

                    var record = new CivilianResidentRecord
                    {
                        SettlementId = state.SettlementId, ResidentId = state.SettlementId + "_resident_" + i,
                        Name = name, BiologicalAge = age, AppearanceSeed = seed, Gender = gender,
                        PawnKindDefName = config.pawnKind.defName, BedFacilityId = bed.FacilityId,
                        SpawnCellIndex = map.cellIndices.CellToIndex(cell),
                        RoleDefName = roleDefs.FirstOrDefault(r => r.activityProfile == role)?.defName
                    };
                    CivilianResidentIdentity.Register(pawn, record);
                    GenSpawn.Spawn(pawn, cell, map);
                    if (pawn.Spawned) state.Residents.Add(record);
                }
                catch (Exception ex)
                {
                    Log.Warning("[RimHistory][DPS] Resident " + i + " failed in " + state.SettlementId + ": " + ex);
                }
                finally
                {
                    Rand.PopState();
                    if (pawn != null && !pawn.Spawned && !pawn.Destroyed && Find.WorldPawns?.Contains(pawn) != true)
                        pawn.Destroy(DestroyMode.Vanish);
                }
            }
            SettlementLog.Debug("Civilian residents for " + state.SettlementId + ": " + state.Residents.Count + "/" + target);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    internal static class CivilianResidentInspectPatch
    {
        private static void Postfix(Pawn __instance, ref string __result)
        {
            if (!CivilianResidentIdentity.TryGetResidentRecord(__instance, out CivilianResidentRecord record)) return;
            string role = CivilianResidentGenerator.GetResidentRole(__instance)?.LabelCap.ToString() ?? "居民";
            string identity = "民间居民 · " + role + "\n所属聚落：" + record.SettlementId;
            __result = string.IsNullOrEmpty(__result) ? identity : __result + "\n" + identity;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), "DetermineNextJob")]
    internal static class CivilianIdleJobPatch
    {
        private static bool Prefix(Pawn ___pawn, ref ThinkTreeDef __0, ref ThinkResult __result)
        {
            if (!CivilianResidentIdentity.IsCivilianResident(___pawn)) return true;
            __0 = null;
            Job job = JobMaker.MakeJob(JobDefOf.Wait, 150);
            Map map = ___pawn.Map;
            if (map != null && ___pawn.Position.InBounds(map))
            {
                IntVec3 cell = ___pawn.Position + new IntVec3(Rand.RangeInclusive(-4, 4), 0, Rand.RangeInclusive(-4, 4));
                if (cell.InBounds(map) && cell.Standable(map)
                    && CivilianResidentIdentity.IsInsideOwnSettlement(___pawn, cell)
                    && ___pawn.CanReach(cell, PathEndMode.OnCell, Danger.None))
                    job = JobMaker.MakeJob(JobDefOf.Goto, cell);
            }
            __result = new ThinkResult(job, null);
            return false;
        }
    }

    [HarmonyPatch(typeof(Need_Food), nameof(Need_Food.NeedInterval))]
    internal static class CivilianFoodPatch
    {
        private static bool Prefix(Need_Food __instance, Pawn ___pawn)
        {
            if (!CivilianResidentIdentity.IsCivilianResident(___pawn)) return true;
            __instance.CurLevelPercentage = 1f;
            return false;
        }
    }

    [HarmonyPatch(typeof(Need_Rest), nameof(Need_Rest.NeedInterval))]
    internal static class CivilianRestPatch
    {
        private static bool Prefix(Need_Rest __instance, Pawn ___pawn)
        {
            if (!CivilianResidentIdentity.IsCivilianResident(___pawn)) return true;
            __instance.CurLevelPercentage = 1f;
            return false;
        }
    }
}
