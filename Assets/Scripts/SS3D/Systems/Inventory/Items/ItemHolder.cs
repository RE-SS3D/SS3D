using System;
using FishNet.Object;
using FishNet.Serializing;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>What holds an item: nothing (it lies in the world), a container, or a disposal pipe.</summary>
    public enum HolderKind : byte
    {
        None,
        Container,
        Transit,
    }

    /// <summary>
    /// Where an item is held, replicated on the item itself (<see cref="Item.Holder"/>), so a client presents the item from
    /// the item's own state and never from a message on another object it may not have (contributor-scale debt Phase D).
    /// <para>
    /// On a client the container may not be spawned yet (out of range, or later in the same spawn batch): the holder then
    /// keeps only its ids and is pending, and <see cref="ItemPlacementApplier"/> resolves it when that container starts.
    /// </para>
    /// </summary>
    public readonly struct ItemHolder : IEquatable<ItemHolder>
    {
        public readonly AttachedContainer Container;
        public readonly int ObjectId;
        public readonly byte ComponentIndex;
        public readonly HolderKind Kind;

        private ItemHolder(AttachedContainer container, int objectId, byte componentIndex, HolderKind kind)
        {
            Container = container;
            ObjectId = objectId;
            ComponentIndex = componentIndex;
            Kind = kind;
        }

        public static ItemHolder None => default;

        public static ItemHolder Transit => new(null, NetworkObject.UNSET_OBJECTID_VALUE, 0, HolderKind.Transit);

        public static ItemHolder In(AttachedContainer container) => container == null ? None
            : new ItemHolder(container, IdOf(container), container.ComponentIndex, HolderKind.Container);

        /// <summary>A container this peer hasn't spawned: only its ids.</summary>
        public static ItemHolder Pending(int objectId, byte componentIndex) => new(null, objectId, componentIndex, HolderKind.Container);

        /// <summary>Held by a container that this peer can't resolve yet.</summary>
        public bool IsPending => Kind == HolderKind.Container && Container == null;

        /// <summary>Whether <paramref name="container"/> is the one a pending holder names.</summary>
        public bool Names(AttachedContainer container) =>
            container != null && Kind == HolderKind.Container && ObjectId == IdOf(container) && ComponentIndex == container.ComponentIndex;

        /// <summary>The container's id now, or unset before it spawns (the writer reads it again at send time).</summary>
        internal static int IdOf(AttachedContainer container)
        {
            NetworkObject networkObject = container.NetworkObject;
            return networkObject != null && networkObject.IsSpawned ? networkObject.ObjectId : NetworkObject.UNSET_OBJECTID_VALUE;
        }

        /// <summary>The same kind and the same container: by reference when both hold one, by ids while a client is pending.</summary>
        public bool Equals(ItemHolder other)
        {
            if (Kind != other.Kind)
            {
                return false;
            }

            if (Kind != HolderKind.Container)
            {
                return true;
            }

            bool hasContainer = !ReferenceEquals(Container, null);
            bool otherHasContainer = !ReferenceEquals(other.Container, null);
            if (hasContainer && otherHasContainer)
            {
                return ReferenceEquals(Container, other.Container);
            }

            return !hasContainer && !otherHasContainer && ObjectId == other.ObjectId && ComponentIndex == other.ComponentIndex;
        }

        public override bool Equals(object obj) => obj is ItemHolder other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Kind, ObjectId, ComponentIndex);

        public override string ToString() => Kind switch
        {
            HolderKind.Container when !ReferenceEquals(Container, null) => Container != null ? Container.ContainerName : "destroyed container",
            HolderKind.Container => $"pending container {ObjectId}:{ComponentIndex}",
            _ => Kind.ToString(),
        };
    }

    /// <summary>
    /// FishNet serializer for <see cref="ItemHolder"/>. The container's ids are read when the holder is sent, not when it
    /// was set, so a holder set before the container spawned (map load, a setup restore) still names it.
    /// </summary>
    public static class ItemHolderSerializer
    {
        public static void WriteItemHolder(this Writer writer, ItemHolder value)
        {
            writer.WriteUInt8Unpacked((byte)value.Kind);
            if (value.Kind != HolderKind.Container)
            {
                return;
            }

            bool hasContainer = value.Container != null;
            writer.WriteSignedPackedWhole(hasContainer ? ItemHolder.IdOf(value.Container) : value.ObjectId);
            writer.WriteUInt8Unpacked(hasContainer ? value.Container.ComponentIndex : value.ComponentIndex);
        }

        public static ItemHolder ReadItemHolder(this Reader reader)
        {
            var kind = (HolderKind)reader.ReadUInt8Unpacked();
            if (kind == HolderKind.None)
            {
                return ItemHolder.None;
            }

            if (kind == HolderKind.Transit)
            {
                return ItemHolder.Transit;
            }

            int objectId = (int)reader.ReadSignedPackedWhole();
            byte componentIndex = reader.ReadUInt8Unpacked();
            AttachedContainer container = Resolve(reader, objectId, componentIndex);
            return container != null ? ItemHolder.In(container) : ItemHolder.Pending(objectId, componentIndex);
        }

        /// <summary>The container if this peer has it spawned; a client first, as FishNet's own reader does.</summary>
        private static AttachedContainer Resolve(Reader reader, int objectId, byte componentIndex)
        {
            if (objectId == NetworkObject.UNSET_OBJECTID_VALUE || reader.NetworkManager == null)
            {
                return null;
            }

            NetworkObject networkObject = null;
            if (reader.NetworkManager.IsClientStarted)
            {
                reader.NetworkManager.ClientManager.Objects.Spawned.TryGetValue(objectId, out networkObject);
            }

            if (networkObject == null && reader.NetworkManager.IsServerStarted)
            {
                reader.NetworkManager.ServerManager.Objects.Spawned.TryGetValue(objectId, out networkObject);
            }

            return ItemPlacementApplier.ContainerOn(networkObject, componentIndex);
        }
    }
}
