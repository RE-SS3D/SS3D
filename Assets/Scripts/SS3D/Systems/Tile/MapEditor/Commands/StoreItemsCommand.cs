using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Puts new items straight into a placed locker, shut or open (click and hold a locker in the map editor). What it has no
    /// room for spills onto the floor in front of it. What the locker holds is its saved setup, so undo and redo are the
    /// setup change it made (<see cref="SetObjectSetupCommand"/>) and the spilled items' placing.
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

        /// <param name="position">The locker's tile, as its other commands name it (<see cref="For"/>).</param>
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

        /// <summary>What a client sends to add <paramref name="amount"/> of <paramref name="item"/> to <paramref name="locker"/>.</summary>
        public static MapEditorCommandDto For(PlacedTileObject locker, ItemObjectSo item, int amount) =>
            new StoreItemsCommand(item.NameString, amount, locker.NameString,
                new Vector3(locker.WorldOrigin.x, 0f, locker.WorldOrigin.y), locker.Direction).ToDto();

        /// <summary>The storage of a placed locker; null for anything else.</summary>
        public static AttachedContainer StorageOf(GameObject placed) =>
            placed != null && placed.TryGetComponent(out Locker _) ? placed.GetComponentInChildren<AttachedContainer>(true) : null;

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

            GameObject locker = MapEditorSetupCopy.FindPlaced(ctx.Map, ctx.ResolveAsset(_lockerName), false, _position, _direction);
            AttachedContainer storage = StorageOf(locker);
            if (storage == null || ctx.ResolveAsset(_itemName) is not ItemObjectSo item
                || !Assets.Get<GameObject>(item.PrefabAsset).TryGetComponent(out Item prefab))
            {
                return;
            }

            SavedSetupEntry[] before = ObjectSetup.Capture(locker);
            int added = ContainerFill.Add(storage, prefab, _amount, _setup);
            Toast = added > 0 ? $"Put {added} × {_itemName} in the locker" : null;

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

        // Three across and two deep in front of the door, then a layer above. Low, so each comes to rest near enough to its
        // spot for undo to find it.
        private static Vector3 SpillSpot(Transform locker, int index)
        {
            float across = ((index % 3) - 1) * SpillSpacing;
            float ahead = 0.5f + (index / 3 % 2 * SpillSpacing);
            float up = 0.05f + (index / 6 * SpillSpacing);
            return locker.position + (locker.right * across) + (locker.forward * ahead) + (Vector3.up * up);
        }
    }
}
