using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: on Rooms, pressing on one tile and letting go on another paints the whole line between them into a new
    // room, as floors drag, and undo takes it back · Not cheaper because: the bug was the editor reading a release-only
    // input action as the press, which only a running editor with a mouse shows
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorRoomPaintScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Vector2Int StrokeStart = new(0, -2);
        private static readonly Vector2Int StrokeEnd = new(2, -2);

        private readonly List<InputDevice> _silenced = new();
        private InputSettings.EditorInputBehaviorInPlayMode _behaviourBefore;
        private InputSettings.BackgroundBehavior _backgroundBefore;
        private MapEditorSubSystem _editor;
        private Mouse _mouse;

        private static TileMap Map => SubSystems.Get<TileSubSystem>().CurrentMap;

        [UnityTest]
        public IEnumerator DraggingOnRooms_PaintsEveryTileOfTheStroke()
        {
            ChangesRoom = true;
            yield return SetUpEditor();
            try
            {
                ushort before = AreaAt(StrokeStart);
                yield return MouseAt(StrokeStart, pressed: false);
                yield return MouseAt(StrokeStart, pressed: true);
                yield return MouseAt(StrokeStart + Vector2Int.right, pressed: true);
                yield return MouseAt(StrokeEnd, pressed: true);
                yield return MouseAt(StrokeEnd, pressed: false);

                yield return WaitFor(() => AreaAt(StrokeStart) != before, "the stroke made a room");
                ushort room = AreaAt(StrokeStart);
                for (int x = StrokeStart.x; x <= StrokeEnd.x; x++)
                    Assert.AreEqual(room, AreaAt(new Vector2Int(x, StrokeStart.y)), $"tile {x} is in the stroke's room");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => AreaAt(StrokeEnd) == before, "undo takes the stroke back");
            }
            finally
            {
                TearDownEditor();
            }
        }

        private static ushort AreaAt(Vector2Int tile) =>
            Map.TryGetAreaId(new TileCoord(Map.MapId, tile), out ushort area) ? area : (ushort)0;

        private IEnumerator SetUpEditor()
        {
            _editor = SubSystems.Get<MapEditorSubSystem>();

            // Nobody has the game view focused in a batch run, and then the Input System drops what a mouse does.
            _behaviourBefore = InputSystem.settings.editorInputBehaviorInPlayMode;
            _backgroundBefore = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (InputDevice device in InputSystem.devices.Where(device => device is Mouse && device.enabled))
                _silenced.Add(device);
            _silenced.ForEach(device => InputSystem.DisableDevice(device));
            _mouse = InputSystem.AddDevice<Mouse>("MapEditorRoomPaintScenarioMouse");

            Invoke("SetActive", true);
            yield return Hold(0.3f);

            // From nearly straight above, and without the editor's panels, which cover a batch run's small screen.
            MapEditorSession session = (MapEditorSession)typeof(MapEditorSubSystem).GetField("_session", Private).GetValue(_editor);
            session.CenterOn(new Vector3(1f, 0f, -2f));
            typeof(MapEditorSession).GetField("_pitchTarget", Private).SetValue(session, 80f);
            session.Settle();
            MapEditorViewModel view = (MapEditorViewModel)typeof(MapEditorSubSystem).GetField("_viewModel", Private).GetValue(_editor);
            view.OpenSubTab(MapEditorSubcategory.Rooms);
            view.HideUI = true;
            view.NotifyChanged();
            // No room picked: the stroke makes a new one.
            Invoke("OnRoomPaletteSelected", (ushort)0);
            yield return MouseAt(StrokeStart, pressed: false);
            yield return WaitFor(() => !_editor.MouseOverUI, "nothing covers the stroke", 15f);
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

        /// <summary>One frame with the cursor on <paramref name="tile"/>'s floor.</summary>
        private IEnumerator MouseAt(Vector2Int tile, bool pressed)
        {
            MouseState state = new() { position = _editor.PickCamera.WorldToScreenPoint(new Vector3(tile.x, 0f, tile.y)) };
            InputSystem.QueueStateEvent(_mouse, state.WithButton(MouseButton.Left, pressed));
            _mouse.MakeCurrent();
            yield return null;
        }

        private void Invoke(string method, params object[] arguments) =>
            typeof(MapEditorSubSystem).GetMethod(method, Private).Invoke(_editor, arguments);
    }
}
