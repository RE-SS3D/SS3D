using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor.ObjectSettings;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Puts new items straight into a placed storage, shut or open: a locker, crate, parcel, bag or toolbox (click and hold
    /// one in the map editor; <see cref="ObjectContents.StoragesOf"/> says what counts). What it has no room for spills onto the floor in front of it. What it holds is its saved setup, so undo and
    /// redo are the setup change it made (<see cref="SetObjectSetupCommand"/>) and the spilled items' placing.
    /// </summary>
    public sealed class StoreItemsCommand : IMapEditorCommand, IReportsChange, IToastsResult
    {
        /// <summary>The most one command adds; a locker holds fewer, but a client may ask for anything.</summary>
        public const int MaxAmount = 999;

        /// <summary>The most one command spills: two layers of <see cref="SpillSpot"/>'s six places.</summary>
        public const int MaxSpill = 12;

        private const float SpillSpacing = 0.3f;

        private readonly string _itemName;
        private readonly string _lockerName;
        private readonly Vector3 _position;
        private readonly Direction _direction;
        private readonly int _amount;
        private readonly SavedSetupEntry[] _setup;

        // Set by the first Apply.
        private CompoundCommand _change;

        /// <param name="lockerName">The locker's or parcel's asset.</param>
        /// <param name="position">Where it is, as its other commands name it (<see cref="For"/>).</param>
        /// <param name="setup">A Dropper copy's setup (a filled bag), which each added item carries; null for the default.</param>
        public StoreItemsCommand(string itemName, int amount, string lockerName, Vector3 position, Direction direction,
            SavedSetupEntry[] setup = null)
        {
            _itemName = itemName;
            _amount = ClampAmount(amount);
            _lockerName = lockerName;
            _position = position;
            _direction = direction;
            _setup = setup;
        }

        public bool Changed => _change != null;

        public string Toast { get; private set; }

        public static int ClampAmount(int amount) => Mathf.Clamp(amount, 1, MaxAmount);

        /// <summary>What a client sends to add <paramref name="amount"/> of <paramref name="item"/> to <paramref name="target"/>.</summary>
        public static MapEditorCommandDto For(GameObject target, ItemObjectSo item, int amount)
        {
            if (target.TryGetComponent(out PlacedTileObject tile))
            {
                return new StoreItemsCommand(item.NameString, amount, tile.NameString,
                    new Vector3(tile.WorldOrigin.x, 0f, tile.WorldOrigin.y), tile.Direction).ToDto();
            }

            return new StoreItemsCommand(item.NameString, amount, target.GetComponent<PlacedItemObject>().NameString,
                target.transform.position, Direction.North).ToDto();
        }

        /// <summary>The first storage of a placed object (<see cref="ObjectContents.StoragesOf"/>); null for one with none.</summary>
        public static AttachedContainer StorageOf(GameObject placed)
        {
            if (placed == null || (!placed.TryGetComponent(out PlacedTileObject _) && !placed.TryGetComponent(out PlacedItemObject _)))
                return null;

            List<AttachedContainer> storages = ObjectContents.StoragesOf(placed);
            return storages.Count > 0 ? storages[0] : null;
        }

        /// <summary>What the map editor calls <paramref name="placed"/>: "locker", "parcel", else its palette name.</summary>
        public static string NounFor(GameObject placed)
        {
            if (placed == null || placed.TryGetComponent(out Locker _))
                return "locker";

            if (placed.TryGetComponent(out Parcel _))
                return "parcel";

            string name = placed.TryGetComponent(out PlacedItemObject item) ? item.NameString
                : placed.TryGetComponent(out PlacedTileObject tile) ? tile.NameString : null;
            return string.IsNullOrEmpty(name) ? "storage" : MapEditorCatalog.PaletteLabel(name);
        }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.StoreItems,
                AssetName = _itemName,
                SecondaryAssetName = _lockerName,
                Position = _position,
                Direction = _direction,
                Amount = _amount,
                Setup = _setup,
            };

        public void Apply(MapEditorCommandContext ctx)
        {
            if (_change != null)
            {
                _change.Apply(ctx);
                return;
            }

            GenericObjectSo target = ctx.ResolveAsset(_lockerName);
            GameObject locker = MapEditorSetupCopy.FindPlaced(ctx.Map, target, target is ItemObjectSo, _position, _direction);
            AttachedContainer storage = StorageOf(locker);
            if (storage == null || ctx.ResolveAsset(_itemName) is not ItemObjectSo item
                || !Assets.Get<GameObject>(item.PrefabAsset).TryGetComponent(out Item prefab))
            {
                return;
            }

            SavedSetupEntry[] before = ObjectSetup.Capture(locker);
            int added = ContainerFill.Add(storage, prefab, _amount, _setup);
            Toast = added > 0 ? $"Put {added} × {_itemName} in the {NounFor(locker)}" : null;

            List<IMapEditorCommand> changes = new();
            if (SetObjectSetupCommand.TryCreate(locker, before, ObjectSetup.Capture(locker), out SetObjectSetupCommand stored))
                changes.Add(stored);

            Spill(ctx, locker.transform, Mathf.Min(_amount - added, MaxSpill), changes);
            if (changes.Count > 0)
                _change = new CompoundCommand(changes.ToArray());
        }

        public void Revert(MapEditorCommandContext ctx) => _change?.Revert(ctx);

        private void Spill(MapEditorCommandContext ctx, Transform locker, int amount, List<IMapEditorCommand> changes)
        {
            // Another spot first each time, so one click after another doesn't drop everything in the same place.
            int first = Random.Range(0, MaxSpill / 2);
            for (int i = 0; i < amount; i++)
            {
                int spot = (first + i) % MaxSpill;
                PlaceItemCommand place = new(_itemName, SpillSpot(locker, spot), _direction, _setup, Random.Range(0f, 360f));
                place.Apply(ctx);
                if (place.Changed)
                    changes.Add(place);
            }
        }

        // Three across and two deep in front of the door, then a layer above.
        private static Vector3 SpillSpot(Transform locker, int index)
        {
            float across = ((index % 3) - 1) * SpillSpacing;
            float ahead = 0.5f + (index / 3 % 2 * SpillSpacing);
            float up = 0.05f + (index / 6 * SpillSpacing);
            // Level with the floor, however a parcel happens to lie.
            float yaw = locker.eulerAngles.y;
            return locker.position + (Quaternion.Euler(0f, yaw, 0f) * new Vector3(across, up, ahead));
        }
    }
}
