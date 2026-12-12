using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: with an item picked in the map editor, holding the mouse on a locker and turning the wheel puts that many
    // inside, shut or open, without zooming or leaving one on the floor; undo takes them out, a right click cancels, the
    // count stops at what fits, a full locker spills instead, and stacks fill up · Not cheaper because: the press, the pick under the cursor, the
    // editor's RPC and the items' spawns only meet in a running session
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorLockerScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Vector3 LockerCell = new(1f, 0f, -2f);

        private readonly List<InputDevice> _silenced = new();
        private InputSettings.EditorInputBehaviorInPlayMode _behaviourBefore;
        private InputSettings.BackgroundBehavior _backgroundBefore;
        private MapEditorSubSystem _editor;
        private ConstructionHologramManager _holograms;
        private MapEditorSession _session;
        private Mouse _mouse;
        private Locker _locker;
        private AttachedContainer _storage;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator HoldingAnItemOnALocker_PutsAsManyInAsTheWheelSays()
        {
            ChangesRoom = true;
            yield return SetUpEditor();
            try
            {
                Pick("Medkit");
                int loose = LooseItems();
                float distance = CameraDistance();
                yield return HoldOnLocker(wheelNotches: 4);
                Assert.AreEqual(distance, CameraDistance(), 0.001f, "The wheel counts, it doesn't zoom");
                Assert.AreEqual(0, _storage.ItemCount, "Nothing goes in before the button is let go");
                yield return Mouse(pressed: false);
                yield return WaitFor(() => _storage.ItemCount == 5, "one for the press and one per notch go in the shut locker");
                Assert.AreEqual(loose, LooseItems(), "None is left on the floor");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => _storage.ItemCount == 0, "one undo takes them all out");
                Invoke("OnRedoRequested");
                yield return WaitFor(() => _storage.ItemCount == 5, "redo puts them back");
                yield return Hold(0.3f);

                yield return HoldOnLocker(wheelNotches: 2);
                yield return Mouse(pressed: true, right: true);
                yield return Mouse(pressed: false);
                yield return Hold(0.5f);
                Assert.AreEqual(5, _storage.ItemCount, "A right click cancels");

                _locker.IsOpen.Value = true;
                yield return Hold(0.5f);
                Pick("Crowbar");
                yield return HoldOnLocker(wheelNotches: 40);
                yield return Mouse(pressed: false);
                yield return WaitFor(() => _storage.ItemCount == 16, "the count stops at the slots left");
                LockerContents contents = _storage.GetComponent<LockerContents>();
                yield return WaitFor(() => contents.ShownCount == 16, "they drop onto the heap of the open locker");
                yield return WaitFor(() => !contents.IsMoving, "the heap comes to rest", 10f);

                yield return HoldOnLocker(wheelNotches: 2);
                yield return Mouse(pressed: false);
                yield return WaitFor(() => LooseItems() == loose + 3, "a full locker spills the new ones on the floor");
                Assert.AreEqual(16, _storage.ItemCount, "A full locker takes no more");
                yield return Hold(1f);

                Invoke("OnUndoRequested");
                yield return WaitFor(() => LooseItems() == loose, "one undo takes the spilled ones away");
                Assert.AreEqual(16, _storage.ItemCount, "and leaves the locker full");
            }
            finally
            {
                TearDownEditor();
            }
        }

        [UnityTest]
        public IEnumerator AStackableItem_FillsUpItsStacks()
        {
            ChangesRoom = true;
            yield return SetUpEditor();
            try
            {
                Pick("SteelSheet");
                yield return HoldOnLocker(wheelNotches: 2);
                yield return Mouse(pressed: false);
                yield return WaitFor(() => Units() > 0, "the sheets go in");
                int each = Units() / 3;
                Assert.Greater(each, 1, "each is a whole stack, as the editor places it");
                int max = _storage.Items.First().MaxStackSize;
                yield return Hold(0.3f);

                yield return HoldOnLocker(wheelNotches: 3);
                yield return Mouse(pressed: false);
                yield return WaitFor(() => Units() == each * 7, "more sheets top up what is there");
                Assert.AreEqual(Mathf.CeilToInt(each * 7f / (max / each * each)), _storage.ItemCount, "in as few stacks as they fit");
            }
            finally
            {
                TearDownEditor();
            }
        }

        private IEnumerator SetUpEditor()
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Locker"), LockerCell, Direction.South, true, false,
                false, out GameObject placed), "The locker places");
            _locker = placed.GetComponent<Locker>();
            _storage = placed.GetComponentInChildren<AttachedContainer>();
            _editor = SubSystems.Get<MapEditorSubSystem>();
            _holograms = (ConstructionHologramManager)typeof(MapEditorSubSystem).GetField("_hologramManager", Private).GetValue(_editor);
            _session = (MapEditorSession)typeof(MapEditorSubSystem).GetField("_session", Private).GetValue(_editor);

            // Nobody has the game view focused in a batch run, and then the Input System drops what a mouse does.
            _behaviourBefore = InputSystem.settings.editorInputBehaviorInPlayMode;
            _backgroundBefore = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (InputDevice device in InputSystem.devices.Where(device => device is Mouse && device.enabled))
                _silenced.Add(device);
            _silenced.ForEach(device => InputSystem.DisableDevice(device));
            _mouse = InputSystem.AddDevice<Mouse>("MapEditorLockerScenarioMouse");

            Invoke("SetActive", true);
            yield return Hold(0.3f);

            // From nearly straight above, clear of the room's walls, and without the editor's panels, which cover the
            // middle of a batch run's small screen (F7 hides them).
            _session.CenterOn(_locker.transform.position);
            typeof(MapEditorSession).GetField("_pitchTarget", Private).SetValue(_session, 80f);
            _session.Settle();
            MapEditorViewModel view = (MapEditorViewModel)typeof(MapEditorSubSystem).GetField("_viewModel", Private).GetValue(_editor);
            view.HideUI = true;
            view.NotifyChanged();
            yield return Mouse(pressed: false);
            // The round's opening screens may still be fading over the first scenario after a boot.
            yield return WaitFor(() => !_editor.MouseOverUI, "nothing covers the locker", 15f);
        }

        private void TearDownEditor()
        {
            if (_editor.IsActive)
                Invoke("SetActive", false);
            InputSystem.RemoveDevice(_mouse);
            _silenced.ForEach(device => InputSystem.EnableDevice(device));
            _silenced.Clear();
            InputSystem.settings.editorInputBehaviorInPlayMode = _behaviourBefore;
            InputSystem.settings.backgroundBehavior = _backgroundBefore;
        }

        private void Pick(string item) => _holograms.SetSelectedObject(Tiles.GetAsset(item));

        private IEnumerator HoldOnLocker(int wheelNotches)
        {
            yield return Mouse(pressed: false);
            yield return Mouse(pressed: false);
            yield return Mouse(pressed: true);
            for (int i = 0; i < wheelNotches; i++)
                yield return Mouse(pressed: true, wheel: 1f);
            yield return Mouse(pressed: true);
        }

        /// <summary>One frame with the cursor on the locker's top.</summary>
        private IEnumerator Mouse(bool pressed, bool right = false, float wheel = 0f)
        {
            Bounds body = _locker.GetComponent<Collider>().bounds;
            Vector3 top = new(body.center.x, body.max.y, body.center.z);
            MouseState state = new() { position = _editor.PickCamera.WorldToScreenPoint(top), scroll = new Vector2(0f, wheel) };
            state = state.WithButton(MouseButton.Left, pressed).WithButton(MouseButton.Right, right);
            InputSystem.QueueStateEvent(_mouse, state);
            _mouse.MakeCurrent();
            yield return null;
        }

        private int Units() => _storage.Items.Sum(item => item.StackCount);

        private static int LooseItems() => Object.FindObjectsByType<PlacedItemObject>(FindObjectsSortMode.None).Length;

        private float CameraDistance() => (float)typeof(MapEditorSession).GetField("_distanceTarget", Private).GetValue(_session);

        private void Invoke(string method, params object[] arguments) =>
            typeof(MapEditorSubSystem).GetMethod(method, Private).Invoke(_editor, arguments);
    }
}
