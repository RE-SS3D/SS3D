using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Wall panelling, a layer of its own on a wall or window like a floor tile on plating. Each side of the wall that
    /// faces a room can carry a panel: use a floor tile on it (grey for metal, dark, white for light, or wood), and a
    /// crowbar used on the wall, from any side, pries it off and hands the tile back. The radial menu also offers split
    /// panelling.
    /// <para>
    /// The pieces follow the wall's shape, ported from Deluxe's WallTrim: a straight face, the outside of a corner, the
    /// end of a wall, a pillar, and on windows the run under the glass with its end posts. Inside corners get a small
    /// filler between the two arms when the wall an arm joins is panelled on that side, so a panelled room has no gap
    /// in its corners. Pieces are children of the wall, rebuilt whenever the wall changes shape or a panel changes
    /// here or next door; they are modelled for the classic 2.07 m wall and stretched to RE:SS3D's taller one
    /// (and back to classic height when the player picks <see cref="ClassicWallHeight"/>).
    /// </para>
    /// <para>Synced as one SyncVar (a byte per side), saved as the wall's setup. A panelled wall must be stripped
    /// before it can be taken apart.</para>
    /// <para>Being on the wall's root makes this the wall's interaction target, so it must name the wall
    /// (<see cref="IGameObjectProvider"/>): tools in hand (C4, welders, wrenches) find the wall through it.</para>
    /// <para>Registered by cell in <see cref="WallPanelSides"/>, through which the map editor edits it face by face.</para>
    /// </summary>
    public sealed class WallPanels : NetworkActor, IInteractionTarget, IGameObjectProvider, IGridSidedSetup, IAdjacencyViewListener,
        IWallPanelSides
    {
        /// <summary>Panels are modelled for the classic wall; RE:SS3D's are this much taller.</summary>
        public const float TallStretch = 1f / ClassicWallHeight.Squash;

        /// <summary>Sides clockwise from north, as tile offsets (x east, y north).</summary>
        private static readonly Vector2Int[] Dir = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private const int North = 0;
        private const int West = 3;

        // How each source piece sits at yaw 0 (measured from the meshes): I pieces cover the face toward west;
        // L1 wraps the outside of a corner whose arms go north and east; L2 fills the inside corner between arms north
        // and east; C wraps the end of a wall whose one arm goes north.
        private const int IFace = West;
        private const int CornerArm = North;
        private const int EndArm = North;

        private const float FitSeconds = 1.5f;
        private const float PrySeconds = 1.5f;

        [SerializeField]
        private WallPanelPieces _pieces;

        [SerializeField]
        private bool _window;

        /// <summary>A <see cref="WallPanelKind"/> per side, side n in bits 8n..8n+7.</summary>
        private readonly SyncVar<uint> _sides = new();

        private byte _connections;
        private bool _hasConnections;
        private uint _preview;
        private bool _hasPreview;
        private bool _registered;
        private TileCoord _cell;
        private Transform _holder;

        protected override void OnAwake()
        {
            base.OnAwake();
            _sides.OnChange += SyncSides;
        }

        public bool IsWindow => _window;

        /// <summary>Whether any side is panelled.</summary>
        public bool HasAny => _sides.Value != 0;

        /// <summary>A <see cref="WallPanelKind"/> per side, side n in bits 8n..8n+7 (as synced and saved).</summary>
        public uint Sides => _sides.Value;

        /// <summary>Whether a map editor preview is drawn instead of the real panels (<see cref="SetPreview"/>).</summary>
        public bool HasPreview => _hasPreview;

        public string SetupKey => "wallPanels";

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(WallPanelPieces pieces, bool window)
        {
            _pieces = pieces;
            _window = window;
        }
#endif

        /// <summary>Whether <paramref name="placed"/> carries panelling (construction refuses to take it apart).</summary>
        public static bool IsPanelled(PlacedTileObject placed) =>
            placed != null && placed.TryGetComponent(out WallPanels panels) && panels.HasAny;

        public WallPanelKind Get(int side) => (WallPanelKind)((_sides.Value >> (side * 8)) & 0xFF);

        /// <summary>Whether the wall at <paramref name="cell"/> is panelled on <paramref name="side"/> (for wall mounts).</summary>
        public static bool IsPanelledAt(TileCoord cell, int side) =>
            WallPanelSides.At(cell) is { } wall && wall.Get(side) != WallPanelKind.None;

        public static string Describe(WallPanelKind kind) => kind switch
        {
            WallPanelKind.Metal => "metal",
            WallPanelKind.MetalSplit => "split metal",
            WallPanelKind.Dark => "dark",
            WallPanelKind.DarkSplit => "split dark",
            WallPanelKind.Light => "light",
            WallPanelKind.LightSplit => "split light",
            WallPanelKind.Wood => "wood",
            _ => "no",
        };

        /// <summary>The panel a floor tile item makes, by the item's catalog name; None for tiles that don't panel.</summary>
        public static WallPanelKind KindFor(string tileItemName, bool split)
        {
            WallPanelKind kind = tileItemName switch
            {
                ConstructionNames.FloorTileItem => WallPanelKind.Metal,
                "FloorTileGreyDark" => WallPanelKind.Dark,
                "FloorTileWhite" => WallPanelKind.Light,
                "FloorTileWood" => WallPanelKind.Wood,
                _ => WallPanelKind.None,
            };
            return split && kind is WallPanelKind.Metal or WallPanelKind.Dark or WallPanelKind.Light ? kind + 1 : kind;
        }

        /// <summary>The floor tile item a panel hands back when pried off.</summary>
        public static string TileItemFor(WallPanelKind kind) => kind switch
        {
            WallPanelKind.Dark or WallPanelKind.DarkSplit => "FloorTileGreyDark",
            WallPanelKind.Light or WallPanelKind.LightSplit => "FloorTileWhite",
            WallPanelKind.Wood => "FloorTileWood",
            WallPanelKind.None => null,
            _ => ConstructionNames.FloorTileItem,
        };

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            ClassicWallHeight.Changed += OnClassicWallsChanged;

            // By position: on a client the wall's PlacedTileObject may not know its map yet.
            _cell = TileCoord.At(transform.position);
            WallPanelSides.Register(_cell, this);
            _registered = true;
            RefreshAround();
            WallMountStandoff.RefreshCell(_cell);
        }

        public override void OnStopNetwork()
        {
            ClassicWallHeight.Changed -= OnClassicWallsChanged;
            if (_registered)
            {
                WallPanelSides.Unregister(_cell, this);
            }

            _registered = false;
            RefreshAround();
            WallMountStandoff.RefreshCell(_cell);
            base.OnStopNetwork();
        }

        public void OnAdjacencyApplied(byte connections)
        {
            _connections = connections;
            _hasConnections = true;
            Rebuild();
        }

        private void SyncSides(uint previous, uint next, bool asServer)
        {
            RefreshAround();

            // Mounts stand out over panelling on the server too, so their colliders and reach match what's drawn.
            WallMountStandoff.RefreshCell(_cell);
        }

        /// <summary>Re-fits this wall and the eight around it: a panel here reaches into a neighbour's inside corner.</summary>
        private void RefreshAround()
        {
            Rebuild();
            if (!_registered)
            {
                return;
            }

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if ((dx != 0 || dy != 0) && WallPanelSides.At(_cell.Offset(dx, dy)) is WallPanels other)
                    {
                        other.Rebuild();
                    }
                }
            }
        }

        private bool Connected(int side) => (_connections & (1 << (side * 2))) != 0;

        /// <summary>Whether <paramref name="side"/> faces open floor (not another wall), so it can take a panel.</summary>
        public bool IsOpen(int side) => side is >= 0 and <= 3 && !Connected(side);

        /// <summary>Whether the diagonal between <paramref name="side"/> and the side clockwise of it holds a wall.</summary>
        private bool DiagonalWall(int side) => (_connections & (1 << ((side * 2) + 1))) != 0;

        private static int Turn(int side, int quarterTurns) => (((side + quarterTurns) % 4) + 4) % 4;

        private WallPanels Neighbour(Vector2Int offset) =>
            WallPanelSides.At(_cell.Offset(offset)) is WallPanels other && other != this ? other : null;

        /// <summary>
        /// The sides one panel covers when fitted to <paramref name="side"/>: a straight face alone, or the two sides
        /// of an outside corner, the three of a wall end, the four of a pillar. Empty when the side joins another wall.
        /// </summary>
        public List<int> GroupOf(int side)
        {
            List<int> group = new(4);
            if (side < 0 || side > 3 || Connected(side))
            {
                return group;
            }

            int r = Turn(side, 1), l = Turn(side, 3), back = Turn(side, 2);
            bool cr = Connected(r), cl = Connected(l), cb = Connected(back);
            group.Add(side);
            if (cr && cl)
            {
                return group;
            }

            if (cr ^ cl)
            {
                group.Add(cr ? l : r);
                if (!cb)
                {
                    group.Add(back);
                }

                return group;
            }

            if (cb)
            {
                group.Add(r);
                group.Add(l);
                return group;
            }

            group.Add(r);
            group.Add(l);
            group.Add(back);
            return group;
        }

        /// <inheritdoc/>
        public int PanelGroup(int side)
        {
            // A dual-grid wall draws each side's panel on its own quarters, so a side stands alone.
            if (TryGetComponent(out DualGridWallConnector _))
                return IsOpen(side) ? 1 << side : 0;

            int mask = 0;
            foreach (int covered in GroupOf(side))
                mask |= 1 << covered;

            return mask;
        }

        /// <summary>The open side of the wall facing <paramref name="from"/>, or -1 when every side joins another wall.</summary>
        public int SideToward(Vector3 from) => Facing(OpenSides(), from);

        /// <summary>
        /// The side a crowbar pries from <paramref name="from"/>: any panelled side, the one facing it first, so the
        /// player needn't turn the camera to reach a panel on another face. A side another wall has since joined comes
        /// last, so its panel doesn't stay stuck behind the neighbour. -1 when nothing is panelled.
        /// </summary>
        public int PrySide(Vector3 from)
        {
            int panelled = 0;
            for (int side = 0; side < 4; side++)
            {
                panelled |= Get(side) == WallPanelKind.None ? 0 : 1 << side;
            }

            int open = panelled & OpenSides();
            return Facing(open != 0 ? open : panelled, from);
        }

        /// <summary>A bit per side that joins no other wall.</summary>
        private int OpenSides()
        {
            int open = 0;
            for (int side = 0; side < 4; side++)
            {
                open |= Connected(side) ? 0 : 1 << side;
            }

            return open;
        }

        private int Facing(int sideMask, Vector3 from) => WallPanelSides.Facing(sideMask,
            new Vector2(from.x - transform.position.x, from.z - transform.position.z));

        /// <summary>Server: sets every side in <paramref name="sides"/> to <paramref name="kind"/>.</summary>
        public void ServerSet(IEnumerable<int> sides, WallPanelKind kind)
        {
            uint value = _sides.Value;
            foreach (int side in sides)
            {
                value &= ~(0xFFu << (side * 8));
                value |= (uint)kind << (side * 8);
            }

            _sides.Value = value;
        }

        /// <summary>Server: every side at once (map editor undo).</summary>
        public void ServerSetSides(uint sides) => _sides.Value = sides;

        /// <summary>
        /// This machine only: draws <paramref name="sides"/> instead of the real panels until <see cref="ClearPreview"/>
        /// (the map editor's panel painter shows what a click does). Gameplay still reads the real sides.
        /// </summary>
        public void SetPreview(uint sides)
        {
            if (_hasPreview && _preview == sides)
            {
                return;
            }

            _preview = sides;
            _hasPreview = true;
            RefreshAround();
        }

        public void ClearPreview()
        {
            if (!_hasPreview)
            {
                return;
            }

            _hasPreview = false;
            RefreshAround();
        }

        /// <summary>What is drawn: the preview while there is one, else the real sides.</summary>
        private uint ShownSides => _hasPreview ? _preview : _sides.Value;

        private WallPanelKind Shown(int side) => WallPanelSides.KindOn(ShownSides, side);

        public string CaptureSetup() => JsonOf(_sides.Value);

        public void RestoreSetup(string json)
        {
            _sides.Value = SidesOf(json);
            RefreshAround();
        }

        public string TurnSetup(string json, int quarterTurns) => JsonOf(WallPanelSides.Turn(SidesOf(json), quarterTurns));

        /// <summary>Two rooms sharing this wall each keep their own side's panels.</summary>
        public string MergeSetup(string standing, string landing) => JsonOf(WallPanelSides.Merge(SidesOf(standing), SidesOf(landing)));

        private static uint SidesOf(string json) =>
            string.IsNullOrEmpty(json) ? 0 : unchecked((uint)JsonUtility.FromJson<Setup>(json).sides);

        private static string JsonOf(uint sides) => sides == 0 ? null : JsonUtility.ToJson(new Setup { sides = unchecked((int)sides) });

        [System.Serializable]
        private sealed class Setup
        {
            public int sides;
        }

        // ------------------------------------------------------------------ the pieces

        private void Rebuild()
        {
            ClearPieces();
#if UNITY_SERVER
            return;
#else
            if (!_hasConnections)
            {
                return;
            }

            // A dual-grid wall draws its panels as shells over its quarters, one merged mesh on a child of its own.
            if (TryGetComponent(out DualGridWallConnector dualGrid))
            {
                dualGrid.SetPanels(_connections, DualGridKey());
                return;
            }

            if (_pieces == null)
            {
                return;
            }

            bool any = PanelFaces() | InsideCorners();
            if (any && TryGetComponent(out PlacedTileObject placed))
            {
                placed.RefreshHostVisibility();
            }

            // The pieces belong to the wall's pick: hovering a panel hovers the wall.
            if (TryGetComponent(out SS3D.Systems.Selection.Selectable selectable))
            {
                selectable.RefreshPickRenderers();
            }
#endif
        }

        private bool PanelFaces()
        {
            if (ShownSides == 0)
            {
                return false;
            }

            bool any = false;
            bool[] done = new bool[4];
            for (int d = 0; d < 4; d++)
            {
                WallPanelKind kind = Shown(d);
                if (Connected(d) || done[d] || kind == WallPanelKind.None)
                {
                    continue;
                }

                int r = Turn(d, 1), l = Turn(d, 3), back = Turn(d, 2);
                bool cr = Connected(r), cl = Connected(l), cb = Connected(back);
                if (cr && cl)
                {
                    // A straight face. Under a window, the run gets its end posts where the windows stop.
                    done[d] = true;
                    if (!_window)
                    {
                        any |= Put(Name(kind, "I", false), Turn(d, -IFace), false);
                        continue;
                    }

                    bool endR = !IsWindowAt(Dir[r]), endL = !IsWindowAt(Dir[l]);
                    // I2 has its post on the face's right-hand side, I3 on the left, I1 is the middle run.
                    if (endR)
                    {
                        any |= Put(Name(kind, "I2", true), Turn(d, -IFace), false);
                    }

                    if (endL)
                    {
                        any |= Put(Name(kind, "I3", true), Turn(d, -IFace), endR);
                    }

                    if (!endR && !endL)
                    {
                        any |= Put(Name(kind, "I1", true), Turn(d, -IFace), false);
                    }
                }
                else if (cr ^ cl)
                {
                    int arm = cr ? r : l, other = cr ? l : r;
                    if (cb)
                    {
                        // The outside of a corner (arms: back and the joined side); one wrap covers d and other.
                        done[d] = done[other] = true;
                        int first = Turn(back, 1) == arm ? back : arm;
                        any |= Put(Name(kind, "L1", _window), Turn(first, -CornerArm), false);
                    }
                    else
                    {
                        // The end of a wall with its one arm to the side.
                        done[d] = done[other] = done[back] = true;
                        any |= Put(Name(kind, "C", _window), Turn(arm, -EndArm), false);
                    }
                }
                else if (cb)
                {
                    // The end of a wall facing straight out.
                    done[d] = done[r] = done[l] = true;
                    any |= Put(Name(kind, "C", _window), Turn(back, -EndArm), false);
                }
                else
                {
                    // A pillar.
                    for (int i = 0; i < 4; i++)
                    {
                        done[i] = true;
                    }

                    any |= Put(Name(kind, "O", _window), 0, false);
                }
            }

            return any;
        }

        /// <summary>
        /// Inside corners: between two joined arms with open floor in the corner, filled when the wall either arm
        /// joins is panelled on the side facing into the corner.
        /// </summary>
        private bool InsideCorners()
        {
            bool any = false;
            for (int d = 0; d < 4; d++)
            {
                int e = Turn(d, 1);
                if (!Connected(d) || !Connected(e) || DiagonalWall(d))
                {
                    continue;
                }

                WallPanels arm = Neighbour(Dir[d]);
                WallPanelKind kind = arm != null ? arm.Shown(e) : WallPanelKind.None;
                if (kind == WallPanelKind.None)
                {
                    arm = Neighbour(Dir[e]);
                    kind = arm != null ? arm.Shown(d) : WallPanelKind.None;
                }

                if (kind != WallPanelKind.None)
                {
                    any |= Put(Name(kind, "L2", _window), Turn(d, -CornerArm), false);
                }
            }

            return any;
        }

        /// <summary>
        /// The panel styles a dual-grid wall's quarters wear (<see cref="DualGridPanelKey"/>). Corner c's quarter sits
        /// between side c (its north) and the side clockwise of it (its east). An open side wears that side's panel; an
        /// inside corner (both joined, open floor between) continues the faces of the two walls it joins, as
        /// <see cref="InsideCorners"/> does: its north half the east neighbour's, its east half the north neighbour's.
        /// </summary>
        private ushort DualGridKey()
        {
            if (ShownSides == 0 && !AnyInsideCorner())
            {
                return 0;
            }

            ushort key = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                int n = corner, e = Turn(corner, 1);
                WallPanelKind north, east;
                if (Connected(n) && Connected(e))
                {
                    if (DiagonalWall(n))
                    {
                        continue;
                    }

                    WallPanels eastArm = Neighbour(Dir[e]), northArm = Neighbour(Dir[n]);
                    north = eastArm != null ? eastArm.Shown(n) : WallPanelKind.None;
                    east = northArm != null ? northArm.Shown(e) : WallPanelKind.None;
                }
                else
                {
                    north = Connected(n) ? WallPanelKind.None : Shown(n);
                    east = Connected(e) ? WallPanelKind.None : Shown(e);
                }

                key = DualGridPanelKey.With(key, corner, StyleOf(north), StyleOf(east));
            }

            return key;
        }

        /// <summary>Whether a joined neighbour carries panelling into one of this wall's inside corners.</summary>
        private bool AnyInsideCorner()
        {
            for (int d = 0; d < 4; d++)
            {
                if (!Connected(d))
                {
                    continue;
                }

                WallPanels arm = Neighbour(Dir[d]);
                if (arm != null && arm.ShownSides != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Dual-grid walls have one metal look (every shade, split or not) and wood.</summary>
        private static DualGridPanelStyle StyleOf(WallPanelKind kind) => kind switch
        {
            WallPanelKind.None => DualGridPanelStyle.None,
            WallPanelKind.Wood => DualGridPanelStyle.Wood,
            _ => DualGridPanelStyle.Steel,
        };

        private bool IsWindowAt(Vector2Int offset)
        {
            WallPanels other = Neighbour(offset);
            return other != null && other.IsWindow;
        }

        /// <summary>Piece name for a kind and shape (I, I1–I3, L1, L2, C, O). Wood has every shape but no split.</summary>
        private static string Name(WallPanelKind kind, string shape, bool window)
        {
            if (kind == WallPanelKind.Wood)
            {
                string wood = window ? "WoodWindowPanel" : "WoodWallPanel";
                return wood + (window ? (shape == "I" ? "I1" : shape) : (shape.StartsWith("I", System.StringComparison.Ordinal) ? "I" : shape));
            }

            string shade = kind is WallPanelKind.Dark or WallPanelKind.DarkSplit ? "Dark"
                : kind is WallPanelKind.Light or WallPanelKind.LightSplit ? "Light" : string.Empty;
            bool split = kind is WallPanelKind.MetalSplit or WallPanelKind.DarkSplit or WallPanelKind.LightSplit;
            if (window)
            {
                return "WindowPanel" + shade + (shape == "I" ? "I1" : shape);
            }

            if (shape.StartsWith("I", System.StringComparison.Ordinal))
            {
                shape = "I";
            }

            return "WallPanel" + shade + shape + (split ? "b" : "a");
        }

        private bool Put(string meshName, int quarterTurns, bool nudge)
        {
            Mesh mesh = _pieces.Find(meshName);
            if (mesh == null)
            {
                return false;
            }

            Transform holder = Holder();
            GameObject piece = new(meshName);
            piece.layer = gameObject.layer;
            piece.transform.SetParent(holder, false);
            Quaternion rotation = Quaternion.Euler(0f, quarterTurns * 90f, 0f);

            // Two end posts on one tile share their rails: push the second out a hair.
            Vector3 position = transform.position + (nudge ? rotation * new Vector3(-0.002f, 0f, 0f) : Vector3.zero);
            piece.transform.SetPositionAndRotation(position, rotation);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterial = _pieces.Material;
            return true;
        }

        private Transform Holder()
        {
            if (_holder == null)
            {
                // The panels follow classic walls themselves; the wall's mesh squash leaves them alone.
                _holder = new GameObject("Panels").transform;
                _holder.SetParent(transform, false);
                _holder.gameObject.AddComponent<ClassicHeightIgnore>();
                ScaleHolder();
            }

            return _holder;
        }

        /// <summary>Modelled for the classic wall: as is under classic walls, stretched to RE:SS3D's height otherwise.</summary>
        private void ScaleHolder() => _holder.localScale = new Vector3(1f, ClassicWallHeight.Enabled ? 1f : TallStretch, 1f);

        private void OnClassicWallsChanged(bool on)
        {
            if (_holder != null)
            {
                ScaleHolder();
            }
        }

        private void ClearPieces()
        {
            if (_holder == null)
            {
                return;
            }

            for (int i = _holder.childCount - 1; i >= 0; i--)
            {
                // Our own plain pieces (no network state), so they can go at once.
                DestroyImmediate(_holder.GetChild(i).gameObject);
            }
        }

        // ------------------------------------------------------------------ interactions

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new FitInteraction(this, split: false),
            new FitSplitInteraction(this),
            new PryInteraction(this),
        };

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent?.Source?.GetRootSource() as Hand;

        /// <summary>Where the player is working from: the clicked point on the wall, else their hand.</summary>
        private static Vector3 From(InteractionEvent interactionEvent, Hand hand) =>
            interactionEvent.HasPoint ? interactionEvent.Point : hand.InteractionOrigin;

        private static AssemblyWorkVfxKind VfxFor(WallPanelKind kind) =>
            kind == WallPanelKind.Wood ? AssemblyWorkVfxKind.Wood : AssemblyWorkVfxKind.Metal;

        /// <summary>Split panelling: below plain panelling, so a click fits the plain kind and the radial menu offers this.</summary>
        private sealed class FitSplitInteraction : FitInteraction
        {
            public FitSplitInteraction(WallPanels panels)
                : base(panels, split: true)
            {
            }
        }

        /// <summary>Use a floor tile on a bare side of a wall to panel it.</summary>
        private class FitInteraction : DelayedInteraction, IInteraction, IHeldItemInteraction, IToolInteraction
        {
            private readonly WallPanels _panels;
            private readonly bool _split;
            private int _cueId;

            public FitInteraction(WallPanels panels, bool split)
            {
                _panels = panels;
                _split = split;
                Delay = FitSeconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the construction steps (35): a tile on a wall means panelling.</summary>
            public int Priority => _split ? 34 : 36;

            public override InteractionClip Clip => InteractionClip.WallWork;

            public override string GetName(InteractionEvent interactionEvent) => _split ? "Fit split panelling" : "Fit panelling";

            public override InteractionId Id => InteractionId.Of(GetType(), _split ? "WallPanelFitSplit" : "WallPanelFit");

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public override bool CanInteract(InteractionEvent interactionEvent) => Resolve(interactionEvent, out _, out _, out _);

            private bool Resolve(InteractionEvent interactionEvent, out Item tile, out WallPanelKind kind, out int side)
            {
                tile = null;
                kind = WallPanelKind.None;
                side = -1;
                Hand hand = HandOf(interactionEvent);
                if (_panels == null || hand == null || interactionEvent.Source is not Item held || held != hand.ItemInHand
                    || !SubSystems.TryGet(out TileSubSystem tiles) || held.Asset == null)
                {
                    return false;
                }

                kind = KindFor(tiles.GetAsset(held.Asset)?.NameString, _split);
                if (kind == WallPanelKind.None || (_split && kind == WallPanelKind.Wood) || held.StackCount < 1)
                {
                    return false;
                }

                side = _panels.SideToward(From(interactionEvent, hand));
                if (side < 0 || _panels.Get(side) != WallPanelKind.None)
                {
                    return false;
                }

                tile = held;
                return InteractionExtensions.RangeCheck(interactionEvent);
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                bool started = base.Start(interactionEvent, reference);
                if (started && Resolve(interactionEvent, out Item tile, out WallPanelKind kind, out _))
                {
                    _cueId = ConstructionWorkCuePlayer.BeginInteractionCue(interactionEvent, _panels.transform,
                        _panels.IsServerInitialized, ConstructionInput.FloorTile, VfxFor(kind), tile.NetworkObject, FitSeconds);
                }

                return started;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                ConstructionWorkCuePlayer.EndInteractionCue(ref _cueId);
                if (_panels.IsServerInitialized && Resolve(interactionEvent, out Item tile, out WallPanelKind kind, out int side)
                    && tile.TryConsume(1))
                {
                    _panels.ServerSet(_panels.GroupOf(side), kind);
                    ConstructionWorkCuePlayer.PlayInteractionBurst(interactionEvent, _panels.transform, true, VfxFor(kind));
                }
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) =>
                ConstructionWorkCuePlayer.EndInteractionCue(ref _cueId);
        }

        /// <summary>A crowbar on a panelled wall pries a panel off and hands its tile back (<see cref="PrySide"/>).</summary>
        private sealed class PryInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            private readonly WallPanels _panels;
            private int _cueId;

            public PryInteraction(WallPanels panels)
            {
                _panels = panels;
                Delay = PrySeconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the construction steps (35): the panelling comes off before the wall does.</summary>
            public int Priority => 36;

            public override InteractionClip Clip => InteractionClip.WallWork;

            public override string GetName(InteractionEvent interactionEvent) => "Pry off panelling";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public override bool CanInteract(InteractionEvent interactionEvent) => Resolve(interactionEvent, out _, out _);

            private bool Resolve(InteractionEvent interactionEvent, out int side, out Hand hand)
            {
                side = -1;
                hand = HandOf(interactionEvent);
                if (_panels == null || hand == null || interactionEvent.Source is not Item held || held != hand.ItemInHand
                    || !ConstructionTool.Is(held, ConstructionToolKind.Crowbar))
                {
                    return false;
                }

                side = _panels.PrySide(From(interactionEvent, hand));
                return side >= 0 && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                bool started = base.Start(interactionEvent, reference);
                if (started)
                {
                    AssemblyWorkVfxKind vfx = Resolve(interactionEvent, out int side, out _) ? VfxFor(_panels.Get(side)) : AssemblyWorkVfxKind.Metal;
                    _cueId = ConstructionWorkCuePlayer.BeginInteractionCue(interactionEvent, _panels.transform,
                        _panels.IsServerInitialized, ConstructionInput.Crowbar, vfx, null, PrySeconds);
                }

                return started;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                ConstructionWorkCuePlayer.EndInteractionCue(ref _cueId);
                if (!_panels.IsServerInitialized || !Resolve(interactionEvent, out int side, out Hand hand))
                {
                    return;
                }

                WallPanelKind kind = _panels.Get(side);
                List<int> group = _panels.GroupOf(side);
                if (!group.Contains(side))
                {
                    group.Add(side);
                }

                _panels.ServerSet(group, WallPanelKind.None);
                ConstructionWorkCuePlayer.PlayInteractionBurst(interactionEvent, _panels.transform, true, VfxFor(kind));
                ConstructionApply.GiveReturns(TileItemFor(kind), 1, hand,
                    _panels.transform.position + (Vector3.up * 0.8f));
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) =>
                ConstructionWorkCuePlayer.EndInteractionCue(ref _cueId);
        }
    }
}
