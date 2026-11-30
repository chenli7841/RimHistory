using System.Collections.Generic;
using System.Linq;
using RimWorld.Planet;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Stores tile-local mountain masks imported while the world is generated.</summary>
    public sealed class EasternZhouLocalTerrainLayoutWorldComponent : WorldComponent
    {
        private List<EasternZhouLocalTerrainLayout> layouts = new List<EasternZhouLocalTerrainLayout>();

        public EasternZhouLocalTerrainLayoutWorldComponent(World world) : base(world) { }

        public EasternZhouLocalTerrainLayout GetLayout(int tileId) =>
            layouts?.FirstOrDefault(layout => layout != null && layout.TileId == tileId && layout.IsValid);

        public void SetLayout(int tileId, string cells, int gridWidth, int gridHeight)
        {
            if (tileId < 0 || !EasternZhouLocalTerrainLayout.IsValidData(cells, gridWidth, gridHeight)) return;
            if (layouts == null) layouts = new List<EasternZhouLocalTerrainLayout>();
            layouts.RemoveAll(layout => layout == null || layout.TileId == tileId);
            if (cells.Any(cell => cell != '0'))
                layouts.Add(new EasternZhouLocalTerrainLayout
                {
                    TileId = tileId,
                    GridWidth = gridWidth,
                    GridHeight = gridHeight,
                    Cells = cells
                });
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref layouts, "easternZhouLocalTerrainLayouts", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                layouts = layouts ?? new List<EasternZhouLocalTerrainLayout>();
                layouts.RemoveAll(layout => layout == null || layout.TileId < 0 || !layout.IsValid);
            }
        }
    }

    public sealed class EasternZhouLocalTerrainLayout : IExposable
    {
        public const int CurrentGridWidth = 64;
        public const int CurrentGridHeight = 64;

        public int TileId = -1;
        public int GridWidth = CurrentGridWidth;
        public int GridHeight = CurrentGridHeight;
        public string Cells = new string('0', CurrentGridWidth * CurrentGridHeight);

        public bool HasOverrides => IsValid && Cells.Any(cell => cell != '0');

        public char GetCell(int x, int z) => Cells[z * GridWidth + x];

        public static bool IsValidData(string cells, int width, int height) =>
            (width == 32 && height == 32 || width == CurrentGridWidth && height == CurrentGridHeight)
            && cells != null
            && cells.Length == width * height
            && cells.All(cell => cell == '0' || cell == '1' || cell == '2' || cell == '3' || cell == '4');

        public bool IsValid => IsValidData(Cells, GridWidth, GridHeight);

        public void ExposeData()
        {
            Scribe_Values.Look(ref TileId, "tileId", -1);
            Scribe_Values.Look(ref GridWidth, "gridWidth", CurrentGridWidth);
            Scribe_Values.Look(ref GridHeight, "gridHeight", CurrentGridHeight);
            Scribe_Values.Look(ref Cells, "cells");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // Older saves used 32×32 masks and did not serialize dimensions.
                if (Cells != null && Cells.Length == 32 * 32
                    && GridWidth == CurrentGridWidth && GridHeight == CurrentGridHeight)
                {
                    GridWidth = 32;
                    GridHeight = 32;
                }
                if (Cells == null) Cells = new string('0', GridWidth * GridHeight);
            }
        }
    }
}
