#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// A dual-grid wall tile's mesh: its four quarters (and any door caps) turned into their corners and merged into one
    /// mesh (rotation 0), made once per kit and shape and shared by every tile of that shape, so walls stay instanced
    /// (<c>tile.md</c>: adjacency assigns <c>sharedMesh</c>). Merging at runtime needs the quarter meshes readable in a
    /// build (<c>DualGridWalls.fbx</c> has Read/Write on).
    /// </summary>
    public static class DualGridWallMeshes
    {
        private static readonly Dictionary<(DualGridWallKit Kit, uint Shape, bool Pane, byte Outside), Mesh> Cache = new();

        private static readonly Dictionary<(DualGridWallKit Kit, ushort Quarters, ushort Panels), Mesh> PanelCache = new();

        private static readonly Dictionary<(DualGridWallKit Kit, DualGridTilePiece Piece, int Turns), Mesh> TileCache = new();

        /// <summary>Bits of the four side neighbours in an adjacency byte.</summary>
        private const byte SideBits = (1 << (int)Direction.North) | (1 << (int)Direction.East) | (1 << (int)Direction.South)
            | (1 << (int)Direction.West);

        /// <summary>
        /// The tile's shape (<see cref="DualGridQuarterPicker"/>): the quarters the kit draws, with a cap on each side
        /// that is an airlock or a run's free end. An airlock side also counts as another kind. Walls meeting each other
        /// are never capped: glass against steel stops at a post. Steel closes a free end with its straight piece under
        /// the cap. Glass pads the half tile at a straight run's end, free or at an airlock (owner, 2026-12-03: "padding
        /// for the wall cap"): that half is solid steel under the cap, and the glass stops at the tile's middle on a post.
        /// A tile that also joins something across the run keeps its corner and post pieces instead. A glass
        /// end with steel or nothing behind it (a lone glass wall) draws its posts under the cap instead. A wall with no
        /// side neighbour is a short straight wall closed at both ends (owner, 2026-12-02: "an I with both ends", not a
        /// pillar), running east–west when <paramref name="loneEastWest"/>, else north–south.
        /// </summary>
        public static uint ShapeOf(DualGridWallKit kit, byte connections, byte otherKinds, byte doorSides, bool loneEastWest = false)
        {
            bool lone = (connections & SideBits) == 0;
            byte posts = (byte)(otherKinds | doorSides);
            bool hasCaps = kit != null && kit.Has(DualGridQuarter.CapE);
            bool hasPosts = kit != null && kit.Has(DualGridQuarter.PostE);
            bool hasEnds = kit != null && kit.Has(DualGridQuarter.EndE);
            bool padded = hasCaps && hasPosts && hasEnds && kit.Has(DualGridQuarter.StopE);
            bool capFreeEnds = hasCaps && (hasPosts || !hasEnds);

            // First what each corner means, and which sides end a run (a free end, or an airlock).
            DualGridQuarter[] picks = new DualGridQuarter[DualGridQuarterPicker.Corners];
            byte endSides = doorSides;
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                picks[corner] = lone
                    ? DualGridQuarterPicker.LoneEnd(loneEastWest, corner)
                    : DualGridQuarterPicker.Pick(connections, posts, corner);
                if (picks[corner] == DualGridQuarter.EndE)
                    endSides |= Bit(DualGridQuarterPicker.Turn(corner, Direction.East));
                else if (picks[corner] == DualGridQuarter.EndN)
                    endSides |= Bit(DualGridQuarterPicker.Turn(corner, Direction.North));
            }

            DualGridQuarter[] quarters = new DualGridQuarter[DualGridQuarterPicker.Corners];
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                DualGridQuarter picked = picks[corner];
                if (padded)
                {
                    picked = Padded(picked, corner, connections, posts, endSides);
                }
                else if (capFreeEnds && picked is DualGridQuarter.EndE or DualGridQuarter.EndN)
                {
                    bool east = picked == DualGridQuarter.EndE;
                    picked = hasPosts
                        ? east ? DualGridQuarter.PostE : DualGridQuarter.PostN
                        : east ? DualGridQuarter.EdgeE : DualGridQuarter.EdgeN;
                }

                quarters[corner] = kit != null ? kit.Resolve(picked) : picked;
            }

            uint shape = DualGridQuarterPicker.Pack(quarters[0], quarters[1], quarters[2], quarters[3]);
            if (!hasCaps)
                return shape;

            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                shape = DualGridQuarterPicker.WithCaps(shape, corner,
                    DualGridQuarterPicker.CapsEast(doorSides, corner) || (capFreeEnds && picks[corner] == DualGridQuarter.EndE),
                    DualGridQuarterPicker.CapsNorth(doorSides, corner) || (capFreeEnds && picks[corner] == DualGridQuarter.EndN));
                if (kit.HasDoorCaps)
                {
                    shape = DualGridQuarterPicker.WithDoorCaps(shape, corner,
                        DualGridQuarterPicker.CapsEast(doorSides, corner), DualGridQuarterPicker.CapsNorth(doorSides, corner));
                }
            }

            return shape;
        }

        /// <summary>
        /// A glass quarter beside a run's end (<paramref name="endSides"/>). On the end's side: solid steel when glass
        /// lies behind, else the post. In the other half of the tile: the glass stops at the middle. Only a straight run
        /// is padded: a tile that also joins a wall or door across the run (glass between an airlock and more glass,
        /// with steel beside it) keeps its corner and post pieces under the cap (owner, 2026-12-04: the padded half
        /// broke such a T).
        /// </summary>
        private static DualGridQuarter Padded(DualGridQuarter picked, int corner, byte connections, byte posts, byte endSides)
        {
            bool east = picked is DualGridQuarter.EndE or DualGridQuarter.PostE or DualGridQuarter.EdgeE;
            bool north = picked is DualGridQuarter.EndN or DualGridQuarter.PostN or DualGridQuarter.EdgeN;
            if (!east && !north)
                return picked;

            if (Has(connections, DualGridQuarterPicker.Turn(corner, east ? Direction.North : Direction.East))
                || Has(connections, DualGridQuarterPicker.Turn(corner, east ? Direction.South : Direction.West)))
                return picked;

            Direction side = DualGridQuarterPicker.Turn(corner, east ? Direction.East : Direction.North);
            Direction opposite = DualGridQuarterPicker.Turn(corner, east ? Direction.West : Direction.South);
            if (Has(endSides, side))
            {
                bool glassBehind = Has(connections, opposite) && !Has(posts, opposite);
                return glassBehind
                    ? east ? DualGridQuarter.EndE : DualGridQuarter.EndN
                    : east ? DualGridQuarter.PostE : DualGridQuarter.PostN;
            }

            if (Has(endSides, opposite) && picked is DualGridQuarter.EdgeE or DualGridQuarter.EdgeN)
                return east ? DualGridQuarter.StopE : DualGridQuarter.StopN;

            return picked;
        }

        private static byte Bit(Direction direction) => (byte)(1 << (int)direction);

        private static bool Has(byte mask, Direction direction) => (mask & Bit(direction)) != 0;

        /// <summary>
        /// The whole-tile frame a tile of <paramref name="shape"/> draws (<see cref="DualGridTilePiece"/>) and how many
        /// times it turns 90° clockwise: the piece whose arms, turned, are the sides the tile's quarters join. A run's end
        /// counts as joined on its open side, so a run's end and a lone wall draw the straight piece along their run.
        /// Tools/split_wall_quarters.py's <c>tile_frame</c> picks the same way.
        /// </summary>
        public static DualGridTilePiece TileFrameOf(uint shape, out int turns)
        {
            byte arms = 0;
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                DualGridQuarter quarter = DualGridQuarterPicker.At(shape, corner);
                if (JoinsEast(quarter))
                    arms |= Bit(DualGridQuarterPicker.Turn(corner, Direction.East));
                if (JoinsNorth(quarter))
                    arms |= Bit(DualGridQuarterPicker.Turn(corner, Direction.North));
            }

            return PieceFor(arms, Has(arms, Direction.North) || Has(arms, Direction.South), out turns);
        }

        /// <summary>
        /// The whole-tile piece for a tile joined on the sides in <paramref name="connections"/> (an adjacency byte), as
        /// the grille draws it (<see cref="DualGridGrilleConnector"/>), and its clockwise quarter turns. One side draws the
        /// straight piece along it; none, along the tile's facing (north–south unless <paramref name="loneEastWest"/>).
        /// </summary>
        public static DualGridTilePiece TileFrameOf(byte connections, bool loneEastWest, out int turns)
        {
            byte arms = (byte)(connections & SideBits);
            bool northSouth = arms == 0 ? !loneEastWest : Has(arms, Direction.North) || Has(arms, Direction.South);
            return PieceFor(arms, northSouth, out turns);
        }

        /// <summary>The piece whose arms, turned, are <paramref name="arms"/>; else a straight piece, turned north–south when <paramref name="northSouth"/>.</summary>
        private static DualGridTilePiece PieceFor(byte arms, bool northSouth, out int turns)
        {
            foreach (DualGridTilePiece piece in new[] { DualGridTilePiece.Cross, DualGridTilePiece.Junction, DualGridTilePiece.Corner, DualGridTilePiece.Straight })
            {
                for (turns = 0; turns < DualGridQuarterPicker.Corners; turns++)
                {
                    if (Turned(ArmsOf(piece), turns) == arms)
                        return piece;
                }
            }

            // One side or none: a straight piece along it.
            turns = northSouth ? 1 : 0;
            return DualGridTilePiece.Straight;
        }

        /// <summary>
        /// The kit's whole-tile frame for a tile joined on <paramref name="connections"/>
        /// (<see cref="TileFrameOf(byte, bool, out int)"/>), turned and shared like the frames; null when the kit has none.
        /// </summary>
        public static Mesh TileFrame(DualGridWallKit kit, byte connections, bool loneEastWest)
        {
            if (kit == null || !kit.HasTileFrames)
                return null;

            DualGridTilePiece piece = TileFrameOf(connections, loneEastWest, out int turns);
            (DualGridWallKit, DualGridTilePiece, int) key = (kit, piece, turns);
            if (TileCache.TryGetValue(key, out Mesh cached) && (ReferenceEquals(cached, null) || cached != null))
                return cached;

            Mesh mesh = BuildTileFrame(kit, piece, turns);
            if (mesh != null)
                mesh.hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave;

            TileCache[key] = mesh;
            return mesh;
        }

        /// <summary><paramref name="piece"/> of the kit turned <paramref name="turns"/> times 90° clockwise; not cached (recipes bake the lone grille with it).</summary>
        public static Mesh BuildTileFrame(DualGridWallKit kit, DualGridTilePiece piece, int turns)
        {
            Mesh source = kit != null ? kit.TileFrameOf(piece) : null;
            if (source == null)
                return null;

            Matrix4x4 sink = kit.Clear ? Matrix4x4.Scale(new Vector3(1f, ClearHeight, 1f)) : Matrix4x4.identity;
            Mesh mesh = new()
            {
                name = $"{kit.name} {piece} {90 * turns}",
            };
            mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = source, transform = sink * Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * turns, 0f)) },
            }, true, true);
            return mesh;
        }

        private static bool JoinsEast(DualGridQuarter quarter) =>
            quarter is DualGridQuarter.EdgeE or DualGridQuarter.PostE or DualGridQuarter.StopE or DualGridQuarter.EndE
                or DualGridQuarter.Inner or DualGridQuarter.InnerPostE or DualGridQuarter.InnerPostN
                or DualGridQuarter.InnerPostNE or DualGridQuarter.Fill;

        private static bool JoinsNorth(DualGridQuarter quarter) =>
            quarter is DualGridQuarter.EdgeN or DualGridQuarter.PostN or DualGridQuarter.StopN or DualGridQuarter.EndN
                or DualGridQuarter.Inner or DualGridQuarter.InnerPostE or DualGridQuarter.InnerPostN
                or DualGridQuarter.InnerPostNE or DualGridQuarter.Fill;

        /// <summary>The sides <paramref name="piece"/> joins as authored, unturned.</summary>
        private static byte ArmsOf(DualGridTilePiece piece) =>
            piece switch
            {
                DualGridTilePiece.Straight => (byte)(Bit(Direction.East) | Bit(Direction.West)),
                DualGridTilePiece.Corner => (byte)(Bit(Direction.North) | Bit(Direction.East)),
                DualGridTilePiece.Junction => (byte)(Bit(Direction.West) | Bit(Direction.North) | Bit(Direction.East)),
                _ => SideBits,
            };

        /// <summary><paramref name="sides"/> turned 90° clockwise <paramref name="turns"/> times.</summary>
        private static byte Turned(byte sides, int turns)
        {
            byte turned = 0;
            foreach (Direction side in new[] { Direction.North, Direction.East, Direction.South, Direction.West })
            {
                if (Has(sides, side))
                    turned |= Bit((Direction)(((int)side + (2 * turns)) % 8));
            }

            return turned;
        }

        /// <summary>The frame for <paramref name="shape"/>; <paramref name="outside"/> has a bit per corner that faces outside a shuttle (<see cref="DualGridOutside"/>).</summary>
        public static Mesh Frame(DualGridWallKit kit, uint shape, byte outside = 0) =>
            Get(kit, shape, false, kit != null && kit.HasOutside ? outside : (byte)0);

        /// <summary>The glass for <paramref name="shape"/>, or null when the kit has none there (a steel kit, a filled top).</summary>
        public static Mesh Pane(DualGridWallKit kit, uint shape) => Get(kit, shape, true, 0);

        /// <summary>
        /// A see-through kit's height, as a share of the pieces' own: 5 mm under a 2 m wall. Where a wall caps itself
        /// against the glass panel, the cap reaches into the panel's tile, and their tops would flicker if they met.
        /// </summary>
        private const float ClearHeight = 0.9975f;

        /// <summary>
        /// Merges the pieces of <paramref name="shape"/>; not cached (recipes bake the lone wall with it). A kit with
        /// whole-tile frames draws the one its sides pick (<see cref="TileFrameOf"/>) with its quarters' frames, if it has any:
        /// the shuttle window's floor under its frame, or the grille under it in its set.
        /// </summary>
        public static Mesh Build(DualGridWallKit kit, uint shape, bool pane, byte outside = 0)
        {
            List<CombineInstance> parts = new(DualGridQuarterPicker.Corners * 2);
            Matrix4x4 sink = kit.Clear ? Matrix4x4.Scale(new Vector3(1f, ClearHeight, 1f)) : Matrix4x4.identity;
            if (!pane && kit.HasTileFrames)
            {
                DualGridTilePiece piece = TileFrameOf(shape, out int turns);
                AddMesh(parts, kit.TileFrameOf(piece), sink * Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * turns, 0f)));
            }

            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                Matrix4x4 turn = sink * Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * corner, 0f));
                bool faces = (outside & (1 << corner)) != 0;
                Add(parts, kit, DualGridQuarterPicker.At(shape, corner), pane, faces, turn);

                // A door cap is a solid wall's end: at full height, over the sunk window it closes, and with no glass.
                Matrix4x4 full = Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * corner, 0f));
                if (DualGridQuarterPicker.IsDoorCapEast(shape, corner))
                    AddMesh(parts, pane ? null : kit.DoorCapEast, full);
                else if (DualGridQuarterPicker.HasCapEast(shape, corner))
                    Add(parts, kit, DualGridQuarter.CapE, pane, faces, turn);
                if (DualGridQuarterPicker.IsDoorCapNorth(shape, corner))
                    AddMesh(parts, pane ? null : kit.DoorCapNorth, full);
                else if (DualGridQuarterPicker.HasCapNorth(shape, corner))
                    Add(parts, kit, DualGridQuarter.CapN, pane, faces, turn);
            }

            if (parts.Count == 0)
                return null;

            Mesh mesh = new()
            {
                name = $"{kit.name} {(pane ? "Pane" : "Frame")} {shape:X6}",
            };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return mesh;
        }

        /// <summary>
        /// The panel shells over <paramref name="shape"/>'s quarters (<see cref="DualGridPanelKey"/>), shared like the
        /// frame; null when nothing is panelled. Door caps take no panel: a door side is joined, so it has no face.
        /// </summary>
        public static Mesh Panels(DualGridWallKit kit, uint shape, ushort panelKey)
        {
            if (kit == null || panelKey == 0)
                return null;

            (DualGridWallKit, ushort, ushort) key = (kit, (ushort)(shape & 0xFFFF), panelKey);
            if (PanelCache.TryGetValue(key, out Mesh cached) && (ReferenceEquals(cached, null) || cached != null))
                return cached;

            Mesh mesh = BuildPanels(kit, shape, panelKey);
            if (mesh != null)
                mesh.hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave;

            PanelCache[key] = mesh;
            return mesh;
        }

        /// <summary>Merges the panel halves of <paramref name="shape"/> in the styles <paramref name="panelKey"/> names; not cached.</summary>
        public static Mesh BuildPanels(DualGridWallKit kit, uint shape, ushort panelKey)
        {
            List<CombineInstance> parts = new(DualGridQuarterPicker.Corners * 2);
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                Matrix4x4 turn = Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * corner, 0f));
                DualGridQuarter quarter = DualGridQuarterPicker.At(shape, corner);
                AddMesh(parts, kit.PanelOf(DualGridPanelKey.North(panelKey, corner), quarter).North, turn);
                AddMesh(parts, kit.PanelOf(DualGridPanelKey.East(panelKey, corner), quarter).East, turn);
            }

            if (parts.Count == 0)
                return null;

            Mesh mesh = new()
            {
                name = $"{kit.name} Panels {shape & 0xFFFF:X4} {panelKey:X4}",
            };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return mesh;
        }

        private static void AddMesh(List<CombineInstance> parts, Mesh source, Matrix4x4 turn)
        {
            if (source != null)
                parts.Add(new CombineInstance { mesh = source, transform = turn });
        }

        private static void Add(List<CombineInstance> parts, DualGridWallKit kit, DualGridQuarter quarter, bool pane, bool outside, Matrix4x4 turn)
        {
            Mesh source = pane ? kit.PaneOf(quarter) : kit.FrameOf(quarter, outside);
            if (source != null)
                parts.Add(new CombineInstance { mesh = source, transform = turn });
        }

        private static Mesh Get(DualGridWallKit kit, uint shape, bool pane, byte outside)
        {
            if (kit == null)
                return null;

            // A stored null is a shape with nothing to draw (no glass); a destroyed mesh is built again.
            if (Cache.TryGetValue((kit, shape, pane, outside), out Mesh cached) && (ReferenceEquals(cached, null) || cached != null))
                return cached;

            Mesh mesh = Build(kit, shape, pane, outside);
            if (mesh != null)
                mesh.hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave;

            Cache[(kit, shape, pane, outside)] = mesh;
            return mesh;
        }
    }
}
