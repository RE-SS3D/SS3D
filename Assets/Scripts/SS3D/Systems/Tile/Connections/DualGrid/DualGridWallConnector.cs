#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// The experimental dual-grid wall (owner, 2026-12-02): each tile draws four quarters from its kit, one per corner,
    /// merged into one shared mesh at rotation 0 (<see cref="DualGridWallMeshes"/>), so the wall reads as one shape across
    /// tiles while every tile stays its own object for fog of war, damage and wall mounts. Joins like
    /// <see cref="WallAdjacencyConnector"/> (walls, and doors on their sides). On top of the adjacency byte the server
    /// syncs two things about its side neighbours (<see cref="NeighbourKindsAround"/>): which are a wall of another kind,
    /// where glass stops at a post, and which are airlocks: the wall keeps its shape there (an L beside a double door)
    /// and caps itself with Wall End, and the airlock adds no cap of its own (<see cref="DoorAdjacencyConnector"/>). Any
    /// other wall caps itself the same way against a glass panel (<see cref="DualGridWallKit.CapsAgainst"/>), whose see-through body
    /// would show its open end, and against a girder (<see cref="MultiAdjacencyConnector"/>), plated or not. A wall with no side neighbour is a short straight wall capped at both ends, along its facing (north or east).
    /// A glass kit's pane is a child of its own (<see cref="SetPaneVisible"/>), and so are the panel shells, which
    /// the wall panelling sets per side (<see cref="SetPanels"/>). Only maps tagged
    /// <see cref="ExperimentalWallRules.MapTag"/> take these walls.
    /// </summary>
    public sealed class DualGridWallConnector : EngineDrivenHorizontalConnector, IAdjacencyViewListener, IDualGridGhostFacing
    {
        [SerializeField]
        private DualGridWallKit _kit;

        [Tooltip("The child that draws the glass; its mesh follows the frame's shape. Empty for kits without panes.")]
        [SerializeField]
        private MeshFilter _pane;

        /// <summary>
        /// Low byte: a bit per direction for a connected side neighbour that is a wall of another kind. High byte: a bit
        /// per direction for a connected side neighbour the wall caps itself against: a door, a glass panel or a girder. Third
        /// byte: a bit per corner that faces outside a shuttle (<see cref="DualGridOutside"/>). One value, so a client applies them together.
        /// </summary>
        [Tooltip("The child that draws the wall's panel shells (set by WallPanels per side); its mesh follows the frame's shape.")]
        [SerializeField]
        private MeshFilter _panels;

        private static readonly Dictionary<(Mesh Frame, Mesh Pane), Mesh> Shells = new();

        private readonly SyncVar<uint> _syncedNeighbourKinds = new();

        private readonly DualGridWallResolver _resolver = new();
        private uint _neighbourKinds;
        private bool _hasPendingNeighbourKinds;
        private byte _connections;
        private ushort _panelKey;
        private WallConnectionRule _rule;

        public DualGridWallKit Kit => _kit;

        public override IConnectionRule ConnectionRule => WallConnectionRule.For(SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap, ref _rule);

        protected override IMeshAndDirectionResolver AdjacencyResolver => _resolver;

        private const byte SideBits = (1 << (int)Direction.North) | (1 << (int)Direction.East) | (1 << (int)Direction.South)
            | (1 << (int)Direction.West);

        private byte OtherKinds => (byte)(_neighbourKinds & 0xFF);

        private byte DoorSides => (byte)((_neighbourKinds >> 8) & 0xFF);

        private byte OutsideCorners => (byte)((_neighbourKinds >> 16) & 0xFF);

        protected override void OnAwake()
        {
            base.OnAwake();
            _syncedNeighbourKinds.OnChange += SyncNeighbourKinds;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            if (_hasPendingNeighbourKinds)
                PublishNeighbourKinds(_neighbourKinds);
        }

        public override void OnStartClient()
        {
            if (!IsServerInitialized)
                _neighbourKinds = _syncedNeighbourKinds.Value;

            base.OnStartClient();
        }

        public override void SetAdjacencyConnections(byte horizontalConnections)
        {
            _neighbourKinds = NeighbourKindsAround(horizontalConnections);
            _hasPendingNeighbourKinds = true;
            base.SetAdjacencyConnections(horizontalConnections);

            // After the byte, so a host's change callback applies the new byte with the new kinds.
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
                PublishNeighbourKinds(_neighbourKinds);
        }

        /// <summary>How far the face on the wall's <paramref name="side"/> (north, east, south or west) stands from its centre: a hull's outside is thicker.</summary>
        public float FaceDepthToward(Direction side)
        {
            if (_kit == null)
                return 0f;

            // The two corners on that side: the one that calls it north, and the one before it, which calls it east.
            int first = (int)side / 2;
            int both = (1 << first) | (1 << ((first + 3) % DualGridQuarterPicker.Corners));
            return _kit.OutsideFaceDepth > 0f && (OutsideCorners & both) == both ? _kit.OutsideFaceDepth : _kit.FaceDepth;
        }

        /// <summary>Shows or hides the glass on this machine (nothing syncs it yet).</summary>
        public void SetPaneVisible(bool visible)
        {
            if (_pane != null && _pane.TryGetComponent(out MeshRenderer paneRenderer))
                paneRenderer.forceRenderingOff = !visible;
        }

        /// <summary>
        /// Draws the panel shells <paramref name="panelKey"/> names (<see cref="DualGridPanelKey"/>) over the shape
        /// <paramref name="connections"/> gives. Called by the wall's panelling whenever it or the shape changes.
        /// </summary>
        public void SetPanels(byte connections, ushort panelKey)
        {
            _connections = connections;
            _panelKey = panelKey;
            ApplyPanels();
        }

        /// <summary>A map editor ghost's facing (it has no placed direction): sets which way it runs while lone.</summary>
        public void SetGhostDirection(Direction direction) => _resolver.LoneEastWest = IsEastWest(direction);

        /// <summary>A map editor ghost applies its byte straight to the view; keep its glass in step with the frame.</summary>
        public void OnAdjacencyApplied(byte connections)
        {
            ApplyPane(connections);
            ApplySurfaceCollider();

            // A lone wall is a short straight wall: it blocks sight along its axis, not as a post.
            if ((connections & SideBits) == 0 && TryGetComponent(out VisionOccluder occluder))
            {
                bool eastWest = _resolver.LoneEastWest;
                occluder.ApplyArms(!eastWest, eastWest, !eastWest, eastWest);
            }
        }

        protected override void ConfigureAdjacencyView()
        {
            _resolver.Kit = _kit;
            base.ConfigureAdjacencyView();
        }

        protected override void ApplyEngineConnections(byte connections)
        {
            _resolver.Kit = _kit;
            _resolver.OtherKinds = OtherKinds;
            _resolver.DoorSides = DoorSides;
            bool turned = _resolver.OutsideCorners != OutsideCorners;
            _resolver.OutsideCorners = OutsideCorners;
            _resolver.LoneEastWest = PlacedObject != null && IsEastWest(PlacedObject.Direction);

            // Before the frame: the view then refreshes the damage overlays, which copy every renderer's mesh.
            ApplyPane(connections);
            base.ApplyEngineConnections(connections);

            // What hangs on the wall moves with its face.
            if (turned)
                Construction.WallMountStandoff.RefreshCell(TileCoord.At(transform.position));
        }

        /// <summary>
        /// A wall whose root collider is a mesh (the opaque steel walls) collides as it is drawn, so what lands on it, hits it
        /// or is traced against it meets the visible face, not a 1 m box standing 0.2 m off it. The collider takes the frame's
        /// shared mesh each time the shape changes (cooked once per shape, then reused). A wall with a box keeps it: glass
        /// panes are separate meshes, and a mesh collider from the frame alone would leave them open.
        /// </summary>
        private void ApplySurfaceCollider()
        {
            if (!TryGetComponent(out MeshCollider surface) || !TryGetComponent(out MeshFilter frame))
                return;

            Mesh mesh = frame.sharedMesh;
            if (mesh == null)
                return;

            // A glass wall's pane is a child mesh the frame lacks: the collider is both, so the glass blocks too.
            if (_pane != null && _pane.sharedMesh != null)
                mesh = Shell(mesh, _pane.sharedMesh);

            if (surface.sharedMesh != mesh)
                surface.sharedMesh = mesh;
        }

        /// <summary>The frame and the pane as one mesh (both sit at the wall's origin), made once per pair: the shapes are shared.</summary>
        private static Mesh Shell(Mesh frame, Mesh pane)
        {
            if (Shells.TryGetValue((frame, pane), out Mesh shell) && shell != null)
                return shell;

            shell = new Mesh { name = $"{frame.name}+{pane.name}", hideFlags = HideFlags.HideAndDontSave };
            shell.CombineMeshes(new[]
            {
                new CombineInstance { mesh = frame, transform = Matrix4x4.identity },
                new CombineInstance { mesh = pane, transform = Matrix4x4.identity },
            }, true, true);
            Shells[(frame, pane)] = shell;
            return shell;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetShells()
        {
            foreach (Mesh shell in Shells.Values)
            {
                if (shell != null)
                    UnityEngine.Object.Destroy(shell);
            }

            Shells.Clear();
            return 0;
        }

        private void ApplyPane(byte connections)
        {
            _connections = connections;
            ApplyPanels();
            if (_pane == null || _kit == null)
                return;

            Mesh pane = DualGridWallMeshes.Pane(_kit, _resolver.ShapeOf(connections));
            if (_pane.sharedMesh != pane)
                _pane.sharedMesh = pane;
        }

        private void ApplyPanels()
        {
            if (_panels == null || _kit == null)
                return;

            Mesh panels = DualGridWallMeshes.Panels(_kit, _resolver.ShapeOf(_connections), _panelKey);
            if (_panels.sharedMesh == panels)
                return;

            _panels.sharedMesh = panels;

            // The view refreshed the damage overlays before the panelling caught up.
            if (TryGetComponent(out StructuralDamage.StructuralIntegrityPresenter integrity))
                integrity.RefreshWallOverlayMesh();
        }

        /// <summary>
        /// Server: for the connected side neighbours, which are not a dual-grid wall of this kit (low byte) and which
        /// this wall caps itself against (second byte): doors, and glass panels. For a hull wall, the corners facing outside too (third byte).
        /// </summary>
        private uint NeighbourKindsAround(byte connections)
        {
            Setup();
            TileMap map = SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap;
            if (map == null || PlacedObject == null)
                return 0;

            PlacedTileObject[] neighbours = map.GetNeighbourPlacedObjects(PlacedObject.Layer, PlacedObject.transform.position);
            int otherKinds = 0;
            int capped = 0;
            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction += 2)
            {
                if ((connections & (1 << (int)direction)) == 0)
                    continue;

                PlacedTileObject neighbour = neighbours[(int)direction];
                if (neighbour != null && neighbour.GenericType == TileObjectGenericType.Door)
                {
                    capped |= 1 << (int)direction;
                    continue;
                }

                DualGridWallConnector other = null;
                bool dualGrid = neighbour != null && neighbour.TryGetComponent(out other);
                bool sameKind = dualGrid && other._kit == _kit;
                if (!sameKind)
                    otherKinds |= 1 << (int)direction;

                // A wall caps itself against the glass panel like at an airlock: its end would show through the glass.
                // Against a girder too: its frame is open, and the wall's end is not closed on its own.
                bool girder = neighbour != null && neighbour.TryGetComponent(out MultiAdjacencyConnector _);
                if (girder || (dualGrid && DualGridWallKit.CapsAgainst(_kit, other._kit)))
                    capped |= 1 << (int)direction;
            }

            byte outside = _kit != null && _kit.HasOutside
                ? DualGridOutside.CornersOf(map, PlacedObject, connections, IsEastWest(PlacedObject.Direction))
                : (byte)0;
            return (uint)(otherKinds | (capped << 8) | (outside << 16));
        }

        private static bool IsEastWest(Direction direction) => direction is Direction.East or Direction.West;

        private void PublishNeighbourKinds(uint kinds)
        {
            _syncedNeighbourKinds.Value = kinds;
            _hasPendingNeighbourKinds = false;
        }

        private void SyncNeighbourKinds(uint _, uint kinds, bool asServer)
        {
            if (asServer)
                return;

            _neighbourKinds = kinds;
            ApplyEngineConnections(SyncedEngineConnections);
        }
    }
}
