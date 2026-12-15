using System.Collections.Generic;
using System.Globalization;
using SS3D.Systems.Cargo;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: anything with storage (Documents/architecture/2026-12_admin-inspector.md, Phase 4): a locker, a crate, a
    /// toolbox or backpack. The lid (open, locked, the access it asks for), then each storage container's contents as cells
    /// (× deletes, a click inspects), Add item from a search with a count, Tip out and Delete all. A storage item keeps
    /// the Item section too.
    /// </summary>
    public sealed class ContainerInspectorKind : IInspectorKind
    {
        public const string LidKey = "container.lid";
        public const string LockedKey = "container.locked";

        /// <summary>The most one Add item spawns.</summary>
        public const int MaxAdd = 20;

        private static readonly string[] Lids = { "Closed", "Open" };

        public int Order => 200;

        public bool Matches(InspectSubject subject) =>
            subject.Root != null && subject.Root.GetComponent<Human>() == null && StorageOf(subject).Count > 0;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            Item item = subject.Root.GetComponent<Item>();
            string name = item != null ? item.Name : GenericInspectorKind.DisplayName(subject.Root);
            string id = item != null ? ItemInspectorKind.IdOf(item, subject.Root) : GenericInspectorKind.PrefabId(subject.Root);
            builder.Header(name, id, "crate", "trade");

            Lid(subject, builder);
            if (item != null)
            {
                ItemInspectorKind.ItemSection(builder, item);
            }

            List<AttachedContainer> storage = StorageOf(subject);
            for (int i = 0; i < storage.Count; i++)
            {
                Contents(builder, storage[i], i, storage.Count > 1);
            }

            GenericInspectorKind.ObjectSection(subject, builder);
        }

        /// <summary>The storage containers (with a storage panel) that are this thing's own, not those of items stored in it.</summary>
        public static List<AttachedContainer> StorageOf(InspectSubject subject)
        {
            List<AttachedContainer> storage = new();
            foreach (AttachedContainer container in subject.Root.GetComponentsInChildren<AttachedContainer>(true))
            {
                if (container.HasUi && container.NetworkObject != null
                    && AdminInspectorSubSystem.RootOf(container.NetworkObject) == subject.NetworkObject)
                {
                    storage.Add(container);
                }
            }

            return storage;
        }

        private static void Lid(InspectSubject subject, InspectBuilder builder)
        {
            Locker locker = subject.Root.GetComponent<Locker>();
            SupplyCrate crate = subject.Root.GetComponent<SupplyCrate>();
            NetworkedOpenable openable = subject.Root.GetComponentInChildren<NetworkedOpenable>();
            AttachedContainerLock containerLock = subject.Root.GetComponentInChildren<AttachedContainerLock>();
            if (locker == null && crate == null && openable == null && containerLock == null)
            {
                return;
            }

            InspectSectionBuilder section = builder.Section("Lid", "crate", "trade");
            bool open;
            bool locked;
            if (locker != null)
            {
                open = locker.IsOpen.Value;
                locked = locker.IsLocked.Value;
                section.Choice(LidKey, "Lid", Lids, open ? 1 : 0, pick => locker.ServerSetOpen(pick == 1));
                if (locker.Lockable.Value)
                {
                    section.Toggle(LockedKey, "Locked", locked, on => Require(locker.ServerSetLocked(on), "nothing changed"));
                }
            }
            else if (crate != null)
            {
                open = crate.IsOpen;
                locked = crate.IsLocked;
                section.Choice(LidKey, "Lid", Lids, open ? 1 : 0,
                    pick => Require(pick == 1 ? crate.ServerOpen() : crate.ServerClose(), locked ? "it is locked" : "nothing changed"));
                if (crate.IsSecure)
                {
                    section.Toggle(LockedKey, "Locked", locked, on => Require(crate.ServerAdminSetLocked(on), "close it first"));
                }

                if (crate.LockAccess == 0)
                {
                    section.Text("Access", "Any ID");
                }
                else
                {
                    DoorInspectorKind.AccessTags(section, new AccessMask(crate.LockAccess));
                }
            }
            else if (openable != null)
            {
                open = openable.IsOpen();
                locked = false;
                section.Choice(LidKey, "Lid", Lids, open ? 1 : 0, pick => openable.SetOpenState(pick == 1));
            }
            else
            {
                open = true;
                locked = false;
            }

            if (containerLock != null)
            {
                AccessMask access = containerLock.RequiredAccess;
                if (access.IsNone)
                {
                    section.Text("Access", "None");
                }
                else
                {
                    DoorInspectorKind.AccessTags(section, access);
                }
                locked |= containerLock.IsLocked;
            }

            if (locked)
            {
                builder.SetStatus("Locked", "warn", "lock");
            }
            else
            {
                builder.SetStatus(open ? "Open" : "Closed", open ? "ok" : "info");
            }
        }

        private static void Contents(InspectBuilder builder, AttachedContainer container, int index, bool several)
        {
            string prefix = string.Concat("container.", index.ToString(CultureInfo.InvariantCulture), ".");
            string where = several ? container.ContainerName : "Contents";
            InspectSectionBuilder section = builder.Section(where, "box", "trade");
            int capacity = container.Size.x * container.Size.y;
            if (capacity > 0)
            {
                string words = string.Concat(container.ItemCount.ToString(CultureInfo.InvariantCulture), " of ",
                    capacity.ToString(CultureInfo.InvariantCulture));
                section.Meter("Space", (float)container.ItemCount / capacity, words, "info");
            }

            foreach (Item stored in container.Items)
            {
                if (stored == null || stored.NetworkObject == null)
                {
                    continue;
                }

                Item held = stored;
                string id = held.Asset != null ? held.Asset.Id : string.Empty;
                section.Cell(string.Concat("cell.", held.NetworkObject.ObjectId.ToString(CultureInfo.InvariantCulture)), held.Name,
                    held.StackCount, id, InspectTarget.ForObject(held.NetworkObject.ObjectId), () =>
                    {
                        string gone = held.Name;
                        held.Delete();
                        return "Deleted " + gone;
                    });
            }

            section.Search(prefix + "add", "Add item", MaxAdd, (id, count) =>
            {
                Item prefab = InspectItems.Resolve(id);
                return InspectItems.Spawned(prefab, InspectItems.SpawnInto(container, prefab, count), count, where.ToLowerInvariant());
            });
            section.Action(prefix + "tip", "Tip out", () =>
            {
                int count = container.ItemCount;
                if (count == 0)
                {
                    throw new InspectRefusedException("It is empty");
                }

                container.Dump();
                return string.Concat("Tipped out ", count.ToString(CultureInfo.InvariantCulture), " items");
            }).WithIcon("box");
            section.Action(prefix + "purge", "Delete all", () =>
            {
                int count = container.ItemCount;
                if (count == 0)
                {
                    throw new InspectRefusedException("It is empty");
                }

                container.Purge();
                return string.Concat("Deleted ", count.ToString(CultureInfo.InvariantCulture), " items");
            }, danger: true).WithIcon("trash");
        }

        private static void Require(bool done, string why)
        {
            if (!done)
            {
                throw new InspectRefusedException(why);
            }
        }
    }
}
