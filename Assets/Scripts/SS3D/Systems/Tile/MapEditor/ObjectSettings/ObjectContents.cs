using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.ObjectSettings
{
    /// <summary>
    /// The Settings panel's Contents section (owner, 2026-12-20: "when I select a toolbox, or any container thing, I want
    /// to be able to edit the contents"): what a placed object's storages hold, nested storages included, and the edits
    /// the panel sends. A storage is a container a player opens in the world (<see cref="ContainerInteractive"/>: lockers,
    /// crates, bags, belts, toolboxes, medkits) or a parcel's, and only one whose contents save with the map
    /// (<see cref="AttachedContainer.SetupKey"/>): a box that always packs itself isn't listed. A locker type's preset
    /// (<see cref="ContainerStartingContents"/>) is a switch on its storage's row, and what it packed is listed but can't be
    /// edited item by item (owner, 2027-01-01). Edits run on the server inside
    /// <see cref="MapEditorSetupTracker"/>, so each one is an undo step and marks the map unsaved.
    /// </summary>
    public static class ObjectContents
    {
        /// <summary>How deep the panel lists nested storages (locker → backpack → box → …).</summary>
        public const int MaxDepth = 4;

        /// <summary>The most rows one reply lists; a crate of loose screws stops here.</summary>
        public const int MaxRows = 200;

        /// <summary>The most one Add puts in.</summary>
        public const int MaxAdd = 100;

        public const int MaxPathLength = 256;

        private const string PresetMessage = "That comes with the preset. Switch Preset contents off to leave it out.";

        private const char Separator = '/';
        private const char SlotMark = '@';

        /// <summary>
        /// The storages a mapper fills on <paramref name="owner"/> (a placed object, or an item stored in one), the
        /// parcel's first. Not those of what it holds: a backpack in a locker is the backpack's own.
        /// </summary>
        public static List<AttachedContainer> StoragesOf(GameObject owner)
        {
            List<AttachedContainer> storages = new();
            if (owner == null)
                return storages;

            GameObject ownItem = owner.TryGetComponent(out Item self) ? self.gameObject : null;
            void Add(AttachedContainer container)
            {
                if (container == null || storages.Contains(container) || string.IsNullOrEmpty(container.SetupKey))
                    return;

                Item holder = container.GetComponentInParent<Item>(true);
                if ((holder != null ? holder.gameObject : null) == ownItem)
                    storages.Add(container);
            }

            if (owner.TryGetComponent(out Parcel parcel))
                Add(parcel.Contents);

            foreach (ContainerInteractive interactive in owner.GetComponentsInChildren<ContainerInteractive>(true))
                Add(interactive.attachedContainer);

            return storages;
        }

        /// <summary>The rows the panel shows for <paramref name="root"/>: each storage, then what it holds, depth first.</summary>
        public static ObjectContentsRow[] Describe(GameObject root)
        {
            List<ObjectContentsRow> rows = new();
            SubSystems.TryGet(out TileSubSystem tiles);
            List<AttachedContainer> storages = StoragesOf(root);
            foreach (AttachedContainer storage in storages)
            {
                string path = storage.SetupKey;
                rows.Add(new ObjectContentsRow
                {
                    Path = path,
                    Label = storages.Count == 1 ? "Contents" : StorageLabel(storage),
                    IsStorage = true,
                    Depth = 0,
                    Count = storage.ItemCount,
                    Max = storage.Size.x * storage.Size.y,
                    AddPath = path,
                    Preset = (byte)PresetOf(storage),
                });

                AddItems(storage, path, 1, false, rows, tiles);
            }

            return rows.ToArray();
        }

        /// <summary>
        /// Finds what <paramref name="path"/> names below <paramref name="root"/>: a storage (<paramref name="item"/> null)
        /// or an item and the storage it sits in. False for anything that isn't there now.
        /// </summary>
        public static bool TryResolve(GameObject root, string path, out AttachedContainer storage, out Item item)
        {
            storage = null;
            item = null;
            if (root == null || string.IsNullOrEmpty(path) || path.Length > MaxPathLength)
                return false;

            string[] segments = path.Split(Separator);
            GameObject current = root;
            for (int i = 0; i < segments.Length; i++)
            {
                if (current == null || !TryParseSegment(segments[i], out string key, out Vector2Int? slot))
                    return false;

                // The bag a path went through isn't what it names: only its last segment's slot is.
                item = null;
                storage = StoragesOf(current).FirstOrDefault(container => container.SetupKey == key);
                if (storage == null)
                    return false;

                if (!slot.HasValue)
                    return i == segments.Length - 1;

                item = storage.ItemAt(slot.Value);
                if (item == null)
                    return false;

                current = i < segments.Length - 1 ? item.gameObject : null;
            }

            return item != null;
        }

        /// <summary>The path of the item sitting at <paramref name="slot"/> in the storage at <paramref name="storagePath"/>.</summary>
        public static string ItemPath(string storagePath, Vector2Int slot) =>
            storagePath + SlotMark + slot.x.ToString(CultureInfo.InvariantCulture) + "," + slot.y.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Server: carries out one edit on what <paramref name="root"/> holds. Null when it was done, else what to tell
        /// the editor. <paramref name="isSandboxPlayer"/> refuses the assets a sandbox may not build.
        /// </summary>
        public static string Apply(GameObject root, ObjectContentsEdit edit, bool isSandboxPlayer, Func<string, ItemObjectSo> resolveItem)
        {
            if (!TryResolve(root, edit.Path, out AttachedContainer storage, out Item item))
                return "That isn't there any more.";

            // A bag the preset packed is packed again on load, without what was put in it.
            if (IsInPreset(storage))
                return PresetMessage;

            switch ((ObjectContentsAction)edit.Action)
            {
                case ObjectContentsAction.Remove when item != null:
                    if (ContainerStartingContents.PackedUnits(item) > 0)
                        return PresetMessage;

                    ItemLifecycle.ServerDelete(item);
                    return null;

                case ObjectContentsAction.SetCount when item != null && item.IsStackable:
                    int least = ContainerStartingContents.PackedUnits(item);
                    item.SetStackCount(Mathf.Max(least, ItemStackRules.ClampCount(edit.Amount, item.MaxStackSize)));
                    return least > 0 && edit.Amount < least ? PresetMessage : null;

                case ObjectContentsAction.Empty when item == null:
                    Empty(storage);
                    return null;

                case ObjectContentsAction.SetPreset when item == null && PresetOf(storage) != ContainerContentsSetup.PresetUse.Unsaid:
                    return SetPreset(storage, edit.Amount > 0);

                case ObjectContentsAction.Add when item == null:
                    return Add(storage, edit, isSandboxPlayer, resolveItem);

                default:
                    return "That can't be done to it.";
            }
        }

        /// <summary>
        /// Operations an edit costs its sender: one per item it may spawn, so switching a preset on costs what it packs.
        /// </summary>
        public static int OperationCost(GameObject root, ObjectContentsEdit edit)
        {
            switch ((ObjectContentsAction)edit.Action)
            {
                case ObjectContentsAction.Add:
                    return Mathf.Clamp(edit.Amount, 1, MaxAdd);

                case ObjectContentsAction.SetPreset when TryResolve(root, edit.Path, out AttachedContainer storage, out _):
                    ContainerStartingContents preset = ContainerStartingContents.Of(storage);
                    return preset == null ? 1 : Mathf.Max(1, preset.Items.Count);

                default:
                    return 1;
            }
        }

        private static ContainerContentsSetup.PresetUse PresetOf(AttachedContainer storage)
        {
            ContainerStartingContents preset = ContainerStartingContents.Of(storage);
            if (preset == null)
                return ContainerContentsSetup.PresetUse.Unsaid;

            return preset.UsesPreset ? ContainerContentsSetup.PresetUse.On : ContainerContentsSetup.PresetUse.Off;
        }

        /// <summary>Whether the storage is that of an item a preset packed, or is somewhere inside one.</summary>
        private static bool IsInPreset(AttachedContainer storage)
        {
            for (int depth = 0; storage != null && depth <= MaxDepth; depth++)
            {
                Item holder = storage.GetComponentInParent<Item>(true);
                if (holder == null)
                    return false;

                if (ContainerStartingContents.PackedUnits(holder) > 0)
                    return true;

                storage = holder.Container;
            }

            return false;
        }

        private static void Empty(AttachedContainer storage)
        {
            foreach (Item stored in storage.Items.Where(stored => stored != null).ToArray())
            {
                int packed = ContainerStartingContents.PackedUnits(stored);
                if (packed == 0)
                    ItemLifecycle.ServerDelete(stored);
                else if (stored.StackCount > packed)
                    stored.SetStackCount(packed);
            }
        }

        private static string SetPreset(AttachedContainer storage, bool on)
        {
            ContainerContentsSetup.SetPreset(storage, on);
            int leftOut = on ? ContainerStartingContents.Of(storage).LeftOut : 0;
            return leftOut > 0 ? $"No room for {leftOut} of the preset's items." : null;
        }

        private static string Add(AttachedContainer storage, ObjectContentsEdit edit, bool isSandboxPlayer, Func<string, ItemObjectSo> resolveItem)
        {
            ItemObjectSo asset = string.IsNullOrEmpty(edit.AssetName) ? null : resolveItem(edit.AssetName);
            if (asset == null || !Assets.Get<GameObject>(asset.PrefabAsset).TryGetComponent(out Item prefab))
                return "That isn't an item.";

            if (isSandboxPlayer && MapEditorSandboxRules.IsDeniedAsset(asset.NameString))
                return MapEditorSandboxRules.DeniedMessage;

            int added = ContainerFill.Add(storage, prefab, Mathf.Clamp(edit.Amount, 1, MaxAdd));
            return added > 0 ? null : $"{asset.NameString} doesn't fit in there.";
        }

        private static void AddItems(AttachedContainer storage, string storagePath, int depth, bool inPreset,
            List<ObjectContentsRow> rows, TileSubSystem tiles)
        {
            foreach (Item item in storage.Items.Where(item => item != null).OrderBy(item => storage.PositionOf(item).y)
                         .ThenBy(item => storage.PositionOf(item).x))
            {
                if (rows.Count >= MaxRows)
                    return;

                string path = ItemPath(storagePath, storage.PositionOf(item));
                List<AttachedContainer> nested = depth < MaxDepth ? StoragesOf(item.gameObject) : new List<AttachedContainer>();
                int packed = inPreset ? Mathf.Max(1, item.StackCount) : ContainerStartingContents.PackedUnits(item);
                rows.Add(new ObjectContentsRow
                {
                    Path = path,
                    Label = item.Name,
                    IsStorage = false,
                    Depth = depth,
                    Count = item.StackCount,
                    Max = item.IsStackable ? item.MaxStackSize : 1,
                    PresetCount = packed,
                    AddPath = nested.Count > 0 && packed == 0 ? path + Separator + nested[0].SetupKey : string.Empty,
                    AssetName = (tiles != null && item.Asset != null ? tiles.GetSavedAsset(item.Asset.Id, null)?.NameString : null)
                        ?? string.Empty,
                });

                foreach (AttachedContainer inner in nested)
                    AddItems(inner, path + Separator + inner.SetupKey, depth + 1, packed > 0, rows, tiles);
            }
        }

        private static bool TryParseSegment(string segment, out string key, out Vector2Int? slot)
        {
            key = segment;
            slot = null;
            int mark = segment.LastIndexOf(SlotMark);
            if (mark < 0)
                return segment.Length > 0;

            key = segment[..mark];
            string[] xy = segment[(mark + 1)..].Split(',');
            if (key.Length == 0 || xy.Length != 2
                || !int.TryParse(xy[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                || !int.TryParse(xy[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                return false;

            slot = new Vector2Int(x, y);
            return true;
        }

        private static string StorageLabel(AttachedContainer storage)
        {
            const string cloneSuffix = "(Clone)";
            string name = storage.gameObject.name;
            if (name.EndsWith(cloneSuffix, StringComparison.Ordinal))
                name = name[..^cloneSuffix.Length].TrimEnd();

            return MapEditorCatalog.PaletteLabel(name);
        }
    }
}
