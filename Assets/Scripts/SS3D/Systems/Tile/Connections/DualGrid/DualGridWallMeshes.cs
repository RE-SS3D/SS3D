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
        private static readonly Dictionary<(DualGridWallKit Kit, uint Shape, bool Pane), Mesh> Cache = new();

        private static readonly Dictionary<(DualGridWallKit Kit, ushort Quarters, ushort Panels), Mesh> PanelCache = new();

        /// <summary>Bits of the four side neighbours in an adjacency byte.</summary>
        private const byte SideBits = (1 << (int)Direction.North) | (1 << (int)Direction.East) | (1 << (int)Direction.South)
            | (1 << (int)Direction.West);

        /// <summary>
        /// The tile's shape (<see cref="DualGridQuarterPicker"/>): the quarters the kit draws, with a cap on each side
        /// that is an airlock. An airlock side also counts as another kind, so glass stops at a post there. A kit without
        /// end pieces caps a run's end the same way. A wall with no side neighbour is a short straight wall closed at
        /// both ends (owner, 2026-12-02: "an I with both ends", not a pillar), running east–west when
        /// <paramref name="loneEastWest"/>, else north–south.
        /// </summary>
        public static uint ShapeOf(DualGridWallKit kit, byte connections, byte otherKinds, byte doorSides, bool loneEastWest = false)
        {
            bool lone = (connections & SideBits) == 0;
            byte posts = (byte)(otherKinds | doorSides);
            bool hasCaps = kit != null && kit.FrameOf(DualGridQuarter.CapE) != null;
            DualGridQuarter[] quarters = new DualGridQuarter[DualGridQuarterPicker.Corners];
            bool[] endCapsEast = new bool[DualGridQuarterPicker.Corners];
            bool[] endCapsNorth = new bool[DualGridQuarterPicker.Corners];
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                DualGridQuarter picked = lone
                    ? DualGridQuarterPicker.LoneEnd(loneEastWest, corner)
                    : DualGridQuarterPicker.Pick(connections, posts, corner);

                // A kit without end pieces (steel) closes a run's end as glass does (owner, 2026-12-02): its straight
                // piece to the tile's edge with Wall End on top, the cap a door side gets.
                if (hasCaps && picked is (DualGridQuarter.EndE or DualGridQuarter.EndN) && kit.FrameOf(picked) == null)
                {
                    endCapsEast[corner] = picked == DualGridQuarter.EndE;
                    endCapsNorth[corner] = picked == DualGridQuarter.EndN;
                    picked = picked == DualGridQuarter.EndE ? DualGridQuarter.EdgeE : DualGridQuarter.EdgeN;
                }

                quarters[corner] = kit != null ? kit.Resolve(picked) : picked;
            }

            uint shape = DualGridQuarterPicker.Pack(quarters[0], quarters[1], quarters[2], quarters[3]);
            if (!hasCaps)
                return shape;

            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                shape = DualGridQuarterPicker.WithCaps(shape, corner,
                    endCapsEast[corner] || DualGridQuarterPicker.CapsEast(doorSides, corner),
                    endCapsNorth[corner] || DualGridQuarterPicker.CapsNorth(doorSides, corner));
            }

            return shape;
        }

        public static Mesh Frame(DualGridWallKit kit, uint shape) => Get(kit, shape, false);

        /// <summary>The glass for <paramref name="shape"/>, or null when the kit has none there (a steel kit, a filled top).</summary>
        public static Mesh Pane(DualGridWallKit kit, uint shape) => Get(kit, shape, true);

        /// <summary>Merges the pieces of <paramref name="shape"/>; not cached (recipes bake the lone wall with it).</summary>
        public static Mesh Build(DualGridWallKit kit, uint shape, bool pane)
        {
            List<CombineInstance> parts = new(DualGridQuarterPicker.Corners * 2);
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                Matrix4x4 turn = Matrix4x4.Rotate(Quaternion.Euler(0f, 90f * corner, 0f));
                Add(parts, kit, DualGridQuarterPicker.At(shape, corner), pane, turn);
                if (DualGridQuarterPicker.HasCapEast(shape, corner))
                    Add(parts, kit, DualGridQuarter.CapE, pane, turn);
                if (DualGridQuarterPicker.HasCapNorth(shape, corner))
                    Add(parts, kit, DualGridQuarter.CapN, pane, turn);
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
                AddPanel(parts, kit.PanelOf(DualGridPanelKey.North(panelKey, corner), quarter).North, turn);
                AddPanel(parts, kit.PanelOf(DualGridPanelKey.East(panelKey, corner), quarter).East, turn);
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

        private static void AddPanel(List<CombineInstance> parts, Mesh source, Matrix4x4 turn)
        {
            if (source != null)
                parts.Add(new CombineInstance { mesh = source, transform = turn });
        }

        private static void Add(List<CombineInstance> parts, DualGridWallKit kit, DualGridQuarter quarter, bool pane, Matrix4x4 turn)
        {
            Mesh source = pane ? kit.PaneOf(quarter) : kit.FrameOf(quarter);
            if (source != null)
                parts.Add(new CombineInstance { mesh = source, transform = turn });
        }

        private static Mesh Get(DualGridWallKit kit, uint shape, bool pane)
        {
            if (kit == null)
                return null;

            // A stored null is a shape with nothing to draw (no glass); a destroyed mesh is built again.
            if (Cache.TryGetValue((kit, shape, pane), out Mesh cached) && (ReferenceEquals(cached, null) || cached != null))
                return cached;

            Mesh mesh = Build(kit, shape, pane);
            if (mesh != null)
                mesh.hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave;

            Cache[(kit, shape, pane)] = mesh;
            return mesh;
        }
    }
}
