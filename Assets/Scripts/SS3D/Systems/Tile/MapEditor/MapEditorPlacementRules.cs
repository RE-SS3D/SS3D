#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Data;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>What a turf object is, for the editor's paint-over rules.</summary>
    public enum TurfKind
    {
        /// <summary>Not a turf object, or an empty turf slot.</summary>
        None,
        Floor,
        /// <summary>Walls and windows.</summary>
        Wall,
        Door,
    }

    public enum PlacementOutcome
    {
        Place,
        /// <summary>The same object is already there: nothing to do, and nothing to report.</summary>
        AlreadyThere,
        Blocked,
    }

    /// <summary>A cell the editor lays a subfloor on before placing what needs one.</summary>
    public readonly struct SubfloorCell
    {
        public SubfloorCell(Vector3 position, bool replacesGrating)
        {
            Position = position;
            ReplacesGrating = replacesGrating;
        }

        public Vector3 Position { get; }

        /// <summary>A catwalk or lattice is swapped for the subfloor, since turf can't stand on one; its wires and pipes stay.</summary>
        public bool ReplacesGrating { get; }
    }

    /// <summary>What one map editor placement will do: place (with or without replacing), skip, or refuse.</summary>
    public readonly struct PlacementPlan
    {
        private static readonly SubfloorCell[] NoSubfloor = Array.Empty<SubfloorCell>();
        private static readonly BuildFailReason[] NoFailures = Array.Empty<BuildFailReason>();

        public PlacementOutcome Outcome { get; init; }

        /// <summary>Swap out what is in the slot: Alt held, or the paint-over rules.</summary>
        public bool Replace { get; init; }

        public BuildFailReason[] Failures { get; init; }

        /// <summary>Cells that get a subfloor first; empty when the footprint already has one.</summary>
        public IReadOnlyList<SubfloorCell> Subfloor { get; init; }

        /// <summary>A wall painted over the glass panel's grille: the grille is cleared first (<see cref="MapEditorPlacementRules.PaintsOverGrille"/>).</summary>
        public bool ClearsGrille { get; init; }

        public bool CanPlace => Outcome == PlacementOutcome.Place;

        public string PrimaryMessage => BuildFailMessages.FormatPrimary(Failures);

        public static PlacementPlan Place(bool replace, IReadOnlyList<SubfloorCell> subfloor = null, bool clearsGrille = false) => new()
        {
            Outcome = PlacementOutcome.Place,
            Replace = replace,
            Failures = NoFailures,
            Subfloor = subfloor ?? NoSubfloor,
            ClearsGrille = clearsGrille,
        };

        public static PlacementPlan AlreadyThere => new()
        {
            Outcome = PlacementOutcome.AlreadyThere,
            Failures = NoFailures,
            Subfloor = NoSubfloor,
        };

        public static PlacementPlan Blocked(BuildFailReason[] failures, bool replace = false) => new()
        {
            Outcome = PlacementOutcome.Blocked,
            Replace = replace,
            Failures = failures ?? NoFailures,
            Subfloor = NoSubfloor,
        };
    }

    /// <summary>
    /// The map editor's placement rules on top of <see cref="BuildChecker"/>, shared by the client's ghosts and the
    /// server's commands so both agree on what a click does:
    /// <list type="bullet">
    /// <item>Auto subfloor: anything that needs a subfloor gets one when its cell has none (or only a catwalk under turf).</item>
    /// <item>Paint-over: floors repaint floors, walls go over floors and walls, doors go into floors, walls and doors,
    /// all without Alt. Floors never replace walls or doors, and walls never replace doors, unless Alt is held.</item>
    /// <item>Placing the same object where it already is does nothing, silently.</item>
    /// <item>A tabletop machine (microwave, cell charger) only goes on a table.</item>
    /// <item>A wall painted over the glass panel's grille clears the grille first; the glass panel stands on it.</item>
    /// </list>
    /// Editor only: in-round construction still uses <see cref="BuildChecker"/> as is.
    /// </summary>
    public static class MapEditorPlacementRules
    {
        /// <summary>The subfloor asset auto subfloor lays (<see cref="GenericObjectSo.NameString"/>).</summary>
        public const string SubfloorAssetName = "Plenum";

        /// <summary>Largest drag the editor previews and sends: a 64 × 64 rectangle.</summary>
        public const int MaxDragCells = 4096;

        // A run of doors is scanned through to the walls either side of it, as SS13 import does.
        private const int DoorRunScan = 8;

        public static TurfKind KindOf(TileObjectSo tile) => tile == null ? TurfKind.None : KindOf(tile.layer, tile.genericType);

        public static TurfKind KindOf(TileLayer layer, TileObjectGenericType type)
        {
            if (layer != TileLayer.Turf)
                return TurfKind.None;

            return type switch
            {
                TileObjectGenericType.Wall => TurfKind.Wall,
                TileObjectGenericType.Door => TurfKind.Door,
                _ => TurfKind.Floor,
            };
        }

        /// <summary>The furthest a free-rotated object is turned off its grid direction: it takes the nearest of the four sides.</summary>
        public const float MaxYawOffset = 45f;

        private static readonly Dictionary<string, bool> FreeRotation = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, bool> FacingJoins = new(StringComparer.Ordinal);

        /// <summary>
        /// Whether the map editor may turn <paramref name="tile"/> off the grid (drag to turn): one-off furniture and small
        /// machines marked <see cref="TileObjectSo.freeRotation"/>. Never a tile that spans cells, faces only some ways,
        /// carries pipe ports or joins its neighbours (a power connector only links the cable under it, so it may), nor
        /// walls, floors, doors, mounts, pipes or cables, whose places depend on the side they face.
        /// </summary>
        public static bool AllowsFreeRotation(TileObjectSo tile)
        {
            if (tile == null || !tile.freeRotation || tile.layer is not (TileLayer.FurnitureBase or TileLayer.FurnitureTop)
                || tile.IsMultiTile)
                return false;

            if (FreeRotation.TryGetValue(tile.NameString, out bool known))
                return known;

            GameObject prefab = tile.PrefabAsset ? Assets.Get<GameObject>(tile.PrefabAsset) : null;
            bool allowed = prefab != null
                           && prefab.GetComponentsInChildren<IAdjacencyConnector>(true).All(c => c is ElectricAdjacencyConnector)
                           && prefab.GetComponentInChildren<ICustomGhostRotation>(true) == null
                           && prefab.GetComponentInChildren<IPipePortDevice>(true) == null;
            FreeRotation[tile.NameString] = allowed;
            return allowed;
        }

        /// <summary>Whether <paramref name="tile"/> joins its neighbours by the way they face (booths, benches).</summary>
        public static bool JoinsByFacing(TileObjectSo tile)
        {
            if (tile == null || tile.IsMultiTile || tile.PrefabAsset == null)
                return false;

            if (FacingJoins.TryGetValue(tile.NameString, out bool known))
                return known;

            GameObject prefab = Assets.Get<GameObject>(tile.PrefabAsset);
            bool joins = prefab != null && prefab.GetComponentInChildren<DirectionalAdjacencyConnector>(true) != null;
            FacingJoins[tile.NameString] = joins;
            return joins;
        }

        /// <summary>
        /// The way a dragged line of booths faces. Booths join side by side facing the same way, so the line faces across
        /// itself: <paramref name="held"/> when it already does, else a quarter turn clockwise from it. A one-cell drag,
        /// a square diagonal or a diagonal facing keeps <paramref name="held"/>.
        /// </summary>
        public static Direction FacingAcrossLine(Direction held, Vector2Int start, Vector2Int end)
        {
            int dx = Mathf.Abs(end.x - start.x);
            int dz = Mathf.Abs(end.y - start.y);
            if (dx == dz || !TileHelper.IsCardinal(held))
                return held;

            bool heldAlongX = held is Direction.East or Direction.West;
            return heldAlongX == dx > dz ? TileHelper.GetNextCardinalDir(held) : held;
        }

        /// <summary>A placement's yaw as the server takes it: none for a tile that may not turn, else <see cref="ClampYaw"/>.</summary>
        public static float SanitizeYaw(TileObjectSo tile, float yaw) => AllowsFreeRotation(tile) ? ClampYaw(yaw) : 0f;

        /// <summary>A turn off the grid made safe to place: finite, and within <see cref="MaxYawOffset"/> of the side either way.</summary>
        public static float ClampYaw(float yaw) =>
            float.IsNaN(yaw) || float.IsInfinity(yaw)
                ? 0f
                : Mathf.Round(Mathf.Clamp(Mathf.DeltaAngle(0f, yaw), -MaxYawOffset, MaxYawOffset) * 10f) / 10f;

        /// <summary>An item's yaw as the server takes it: any heading, a turn either way, finite.</summary>
        public static float SanitizeItemYaw(float yaw) =>
            float.IsNaN(yaw) || float.IsInfinity(yaw) ? 0f : Mathf.Round(Mathf.DeltaAngle(0f, yaw) * 10f) / 10f;

        /// <summary>
        /// A heading in degrees (0 = north, clockwise) as the nearest side and the turn off it, which is what a placement
        /// stores: <c>direction</c> for logic and saves, <c>yaw</c> for the look.
        /// </summary>
        public static (Direction Direction, float Yaw) SplitHeading(float heading)
        {
            float wrapped = Mathf.Repeat(heading, 360f);
            int side = Mathf.RoundToInt(wrapped / 90f) & 3;
            Direction direction = side switch { 0 => Direction.North, 1 => Direction.East, 2 => Direction.South, _ => Direction.West };
            return (direction, Mathf.DeltaAngle(TileHelper.GetRotationAngle(direction), wrapped));
        }

        /// <summary>Whether placing <paramref name="placing"/> swaps out <paramref name="existing"/> turf without Alt.</summary>
        public static bool PaintsOver(TurfKind placing, TurfKind existing) => (placing, existing) switch
        {
            (TurfKind.Floor, TurfKind.Floor) => true,
            (TurfKind.Wall, TurfKind.Floor or TurfKind.Wall) => true,
            (TurfKind.Door, TurfKind.Floor or TurfKind.Wall or TurfKind.Door) => true,
            _ => false,
        };

        /// <summary>Windows are walls to the tile map; the room tool and the room-wall memory tell them apart by name.</summary>
        public static bool IsWindow(TileObjectSo tile) =>
            tile != null && tile.NameString.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The turf object in <paramref name="cell"/>, or null for an empty or unknown cell.</summary>
        public static TileObjectSo TurfAt(TileMap map, Vector3 cell)
        {
            if (map == null
                || !map.TryGetTileLocation(TileLayer.Turf, cell, out ITileLocation turf)
                || !turf.TryGetPlacedObject(out PlacedTileObject placed)
                || placed == null)
                return null;

            return placed.tileObjectSO;
        }

        /// <summary>The turf kind in <paramref name="cell"/>, or <see cref="TurfKind.None"/> for an empty or unknown cell.</summary>
        public static TurfKind TurfKindAt(TileMap map, Vector3 cell) => KindOf(TurfAt(map, cell));

        /// <summary>
        /// What placing <paramref name="tile"/> at <paramref name="position"/> will do.
        /// </summary>
        /// <param name="forceReplace">Replace whatever is in the slot. The editor asks for it by default; Alt held turns it off.</param>
        /// <param name="autoSubfloor">Lay a subfloor where the footprint has none.</param>
        /// <param name="yaw">Degrees the object is turned off <paramref name="direction"/>; the same object at another angle is a new placement.</param>
        public static PlacementPlan Plan(TileMap map, TileObjectSo tile, Vector3 position, Direction direction,
            bool forceReplace, bool autoSubfloor, float yaw = 0f)
        {
            if (map == null || tile == null)
                return PlacementPlan.Blocked(null);

            Vector3 cell = TileHelper.GetClosestPosition(position);
            bool replace = forceReplace;

            if (map.TryGetTileLocation(tile.layer, cell, out ITileLocation slot)
                && slot.TryGetPlacedObject(out PlacedTileObject existing, direction)
                && existing != null
                && existing.tileObjectSO != null)
            {
                // A multi-cell object is only "already there" when anchored on this cell, not passing through it.
                bool anchoredHere = !tile.IsMultiTile || TileFootprint.IsAnchor(existing, cell);
                if (anchoredHere && IsSameObject(tile, direction, existing.tileObjectSO, existing.Direction, yaw, existing.YawOffset))
                    return PlacementPlan.AlreadyThere;

                if (PaintsOver(KindOf(tile), KindOf(existing.tileObjectSO)))
                    replace = true;
            }

            if (LacksTable(map, tile, cell))
                return PlacementPlan.Blocked(new[] { BuildFailReason.NeedsTable }, replace);

            BuildFailReason[] failures = map.EvaluateBuild(tile, cell, direction, replace);

            // The grille is the one furniture a wall may be painted over: it goes first, as a wall painted over would.
            bool clearsGrille = PaintsOverGrille(map, tile, cell);
            if (clearsGrille)
                failures = Array.FindAll(failures, failure => failure != BuildFailReason.NoWallsOnFurniture);

            if (failures.Length == 0)
                return PlacementPlan.Place(replace, clearsGrille: clearsGrille);

            if (!autoSubfloor || tile.layer == TileLayer.Plenum || !OnlySubfloorFailures(failures))
                return PlacementPlan.Blocked(failures, replace);

            List<SubfloorCell> subfloor = new(1);
            foreach (Vector2Int offset in tile.GetGridOffsetList(direction))
            {
                Vector3 footprint = new(cell.x + offset.x, 0f, cell.z + offset.y);
                map.TryGetTileLocation(TileLayer.Plenum, footprint, out ITileLocation plenumLocation);
                if (plenumLocation is not SingleTileLocation plenum)
                    return PlacementPlan.Blocked(failures, replace);

                if (plenum.IsEmpty())
                    subfloor.Add(new SubfloorCell(footprint, replacesGrating: false));
                else if (tile.layer == TileLayer.Turf && BuildChecker.IsGrating(plenum.PlacedObject.NameString))
                    subfloor.Add(new SubfloorCell(footprint, replacesGrating: true));
            }

            return subfloor.Count > 0
                ? PlacementPlan.Place(replace, subfloor, clearsGrille)
                : PlacementPlan.Blocked(failures, replace);
        }

        /// <summary>A tabletop machine (<see cref="TileObjectSo.tabletop"/>) over a cell with no table for it to stand on.</summary>
        public static bool LacksTable(TileMap map, TileObjectSo tile, Vector3 cell) =>
            tile.tabletop && FurnitureStacking.HeightAt(map, tile, cell) <= 0f;

        /// <summary>
        /// Whether placing <paramref name="tile"/> in <paramref name="cell"/> paints over the grille standing there
        /// (<see cref="GlassPanelRules"/>). The grille is a wall piece in the editor, so any wall placed on it takes
        /// its place, as walls do each other. The glass panel and shuttle window stand on it instead, and other furniture still blocks a wall.
        /// </summary>
        public static bool PaintsOverGrille(TileMap map, TileObjectSo tile, Vector3 cell) =>
            KindOf(tile) == TurfKind.Wall && !tile.IsMultiTile && !GlassPanelRules.TakesGrille(tile.NameString)
            && GrilleAt(map, cell) != null
            && map.TryGetTileLocation(TileLayer.FurnitureTop, cell, out ITileLocation top)
            && top.IsFullyEmpty();

        /// <summary>The grille standing in <paramref name="cell"/>, or null.</summary>
        public static PlacedTileObject GrilleAt(TileMap map, Vector3 cell) =>
            map != null
            && map.TryGetTileLocation(TileLayer.FurnitureBase, cell, out ITileLocation furniture)
            && furniture.TryGetPlacedObject(out PlacedTileObject placed)
            && placed != null
            && GlassPanelRules.IsGrille(placed.NameString)
                ? placed
                : null;

        /// <summary>
        /// The same asset already in the slot. Floors and walls have no facing worth keeping, so any direction
        /// matches; everything else must face the same way (a rotated chair is a different placement). A dual-grid
        /// wall is the exception among walls: standing alone it runs along its facing, so turning it (R) between
        /// north–south and east–west is a new placement.
        /// </summary>
        public static bool IsSameObject(TileObjectSo placing, Direction direction, TileObjectSo existing, Direction existingDirection,
            float yaw = 0f, float existingYaw = 0f)
        {
            if (placing == null || existing == null
                || !string.Equals(placing.NameString, existing.NameString, StringComparison.Ordinal))
                return false;

            TurfKind kind = KindOf(placing);
            if (kind == TurfKind.Wall && ExperimentalWallRules.IsDualGridWall(placing.NameString))
                return RunsEastWest(direction) == RunsEastWest(existingDirection);

            return kind is TurfKind.Floor or TurfKind.Wall
                   || (existingDirection == direction && Mathf.Abs(Mathf.DeltaAngle(yaw, existingYaw)) < 0.5f);
        }

        private static bool RunsEastWest(Direction direction) => direction is Direction.East or Direction.West;

        private static bool OnlySubfloorFailures(BuildFailReason[] failures)
        {
            foreach (BuildFailReason failure in failures)
            {
                if (failure is not (BuildFailReason.TurfNeedsPlenum or BuildFailReason.MissingOrInvalidPlenum))
                    return false;
            }

            return failures.Length > 0;
        }

        /// <summary>
        /// The direction a door in <paramref name="cell"/> faces, from the walls either side of it: walls north and south
        /// make an east-west passage (East), walls east and west a north-south one (South), as SS13 import infers.
        /// False at a corner, a crossing or in the open, where the author's rotation stands.
        /// </summary>
        public static bool TryInferDoorDirection(TileMap map, Vector3 cell, out Direction direction)
        {
            cell = TileHelper.GetClosestPosition(cell);
            bool northSouth = HasWallAlong(map, cell, 0, 1) || HasWallAlong(map, cell, 0, -1);
            bool eastWest = HasWallAlong(map, cell, 1, 0) || HasWallAlong(map, cell, -1, 0);

            direction = Direction.South;
            if (northSouth == eastWest)
                return false;

            direction = northSouth ? Direction.East : Direction.South;
            return true;
        }

        private static bool HasWallAlong(TileMap map, Vector3 cell, int dx, int dz)
        {
            for (int step = 1; step <= DoorRunScan; step++)
            {
                TurfKind kind = TurfKindAt(map, cell + new Vector3(dx * step, 0f, dz * step));
                if (kind == TurfKind.Wall)
                    return true;
                if (kind != TurfKind.Door)
                    return false;
            }

            return false;
        }

        /// <summary>The cardinal direction an offset within a tile points most towards (+z is North, +x East).</summary>
        public static Direction CardinalFrom(Vector3 offset)
        {
            if (Mathf.Abs(offset.x) > Mathf.Abs(offset.z))
                return offset.x >= 0f ? Direction.East : Direction.West;

            return offset.z >= 0f ? Direction.North : Direction.South;
        }

        /// <summary>The four cardinal directions, the one <paramref name="offset"/> points most towards first.</summary>
        public static void CardinalsByCloseness(Vector3 offset, List<Direction> into)
        {
            into.Clear();
            into.Add(Direction.North);
            into.Add(Direction.East);
            into.Add(Direction.South);
            into.Add(Direction.West);
            into.Sort((a, b) => Dot(offset, b).CompareTo(Dot(offset, a)));
        }

        private static float Dot(Vector3 offset, Direction direction)
        {
            Tuple<int, int> vector = TileHelper.ToCardinalVector(direction);
            return offset.x * vector.Item1 + offset.z * vector.Item2;
        }

        /// <summary>One step from <paramref name="cell"/> towards <paramref name="direction"/>.</summary>
        public static Vector3 Step(Vector3 cell, Direction direction)
        {
            Tuple<int, int> vector = TileHelper.ToCardinalVector(direction);
            return cell + new Vector3(vector.Item1, 0f, vector.Item2);
        }

        /// <summary>
        /// Splits the rectangle between two corner tiles into its border (walls) and interior (floor). A rectangle one tile
        /// wide or deep is all border.
        /// </summary>
        public static void RoomCells(Vector2Int corner, Vector2Int oppositeCorner, List<Vector3> border, List<Vector3> interior)
        {
            border.Clear();
            interior.Clear();
            int x1 = Math.Min(corner.x, oppositeCorner.x);
            int x2 = Math.Max(corner.x, oppositeCorner.x);
            int z1 = Math.Min(corner.y, oppositeCorner.y);
            int z2 = Math.Max(corner.y, oppositeCorner.y);

            for (int z = z1; z <= z2; z++)
            {
                for (int x = x1; x <= x2; x++)
                {
                    bool edge = x == x1 || x == x2 || z == z1 || z == z2;
                    (edge ? border : interior).Add(new Vector3(x, 0f, z));
                }
            }
        }

        /// <summary>The cells a plain drag lays: the line from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public static void FillLine(Vector2Int start, Vector2Int end, List<Vector2> scratch, List<Vector3> into)
        {
            into.Clear();
            SS3D.Utils.MathUtility.FillTilesOnLine(start.x, start.y, end.x, end.y, scratch);
            foreach (Vector2 tile in scratch)
                into.Add(new Vector3(tile.x, 0f, tile.y));
        }

        /// <summary>The cells a Shift drag lays: the rectangle with corners <paramref name="start"/> and <paramref name="end"/>.</summary>
        public static void FillRectangle(Vector2Int start, Vector2Int end, List<Vector3> into)
        {
            into.Clear();
            for (int z = Math.Min(start.y, end.y); z <= Math.Max(start.y, end.y); z++)
            {
                for (int x = Math.Min(start.x, end.x); x <= Math.Max(start.x, end.x); x++)
                    into.Add(new Vector3(x, 0f, z));
            }
        }

        /// <summary>Adds every cell of the rectangle between two corner tiles.</summary>
        public static void AddRectangle(ISet<Vector2Int> into, Vector2Int corner, Vector2Int oppositeCorner)
        {
            Vector2Int from = Vector2Int.Min(corner, oppositeCorner);
            Vector2Int to = Vector2Int.Max(corner, oppositeCorner);
            for (int y = from.y; y <= to.y; y++)
            {
                for (int x = from.x; x <= to.x; x++)
                    into.Add(new Vector2Int(x, y));
            }
        }

        /// <summary>Cells in the rectangle between two corner tiles.</summary>
        public static int RectangleCellCount(Vector2Int corner, Vector2Int oppositeCorner) =>
            (Math.Abs(corner.x - oppositeCorner.x) + 1) * (Math.Abs(corner.y - oppositeCorner.y) + 1);

        /// <summary>"7 × 5 · 35 tiles": a rectangle's size, for the cursor badge while dragging.</summary>
        public static string RectangleReadout(Vector2Int corner, Vector2Int oppositeCorner)
        {
            int width = Math.Abs(corner.x - oppositeCorner.x) + 1;
            int depth = Math.Abs(corner.y - oppositeCorner.y) + 1;
            return $"{width} × {depth} · {width * depth} tiles";
        }

        /// <summary>
        /// Whether a dragged <paramref name="cell"/> gets a copy of <paramref name="tile"/>: copies of a multi-cell
        /// object sit one footprint apart from the drag's start, so a drag lays them side by side instead of
        /// overlapping. Every cell qualifies for a one-cell object.
        /// </summary>
        public static bool IsOnFootprintStride(TileObjectSo tile, Direction direction, Vector2Int start, Vector2Int cell)
        {
            if (tile == null || !tile.IsMultiTile)
                return true;

            int minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            foreach (Vector2Int offset in tile.GetGridOffsetList(direction))
            {
                minX = Math.Min(minX, offset.x);
                maxX = Math.Max(maxX, offset.x);
                minZ = Math.Min(minZ, offset.y);
                maxZ = Math.Max(maxZ, offset.y);
            }

            return (cell.x - start.x) % (maxX - minX + 1) == 0
                && (cell.y - start.y) % (maxZ - minZ + 1) == 0;
        }
    }
}
