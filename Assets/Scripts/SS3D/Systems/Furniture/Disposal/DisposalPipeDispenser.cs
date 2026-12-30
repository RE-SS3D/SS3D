using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The disposal pipe dispenser (/tg/ <c>machinery/pipedispenser/disposal</c>): hands out loose disposal pieces for
    /// free, one a second, and takes back a loose one dragged to it. It needs no power.
    /// </summary>
    public sealed class DisposalPipeDispenser : InteractionTargetNetworkBehaviour
    {
        /// <summary>/tg/ <c>wait = world.time + 1 SECONDS</c>.</summary>
        private const float CooldownSeconds = 1f;

        /// <summary>How far in front of its middle a piece comes out, m.</summary>
        private const float OutDistance = 0.85f;

        private static readonly RadialCategorySegment Pipes = new("disposal_pipes", "Pipes", order: 0);
        private static readonly RadialCategorySegment Junctions = new("disposal_junctions", "Junctions", order: 1);
        private static readonly RadialCategorySegment Machines = new("disposal_machines", "Machines", order: 2);

        /// <summary>/tg/ <c>disposal_pipe_recipes</c>; a junction's or rotator's mirror is its "Flip".</summary>
        internal static readonly (DisposalPiece Piece, string Name, RadialCategorySegment Category)[] Menu =
        {
            (DisposalPiece.Pipe, "Pipe", Pipes),
            (DisposalPiece.BentPipe, "Bent pipe", Pipes),
            (DisposalPiece.Trunk, "Trunk", Pipes),
            (DisposalPiece.Junction, "Junction", Junctions),
            (DisposalPiece.YJunction, "Y-junction", Junctions),
            (DisposalPiece.Sorting, "Sort junction", Junctions),
            (DisposalPiece.Rotator, "Rotator", Junctions),
            (DisposalPiece.Unit, "Disposal unit", Machines),
            (DisposalPiece.Outlet, "Outlet", Machines),
            (DisposalPiece.Chute, "Delivery chute", Machines),
        };

        /// <summary>How far the lever goes down as a piece comes out, m, and how long it takes there and back.</summary>
        private const float LeverDrop = 0.1f;
        private const float LeverSeconds = 0.45f;

        [SerializeField] private Transform _lever;

        private float _readyAt;
        private Vector3 _leverRest;
        private float _pulledAt = float.NegativeInfinity;
        private bool _pulling;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            IInteraction[] interactions = new IInteraction[Menu.Length + 1];
            for (int i = 0; i < Menu.Length; i++)
            {
                interactions[i] = new DispenseInteraction(this, i);
            }

            interactions[Menu.Length] = new PutBackInteraction(this);
            return interactions;
        }

        private void ServerDispense(DisposalPiece piece)
        {
            if (!IsServerInitialized || Time.time < _readyAt)
            {
                return;
            }

            _readyAt = Time.time + CooldownSeconds;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 at = transform.position + (forward * OutDistance);
            float yaw = Tile.TileMaps.FrameOf(DisposalBuilding.CellOf(at).MapId).HeadingToMap(Quaternion.LookRotation(forward).eulerAngles.y);
            int quarter = Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 90f) % 4;
            DisposalConstruct.ServerSpawn(piece, (Tile.Direction)(quarter * 2), at, anchored: false);
            RpcPulled();
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _leverRest = _lever.localPosition;
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcPulled()
        {
            _pulledAt = Time.time;
            _pulling = true;
        }

        private void Update()
        {
            if (!_pulling)
            {
                return;
            }

            float through = (Time.time - _pulledAt) / LeverSeconds;
            _pulling = through < 1f;
            _lever.localPosition = _leverRest + (Vector3.down * (LeverDrop * Mathf.Sin(Mathf.Clamp01(through) * Mathf.PI)));
        }

        /// <summary>The loose piece <paramref name="interactionEvent"/>'s body is dragging.</summary>
        private static bool TryGetDragged(InteractionEvent interactionEvent, out Item item)
        {
            item = null;
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (actor != null && DragRegistry.TryGetTarget(actor, out object held) && held is Item dragged && dragged != null
                && dragged.TryGetComponent(out DisposalConstruct construct) && !construct.Anchored)
            {
                item = dragged;
            }

            return item != null;
        }

        private sealed class DispenseInteraction : IInteraction, IRadialCategoryProvider, IMenuOnlyInteraction
        {
            private readonly DisposalPipeDispenser _dispenser;
            private readonly int _entry;

            public DispenseInteraction(DisposalPipeDispenser dispenser, int entry)
            {
                _dispenser = dispenser;
                _entry = entry;
            }

            public int Priority => 30;

            public string GetName(InteractionEvent interactionEvent) => Menu[_entry].Name;

            public InteractionId Id => InteractionId.Of(GetType(), "Dispense" + Menu[_entry].Piece);

            public Sprite GetIcon(InteractionEvent interactionEvent) => DisposalPieceIcons.Get(Menu[_entry].Piece);

            public bool UsesPreviewIcon => true;

            public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent)
            {
                // A category shows the piece of the first entry that opens it.
                RadialCategorySegment category = Menu[_entry].Category;
                return new[]
                {
                    new RadialCategorySegment(category.Id, category.DisplayName, order: category.Order,
                        preview: DisposalPieceIcons.Get(Menu[_entry].Piece)),
                };
            }

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _dispenser.ServerDispense(Menu[_entry].Piece);
                }

                return false;
            }
        }

        /// <summary>/tg/ drag-and-drop onto the dispenser: the loose piece goes back in.</summary>
        private sealed class PutBackInteraction : IInteraction
        {
            private readonly DisposalPipeDispenser _dispenser;

            public PutBackInteraction(DisposalPipeDispenser dispenser) => _dispenser = dispenser;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => "Put piece back";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _dispenser != null && InteractionExtensions.RangeCheck(interactionEvent)
                && TryGetDragged(interactionEvent, out _);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && TryGetDragged(interactionEvent, out Item item))
                {
                    item.Delete();
                }

                return false;
            }
        }
    }
}
