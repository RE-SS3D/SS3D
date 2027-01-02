using FishNet;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A container's contents as authored setup (Documents/architecture/2026-11_object-setup-persistence.md Q13): what a
    /// mapper put in a locker, crate or bag stays there in the saved station. Each stored item carries its own setup, so a
    /// box in a bag in a locker comes back whole; every level is a string inside its parent's.
    /// <para>
    /// A container with a preset (<see cref="ContainerStartingContents"/>) saves whether it uses it and, beside that, only
    /// what was added: the preset's own items are packed afresh on load. Taking one of them out by hand doesn't save; the
    /// preset is all or nothing.
    /// </para>
    /// </summary>
    public static class ContainerContentsSetup
    {
        private const string KeyPrefix = "container";
        private const int MaxNesting = 16;

        /// <summary>Whether a saved container comes with its preset.</summary>
        public enum PresetUse
        {
            /// <summary>It had no preset when it was saved, so it holds exactly what is listed, whatever its type has gained since.</summary>
            Unsaid = 0,
            On = 1,
            Off = 2,
        }

        /// <summary>One stored item: the asset to spawn, where it sat, its stack size and its own setup.</summary>
        [Serializable]
        public struct SavedContainedItem
        {
            /// <summary>The item asset's prefab id; loading tries it first, like a placed item.</summary>
            public string id;

            public string itemName;

            public Vector2Int position;

            /// <summary>The stack's size; 1 for an item that doesn't stack.</summary>
            public int count;

            public SavedSetupEntry[] setup;
        }

        [Serializable]
        public sealed class SavedContents
        {
            public SavedContainedItem[] items = Array.Empty<SavedContainedItem>();

            public PresetUse preset;
        }

        /// <summary>
        /// "container" for a container on its object's root, "container:&lt;child name&gt;" for one on a child. Unique
        /// within an object while its child containers have distinct names; the asset audit checks that.
        /// </summary>
        public static string KeyFor(AttachedContainer container)
        {
            GameObject owner = OwnerOf(container);
            return owner == null || owner == container.gameObject ? KeyPrefix : $"{KeyPrefix}:{TrimClone(container.gameObject.name)}";
        }

        public static bool IsContainerKey(string key) =>
            key == KeyPrefix || (key != null && key.StartsWith(KeyPrefix + ":", StringComparison.Ordinal));

        /// <summary>
        /// Null at the default: nothing added, and the preset on where there is one. One that always fills itself has no
        /// setup key (<c>_saveContents</c> off).
        /// </summary>
        public static string Capture(AttachedContainer container)
        {
            SubSystems.TryGet(out TileSubSystem tiles);
            ContainerStartingContents preset = ContainerStartingContents.Of(container);
            List<SavedContainedItem> items = new();
            foreach (Item item in container.Items)
            {
                int added = item == null ? 0 : Mathf.Max(1, item.StackCount) - ContainerStartingContents.PackedUnits(item);
                if (added > 0)
                    items.Add(CaptureItem(item, added, container.PositionOf(item), tiles));
            }

            return ToJson(new SavedContents
            {
                items = items.ToArray(),
                preset = preset == null ? PresetUse.Unsaid : preset.UsesPreset ? PresetUse.On : PresetUse.Off,
            });
        }

        /// <summary>
        /// Server: replaces the contents with the saved ones. A no-op when they already match, so a second call leaves the
        /// same items in place. An item whose asset this build doesn't have is counted in the load report and left out.
        /// </summary>
        public static void Restore(AttachedContainer container, string json)
        {
            SavedContents saved = string.IsNullOrEmpty(json) ? new SavedContents() : JsonUtility.FromJson<SavedContents>(json);
            if (saved == null)
                throw new ArgumentException("container contents JSON is empty");

            saved.items ??= Array.Empty<SavedContainedItem>();
            ContainerStartingContents preset = ContainerStartingContents.Of(container);
            bool usesPreset = preset != null && UsesPreset(saved);
            saved.preset = preset == null ? PresetUse.Unsaid : usesPreset ? PresetUse.On : PresetUse.Off;
            if (Capture(container) == ToJson(saved))
                return;

            DeleteContents(container);
            if (preset != null)
                preset.ServerReset(usesPreset);

            // The added items first, each in its own slot; the preset fills the slots left.
            SubSystems.TryGet(out TileSubSystem tiles);
            foreach (SavedContainedItem record in saved.items)
                RestoreItem(container, record, tiles);

            if (preset != null)
                preset.ServerPack();
        }

        /// <summary>Server: switches the container's preset on or off and keeps what was added to it.</summary>
        public static void SetPreset(AttachedContainer container, bool on)
        {
            string now = Capture(container);
            SavedContents contents = now == null ? new SavedContents() : JsonUtility.FromJson<SavedContents>(now);
            contents.preset = on ? PresetUse.On : PresetUse.Off;
            Restore(container, JsonUtility.ToJson(contents));
        }

        /// <summary>
        /// Whether a container with a preset comes with it. One saved before its type had a preset keeps exactly what its
        /// mapper put in; nothing saved is the default, so it gets the preset.
        /// </summary>
        public static bool UsesPreset(SavedContents saved) => saved.preset switch
        {
            PresetUse.On => true,
            PresetUse.Off => false,
            _ => saved.items.Length == 0,
        };

        private static string ToJson(SavedContents contents) =>
            contents.items.Length == 0 && contents.preset != PresetUse.Off ? null : JsonUtility.ToJson(contents);

        /// <summary>
        /// The asset names of every item a saved setup would put into containers, nested ones included; for checks that
        /// must see a copy's whole contents (the sandbox's denied assets).
        /// </summary>
        public static void CollectItemNames(IReadOnlyList<SavedSetupEntry> setup, List<string> into, int depth = 0)
        {
            if (setup == null || depth > MaxNesting)
                return;

            foreach (SavedSetupEntry entry in setup)
            {
                if (!IsContainerKey(entry.key) || !TryParse(entry.json, out SavedContents contents))
                    continue;

                foreach (SavedContainedItem item in contents.items)
                {
                    into.Add(item.itemName);
                    CollectItemNames(item.setup, into, depth + 1);
                }
            }
        }

        private static bool TryParse(string json, out SavedContents contents)
        {
            contents = null;
            if (string.IsNullOrEmpty(json))
                return false;

            try
            {
                contents = JsonUtility.FromJson<SavedContents>(json);
            }
            catch (ArgumentException)
            {
                return false;
            }

            return contents?.items != null;
        }

        private static SavedContainedItem CaptureItem(Item item, int count, Vector2Int position, TileSubSystem tiles)
        {
            GenericObjectSo asset = tiles != null && item.Asset != null ? tiles.GetSavedAsset(item.Asset.Id, null) : null;
            return new SavedContainedItem
            {
                id = asset != null ? SavedAssetLookup.IdOf(asset) : item.Asset?.Id,
                itemName = asset != null ? asset.NameString : TrimClone(item.gameObject.name),
                position = position,
                count = count,
                setup = ObjectSetup.Capture(item.gameObject),
            };
        }

        private static void RestoreItem(AttachedContainer container, SavedContainedItem record, TileSubSystem tiles)
        {
            if (tiles == null || tiles.GetSavedAsset(record.id, record.itemName) is not ItemObjectSo itemSo)
            {
                Log.Warning(container, "Skipping unknown or removed item asset '{assetName}' stored in {container}",
                    Logs.ServerOnly, record.itemName, container.gameObject.name);
                ObjectSetup.ReportSkipped(string.IsNullOrEmpty(record.itemName) ? "(unnamed)" : record.itemName);
                return;
            }

            if (!TryAddNew(container, Assets.Get<GameObject>(itemSo.PrefabAsset), itemSo.NameString, record.count, record.setup, record.position))
                ObjectSetup.ReportSkipped(itemSo.NameString);
        }

        /// <summary>
        /// Server: spawns one new item, with its stack size and setup, straight into the container. False when it doesn't go
        /// in, and then nothing of it is left.
        /// </summary>
        /// <param name="slot">Where it goes if that is free; null, or taken, the first free slot.</param>
        internal static bool TryAddNew(AttachedContainer container, GameObject prefab, string assetName, int count,
            SavedSetupEntry[] setup, Vector2Int? slot = null)
        {
            GameObject instance = UnityEngine.Object.Instantiate(prefab, container.transform.position, Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(instance);
            if (!instance.TryGetComponent(out Item item))
            {
                InstanceFinder.ServerManager.Despawn(instance);
                return false;
            }

            if (item.IsStackable)
                item.SetStackCount(count);

            ObjectSetup.Restore(instance, setup, assetName);

            // A stack re-merges into a matching one on add; a slot that no longer fits falls back to the first free one.
            if ((slot.HasValue && container.AddItemPosition(item, slot.Value)) || container.AddItem(item))
                return true;

            Log.Warning(container, "{item} doesn't fit in {container}; left out",
                Logs.ServerOnly, assetName, container.gameObject.name);
            ItemLifecycle.ServerDelete(item);
            return false;
        }

        /// <summary>Server: deletes everything stored here, nested contents first, and lets nothing go on the way.</summary>
        private static void DeleteContents(AttachedContainer container)
        {
            foreach (Item item in container.Items.Where(item => item != null).ToArray())
                ItemLifecycle.ServerDelete(item);
        }

        private static GameObject OwnerOf(AttachedContainer container)
        {
            Item item = container.GetComponentInParent<Item>(true);
            if (item != null)
                return item.gameObject;

            PlacedTileObject tile = container.GetComponentInParent<PlacedTileObject>(true);
            return tile != null ? tile.gameObject : container.transform.root.gameObject;
        }

        private static string TrimClone(string objectName)
        {
            const string cloneSuffix = "(Clone)";
            return objectName.EndsWith(cloneSuffix, StringComparison.Ordinal)
                ? objectName[..^cloneSuffix.Length].TrimEnd()
                : objectName;
        }
    }
}
