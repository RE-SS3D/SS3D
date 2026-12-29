#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Component.Transforming;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>What this peer last applied for an item: <see cref="ItemPlacementApplier"/> owns it (SS3D0009).</summary>
    public sealed class AppliedPlacement
    {
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal AttachedContainer Applied;
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal HolderKind Kind;
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal bool Pending;
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal int PendingId;

        /// <summary>The container a pending holder resolved to when it started on this peer.</summary>
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal AttachedContainer Resolved;

        /// <summary>A container this peer lost (it left the client's range): its reference no longer counts.</summary>
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal AttachedContainer Lost;

        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal bool Shown = true;

        /// <summary>The root of the grid whose deck it lies on: its parent while it is loose.</summary>
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal Transform Deck;

        /// <summary>What it was a child of before it came aboard (the map, for one it keeps).</summary>
        [SingleWriter("SS3D.Systems.Inventory.Items.ItemPlacementApplier")]
        internal Transform Home;
    }

    /// <summary>
    /// The one place that puts an item where its holder (<see cref="Item.Holder"/>) says: parented, frozen and hidden in a
    /// container, hidden in a disposal pipe, or loose in the world. Every peer runs it from the item's own replicated
    /// state: the server at once when it sets the holder, every client (the host's too) from the holder's change and at
    /// the item's start. It is idempotent, so the host's second pass changes nothing.
    /// <para>
    /// A client that hasn't spawned the container (out of its range) keeps the item hidden, frozen and unparented where it
    /// is, until the container starts on it. A client that loses a container lets its items go in place first, so they
    /// aren't destroyed with it. Contributor-scale debt Phase D; Documents/architecture/systems/inventory.md.
    /// </para>
    /// </summary>
    public static class ItemPlacementApplier
    {
        /// <summary>Items on this client whose container isn't spawned here, by the container's object id.</summary>
        private static readonly Dictionary<int, List<Item>> PendingOn = new();

        /// <summary>
        /// Containers started on this client, by object id and behaviour index. A late join reads an item's holder before
        /// its container spawns, and the container can start before the item does; the item looks here when it starts.
        /// </summary>
        private static readonly Dictionary<(int, byte), AttachedContainer> Started = new();

        /// <summary>The container behind a NetworkObject's behaviour index, if it is one.</summary>
        public static AttachedContainer ContainerOn(NetworkObject networkObject, byte componentIndex)
        {
            if (networkObject == null || networkObject.NetworkBehaviours == null || componentIndex >= networkObject.NetworkBehaviours.Count)
            {
                return null;
            }

            return networkObject.NetworkBehaviours[componentIndex] as AttachedContainer;
        }

        /// <summary>The container <paramref name="holder"/> names, as far as this peer has it.</summary>
        public static AttachedContainer ContainerOf(ItemHolder holder, AppliedPlacement placement)
        {
            if (holder.Kind != HolderKind.Container)
            {
                return null;
            }

            if (holder.Container != null && !ReferenceEquals(holder.Container, placement.Lost))
            {
                return holder.Container;
            }

            AttachedContainer resolved = placement.Resolved;
            return resolved != null && holder.Names(resolved) ? resolved : null;
        }

        /// <summary>Puts the item where its holder says. Changes nothing when that is where it is already.</summary>
        public static void Apply(Item item)
        {
            if (item == null || !item.IsSceneInstance)
            {
                return;
            }

            ItemPlacementCheck.Track(item);
            AppliedPlacement state = item.Placement;
            ItemHolder holder = item.Holder;
            if (holder.IsPending && ContainerOf(holder, state) == null
                && Started.TryGetValue((holder.ObjectId, holder.ComponentIndex), out AttachedContainer started)
                && started != null && !ReferenceEquals(started, state.Lost))
            {
                state.Resolved = started;
            }

            AttachedContainer target = ContainerOf(holder, state);
            bool pending = holder.Kind == HolderKind.Container && target == null;
            bool same = state.Kind == holder.Kind && ReferenceEquals(state.Applied, target) && state.Pending == pending
                && (!pending || state.PendingId == holder.ObjectId);
            if (!same)
            {
                AttachedContainer from = state.Applied;
                Leave(item, state, target);
                Enter(item, state, holder, target, from);
            }

            UpdateShown(item, force: false);
        }

        /// <summary>
        /// Names the grid root the item lies aboard, or null for none (<see cref="GridCargo"/>). A loose item hangs under it;
        /// a held one stays with its holder, and goes to the deck if it is let go while still named aboard.
        /// </summary>
        public static void SetDeck(Item item, Transform deck, bool keepWorldPose = true)
        {
            AppliedPlacement state = item.Placement;
            Transform from = state.Deck;
            state.Deck = deck;
            if (item.Holder.Kind != HolderKind.None || state.Kind != HolderKind.None)
            {
                return;
            }

            Transform parent = item.transform.parent;
            if (deck == null)
            {
                Transform home = state.Home != null ? state.Home : null;
                state.Home = null;
                if (parent != null && parent == from)
                {
                    item.transform.SetParent(home, true);
                }

                return;
            }

            if (parent == deck)
            {
                return;
            }

            if (parent == null || parent != from)
            {
                // The grid's own map goes where the grid goes: no place to leave an item that is off it.
                state.Home = parent != null && !parent.IsChildOf(deck) ? parent : null;
            }

            item.transform.SetParent(deck, keepWorldPose);
        }

        /// <summary>
        /// Derives the item's shown state again and pushes it to its renderers, inactive ones included, and to what it holds.
        /// For a presenter that starts or stops showing it, and for a swap of the item's own renderers (a paper's shape).
        /// </summary>
        public static void Reapply(Item item)
        {
            if (item != null)
            {
                UpdateShown(item, force: true);
            }
        }

        /// <summary>Client: a container started here; the items that named it take their place in it.</summary>
        public static void ContainerStarted(AttachedContainer container)
        {
            int id = ItemHolder.IdOf(container);
            if (id != NetworkObject.UNSET_OBJECTID_VALUE)
            {
                Started[(id, container.ComponentIndex)] = container;
            }

            if (!PendingOn.TryGetValue(id, out List<Item> items))
            {
                return;
            }

            foreach (Item item in items.ToArray())
            {
                if (item != null && item.Holder.Names(container))
                {
                    item.Placement.Resolved = container;
                    Apply(item);
                }
            }
        }

        /// <summary>
        /// Client: the container is about to be destroyed here (it left the client's range), while the server keeps its
        /// items in it. They go pending, let go where they are, so the container doesn't take them along.
        /// </summary>
        public static void ContainerLost(AttachedContainer container)
        {
            ContainerStopped(container);
            foreach (Item item in container.AppliedItems.ToArray())
            {
                if (item == null)
                {
                    continue;
                }

                item.Placement.Lost = container;
                if (ReferenceEquals(item.Placement.Resolved, container))
                {
                    item.Placement.Resolved = null;
                }

                Apply(item);
            }
        }

        /// <summary>The item is leaving the network on this peer: nothing presents it any more.</summary>
        public static void Forget(Item item)
        {
            ItemPlacementCheck.Untrack(item);
            AppliedPlacement state = item.Placement;
            Unregister(item, state);
            AttachedContainer from = state.Applied;
            state.Applied = null;
            state.Kind = HolderKind.None;
            state.Deck = null;
            state.Home = null;
            if (ReferenceEquals(from, null))
            {
                return;
            }

            from.AppliedItems.Remove(item);

            // A scene going away (quit, Play Mode exit) takes the item with its holder: Unity refuses to move it then.
            // A body's scene still reads as valid there, so IsSceneInstance isn't enough.
            // So does a holder being despawned: a host deletes a cabinet's extinguisher, then the cabinet, and its client
            // only stops the extinguisher once Unity is already destroying it with the cabinet (a map clear, 2026-12-17).
            if (from != null && item.gameObject.scene.isLoaded && (from.NetworkObject == null || !from.NetworkObject.IsDestroying))
            {
                if (from.Presenter != null)
                {
                    from.Presenter.Release(item, null);
                }

                // An item deleted in a hand (eaten, used up) leaves it as a dropped one does: the arms went on holding a weapon.
                from.ProcessItemDetached(item);
            }
        }

        /// <summary>
        /// Hangs the item at the container's attachment offset, a container's own way to keep it, unless the container has
        /// a display of its own.
        /// </summary>
        public static void PlaceAtOffset(AttachedContainer container, Item item)
        {
            if (container.HasCustomDisplay)
            {
                return;
            }

            item.transform.SetParent(container.transform, false);
            item.transform.localPosition = container.AttachmentOffset;
        }

        /// <summary>Lets the item go from <paramref name="holder"/>, where it is. False when something else holds it.</summary>
        public static bool LetGo(Item item, Transform holder)
        {
            if (item == null || item.transform.parent != holder)
            {
                return false;
            }

            item.transform.SetParent(null, true);
            return true;
        }

        /// <summary>A garment's folded form, which is how it looks anywhere but on a body.</summary>
        public static void ApplyWorldForm(Item item)
        {
            if (item.TryGetComponent(out ClothingItemPresentation clothing))
            {
                clothing.ApplyWorldForm();
            }
        }

        /// <summary>
        /// A throwaway copy of an item (an icon, an editor preview): every renderer of its own drawn, in its folded form, or in
        /// its worn form for a garment's worn icon (worn children start disabled, so inactive ones count too).
        /// </summary>
        public static void ShowCopy(Item copy, bool wornForm = false)
        {
            foreach (IIconPose part in copy.GetComponentsInChildren<IIconPose>(true))
            {
                part.PoseForIcon();
            }

            if (wornForm && copy.TryGetComponent(out ClothingItemPresentation clothing))
            {
                clothing.ApplyWornShapedForm();
            }
            else
            {
                ApplyWorldForm(copy);
            }

            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(wornForm))
            {
                if (!InteractionOutlineView.IsOutlineRenderer(renderer) && renderer.GetComponentInParent<Item>(true) == copy)
                {
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                }
            }
        }

        private static void Leave(Item item, AppliedPlacement state, AttachedContainer to)
        {
            Unregister(item, state);
            AttachedContainer from = state.Applied;
            state.Applied = null;
            state.Kind = HolderKind.None;
            if (ReferenceEquals(from, null))
            {
                return;
            }

            from.AppliedItems.Remove(item);
            if (from == null)
            {
                return;
            }

            if (from.HideItems)
            {
                ItemStorageHistory.LeftStorage(item);
            }

            LetGo(item, from.transform);
            if (from.Presenter != null)
            {
                from.Presenter.Release(item, to);
            }

            from.ProcessItemDetached(item);
        }

        private static void Enter(Item item, AppliedPlacement state, ItemHolder holder, AttachedContainer target, AttachedContainer from)
        {
            state.Kind = holder.Kind;
            if (holder.Kind != HolderKind.None)
            {
                state.Home = null;
                if (state.Deck != null)
                {
                    LetGo(item, state.Deck);
                }
            }

            switch (holder.Kind)
            {
                case HolderKind.None:
                    if (state.Deck != null)
                    {
                        item.transform.SetParent(state.Deck, true);
                    }

                    item.ApplyRestScale();
                    item.Unfreeze();
                    SetTransformSync(item, true);
                    return;
                case HolderKind.Transit:
                    item.Freeze();
                    SetTransformSync(item, true);
                    return;
            }

            item.Freeze();
            SetTransformSync(item, false);
            if (target == null)
            {
                // Its container isn't spawned here: hidden and frozen where it is, until the container starts.
                state.Pending = true;
                state.PendingId = holder.ObjectId;
                Register(item, holder.ObjectId);
                if (item.transform.parent != null)
                {
                    item.transform.SetParent(null, true);
                }

                return;
            }

            state.Applied = target;
            state.Lost = null;
            target.AppliedItems.Add(item);
            ForgetPlacedObject(item);
            if (target.HideItems)
            {
                ItemStorageHistory.Stored(item);
            }

            if (!target.AttachItems)
            {
                return;
            }

            if (target.Presenter != null)
            {
                target.Presenter.Present(item, from);
            }
            else
            {
                PlaceAtOffset(target, item);
            }

            target.ProcessItemAttached(item);
        }

        /// <summary>
        /// Shown iff loose, or held by a container that shows its items (or whose presenter shows this one), and the item
        /// owning that container is shown. Pushed down to what the item holds when it changes.
        /// </summary>
        internal static bool ComputeShown(Item item)
        {
            AppliedPlacement state = item.Placement;
            if (state.Pending || state.Kind == HolderKind.Transit)
            {
                return false;
            }

            AttachedContainer container = state.Applied;
            if (state.Kind == HolderKind.None || ReferenceEquals(container, null))
            {
                return true;
            }

            if (container == null)
            {
                return false;
            }

            if (container.HideItems && (container.Presenter == null || !container.Presenter.Shows(item)))
            {
                return false;
            }

            Item owner = container.GetComponentInParent<Item>(true);
            return owner == null || owner == item || owner.Placement.Shown;
        }

        private static void UpdateShown(Item item, bool force)
        {
            AppliedPlacement state = item.Placement;
            bool shown = ComputeShown(item);
            if (!force && shown == state.Shown)
            {
                return;
            }

            if (shown && !state.Shown)
            {
                ApplyWorldForm(item);
            }

            state.Shown = shown;
            foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
            {
                // Outline shells manage their own visibility (InteractionOutlineView); what the item holds follows below.
                if (!InteractionOutlineView.IsOutlineRenderer(renderer) && renderer.GetComponentInParent<Item>(true) == item)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Stored, !shown);
                }
            }

            foreach (AttachedContainer container in item.GetComponentsInChildren<AttachedContainer>(true))
            {
                if (container.GetComponentInParent<Item>(true) != item)
                {
                    continue;
                }

                foreach (Item held in container.AppliedItems.ToArray())
                {
                    if (held != null && held != item)
                    {
                        UpdateShown(held, force: false);
                    }
                }
            }
        }

        private static void SetTransformSync(Item item, bool synchronize)
        {
            if (item.TryGetComponent(out NetworkTransform networkTransform))
            {
                networkTransform.SetSynchronizePosition(synchronize);
                networkTransform.SetSynchronizeRotation(synchronize);
            }
        }

        /// <summary>A map-placed item put in a container stops being saved as lying on the map.</summary>
        private static void ForgetPlacedObject(Item item)
        {
            if (!item.TryGetComponent(out PlacedItemObject placedItemObject))
            {
                return;
            }

            TileMap tileMap = SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap;
            if (tileMap != null)
            {
                tileMap.RemovePlacedItemFromTracking(placedItemObject);
            }

            Object.DestroyImmediate(placedItemObject);
        }

        /// <summary>The container stopped on this peer; a later item can't find it here any more.</summary>
        public static void ContainerStopped(AttachedContainer container)
        {
            (int, byte) key = (ItemHolder.IdOf(container), container.ComponentIndex);
            if (Started.TryGetValue(key, out AttachedContainer known) && ReferenceEquals(known, container))
            {
                Started.Remove(key);
                return;
            }

            // A host's container stops after the server despawned it, when its id already reads unset: find it by reference.
            foreach (KeyValuePair<(int, byte), AttachedContainer> entry in Started)
            {
                if (ReferenceEquals(entry.Value, container))
                {
                    Started.Remove(entry.Key);
                    return;
                }
            }
        }

        private static void Register(Item item, int objectId)
        {
            if (!PendingOn.TryGetValue(objectId, out List<Item> items))
            {
                items = new List<Item>();
                PendingOn[objectId] = items;
            }

            if (!items.Contains(item))
            {
                items.Add(item);
            }
        }

        private static void Unregister(Item item, AppliedPlacement state)
        {
            if (!state.Pending)
            {
                return;
            }

            state.Pending = false;
            if (PendingOn.TryGetValue(state.PendingId, out List<Item> items))
            {
                items.Remove(item);
                if (items.Count == 0)
                {
                    PendingOn.Remove(state.PendingId);
                }
            }
        }

        // Play sessions without a domain reload must not inherit the last session's pending items.
        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = PendingOn.Count + Started.Count;
            PendingOn.Clear();
            Started.Clear();
            return found;
        }
    }
}
