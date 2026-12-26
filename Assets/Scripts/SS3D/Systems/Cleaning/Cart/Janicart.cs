using System.Collections.Generic;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What makes a ridden vehicle a janicart (cleaning.md §4a, /tg/ <c>pimpin_ride.dm</c>): a hook for a trash bag, which anyone
    /// uses, its rider aboard or not, and a place under it for one <see cref="JanicartUpgrade"/>. The upgrade works on each tile
    /// the cart comes onto, driven or dragged, with a key in it or not.
    /// </summary>
    public sealed class Janicart : InteractionTargetNetworkBehaviour, IExamineContentProvider
    {
        [SerializeField]
        [Tooltip("The hook, where a trash bag hangs.")]
        private CartSlot _bagSlot;

        [SerializeField]
        [Tooltip("Under it, between the front wheels: holds the one upgrade.")]
        private AttachedContainer _upgradeSlot;

        private readonly TilesEntered _tiles = new();
        private readonly List<Entity> _washed = new();

        public CartSlot BagSlot => _bagSlot;

        /// <summary>The trash bag on its hook, or null.</summary>
        public TrashBag Bag => SingleSlotOps.ItemIn<TrashBag>(_bagSlot.Container);

        /// <summary>The upgrade in it, or null.</summary>
        public JanicartUpgrade Upgrade => SingleSlotOps.ItemIn<JanicartUpgrade>(_upgradeSlot);

        /// <summary>Whether <paramref name="item"/> is a trash bag or an upgrade, room for it or not.</summary>
        public bool Takes(Item item) => _bagSlot.Takes(item) || IsUpgrade(item);

        public static bool IsUpgrade(Item item) => item != null && item.TryGetComponent(out JanicartUpgrade _);

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[]
            {
                new FitOnJanicartInteraction(this),
                new PutInCartBagInteraction(_bagSlot),
                new UnhookBagInteraction(_bagSlot),
                new RemoveUpgradeInteraction(this),
            };

        public override void OnStopServer()
        {
            // /tg/ Destroy: the bag and the upgrade go with it.
            if (InstanceFinder.IsServerStarted)
            {
                ItemLifecycle.ServerDeleteContents(_bagSlot.gameObject);
                ItemLifecycle.ServerDeleteContents(_upgradeSlot.gameObject);
            }

            base.OnStopServer();
        }

        /// <summary>/tg/ <c>examine</c>'s "It has been upgraded with".</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            JanicartUpgrade upgrade = Upgrade;
            if (upgrade != null && upgrade.TryGetComponent(out Item item))
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineDeviceKeys.JanicartUpgrade, ExamineDeviceKeys.JanicartUpgradeFallback, item.Name), ExamineBand.Close));
            }
        }

        /// <summary>Server: hooks a trash bag from a hand on, or puts an upgrade in; says why not when there is one.</summary>
        public void ServerFit(Item item, NetworkObject actor)
        {
            if (!IsServerInitialized || !Takes(item))
            {
                return;
            }

            if (IsUpgrade(item))
            {
                if (Upgrade != null)
                {
                    Warn(ActionMessageKeys.JanicartHasUpgrade, actor);
                }
                else
                {
                    SingleSlotOps.Insert(_upgradeSlot, item);
                }

                return;
            }

            if (_bagSlot.IsFull)
            {
                Warn(ActionMessageKeys.JanicartHasBag, actor);
            }
            else if (SingleSlotOps.Insert(_bagSlot.Container, item))
            {
                StorageAudio.ServerPlayRustle(null, Bag.Contents);
            }
        }

        /// <summary>Server: the upgrade comes out into the free one of the hands <paramref name="acting"/> is of, or else falls where it is.</summary>
        public void ServerRemoveUpgrade(Hand acting)
        {
            JanicartUpgrade upgrade = IsServerInitialized ? Upgrade : null;
            if (upgrade == null || !upgrade.TryGetComponent(out Item item))
            {
                return;
            }

            if (!SingleSlotOps.TakeInto(upgrade, SingleSlotOps.FreeHandBeside(acting)))
            {
                ItemLifecycle.ServerReleaseInPlace(item, true);
            }

            AssemblyToolAudio.ServerPlayScrewdriver(transform.position);
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            JanicartUpgrade upgrade = Upgrade;
            if (upgrade == null)
            {
                _tiles.Forget();
                return;
            }

            MapPoint here = MapPoint.Under(transform.position);
            foreach (TileCoord tile in _tiles.MoveTo(here.Position, here.Tile.MapId))
            {
                Vector3 floor = TileMaps.CentreOf(tile, transform.position.y);
                if (upgrade.Kind == JanicartUpgradeKind.Buffer)
                {
                    Buff(tile, floor);
                }
                else if (IsServerInitialized && Bag != null)
                {
                    Bag.ServerVacuum(floor);
                }
            }
        }

        /// <summary>/tg/ <c>element/cleaning</c>. A gib's blood is each client's own look, so each washes it off itself.</summary>
        private void Buff(TileCoord tile, Vector3 floor)
        {
            if (IsServerInitialized)
            {
                FloorLitter.ServerClear(floor);
                if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
                {
                    FloorBuffing.ServerBuff(liquids, floor);
                }

                _washed.Clear();
                CleanerWash.WashFloor(tile, floor.y, true, _washed);
                foreach (Entity person in _washed)
                {
                    Warn(ActionMessageKeys.JanicartCleansFace, person.NetworkObject);
                }

                _washed.Clear();
            }

            if (IsClientInitialized)
            {
                CleanerWash.WashFloor(tile, floor.y, false);
            }
        }

        private void Warn(string key, NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: NetworkObject);
            }
        }
    }
}
