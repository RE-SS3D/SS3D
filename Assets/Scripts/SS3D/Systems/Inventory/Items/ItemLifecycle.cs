using System.Collections.Generic;
using Coimbra;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Server: the one way an item goes into the world and the one way it leaves the network (contributor-scale debt Phase D,
    /// D-13 to D-15).
    /// <para>
    /// A release takes the item out of whatever holds it, poses it and puts it on the map, so a save keeps it and a round
    /// reset takes it away; a caller that throws it launches it after. A delete takes what the item holds first and never
    /// lets anything go: no stored item turns physical on its way out (a released cell used to fly out of its SMES during
    /// the unload). Analyzer rule SS3D0009 keeps every other Item despawn out; Documents/architecture/systems/inventory.md.
    /// </para>
    /// </summary>
    public static class ItemLifecycle
    {
        /// <summary>
        /// Server: lets the item go into the world at a pose and puts it on the map. On a surface, the item is lifted so its
        /// colliders rest on it. Holds its own components own stay (a planted charge moved); the disk's seat ends. False when
        /// its container keeps it (a removal lock).
        /// </summary>
        public static bool ServerReleaseToWorld(Item item, Vector3 position, Quaternion rotation, bool onSurface = false,
            bool ignoreConditions = false)
        {
            if (item == null || item.Deleting || !Leave(item, ignoreConditions))
            {
                return false;
            }

            // A hold no component on the item owns (the disk's seat in the device) ends with any release.
            item.ServerSetHold(ItemHolds.NukeSlot, false);

            if (onSurface)
            {
                ItemUtility.Place(item, position, rotation);
            }
            else
            {
                ItemUtility.SetWorldPose(item.transform, position, rotation);
            }

            ServerTrack(item);
            return true;
        }

        /// <summary>Server: lets the item go where it is now. False when its container keeps it.</summary>
        public static bool ServerReleaseInPlace(Item item, bool ignoreConditions = false) =>
            item != null && ServerReleaseToWorld(item, item.transform.position, item.transform.rotation, false, ignoreConditions);

        /// <summary>
        /// Server: puts a loose item on the map where it is, so a save keeps it and a reset takes it away. Storing it again
        /// takes it off. An item with no map asset (a gibbed body's limbs and organs) stays off the map, and the round's
        /// unload sweeps it (<see cref="UntrackedItemSweep"/>).
        /// </summary>
        public static void ServerTrack(Item item)
        {
            // By id, which logs nothing: a burst body has seventeen parts and none of them is a map asset.
            if (item == null || item.Holder.Kind != HolderKind.None || item.Asset == null || !SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.GetAssetById(item.Asset.Id) is not ItemObjectSo asset)
            {
                return;
            }

            tiles.Construction.TryPlaceItem(asset, item.transform.position, item.transform.rotation, item.gameObject);
        }

        /// <summary>
        /// Server: deletes the item and, first, everything it holds. Nothing is let go on the way: the holder stays as it is
        /// until the despawn, so no peer shows, frees or drops a stored item that is about to go.
        /// </summary>
        public static void ServerDelete(Item item)
        {
            // In no scene, Unity is destroying it already: a quit or Play Mode exit drops the DontDestroyOnLoad scene
            // the station hangs in before its holder's OnStopServer runs, and FishNet refuses a Despawn then.
            if (item == null || item.Deleting || !item.IsSceneInstance)
            {
                return;
            }

            item.Deleting = true;
            ServerDeleteContents(item.gameObject);
            AttachedContainer container = item.Container;
            if (container != null)
            {
                container.ServerForgetDeleted(item);
            }

            // One made in an EditMode test has no NetworkObject for IsSpawned to ask.
            if (item.NetworkObject != null && item.IsSpawned && InstanceFinder.ServerManager != null)
            {
                InstanceFinder.ServerManager.Despawn(item.gameObject);
            }
            else
            {
                item.gameObject.Dispose(true);
            }
        }

        /// <summary>
        /// Server: deletes what <paramref name="root"/>'s own containers hold, before the object itself goes. Whoever
        /// despawns something with containers (a machine, a locker, a body) calls this first.
        /// </summary>
        public static void ServerDeleteContents(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            List<Item> contents = new();
            Item rootItem = root.GetComponent<Item>();
            foreach (AttachedContainer container in root.GetComponentsInChildren<AttachedContainer>(true))
            {
                if (container.GetComponentInParent<Item>(true) != rootItem)
                {
                    continue;
                }

                contents.AddRange(container.Items.Where(stored => stored != null));
            }

            ServerDeleteAll(contents);
        }

        /// <summary>
        /// Server: deletes <paramref name="items"/>, all found before the first goes: a worn belt and what is in the pockets
        /// fall off when the jumpsuit is deleted (<see cref="DependentSlots"/>), and emptying slot by slot would leave them lying.
        /// </summary>
        public static void ServerDeleteAll(IEnumerable<Item> items)
        {
            foreach (Item item in items.Where(item => item != null).ToList())
            {
                ServerDelete(item);
            }
        }

        private static bool Leave(Item item, bool ignoreConditions)
        {
            switch (item.Holder.Kind)
            {
                case HolderKind.Container:
                    AttachedContainer container = item.Container;
                    return container != null && container.ServerRelease(item, ignoreConditions);
                case HolderKind.Transit:
                    item.SetHolder(ItemHolder.None);
                    return true;
                default:
                    return true;
            }
        }
    }
}
