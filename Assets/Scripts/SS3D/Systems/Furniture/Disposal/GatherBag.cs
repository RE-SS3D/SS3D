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
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// /tg/ <c>storage/bag</c>: clicking an item, or the floor by it, with the bag in hand gathers it and, by default, everything
    /// else on its tile. What it gathers is up to its <see cref="IGatherFilter"/>, or anything without one.
    /// </summary>
    public class GatherBag : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, INotStoredByClick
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

        /// <summary>A vacuum gets what lies this near its floor (m), not what is on a table.</summary>
        private const float VacuumHeight = 0.5f;

        [RoundScoped]
        private static readonly Collider[] Nearby = new Collider[128];

        [SerializeField] private AttachedContainer _contents;

        private readonly SyncVar<byte> _gather = new();

        public AttachedContainer Contents => _contents != null ? _contents : _contents = GetComponentInChildren<AttachedContainer>();

        public Gather Mode => (Gather)_gather.Value;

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
                    return;
                }
            }

            // Every floor click is the bag's, a bare tile's too, or a click that misses a small item would put the bag down.
            interactions.Add(InteractionEntry.SourceOnly(collect));
        }

        /// <summary>
        /// Server: a janicart's vacuum (/tg/ <c>component/vacuum</c>). Everything lying on the floor tile of <paramref name="floor"/>
        /// that goes in the bag goes in; of what doesn't, not a word.
        /// </summary>
        public void ServerVacuum(Vector3 floor)
        {
            bool stored = false;
            foreach (Item item in LooseOnTile(floor))
            {
                stored |= Mathf.Abs(item.transform.position.y - floor.y) < VacuumHeight && Contents.CanContainItem(item) && Contents.AddItem(item);
            }

            if (stored)
            {
                StorageAudio.ServerPlayRustle(null, Contents);
            }
        }

        private bool Takes(Item item) => !TryGetComponent(out IGatherFilter filter) || filter.Takes(item);

        /// <summary>/tg/ <c>on_preattack</c>: a loose item that isn't itself storage.</summary>
        private bool IsGatherable(Item item) =>
            item != null && item.gameObject != gameObject && item.Container == null && Takes(item)
            && !item.GetComponentsInChildren<AttachedContainer>(true).Any(container => container.HasUi);

        private bool IsInHand(InteractionEvent interactionEvent) =>
            TryGetComponent(out Item bag) && HeldItems.IsItemInActorHands(interactionEvent.Source, bag);

        /// <summary>
        /// The item a click is on: the clicked one, or on the floor the one lying nearest on that tile. /tg/ takes only the
        /// click on an item; a shard or an ear is easier to miss in 3D.
        /// </summary>
        private Item ClickedItem(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Target is Item clicked)
            {
                return clicked;
            }

            Vector3 point = interactionEvent.Point;
            return LooseOnTile(point).Where(IsGatherable)
                .OrderBy(item => (item.transform.position - point).sqrMagnitude).FirstOrDefault();
        }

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

            if (stored)
            {
                Tell(ActionMessageKeys.TrashBagGathered, actor);
            }
            else
            {
                Warn(WhyNot(clicked), actor);
            }
        }

        /// <summary>Why <paramref name="item"/> doesn't go in: /tg/ <c>can_insert</c>'s "too big!", "no room!" and "can't hold!", in its order.</summary>
        private string WhyNot(Item item)
        {
            if (item.TooHeavyToLift || item.SizeClass > Contents.MaxSizeClass)
            {
                return ActionMessageKeys.TrashBagTooBig;
            }

            return IsGatherable(item) && Contents.ItemCount >= Contents.Size.x * Contents.Size.y
                ? ActionMessageKeys.TrashBagNoRoom
                : ActionMessageKeys.TrashBagCantHold;
        }

        /// <summary>Tells who clicked <paramref name="point"/> why there was nothing there to take.</summary>
        private void WarnNothing(Vector3 point, NetworkObject actor)
        {
            Item there = LooseOnTile(point).FirstOrDefault();
            Warn(there != null ? WhyNot(there) : ActionMessageKeys.TrashBagNothing, actor);
        }

        private void Warn(string key, NetworkObject actor)
        {
            if (IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: NetworkObject);
            }
        }

        /// <summary>What goes in for a click on <paramref name="clicked"/>, itself first.</summary>
        private List<Item> ServerGathered(Item clicked)
        {
            List<Item> gathered = new() { clicked };
            if (Mode == Gather.One)
            {
                return gathered;
            }

            foreach (Item item in LooseOnTile(clicked.transform.position))
            {
                bool kind = Mode != Gather.SameKind || (item.Asset != null && clicked.Asset != null && item.Asset.Id == clicked.Asset.Id);
                if (kind && item != clicked)
                {
                    gathered.Add(item);
                }
            }

            return gathered;
        }

        /// <summary>The loose items on the tile of <paramref name="at"/>, but this bag.</summary>
        private List<Item> LooseOnTile(Vector3 at)
        {
            List<Item> loose = new();
            TileCoord tile = TileMaps.TileUnder(at);
            Vector3 centre = TileMaps.CentreOf(tile);
            centre.y = at.y;
            int count = Physics.OverlapBoxNonAlloc(centre, new Vector3(0.5f, 1f, 0.5f), Nearby,
                TileMaps.FrameOf(tile.MapId).ToWorld(Quaternion.identity), Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Item item = Nearby[i].GetComponentInParent<Item>();
                if (item == null || loose.Contains(item) || item.gameObject == gameObject || item.Container != null)
                {
                    continue;
                }

                if (TileMaps.TileUnder(item.transform.position) == tile)
                {
                    loose.Add(item);
                }
            }

            return loose;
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
                messages.TellActor(key, actor, item: NetworkObject);
            }
        }

        /// <summary>Gathers what was clicked, or what lies on the clicked floor. On a bare tile it only says so, over Drop.</summary>
        private sealed class CollectInteraction : DelayedInteraction, IInteraction
        {
            private readonly GatherBag _bag;

            public CollectInteraction(GatherBag bag)
            {
                _bag = bag;
                Delay = bag.Mode == Gather.One ? 0f : GatherSeconds;
            }

            public int Priority => 35;

            public override string GetName(InteractionEvent interactionEvent) => "Put in bag";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.ContainerStore);

            public override bool CanInteract(InteractionEvent interactionEvent)
            {
                if (_bag == null || !_bag.IsInHand(interactionEvent))
                {
                    return false;
                }

                return interactionEvent.Target is Item item
                    ? _bag.IsGatherable(item) && InteractionExtensions.RangeCheck(interactionEvent)
                    : interactionEvent.HasPoint && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
                      && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal);
            }

            public override IClientInteraction CreateClient(InteractionEvent interactionEvent) =>
                _bag.ClickedItem(interactionEvent) != null ? base.CreateClient(interactionEvent) : null;

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_bag.ClickedItem(interactionEvent) != null)
                {
                    return base.Start(interactionEvent, reference);
                }

                _bag.WarnNothing(interactionEvent.Point, DisposalActor.Of(interactionEvent));
                return false;
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                Item item = _bag.ClickedItem(interactionEvent);
                if (item != null)
                {
                    _bag.ServerGather(item, DisposalActor.Of(interactionEvent));
                }
            }
        }

        private sealed class ModeInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly GatherBag _bag;

            public ModeInteraction(GatherBag bag) => _bag = bag;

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
