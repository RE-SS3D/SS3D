using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// With an item in hand, a press on a storage (a locker, crate, parcel, bag or toolbox: <see cref="StoreItemsCommand.StorageOf"/>)
    /// puts it inside instead of on the floor: one for a click, and while the
    /// button is held the wheel changes how many (Shift: ten at a time). Letting go adds them, wherever the cursor is by then.
    /// The count stops at what fits; with a full locker it counts what spills out in front of it instead.
    /// </summary>
    internal sealed class ConstructionLockerFill
    {
        private const int FastStep = 10;

        private GameObject _locker;
        private string _noun = "locker";
        private AttachedContainer _storage;
        private ItemObjectSo _asset;
        private Item _item;
        private int _room;
        private bool _spills;
        private float _wheel;

        private bool _shown;
        private int _writtenFor;
        private string _readout;
        private string _hint;

        /// <summary>The cursor is on a locker with an item to put in it, or holds one: the ghost stays away.</summary>
        public bool IsOnLocker => _locker != null;

        /// <summary>The button went down on a locker and is still held: the wheel counts, it doesn't zoom.</summary>
        public bool IsHeld { get; private set; }

        public int Amount { get; private set; }

        /// <summary>Wheel notches to an amount, kept between 1 and <paramref name="room"/>; a part of a notch waits in <paramref name="wheel"/>.</summary>
        public static int Scrolled(int amount, int room, ref float wheel, bool fast)
        {
            int notches = (int)wheel;
            wheel -= notches;
            return Mathf.Clamp(amount + (notches * (fast ? FastStep : 1)), 1, Mathf.Max(1, room));
        }

        /// <summary>Runs every frame. <paramref name="held"/>: the item to place, null when a press wouldn't place one.</summary>
        public void Track(MapEditorSubSystem editor, ConstructionDragFeedback feedback, ItemObjectSo held)
        {
            if (IsHeld)
                Scroll(editor);
            else
                Look(editor, held);

            if (_locker != null)
            {
                Write();
                feedback.Show(editor, _readout, _hint);
                _shown = true;
            }
            else if (_shown)
            {
                _shown = false;
                feedback.Clear(editor);
            }
        }

        /// <summary>The button went down: true when it was on a locker, so the press places nothing else. Starts the count.</summary>
        public bool Press(MapEditorSubSystem editor)
        {
            if (_locker == null)
                return false;

            _room = Mathf.Min(ContainerFill.Room(_storage, _item), StoreItemsCommand.MaxAmount);
            _spills = _room == 0;
            if (_spills && ContainerFill.FreeSlots(_storage) > 0)
            {
                editor.ShowLocalToast($"{_asset.NameString} doesn't fit in a {_noun}");
                return true;
            }

            if (_spills)
                _room = StoreItemsCommand.MaxSpill;

            IsHeld = true;
            Amount = 1;
            _wheel = 0f;
            return true;
        }

        /// <summary>What letting go now adds; false when the locker went away meanwhile.</summary>
        public bool TryGetCommand(out MapEditorCommandDto command)
        {
            command = default;
            if (!IsHeld || _locker == null)
                return false;

            command = StoreItemsCommand.For(_locker, _asset, Amount);
            return true;
        }

        /// <summary>The button was let go, or the gesture cancelled.</summary>
        public void Release()
        {
            IsHeld = false;
            Amount = 0;
        }

        private void Scroll(MapEditorSubSystem editor)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || editor.MouseOverUI)
                return;

            // Some systems turn the wheel sideways while Shift is held.
            Vector2 scroll = mouse.scroll.ReadValue();
            _wheel += Mathf.Abs(scroll.y) >= Mathf.Abs(scroll.x) ? scroll.y : scroll.x;
            Keyboard keyboard = Keyboard.current;
            Amount = Scrolled(Amount, _room, ref _wheel, keyboard != null && keyboard.shiftKey.isPressed);
        }

        private void Look(MapEditorSubSystem editor, ItemObjectSo held)
        {
            if (held != _asset)
            {
                _asset = held;
                _item = held != null ? Assets.Get<GameObject>(held.PrefabAsset).GetComponent<Item>() : null;
            }

            GameObject locker = held != null && !editor.IsOrbiting && !editor.MouseOverUI
                ? ConstructionItemPick.StorageUnderCursor(editor.PickCamera)
                : null;
            // A parcel set on a parcel lies on it, as any item does on a surface; it doesn't go inside.
            if (locker != null && locker.TryGetComponent(out Parcel _) && _item != null && _item.TryGetComponent(out Parcel _))
                locker = null;

            if (locker != _locker)
            {
                _locker = locker;
                _storage = StoreItemsCommand.StorageOf(locker);
                _noun = StoreItemsCommand.NounFor(locker);
                _readout = null;
            }
        }

        // Written again only when the amount changes, not every frame.
        private void Write()
        {
            if (_readout != null && _writtenFor == Amount)
                return;

            _writtenFor = Amount;
            if (!IsHeld)
            {
                _readout = $"into the {_noun}";
                _hint = $"Click to put it in the {_noun} · hold and scroll to add more";
                return;
            }

            int each = ContainerFill.UnitsEach(_item);
            string units = each > 1 ? $" ({Amount * each})" : string.Empty;
            _readout = $"× {Amount}{units} {(_spills ? "in front of" : "into")} the {_noun}";
            _hint = $"{Amount} of up to {_room} · scroll to change, Shift: by {FastStep} · let go to add · right-click cancels";
        }
    }
}
