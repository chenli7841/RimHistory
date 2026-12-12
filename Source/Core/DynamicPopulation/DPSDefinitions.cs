using System;
using System.Collections.Generic;
using Verse;

namespace RimHistory.Core.DynamicPopulation
{
    public enum SettlementLifecycleState
    {
        Undetermined,
        Eligible,
        Reserved,
        Generated
    }

    public enum SettlementGenerationDecision
    {
        Undetermined,
        NoSettlement,
        HasSettlement
    }

    public enum SettlementRegionShape
    {
        Rectangle,
        CustomMask
    }

    public enum SettlementActorType
    {
        External,
        SettlementResident
    }

    public sealed class CivilianSettlementDef : Def
    {
        public float targetAreaRatio;
        public float generationWeight;
        public IntRange residentCountRange;
        public float minAspectRatio = 0.5f;
        public float maxAspectRatio = 2f;
        public string layoutProfile;
        public bool allowCornerPlacement = true;
        public bool allowEdgePlacement = true;
        public bool allowInteriorPlacement = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(targetAreaRatio) || float.IsInfinity(targetAreaRatio)
                || targetAreaRatio <= 0f || targetAreaRatio >= 1f)
                yield return "targetAreaRatio must be greater than 0 and less than 1.";
            if (float.IsNaN(generationWeight) || float.IsInfinity(generationWeight) || generationWeight < 0f)
                yield return "generationWeight must be non-negative.";
            if (residentCountRange.min < 0 || residentCountRange.max < residentCountRange.min)
                yield return "residentCountRange must be a valid non-negative range.";
            if (float.IsNaN(minAspectRatio) || float.IsInfinity(minAspectRatio) || minAspectRatio <= 0f)
                yield return "minAspectRatio must be greater than zero.";
            if (float.IsNaN(maxAspectRatio) || float.IsInfinity(maxAspectRatio)
                || maxAspectRatio <= 0f || maxAspectRatio < minAspectRatio)
                yield return "maxAspectRatio must be positive and greater than or equal to minAspectRatio.";
            if (string.IsNullOrWhiteSpace(layoutProfile)) yield return "layoutProfile is required.";
            if (!allowCornerPlacement && !allowEdgePlacement && !allowInteriorPlacement)
                yield return "At least one placement type must be allowed.";
        }
    }

    public sealed class CivilianResidentRoleDef : Def
    {
        public string activityProfile;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(activityProfile))
                yield return "activityProfile is required.";
        }
    }

    /// <summary>Authoritative, sparse world-level record for one tile's settlement decision.</summary>
    public sealed class CivilianSettlementState : IExposable
    {
        public string SettlementId;
        public int TileId = -1;
        public string SettlementDefName;
        public int GenerationSeed;
        public int GenerationVersion = 1;
        public int DistributionVersion = 1;
        public SettlementLifecycleState LifecycleState = SettlementLifecycleState.Undetermined;
        public SettlementGenerationDecision GenerationDecision = SettlementGenerationDecision.Undetermined;
        // -1 means the historical founding year has not been assigned.
        public int FoundedYear = -1;
        public int ResidentCount;
        public string HabitatDefName;
        public float HabitabilityScore;
        public float SettlementThreshold;
        public float TargetAreaRatio;
        public bool ExistedBeforeGameStart;
        public float ElapsedYearsAtFounding;
        public string LayoutProfileDefName;
        public int LayoutSeed;
        public int LayoutGenerationVersion;
        public int ActualArea;
        public string PlacementType;
        public SettlementRegionRecord Region;
        public int ResidentGenerationVersion;
        public List<CivilianResidentRecord> Residents = new List<CivilianResidentRecord>();
        public List<SettlementFacilityRecord> Facilities = new List<SettlementFacilityRecord>();

        public bool HasSettlement => GenerationDecision != SettlementGenerationDecision.NoSettlement
            && (GenerationDecision == SettlementGenerationDecision.HasSettlement
                || !string.IsNullOrWhiteSpace(SettlementId));

        public void ExposeData()
        {
            Scribe_Values.Look(ref SettlementId, "settlementId");
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref SettlementDefName, "settlementDefName");
            Scribe_Values.Look(ref GenerationSeed, "generationSeed", 0);
            Scribe_Values.Look(ref GenerationVersion, "generationVersion", 1);
            Scribe_Values.Look(ref DistributionVersion, "distributionVersion", 1);
            Scribe_Values.Look(ref LifecycleState, "lifecycleState", SettlementLifecycleState.Undetermined);
            Scribe_Values.Look(ref GenerationDecision, "generationDecision", SettlementGenerationDecision.Undetermined);
            Scribe_Values.Look(ref FoundedYear, "foundedYear", -1);
            Scribe_Values.Look(ref ResidentCount, "residentCount", 0);
            Scribe_Values.Look(ref HabitatDefName, "habitatDefName");
            Scribe_Values.Look(ref HabitabilityScore, "habitabilityScore", 0f);
            Scribe_Values.Look(ref SettlementThreshold, "settlementThreshold", 0f);
            Scribe_Values.Look(ref TargetAreaRatio, "targetAreaRatio", 0f);
            Scribe_Values.Look(ref ExistedBeforeGameStart, "existedBeforeGameStart", false);
            Scribe_Values.Look(ref ElapsedYearsAtFounding, "elapsedYearsAtFounding", 0f);
            Scribe_Values.Look(ref LayoutProfileDefName, "layoutProfileDefName");
            Scribe_Values.Look(ref LayoutSeed, "layoutSeed", 0);
            Scribe_Values.Look(ref LayoutGenerationVersion, "layoutGenerationVersion", 0);
            Scribe_Values.Look(ref ActualArea, "actualArea", 0);
            Scribe_Values.Look(ref PlacementType, "placementType");
            Scribe_Deep.Look(ref Region, "region");
            Scribe_Values.Look(ref ResidentGenerationVersion, "residentGenerationVersion");
            Scribe_Collections.Look(ref Residents, "residents", LookMode.Deep);
            Scribe_Collections.Look(ref Facilities, "facilities", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Residents = Residents ?? new List<CivilianResidentRecord>();
                Facilities = Facilities ?? new List<SettlementFacilityRecord>();
            }
        }
    }

    public sealed class SettlementRegionRecord : IExposable
    {
        public int MapWidth;
        public int MapHeight;
        public int MinX;
        public int MinZ;
        public int Width;
        public int Height;
        public SettlementRegionShape Shape;
        public List<int> CustomCellIndices = new List<int>();

        public int CellCount
        {
            get
            {
                if (Shape == SettlementRegionShape.Rectangle) return Math.Max(0, Width) * Math.Max(0, Height);
                return CustomCellIndices?.Count ?? 0;
            }
        }

        public bool IsValidForMap(int mapWidth, int mapHeight)
        {
            if (MapWidth != mapWidth || MapHeight != mapHeight || mapWidth <= 0 || mapHeight <= 0
                || MinX < 0 || MinZ < 0 || Width <= 0 || Height <= 0
                || MinX + Width > MapWidth || MinZ + Height > MapHeight) return false;
            if (Shape == SettlementRegionShape.Rectangle) return true;
            if (Shape != SettlementRegionShape.CustomMask || CustomCellIndices == null
                || CustomCellIndices.Count == 0) return false;
            HashSet<int> seen = new HashSet<int>();
            foreach (int index in CustomCellIndices)
            {
                if (index < 0 || index >= MapWidth * MapHeight || !seen.Add(index)) return false;
                int x = index % MapWidth;
                int z = index / MapWidth;
                if (x < MinX || x >= MinX + Width || z < MinZ || z >= MinZ + Height) return false;
            }
            return true;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref MapWidth, "mapWidth", 0);
            Scribe_Values.Look(ref MapHeight, "mapHeight", 0);
            Scribe_Values.Look(ref MinX, "minX", 0);
            Scribe_Values.Look(ref MinZ, "minZ", 0);
            Scribe_Values.Look(ref Width, "width", 0);
            Scribe_Values.Look(ref Height, "height", 0);
            Scribe_Values.Look(ref Shape, "shape", SettlementRegionShape.Rectangle);
            Scribe_Collections.Look(ref CustomCellIndices, "customCellIndices", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                CustomCellIndices = CustomCellIndices ?? new List<int>();
        }
    }

    public sealed class CivilianResidentRecord : IExposable
    {
        public string ResidentId;
        public string SettlementId;
        public string Name;
        public string PawnKindDefName;
        public string RoleDefName;
        public int AppearanceSeed;
        public float BiologicalAge;
        public Gender Gender;
        public string BedFacilityId;
        public int SpawnCellIndex = -1;
        public int DangerRecoveryUntil;
        public int NextDiseaseCheckTick;
        public int DiseaseRecoveryTick;
        public string CivilianDiseaseDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref ResidentId, "residentId");
            Scribe_Values.Look(ref SettlementId, "settlementId");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref PawnKindDefName, "pawnKindDefName");
            Scribe_Values.Look(ref RoleDefName, "roleDefName");
            Scribe_Values.Look(ref AppearanceSeed, "appearanceSeed", 0);
            Scribe_Values.Look(ref Gender, "gender");
            Scribe_Values.Look(ref BedFacilityId, "bedFacilityId");
            Scribe_Values.Look(ref SpawnCellIndex, "spawnCellIndex", -1);
            Scribe_Values.Look(ref DangerRecoveryUntil, "dangerRecoveryUntil");
            Scribe_Values.Look(ref NextDiseaseCheckTick, "nextDiseaseCheckTick");
            Scribe_Values.Look(ref DiseaseRecoveryTick, "diseaseRecoveryTick");
            Scribe_Values.Look(ref CivilianDiseaseDefName, "civilianDiseaseDefName");
            Scribe_Values.Look(ref BiologicalAge, "biologicalAge", 0f);
        }
    }
}
