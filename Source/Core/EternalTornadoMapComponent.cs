using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Maintains one slow, straight, unending vanilla tornado on marked tiles.</summary>
    public sealed class EternalTornadoMapComponent : MapComponent
    {
        private static readonly FieldInfo RealPositionField = AccessTools.Field(typeof(Tornado), "realPosition");
        private static readonly FieldInfo DirectionField = AccessTools.Field(typeof(Tornado), "direction");
        private const int EdgeInsetCells = 4;
        private const float MaximumRouteAngleOffset = 10f;
        private List<Tornado> managedTornados = new List<Tornado>();

        public EternalTornadoMapComponent(Map map) : base(map) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            managedTornados = managedTornados ?? new List<Tornado>();
            managedTornados.RemoveAll(tornado => tornado == null || tornado.Destroyed || !tornado.Spawned);
            if (IsMarked() && managedTornados.Count == 0)
                SpawnAtRandomEdge();
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (!IsMarked()) return;
            managedTornados = managedTornados ?? new List<Tornado>();
            managedTornados.RemoveAll(tornado => tornado == null);

            Tornado current = managedTornados.FirstOrDefault();
            if (current == null)
            {
                SpawnAtRandomEdge();
                return;
            }

            Vector2 realPosition = GetRealPosition(current);
            if (current.Spawned && !current.Destroyed && IsInsideMap(realPosition)) return;

            bool exitedLeft = realPosition.x < 0f;
            bool exitedRight = realPosition.x >= map.Size.x;
            bool exitedBottom = realPosition.y < 0f;
            bool exitedTop = realPosition.y >= map.Size.z;
            IntVec3 insetCell = ClampToInsetCell(realPosition, exitedLeft, exitedRight, exitedBottom, exitedTop);
            if (current.Spawned && !current.Destroyed)
                current.Destroy(DestroyMode.Vanish);
            managedTornados.Remove(current);
            float direction = ChooseDirectionTowardOppositeEdge(exitedLeft, exitedRight, exitedBottom, exitedTop);
            SpawnAt(insetCell, direction);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref managedTornados, "easternZhouEternalTornados", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                managedTornados = managedTornados ?? new List<Tornado>();
        }

        internal bool IsManaged(Tornado tornado) =>
            tornado != null && managedTornados?.Contains(tornado) == true;

        private bool IsMarked()
        {
            if (map == null || map.IsPocketMap || !map.Tile.Valid || Find.World == null) return false;
            return Find.World.GetComponent<EasternZhouLocalTerrainLayoutWorldComponent>()
                ?.IsEternalTornadoTile((int)map.Tile) == true;
        }

        private void SpawnAtRandomEdge()
        {
            int side = Rand.Range(0, 4);
            IntVec3 cell;
            switch (side)
            {
                case 0: cell = new IntVec3(EdgeInsetCells, 0, Rand.Range(EdgeInsetCells, map.Size.z - EdgeInsetCells)); break;
                case 1: cell = new IntVec3(map.Size.x - 1 - EdgeInsetCells, 0,
                    Rand.Range(EdgeInsetCells, map.Size.z - EdgeInsetCells)); break;
                case 2: cell = new IntVec3(Rand.Range(EdgeInsetCells, map.Size.x - EdgeInsetCells), 0,
                    EdgeInsetCells); break;
                default: cell = new IntVec3(Rand.Range(EdgeInsetCells, map.Size.x - EdgeInsetCells), 0,
                    map.Size.z - 1 - EdgeInsetCells); break;
            }
            SpawnAt(cell, ChooseDirectionTowardOppositeEdge(side == 0, side == 1, side == 2, side == 3));
        }

        private void SpawnAt(IntVec3 cell, float direction)
        {
            ThingDef tornadoDef = DefDatabase<ThingDef>.GetNamedSilentFail("Tornado");
            if (tornadoDef == null)
            {
                Log.ErrorOnce("[RimHistory] Eternal Tornado could not find the vanilla Tornado ThingDef.",
                    "EternalTornadoMissingDef".GetHashCode());
                return;
            }

            Tornado tornado = ThingMaker.MakeThing(tornadoDef) as Tornado;
            if (tornado == null) return;
            GenSpawn.Spawn(tornado, cell, map, WipeMode.Vanish);
            if (!tornado.Spawned || tornado.Destroyed) return;

            DirectionField?.SetValue(tornado, direction);
            managedTornados.Add(tornado);
            Log.Message("[RimHistory] Started an Eternal Tornado at " + cell + " on Tile " + (int)map.Tile + ".");
        }

        private float ChooseDirectionTowardOppositeEdge(bool left, bool right, bool bottom, bool top)
        {
            float direction = left ? 0f : right ? 180f : bottom ? -90f : 90f;
            return direction + Rand.Range(-MaximumRouteAngleOffset, MaximumRouteAngleOffset);
        }

        private Vector2 GetRealPosition(Tornado tornado) => RealPositionField?.GetValue(tornado) is Vector2 position
            ? position : new Vector2(tornado.Position.x + 0.5f, tornado.Position.z + 0.5f);

        private bool IsInsideMap(Vector2 position) =>
            position.x >= 0f && position.x < map.Size.x && position.y >= 0f && position.y < map.Size.z;

        private IntVec3 ClampToInsetCell(Vector2 position, bool left, bool right, bool bottom, bool top)
        {
            int minimumX = Mathf.Min(EdgeInsetCells, map.Size.x - 1);
            int maximumX = Mathf.Max(minimumX, map.Size.x - 1 - EdgeInsetCells);
            int minimumZ = Mathf.Min(EdgeInsetCells, map.Size.z - 1);
            int maximumZ = Mathf.Max(minimumZ, map.Size.z - 1 - EdgeInsetCells);
            int x = Mathf.Clamp(Mathf.FloorToInt(position.x), minimumX, maximumX);
            int z = Mathf.Clamp(Mathf.FloorToInt(position.y), minimumZ, maximumZ);
            if (left) x = minimumX;
            else if (right) x = maximumX;
            if (bottom) z = minimumZ;
            else if (top) z = maximumZ;
            return new IntVec3(x, 0, z);
        }
    }

    [HarmonyPatch(typeof(Tornado), "Tick")]
    internal static class EternalTornadoMovementPatch
    {
        private static readonly MethodInfo MovedMethod = AccessTools.Method(typeof(Vector2Utility), "Moved",
            new[] { typeof(Vector2), typeof(float), typeof(float) });
        private static readonly MethodInfo EternalMoveMethod = AccessTools.Method(
            typeof(EternalTornadoMovementPatch), nameof(Move));
        private static readonly MethodInfo PreserveDirectionMethod = AccessTools.Method(
            typeof(EternalTornadoMovementPatch), nameof(PreserveDirection));
        private static readonly FieldInfo DirectionField = AccessTools.Field(typeof(Tornado), "direction");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Stfld && instruction.operand is FieldInfo field
                    && field == DirectionField)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = PreserveDirectionMethod;
                    yield return instruction;
                    continue;
                }

                if (instruction.Calls(MovedMethod))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.operand = EternalMoveMethod;
                }
                yield return instruction;
            }
        }

        private static void PreserveDirection(Tornado tornado, float vanillaDirection)
        {
            if (tornado?.Map?.GetComponent<EternalTornadoMapComponent>()?.IsManaged(tornado) != true)
                DirectionField?.SetValue(tornado, vanillaDirection);
        }

        private static Vector2 Move(Vector2 position, float direction, float distance, Tornado tornado)
        {
            if (tornado?.Map?.GetComponent<EternalTornadoMapComponent>()?.IsManaged(tornado) == true)
                distance = 1f / (6f * GenDate.TicksPerHour);
            return Vector2Utility.Moved(position, direction, distance);
        }
    }
}
