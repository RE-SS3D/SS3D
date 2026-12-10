using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Puts new items straight into a placed locker, shut or open (click and hold a locker in the map editor). What the
    /// locker holds is its saved setup, so undo and redo are the setup change it made (<see cref="SetObjectSetupCommand"/>).
    /// </summary>
    public sealed class StoreItemsCommand : IMapEditorCommand, IReportsChange, IToastsResult
    {
        /// <summary>The most one command adds; a locker holds fewer, but a client may ask for anything.</summary>
        public const int MaxAmount = 999;

        private readonly string _itemName;
        private readonly string _lockerName;
        private readonly Vector3 _position;
        private readonly Direction _direction;
        private readonly int _amount;
        private readonly SavedSetupEntry[] _setup;

        // Set by the first Apply.
        private SetObjectSetupCommand _change;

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
            Toast = added == _amount
                ? $"Put {added} × {_itemName} in the locker"
                : $"Only {added} of {_amount} × {_itemName} fit in the locker";
            SetObjectSetupCommand.TryCreate(locker, before, ObjectSetup.Capture(locker), out _change);
        }

        public void Revert(MapEditorCommandContext ctx) => _change?.Revert(ctx);
    }
}
