using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.ObjectSettings;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a Select-tool click on a placed vent opens its Settings panel, a change made there reaches the vent through
    // the server and undo takes it back; an airlock can be set to open only when used · Not cheaper because: the panel
    // talks to the server by broadcast and records through the editor's setup tracker, which only a running host has
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorObjectSettingsScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Where testroom.json puts its vent and its airlock.
        private static readonly Vector2Int VentTile = new(1, 0);
        private static readonly Vector2Int AirlockTile = new(3, -1);

        private readonly List<InputDevice> _silenced = new();
        private InputSettings.EditorInputBehaviorInPlayMode _behaviourBefore;
        private InputSettings.BackgroundBehavior _backgroundBefore;
        private MapEditorSubSystem _editor;
        private Mouse _mouse;

        [UnityTest]
        public IEnumerator SelectingAVent_OpensItsSettings_AndAnEditIsAnUndoStep()
        {
            ChangesRoom = true;
            VentController vent = Object.FindObjectsByType<VentController>(FindObjectsSortMode.None)
                .First(candidate => Vector3.Distance(candidate.transform.position, new Vector3(VentTile.x, 0f, VentTile.y)) < 0.5f);
            int targetBefore = vent.TargetPressureKpa;

            yield return SetUpEditor(VentTile);
            try
            {
                yield return MouseAt(VentTile, pressed: true);
                yield return MouseAt(VentTile, pressed: false);

                MapEditorObjectSettingsPanel panel = null;
                yield return WaitFor(() => (panel = Panel()) != null && panel.IsShown, "the click opened the vent's settings");
                VisualElement root = PanelRoot();
                yield return WaitFor(() => root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value") != null,
                    "the panel lists the vent's room target");

                root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value").value = "150";
                yield return WaitFor(() => vent.TargetPressureKpa == 150, "typing a target set the vent");

                root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value").value = "900";
                yield return WaitFor(() => vent.TargetPressureKpa == 200, "a target past the range stops at the vent's 200 kPa");

                ((MapEditorView.SwitchRow)root.Q("object-setting-atmos-device-enabled")).Value = false;
                yield return WaitFor(() => !vent.IsEnabled, "the switch turned the vent off");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => vent.IsEnabled, "undo turns it back on");
                Invoke("OnUndoRequested");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => vent.TargetPressureKpa == targetBefore, "and puts the target back");
            }
            finally
            {
                TearDownEditor();
            }
        }

        [UnityTest]
        public IEnumerator AnAirlockSetToOpenOnlyWhenUsed_LeavesTheProximityService()
        {
            ChangesRoom = true;
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None)
                .First(candidate => Vector3.Distance(candidate.transform.position, new Vector3(AirlockTile.x, 0f, AirlockTile.y)) < 0.5f);
            Assert.IsTrue(door.OpensOnApproach, "the testroom's airlock starts opening on approach");
            int registered = AirLockProximityService.Instance.RegisteredCount;

            yield return SetUpEditor(AirlockTile);
            try
            {
                int clientId = InstanceFinder.ClientManager.Connection.ClientId;
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(door.gameObject, clientId, "airlockApproach", "opensOnApproach", "false"));
                Assert.IsFalse(door.OpensOnApproach);
                Assert.AreEqual(registered - 1, AirLockProximityService.Instance.RegisteredCount, "walking up no longer opens it");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => door.OpensOnApproach, "undo makes it open on approach again");
                Assert.AreEqual(registered, AirLockProximityService.Instance.RegisteredCount);
            }
            finally
            {
                TearDownEditor();
            }
        }

        private MapEditorObjectSettingsPanel Panel()
        {
            object tool = typeof(MapEditorSubSystem).GetField("_selectTool", Private).GetValue(_editor);
            return (tool as MapEditorSelectTool)?.Settings;
        }

        private VisualElement PanelRoot() => _editor.GetComponent<UIDocument>().rootVisualElement.Q("object-settings");

        private IEnumerator SetUpEditor(Vector2Int focus)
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
            _mouse = InputSystem.AddDevice<Mouse>("MapEditorObjectSettingsScenarioMouse");

            Invoke("SetActive", true);
            yield return Hold(0.3f);

            // From nearly straight above, and without the editor's panels, which cover a batch run's small screen.
            MapEditorSession session = (MapEditorSession)typeof(MapEditorSubSystem).GetField("_session", Private).GetValue(_editor);
            session.CenterOn(new Vector3(focus.x, 0f, focus.y));
            typeof(MapEditorSession).GetField("_pitchTarget", Private).SetValue(session, 80f);
            session.Settle();
            MapEditorViewModel view = (MapEditorViewModel)typeof(MapEditorSubSystem).GetField("_viewModel", Private).GetValue(_editor);
            // Rooms (where the last scenario may have left it) takes its own clicks.
            view.OpenSubTab(MapEditorSubcategory.Machines);
            view.HideUI = true;
            view.NotifyChanged();
            Invoke("OnToolSelected", MapEditorTool.Select);
            int clientId = InstanceFinder.ClientManager.Connection.ClientId;
            yield return WaitFor(() => _editor.SetupTracker.IsEditing(clientId), "the server knows the editor is open");
            yield return MouseAt(focus, pressed: false);
            yield return WaitFor(() => !_editor.MouseOverUI, "nothing covers the click", 15f);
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
            InputSystem.QueueStateEvent(_mouse, state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, pressed));
            _mouse.MakeCurrent();
            yield return null;
        }

        private void Invoke(string method, params object[] arguments) =>
            typeof(MapEditorSubSystem).GetMethod(method, Private).Invoke(_editor, arguments);
    }
}
