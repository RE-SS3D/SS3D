using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.TileMapCreator;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The rapid pipe dispenser (/tg/ <c>item/pipe_dispenser</c>, its disposal category; design disposal.md §3): set to a
    /// piece and a way round from its menu, it lays that piece on a clicked tile, wrenched down already unless wrench
    /// mode is switched off there (/tg/ <c>WRENCH_MODE</c>), and takes loose pieces and broken stubs apart. Held aimed (<see cref="IAimedTool"/>) it is raised like a pistol and shows a ghost
    /// of the piece on the tile pointed at, blue where it would go down and red with the reason where it wouldn't. Welding is still the welder's.
    /// /tg/'s atmospherics and transit tube categories have nothing to build here.
    /// </summary>
    public sealed class RapidPipeDispenser : InteractionTargetNetworkBehaviour, IInteractionSourceExtension,
        IExamineContentProvider, IAimedTool
    {
        /// <summary>/tg/ <c>disposal_build_speed</c>.</summary>
        private const float BuildSeconds = 0.5f;

        private readonly SyncVar<byte> _piece = new((byte)DisposalPiece.Pipe);
        private readonly SyncVar<byte> _facing = new((byte)Direction.North);
        private readonly SyncVar<bool> _wrenches = new(true);

        // The owner's aim.
        private readonly ConstructionGhostPresenter _ghost = new();
        private bool _aimed;

        // What the ghost last said about the tile it is over: the checks overlap boxes and query tiles, so they are asked
        // when the aim moves to another tile or the piece changes, and a few times a second while it holds still.
        private const float AimRefreshSeconds = 0.25f;
        private Vector2Int _aimCell;
        private DisposalPiece _aimPiece;
        private bool _aimWrenches;
        private float _aimAt = float.NegativeInfinity;
        private string _aimProblem;
        private string _aimText;

        public DisposalPiece Piece => (DisposalPiece)_piece.Value;

        public Direction Facing => (Direction)_facing.Value;

        /// <summary>Wrench mode: a piece it lays is wrenched down too, or else left loose.</summary>
        public bool Wrenches => _wrenches.Value;

        private string Setting => DisposalPieces.Name(Piece) + ", facing " + Facing.ToString().ToLowerInvariant()
            + (Wrenches ? string.Empty : ", left loose");

        /// <summary>Its menu in hand: the pieces, as the pipe dispenser lists them, then Rotate, Flip and wrench mode.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            var menu = DisposalPipeDispenser.Menu;
            IInteraction[] interactions = new IInteraction[menu.Length + 3];
            for (int i = 0; i < menu.Length; i++)
            {
                interactions[i] = new ChooseInteraction(this, i);
            }

            interactions[menu.Length] = new TurnInteraction(this, flip: false);
            interactions[menu.Length + 1] = new TurnInteraction(this, flip: true);
            interactions[menu.Length + 2] = new WrenchModeInteraction(this);
            return interactions;
        }

        // The model's open ring, its head, is at -Z; the angled piece at +Z is the pistol grip.
        Pose IAimedTool.MuzzleInItem => new(new Vector3(0f, 0.045f, -0.22f), Quaternion.Euler(0f, 180f, 0f));

        void IAimedTool.SetAimed(bool aimed)
        {
            _aimed = aimed;
            if (!aimed)
            {
                _ghost.Hide();
            }
        }

        void IAimedTool.ServerTurn(bool flip)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            (DisposalPiece piece, Direction facing) = DisposalPieces.Turned(Piece, Facing, flip);
            _piece.Value = (byte)piece;
            _facing.Value = (byte)facing;
        }

        private void Update()
        {
            if (_aimed)
            {
                ShowAim();
            }
        }

        protected override void OnDisabled()
        {
            _ghost.Hide();
            base.OnDisabled();
        }

        /// <summary>Owner: the ghost on the tile a click would lay on.</summary>
        private void ShowAim()
        {
            InteractionController controller = InteractionController.Local;
            Hands hands = controller != null ? controller.GetComponent<Hands>() : null;
            Hand hand = hands != null ? hands.SelectedHand : null;
            SelectionSubSystem selection = SubSystems.GetOrNull<SelectionSubSystem>();
            var hovered = selection != null ? selection.GetCurrentSelectable() : null;
            if (hand == null || !TryGetComponent(out Item item) || hand.ItemInHand != item
                || controller.CurrentIntent != IntentType.Help || InputInterface.IsPointerOverInterface()
                || hovered == null || !TryGetCell(hovered.gameObject, out Vector2Int cell)
                || !DisposalPieceIcons.TryGetPrefab(out DisposalConstruct prefab))
            {
                _ghost.Hide();
                return;
            }

            Vector3 spot = DisposalBuilding.World(cell);

            if (cell != _aimCell || Piece != _aimPiece || Wrenches != _aimWrenches
                || Time.unscaledTime - _aimAt >= AimRefreshSeconds)
            {
                _aimProblem = Problem(hands, hand, cell);
                var keys = SubSystems.GetOrNull<InputSubSystem>();
                string key = keys != null ? keys.Inputs.Hotkeys.ThrowMode.GetBindingDisplayString() : "R";
                _aimText = _aimProblem ?? ExamineText.Get(DisposalExamineKeys.AimHint, DisposalExamineKeys.AimHintFallback,
                    DisposalPieces.Title(Piece), key);
                _aimCell = cell;
                _aimPiece = Piece;
                _aimWrenches = Wrenches;
                _aimAt = Time.unscaledTime;
            }
            var cameras = SubSystems.GetOrNull<CameraSubSystem>();
            var player = cameras != null ? cameras.PlayerCamera : null;
            Camera camera = player != null ? player.GetComponent<Camera>() : Camera.main;

            DisposalPiece piece = Piece;

            // A wrenched pipe ends up a metre under what is pointed at, which the slanted camera shows as another tile: its
            // ghost is centred at floor height instead, over the tile under the cursor. A machine or a loose piece stands
            // where it will.
            bool buried = Wrenches && DisposalPieces.IsPipe(piece);
            float height = buried ? -prefab.CentreHeightOf(piece) - ConstructionHologram.Lift : prefab.RestHeightOf(piece);
            Vector3 position = spot + (Vector3.up * height);
            _ghost.ShowModel(piece, () => prefab.BuildModel(piece), position, Facing, buried ? spot : position, _aimText,
                _aimProblem == null, camera);
        }

        /// <summary>Why the piece would not go down on <paramref name="cell"/>, in the server's words; null where it would.</summary>
        private string Problem(Hands hands, Hand hand, Vector2Int cell)
        {
            if (!ConstructionCellRules.InReach(hand.ReachOrigin, DisposalBuilding.World(cell),
                    hand.GetInteractionRange().Horizontal))
            {
                return ExamineText.Get(DisposalExamineKeys.OutOfReach, DisposalExamineKeys.OutOfReachFallback);
            }

            string key = DisposalPieces.IsMachine(Piece) && DisposalConstruct.HasMachine(cell)
                ? ActionMessageKeys.DisposalNoRoom
                : null;

            // Only a piece that is to be wrenched down minds what is under and around it.
            if (key == null && Wrenches)
            {
                key = DisposalBuilding.Obstacle(Piece, cell);
                if (key == null && DisposalBuilding.IsFloored(cell) && !HoldsSpareCrowbar(hands, hand))
                {
                    key = ActionMessageKeys.DisposalRemovePlating;
                }
            }

            return key == null ? null : ExamineText.Get(key, ActionMessageKeys.EnglishFor(key), DisposalPieces.Name(Piece));
        }

        private static bool HoldsSpareCrowbar(Hands hands, Hand acting)
        {
            foreach (Hand other in hands.PlayerHands)
            {
                if (other != null && other != acting && ConstructionTool.Is(other.ItemInHand, ConstructionToolKind.Crowbar))
                {
                    return true;
                }
            }

            return false;
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            bool offeredTile = false;
            foreach (IInteractionTarget target in targets)
            {
                IInteraction interaction = null;
                if (target is DisposalConstruct construct)
                {
                    interaction = new ScrapInteraction(this, construct);
                }
                else if (!offeredTile && TryGetCell(target, out Vector2Int cell))
                {
                    offeredTile = true;
                    interaction = new LayInteraction(this, cell);

                    // The piece picker is in the floor's menu too, so it needn't be opened on the dispenser itself.
                    foreach (IInteraction choice in CreateTargetInteractions(context))
                    {
                        if (choice.CanInteract(context.WithTarget(target)))
                        {
                            interactions.Add(new InteractionEntry(target, choice));
                        }
                    }
                }

                if (interaction != null && interaction.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, interaction));
                }
            }
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections?.Add(new ExamineSection(
                ExamineText.Get(DisposalExamineKeys.DispenserSet, DisposalExamineKeys.DispenserSetFallback, Setting),
                ExamineBand.Close));

        /// <summary>The cell of a floor, bare plating or laid pipe: what a piece can be put on.</summary>
        private static bool TryGetCell(IInteractionTarget target, out Vector2Int cell) =>
            TryGetCell(target?.GetGameObject(), out cell);

        private static bool TryGetCell(GameObject gameObject, out Vector2Int cell)
        {
            cell = default;
            PlacedTileObject placed = gameObject != null ? gameObject.GetComponentInParent<PlacedTileObject>() : null;
            if (placed == null
                || !(placed.Layer is TileLayer.Plenum or TileLayer.Disposal
                    || (placed.Layer == TileLayer.Turf && placed.tileObjectSO.genericType == TileObjectGenericType.Floor)))
            {
                return false;
            }

            cell = DisposalBuilding.CellOf(placed.transform.position);
            return true;
        }

        private bool HeldBy(InteractionEvent interactionEvent) =>
            TryGetComponent(out Item item) && HeldItems.IsItemInActorHands(interactionEvent.Source, item);

        /// <summary>
        /// Server: the piece, in wrench mode wrenched down as the wrench would; what stops that leaves it loose and is said.
        /// </summary>
        private void ServerLay(InteractionEvent interactionEvent, Vector2Int cell)
        {
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (DisposalPieces.IsMachine(Piece) && DisposalConstruct.HasMachine(cell))
            {
                DisposalBuilding.Warn(ActionMessageKeys.DisposalNoRoom, actor);
                return;
            }

            DisposalConstruct construct = DisposalConstruct.ServerSpawn(Piece, Facing, DisposalBuilding.World(cell), anchored: false);
            if (construct == null)
            {
                return;
            }

            DisposalEffects.Play(DisposalAudioTrackIds.Dispense, DisposalBuilding.World(cell));
            if (Wrenches)
            {
                construct.ServerWrench(interactionEvent);
            }
        }

        private void ServerChoose(DisposalPiece piece, Direction facing, NetworkObject actor)
        {
            _piece.Value = (byte)piece;
            _facing.Value = (byte)facing;
            TellSetting(actor);
        }

        private void TellSetting(NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(ActionMessageKeys.DisposalDispenserSet, actor, Setting);
            }
        }

        private sealed class ChooseInteraction : IInteraction, IRadialCategoryProvider, IMenuOnlyInteraction
        {
            private readonly RapidPipeDispenser _dispenser;
            private readonly int _entry;

            public ChooseInteraction(RapidPipeDispenser dispenser, int entry)
            {
                _dispenser = dispenser;
                _entry = entry;
            }

            private DisposalPiece Entry => DisposalPipeDispenser.Menu[_entry].Piece;

            public int Priority => 30;

            public string GetName(InteractionEvent interactionEvent) => DisposalPipeDispenser.Menu[_entry].Name;

            public string GetGenericName() => "Set" + Entry;

            public Sprite GetIcon(InteractionEvent interactionEvent) => DisposalPieceIcons.Get(Entry);

            public bool UsesPreviewIcon => true;

            public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent)
            {
                RadialCategorySegment category = DisposalPipeDispenser.Menu[_entry].Category;
                return new[]
                {
                    new RadialCategorySegment(category.Id, category.DisplayName, order: category.Order,
                        preview: DisposalPieceIcons.Get(Entry)),
                };
            }

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && _dispenser.HeldBy(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _dispenser.ServerChoose(Entry, _dispenser.Facing, DisposalActor.Of(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>The piece it will lay turns a quarter, or flips to its mirror, as a loose one does.</summary>
        private sealed class TurnInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly RapidPipeDispenser _dispenser;
            private readonly bool _flip;

            public TurnInteraction(RapidPipeDispenser dispenser, bool flip)
            {
                _dispenser = dispenser;
                _flip = flip;
            }

            public int Priority => 1;

            public string GetName(InteractionEvent interactionEvent) => _flip ? "Flip" : "Rotate";

            public string GetGenericName() => _flip ? "FlipDispenser" : "RotateDispenser";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Configure;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && _dispenser.HeldBy(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent))
                {
                    return false;
                }

                (DisposalPiece piece, Direction facing) = DisposalPieces.Turned(_dispenser.Piece, _dispenser.Facing, _flip);
                _dispenser.ServerChoose(piece, facing, DisposalActor.Of(interactionEvent));
                return false;
            }
        }

        /// <summary>/tg/ wrench mode, on until switched off.</summary>
        private sealed class WrenchModeInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly RapidPipeDispenser _dispenser;

            public WrenchModeInteraction(RapidPipeDispenser dispenser) => _dispenser = dispenser;

            public int Priority => 1;

            public string GetName(InteractionEvent interactionEvent) =>
                _dispenser.Wrenches ? "Turn wrench mode off" : "Turn wrench mode on";

            public string GetGenericName() => "WrenchModeDispenser";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Configure;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && _dispenser.HeldBy(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _dispenser._wrenches.Value = !_dispenser.Wrenches;
                    _dispenser.TellSetting(DisposalActor.Of(interactionEvent));
                }

                return false;
            }
        }

        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class LayInteraction : DelayedInteraction, IInteraction
        {
            private readonly RapidPipeDispenser _dispenser;
            private readonly Vector2Int _cell;

            public LayInteraction(RapidPipeDispenser dispenser, Vector2Int cell)
            {
                _dispenser = dispenser;
                _cell = cell;
                Delay = BuildSeconds;
            }

            /// <remarks>Above dropping it (5).</remarks>
            public int Priority => 30;

            public override string GetName(InteractionEvent interactionEvent) => "Lay " + DisposalPieces.Name(_dispenser.Piece);

            public override string GetGenericName() => "LayDisposal";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => DisposalPieceIcons.Get(_dispenser.Piece);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && InteractionExtensions.RangeCheck(interactionEvent);

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _dispenser.ServerLay(interactionEvent, _cell);
                }
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => ReleaseCancelHooks();
        }

        /// <summary>/tg/ destroy mode: a loose piece or a broken stub is taken back into the dispenser.</summary>
        private sealed class ScrapInteraction : IInteraction
        {
            private readonly RapidPipeDispenser _dispenser;
            private readonly DisposalConstruct _construct;

            public ScrapInteraction(RapidPipeDispenser dispenser, DisposalConstruct construct)
            {
                _dispenser = dispenser;
                _construct = construct;
            }

            /// <remarks>Above the unwelded machine's "not welded" answer (40), which any held item gets.</remarks>
            public int Priority => 46;

            public string GetName(InteractionEvent interactionEvent) => "Scrap piece";

            public string GetGenericName() => "ScrapDisposal";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && _construct != null && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _construct.TryGetComponent(out Item item))
                {
                    DisposalEffects.Play(DisposalAudioTrackIds.Dispense, _construct.transform.position);
                    item.Delete();
                }

                return false;
            }
        }
    }
}
