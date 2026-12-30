using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A loose piece of disposal pipe or machinery (/tg/ <c>structure/disposalconstruct</c>, design disposal.md §3):
    /// dragged where it is wanted, turned, wrenched down to bare plating and welded into the real thing. A broken stub is
    /// one too, which only a welder removes.
    /// </summary>
    public sealed class DisposalConstruct : InteractionTargetNetworkBehaviour, IExamineNameProvider, IPersistentSetup
    {
        /// <summary>The item it is spawned as.</summary>
        public const string ItemName = "DisposalConstruct";

        /// <summary>/tg/ <c>use_tool(src, user, 8)</c>.</summary>
        public const float WeldSeconds = 0.8f;

        /// <summary>/tg/ cuts a pipe, broken or not, in 3 seconds.</summary>
        public const float SliceSeconds = 3f;

        [SerializeField] private Look[] _looks;

        [SerializeField] private MeshFilter[] _slots;

        [SerializeField] private BoxCollider _box;

        /// <summary>On a child in a layer that stops bodies, as an item's own doesn't; off until it stands solid.</summary>
        [SerializeField] private BoxCollider _blocker;

        private readonly SyncVar<byte> _piece = new();
        private readonly SyncVar<byte> _facing = new();
        private readonly SyncVar<bool> _solid = new();
        private Item _body;

        /// <summary>A loaded piece that was wrenched down is bolted again once it is on the network.</summary>
        private bool _anchorOnStart;

        public DisposalPiece Piece => (DisposalPiece)_piece.Value;

        public Direction Facing => (Direction)_facing.Value;

        public bool Anchored => Body.Anchored;

        private Item Body => _body != null ? _body : _body = GetComponent<Item>();

        /// <summary>
        /// Server: a construct of <paramref name="piece"/> at <paramref name="position"/> in the world, facing
        /// <paramref name="facing"/> of the map there; wrenched down when anchored.
        /// </summary>
        public static DisposalConstruct ServerSpawn(DisposalPiece piece, Direction facing, Vector3 position, bool anchored)
        {
            Item spawned = ConstructionDrops.SpawnDropped(ItemName, position, TileHelper.GetRotationAngle(facing),
                snapToSurface: false);
            if (spawned == null || !spawned.TryGetComponent(out DisposalConstruct construct))
            {
                return null;
            }

            construct._piece.Value = (byte)piece;
            construct.ServerFace(facing);
            construct.Show();
            if (anchored)
            {
                construct.ServerAnchorAt(DisposalBuilding.CellOf(position));
            }
            else
            {
                spawned.transform.position = new Vector3(position.x, construct.RestHeight(), position.z);
            }

            return construct;
        }

        /// <summary>
        /// Server: whether a unit, outlet or chute, loose or wrenched down, is already on <paramref name="cell"/>
        /// (/tg/ <c>can_place</c>).
        /// </summary>
        internal static bool HasMachine(TileCoord cell)
        {
            Vector3 centre = DisposalBuilding.World(cell) + (Vector3.up * 0.25f);
            foreach (Collider found in Physics.OverlapBox(centre, new Vector3(0.45f, 0.5f, 0.45f), Turned(cell, Direction.North)))
            {
                DisposalConstruct other = found.GetComponentInParent<DisposalConstruct>();
                if (other != null && DisposalPieces.IsMachine(other.Piece)
                    && DisposalBuilding.CellOf(other.transform.position) == cell)
                {
                    return true;
                }
            }

            return false;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _piece.OnChange += HandlePieceChanged;
            _solid.OnChange += HandleSolidChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (_anchorOnStart)
            {
                _anchorOnStart = false;
                ServerAnchorAt(DisposalBuilding.CellOf(transform.position));
            }
            else
            {
                // An item spawns kinematic until something moves it, and a drag refuses a kinematic one.
                Body.ServerLaunch(Vector3.zero, Vector3.zero);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (Piece == DisposalPiece.Broken)
            {
                return new IInteraction[] { Weld() };
            }

            var interactions = new List<IInteraction>
            {
                new WrenchInteraction(this),
                Weld(),
                new TurnInteraction(this, flip: false),
                new TurnInteraction(this, flip: true),
            };
            if (Piece is DisposalPiece.Unit or DisposalPiece.Chute)
            {
                interactions.Add(new NotWeldedInteraction(this));
            }

            return interactions.ToArray();
        }

        string IExamineNameProvider.ExamineName(string name) => DisposalPieces.Title(Piece);

        string IPersistentSetup.SetupKey => "disposal.construct";

        string IPersistentSetup.CaptureSetup() => JsonUtility.ToJson(
            new ConstructSetup { piece = _piece.Value, facing = _facing.Value, anchored = Anchored });

        void IPersistentSetup.RestoreSetup(string json)
        {
            ConstructSetup setup = string.IsNullOrEmpty(json) ? new ConstructSetup() : JsonUtility.FromJson<ConstructSetup>(json);
            _piece.Value = (byte)setup.piece;
            ServerFace((Direction)setup.facing);
            Show();
            // A stub is fixed where it lies, whatever an older save says.
            if (!setup.anchored && Piece != DisposalPiece.Broken)
            {
                return;
            }

            if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                ServerAnchorAt(DisposalBuilding.CellOf(transform.position));
            }
            else
            {
                _anchorOnStart = true;
            }
        }

        private void HandlePieceChanged(byte previous, byte next, bool asServer) => Show();

        private void HandleSolidChanged(bool previous, bool next, bool asServer) => ShowSolid();

        private void ShowSolid()
        {
            if (_blocker != null)
            {
                _blocker.gameObject.SetActive(_solid.Value);
            }
        }

        /// <summary>A bare copy of a piece's meshes, for its picture in a menu. The caller destroys it.</summary>
        public GameObject BuildModel(DisposalPiece piece)
        {
            int index = (int)piece;
            if (_looks == null || index >= _looks.Length || _looks[index].parts == null)
            {
                return null;
            }

            GameObject model = new($"{piece} picture");
            foreach (Part part in _looks[index].parts)
            {
                GameObject child = new("Part", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(model.transform, false);
                child.transform.localPosition = part.position;
                child.transform.localRotation = part.rotation;
                child.transform.localScale = part.scale;
                child.GetComponent<MeshFilter>().sharedMesh = part.mesh;
                child.GetComponent<MeshRenderer>().sharedMaterials = part.materials;
            }

            return model;
        }

        /// <summary>How far <see cref="BuildModel"/>'s picture of <paramref name="piece"/> is lifted to stand on the floor.</summary>
        public float RestHeightOf(DisposalPiece piece)
        {
            int index = (int)piece;
            return _looks != null && index < _looks.Length ? (_looks[index].size.y * 0.5f) - _looks[index].centre.y : 0f;
        }

        /// <summary>How far above its root the middle of <see cref="BuildModel"/>'s picture of <paramref name="piece"/> is.</summary>
        public float CentreHeightOf(DisposalPiece piece)
        {
            int index = (int)piece;
            return _looks != null && index < _looks.Length ? _looks[index].centre.y : 0f;
        }

        /// <summary>The name, meshes and collider of the piece it is.</summary>
        private void Show()
        {
            Body.Rename(DisposalPieces.Title(Piece));
            int index = (int)Piece;
            if (_looks == null || _slots == null || index >= _looks.Length)
            {
                return;
            }

            Look look = _looks[index];
            for (int i = 0; i < _slots.Length; i++)
            {
                bool used = look.parts != null && i < look.parts.Length;
                _slots[i].sharedMesh = used ? look.parts[i].mesh : null;
                if (!used)
                {
                    continue;
                }

                Transform slot = _slots[i].transform;
                slot.localPosition = look.parts[i].position;
                slot.localRotation = look.parts[i].rotation;
                slot.localScale = look.parts[i].scale;
                _slots[i].GetComponent<MeshRenderer>().sharedMaterials = look.parts[i].materials;
            }

            if (_box != null)
            {
                _box.center = look.centre;
                _box.size = look.size;
            }

            if (_blocker != null)
            {
                _blocker.center = look.centre;
                _blocker.size = look.size;
            }

            ShowSolid();
        }

        /// <summary>The height at which its collider stands on the floor.</summary>
        private float RestHeight() => _box != null ? (_box.size.y * 0.5f) - _box.center.y : 0f;

        private void ServerFace(Direction facing)
        {
            _facing.Value = (byte)facing;
            transform.rotation = Turned(DisposalBuilding.CellOf(transform.position), facing);
        }

        /// <summary>How something facing <paramref name="facing"/> of <paramref name="cell"/>'s map is turned in the world.</summary>
        private static Quaternion Turned(TileCoord cell, Direction facing) =>
            TileMaps.FrameOf(cell.MapId).ToWorld(Quaternion.Euler(0f, TileHelper.GetRotationAngle(facing), 0f));

        private void ServerAnchorAt(TileCoord cell)
        {
            // A pipe or a stub goes where a laid pipe is, under the floor (/tg/ <c>undertile</c>); a machine stands on it.
            // Their meshes are drawn that far down, so only a loose piece is lifted onto the floor.
            bool underfloor = DisposalPieces.IsPipe(Piece) || Piece == DisposalPiece.Broken;
            Vector3 at = DisposalBuilding.World(cell);
            transform.SetPositionAndRotation(new Vector3(at.x, underfloor ? 0f : RestHeight(), at.z),
                Turned(cell, Facing));
            Body.ServerSetHold(ItemHolds.Bolted, true);
            _solid.Value = DisposalPieces.IsMachine(Piece);
        }

        /// <summary>Server: wrenches it down where it lies, or back up.</summary>
        internal void ServerWrench(InteractionEvent interactionEvent)
        {
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (Anchored)
            {
                // Back on top of the floor before anything lets it move.
                Vector3 at = transform.position;
                transform.position = new Vector3(at.x, RestHeight(), at.z);
                Body.ServerSetHold(ItemHolds.Bolted, false);
                _solid.Value = false;
                ConstructionToolAudio.ServerPlayWrench(transform.position);
                DisposalBuilding.Tell(ActionMessageKeys.DisposalDetached, actor, Piece);
                return;
            }

            TileCoord cell = DisposalBuilding.CellOf(transform.position);
            string obstacle = DisposalBuilding.Obstacle(Piece, cell);

            // /tg/: a crowbar in the other hand lifts the floor tile on the way.
            if (obstacle == null && DisposalBuilding.IsFloored(cell)
                && (!HoldsCrowbar(interactionEvent) || !DisposalBuilding.TryPopFloor(cell)))
            {
                obstacle = ActionMessageKeys.DisposalRemovePlating;
            }

            if (obstacle != null)
            {
                DisposalBuilding.Warn(obstacle, actor, Piece);
                return;
            }

            ClearStubs(cell);
            ServerAnchorAt(cell);
            ConstructionToolAudio.ServerPlayWrench(transform.position);
            DisposalBuilding.Tell(ActionMessageKeys.DisposalAttached, actor, Piece);
        }

        private void ServerWeld(InteractionEvent interactionEvent)
        {
            if (Piece == DisposalPiece.Broken)
            {
                Body.Delete();
                return;
            }

            if (!Anchored)
            {
                return;
            }

            NetworkObject actor = DisposalActor.Of(interactionEvent);
            TileCoord cell = DisposalBuilding.CellOf(transform.position);
            string obstacle = DisposalBuilding.Obstacle(Piece, cell);
            if (obstacle != null)
            {
                DisposalBuilding.Warn(obstacle, actor, Piece);
                return;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.GetAsset(DisposalPieces.TileName(Piece)) is not TileObjectSo tile)
            {
                return;
            }

            PlaceResult result = tiles.Construction.On(cell.MapId).TryPlaceTile(tile, cell.Centre, Facing,
                replaceExisting: false, skipBuildCheck: true);
            if (!result.Success)
            {
                return;
            }

            if (Piece is DisposalPiece.Pipe or DisposalPiece.BentPipe
                && result.Instance.TryGetComponent(out DisposalPipeAdjacencyConnector pipe))
            {
                pipe.ServerLay(DisposalPieces.Ends(Piece, Facing));
            }
            else if (result.Instance.TryGetComponent(out DisposalUnit unit))
            {
                unit.ServerBuilt();
            }

            DisposalBuilding.Tell(ActionMessageKeys.DisposalWelded, actor);
            Body.Delete();
        }

        /// <summary>A welder slices a stub away, or welds an attached piece down.</summary>
        private DisposalSliceInteraction Weld()
        {
            bool stub = Piece == DisposalPiece.Broken;
            return new DisposalSliceInteraction(this, stub ? SliceSeconds : WeldSeconds, _ => true, ServerWeld, MayWeld,
                stub ? "Slice away" : "Weld in place");
        }

        /// <summary>Everything that would stop the weld is said now, not after the welder has run its time.</summary>
        private bool MayWeld(InteractionEvent interactionEvent)
        {
            string obstacle = Piece == DisposalPiece.Broken ? null
                : !Anchored ? ActionMessageKeys.DisposalAttachFirst
                : DisposalBuilding.Obstacle(Piece, DisposalBuilding.CellOf(transform.position));
            if (obstacle == null)
            {
                return true;
            }

            DisposalBuilding.Warn(obstacle, DisposalActor.Of(interactionEvent), Piece);
            return false;
        }

        private void ServerTurn(bool flip)
        {
            if (Anchored || Piece == DisposalPiece.Broken)
            {
                return;
            }

            (DisposalPiece piece, Direction facing) = DisposalPieces.Turned(Piece, Facing, flip);
            if (piece == Piece)
            {
                ServerFace(facing);
                return;
            }

            _piece.Value = (byte)piece;
            Show();
        }

        /// <summary>/tg/: a pipe attached over a broken stub takes its place.</summary>
        private void ClearStubs(TileCoord cell)
        {
            if (!DisposalPieces.IsPipe(Piece))
            {
                return;
            }

            // A stub lies under the floor.
            Vector3 centre = DisposalBuilding.World(cell) + (Vector3.down * 0.25f);
            foreach (Collider found in Physics.OverlapBox(centre, new Vector3(0.45f, 0.75f, 0.45f), Turned(cell, Direction.North)))
            {
                DisposalConstruct stub = found.GetComponentInParent<DisposalConstruct>();
                if (stub != null && stub != this && stub.Piece == DisposalPiece.Broken)
                {
                    stub.Body.Delete();
                }
            }
        }

        private static bool HoldsCrowbar(InteractionEvent interactionEvent)
        {
            Hand acting = HeldItems.GetActingHand(interactionEvent);
            if (acting == null || acting.HandsController == null)
            {
                return false;
            }

            foreach (Hand hand in acting.HandsController.PlayerHands)
            {
                if (hand != null && hand != acting && ConstructionTool.Is(hand.ItemInHand, ConstructionToolKind.Crowbar))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>One mesh of a piece's look, placed under the item.</summary>
        [Serializable]
        private sealed class ConstructSetup
        {
            public int piece;

            public int facing;

            public bool anchored;
        }

        [Serializable]
        public struct Part
        {
            public Mesh mesh;
            public Material[] materials;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        /// <summary>How one piece looks while loose, and the box around it.</summary>
        [Serializable]
        public struct Look
        {
            public Part[] parts;
            public Vector3 centre;
            public Vector3 size;
        }

        /// <summary>
        /// What a click with something in hand gets on a unit or chute that is wrenched down but not welded: it looks like
        /// the finished one, so it says why nothing goes in.
        /// </summary>
        private sealed class NotWeldedInteraction : IInteraction
        {
            private readonly DisposalConstruct _construct;

            public NotWeldedInteraction(DisposalConstruct construct) => _construct = construct;

            /// <remarks>Above dropping (5), below the tools.</remarks>
            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => "Dispose";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            // Tools and building materials are left alone: a floor tile still goes down over the piece.
            public bool CanInteract(InteractionEvent interactionEvent)
            {
                if (_construct == null || !_construct.Anchored || !InteractionExtensions.RangeCheck(interactionEvent))
                {
                    return false;
                }

                Item held = HeldItems.GetHeldItem(interactionEvent);
                return held != null && !ConstructionInputs.TryGet(held, out _);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    DisposalBuilding.Warn(ActionMessageKeys.DisposalNotWelded, DisposalActor.Of(interactionEvent));
                }

                return false;
            }
        }

        private sealed class WrenchInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly DisposalConstruct _construct;

            public WrenchInteraction(DisposalConstruct construct) => _construct = construct;

            public int Priority => 45;

            public string GetName(InteractionEvent interactionEvent) =>
                _construct.Anchored ? "Detach from floor" : "Attach to floor";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _construct != null
                && HeldItems.Holds(interactionEvent, Items.Wrench)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _construct.ServerWrench(interactionEvent);
                }

                return false;
            }
        }

        /// <summary>/tg/ <c>simple_rotation</c>: a loose piece turns a quarter, or flips to its mirror.</summary>
        private sealed class TurnInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly DisposalConstruct _construct;
            private readonly bool _flip;

            public TurnInteraction(DisposalConstruct construct, bool flip)
            {
                _construct = construct;
                _flip = flip;
            }

            public int Priority => 1;

            public string GetName(InteractionEvent interactionEvent) => _flip ? "Flip" : "Rotate";

            public InteractionId Id => InteractionId.Of(GetType(), _flip ? "Flip" : "Rotate");

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Configure);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _construct != null && !_construct.Anchored && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _construct.ServerTurn(_flip);
                }

                return false;
            }
        }
    }
}
