using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// /tg/ <c>storage/bag/trash</c> (cleaning.md §5): clicking an item with the bag in hand gathers it and, by default,
    /// everything else on its tile. Its shape follows how much it holds. Used on a disposal unit it empties into it and
    /// stays in the hand.
    /// </summary>
    public sealed class TrashBag : InteractionTargetNetworkBehaviour, IInteractionSourceExtension
    {
        /// <summary>/tg/ <c>collection_mode</c>, in the order its toggle cycles.</summary>
        public enum Gather : byte
        {
            Everything = 0,
            SameKind = 1,
            One = 2,
        }

        /// <summary>/tg/ <c>do_after</c> before a tile's worth goes in.</summary>
        private const float GatherSeconds = 1f;

        [RoundScoped]
        private static readonly Collider[] Nearby = new Collider[128];

        [SerializeField] private AttachedContainer _contents;

        [SerializeField]
        [Tooltip("The bag's shape: empty, holding some, more than ten things, twenty or more.")]
        private Mesh[] _fillMeshes;

        private readonly SyncVar<byte> _fill = new();
        private readonly SyncVar<byte> _gather = new();

        public AttachedContainer Contents => _contents != null ? _contents : _contents = GetComponentInChildren<AttachedContainer>();

        public Gather Mode => (Gather)_gather.Value;

        /// <summary>/tg/ <c>update_icon_state</c>: which shape a bag holding <paramref name="count"/> things has.</summary>
        public static int FillOf(int count) => count >= 20 ? 3 : count > 10 ? 2 : count > 0 ? 1 : 0;

        protected override void OnAwake()
        {
            base.OnAwake();
            _fill.OnChange += HandleFillChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Contents.OnContentsChanged += HandleContentsChanged;
            _fill.Value = (byte)FillOf(Contents.ItemCount);
            Show(_fill.Value);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (Contents != null)
            {
                Contents.OnContentsChanged -= HandleContentsChanged;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show(_fill.Value);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new ModeInteraction(this) };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            CollectInteraction collect = new(this);
            foreach (IInteractionTarget target in targets)
            {
                if (target is Item && collect.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, collect));
                }
            }
        }

        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType change) =>
            _fill.Value = (byte)FillOf(container.ItemCount);

        private void HandleFillChanged(byte previous, byte next, bool asServer) => Show(next);

        /// <summary>The mesh and the box around it follow the fill; the knot, and so the grip, stays where it was.</summary>
        private void Show(byte fill)
        {
            if (_fillMeshes == null || fill >= _fillMeshes.Length || !TryGetComponent(out MeshFilter filter))
            {
                return;
            }

            Mesh mesh = _fillMeshes[fill];
            filter.sharedMesh = mesh;
            if (TryGetComponent(out BoxCollider box))
            {
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
            }
        }

        /// <summary>/tg/ <c>on_preattack</c>: a loose item that isn't itself storage.</summary>
        private bool CanGather(Item item, InteractionEvent interactionEvent) =>
            item != null && item.gameObject != gameObject && item.Container == null
            && !item.GetComponentsInChildren<AttachedContainer>(true).Any(container => container.HasUi)
            && TryGetComponent(out Item bag) && HeldItems.IsItemInActorHands(interactionEvent.Source, bag)
            && InteractionExtensions.RangeCheck(interactionEvent);

        private void ServerGather(Item clicked, NetworkObject actor)
        {
            bool stored = false;
            foreach (Item item in ServerGathered(clicked))
            {
                stored |= Contents.CanContainItem(item) && Contents.AddItem(item);
            }

            if (stored)
            {
                StorageAudio.ServerPlayRustle(null, Contents);
            }

            Tell(stored ? ActionMessageKeys.TrashBagGathered : ActionMessageKeys.TrashBagNoRoom, actor);
        }

        /// <summary>What goes in for a click on <paramref name="clicked"/>, itself first.</summary>
        private List<Item> ServerGathered(Item clicked)
        {
            List<Item> gathered = new() { clicked };
            if (Mode == Gather.One)
            {
                return gathered;
            }

            Vector3 at = clicked.transform.position;
            Vector2Int tile = new(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.z));
            int count = Physics.OverlapBoxNonAlloc(new Vector3(tile.x, at.y, tile.y), new Vector3(0.5f, 1f, 0.5f), Nearby,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Item item = Nearby[i].GetComponentInParent<Item>();
                if (item == null || gathered.Contains(item) || item.gameObject == gameObject || item.Container != null)
                {
                    continue;
                }

                Vector3 position = item.transform.position;
                bool onTile = Mathf.RoundToInt(position.x) == tile.x && Mathf.RoundToInt(position.z) == tile.y;
                bool kind = Mode != Gather.SameKind || (item.Asset != null && clicked.Asset != null && item.Asset.Id == clicked.Asset.Id);
                if (onTile && kind)
                {
                    gathered.Add(item);
                }
            }

            return gathered;
        }

        private void ServerCycleMode(NetworkObject actor)
        {
            _gather.Value = (byte)((_gather.Value + 1) % 3);
            Tell(Mode switch
            {
                Gather.SameKind => ActionMessageKeys.TrashBagModeSame,
                Gather.One => ActionMessageKeys.TrashBagModeOne,
                _ => ActionMessageKeys.TrashBagModeAll,
            }, actor);
        }

        private void Tell(string key, NetworkObject actor)
        {
            if (actor != null && IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, actor, NetworkObject, ActionVisibility.TargetOnly);
            }
        }

        private sealed class CollectInteraction : DelayedInteraction, IInteraction
        {
            private readonly TrashBag _bag;

            public CollectInteraction(TrashBag bag)
            {
                _bag = bag;
                Delay = bag.Mode == Gather.One ? 0f : GatherSeconds;
            }

            public int Priority => 35;

            public override string GetName(InteractionEvent interactionEvent) => "Put in bag";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.ContainerStore);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _bag != null && interactionEvent.Target is Item item && _bag.CanGather(item, interactionEvent);

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (interactionEvent.Target is Item item)
                {
                    _bag.ServerGather(item, DisposalActor.Of(interactionEvent));
                }
            }
        }

        private sealed class ModeInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly TrashBag _bag;

            public ModeInteraction(TrashBag bag) => _bag = bag;

            public string GetName(InteractionEvent interactionEvent) => _bag.Mode switch
            {
                Gather.SameKind => "Picks up: one kind",
                Gather.One => "Picks up: one at a time",
                _ => "Picks up: everything",
            };

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Configure);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _bag != null && InteractionFacing.ActsOnHeldItem(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _bag.ServerCycleMode(DisposalActor.Of(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Nearby, 0, Nearby.Length);
            return 0;
        }
    }
}
