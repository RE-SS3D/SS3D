using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Interactions;
using SS3D.Systems.Tile;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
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
    // Guards: a Select-tool click on a placed vent opens its Settings panel, its focused number box holds the editor's hotkeys off, a change made there reaches the vent through
    // the server and undo takes it back; an airlock can be set to open only when used, or bolted open; a filter's gases,
    // an SMES's switches and charge and a generator's switch can be set; a locker's panel lists what it holds, and items
    // go in (into a bag in it too), come out and change stack through the server as undo steps; a locker type's preset is
    // on until switched off, and a map saves the switch and only what was added · Not cheaper because: the panel
    // talks to the server by broadcast and records through the editor's setup tracker, which only a running host has
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorObjectSettingsScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Where testroom.json puts its vent and its airlock.
        private static readonly Vector2Int VentTile = new(1, 0);
        private static readonly Vector2Int AirlockTile = new(3, -1);

        // An empty floor tile in testroom.json, as MapEditorLockerScenarios uses.
        private static readonly Vector2Int LockerTile = new(1, -2);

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

                // A focused number box holds the editor's hotkeys off, so typing 25 doesn't switch to the Room tool (5).
                root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value").Focus();
                yield return WaitFor(() => InputInterface.IsCapturingText, "a focused number box captures the keyboard");
                int ventId = panel.ObjectId;
                panel.Hide();
                Assert.IsFalse(InputInterface.IsCapturingText, "closing the panel gives the hotkeys back");
                panel.Show(ventId);
                yield return WaitFor(() => root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value") != null,
                    "the panel shows the vent again");

                root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value").value = "150";
                yield return WaitFor(() => vent.TargetPressureKpa == 150, "typing a target set the vent");

                root.Q<TextField>("object-setting-atmos-device-targetPressureKpa-value").value = "9000";
                yield return WaitFor(() => vent.TargetPressureKpa == AtmosPortConstants.VentMaxPressureKpa, "a target past the range stops at the vent's highest");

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

                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(door.gameObject, clientId, "airlockApproach", "open", "true"));
                yield return WaitFor(() => door.IsOpen, "the door opens");
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(door.gameObject, clientId, "airlockApproach", "bolted", "true"));
                Assert.IsTrue(door.IsBolted, "and is bolted open");
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(door.gameObject, clientId, "airlockApproach", "open", "false"));
                yield return WaitFor(() => !door.IsOpen, "a bolted door still closes from its setup");
                Assert.IsTrue(door.IsBolted, "and is bolted shut");
            }
            finally
            {
                TearDownEditor();
            }
        }

        [UnityTest]
        public IEnumerator FilterSmesAndGenerator_TakeTheirSettings()
        {
            ChangesRoom = true;
            GameObject filterObject = Place("AtmosFilterL2", new Vector3(2f, 0f, 4f));
            GameObject smesObject = Place("SMES", new Vector3(5f, 0f, 4f));
            GameObject generatorObject = Place("PacManGenerator", new Vector3(5f, 0f, 2f));
            AtmosFilterController filter = filterObject.GetComponent<AtmosFilterController>();
            SmesBattery smes = smesObject.GetComponent<SmesBattery>();
            GenericToggleInteractionTarget generator = generatorObject.GetComponent<GenericToggleInteractionTarget>();

            yield return SetUpEditor(new Vector2Int(4, 4));
            try
            {
                int clientId = InstanceFinder.ClientManager.Connection.ClientId;
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(filterObject, clientId, "atmos-device", "plasma", "true"));
                Assert.IsTrue(filter.IsSelected(AtmosConstants.Plasma), "the filter takes plasma");
                Assert.IsFalse(filter.IsSelected(AtmosConstants.Oxygen), "and nothing else");

                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(smesObject, clientId, "smes", "chargePercent", "40"));
                Assert.AreEqual(0.4f * smes.MaxCapacityKwh, smes.StoredEnergyKwh, 0.01f * smes.MaxCapacityKwh, "the SMES holds 40%");
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(smesObject, clientId, "smes", "outputOn", "false"));
                Assert.IsFalse(smes.IsOn, "its output is off");

                Assert.IsFalse(generator.GetState(), "the generator starts off");
                Assert.IsTrue(MapEditorObjectSettingsServer.Apply(generatorObject, clientId, "generator", "on", "true"));
                Assert.IsTrue(generator.GetState(), "and runs once switched on");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => !generator.GetState(), "undo stops the generator");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => smes.IsOn, "undo turns the SMES's output back on");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => smes.StoredEnergyKwh > 0.99f * smes.MaxCapacityKwh, "undo fills it again");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => !filter.IsSelected(AtmosConstants.Plasma), "undo clears the filter");
            }
            finally
            {
                TearDownEditor();
            }
        }

        [UnityTest]
        public IEnumerator ALockersContents_AreListed_FilledEmptiedAndUndone()
        {
            ChangesRoom = true;
            GameObject locker = Place("Locker", new Vector3(LockerTile.x, 0f, LockerTile.y));
            AttachedContainer storage = ObjectContents.StoragesOf(locker).Single();
            string path = storage.SetupKey;

            yield return SetUpEditor(LockerTile);
            try
            {
                yield return MouseAt(LockerTile, pressed: true);
                yield return MouseAt(LockerTile, pressed: false);

                MapEditorObjectSettingsPanel panel = null;
                yield return WaitFor(() => (panel = Panel()) != null && panel.IsShown && panel.Contents.HasRows,
                    "the click opened the locker's panel with its contents");
                Assert.AreEqual(path, panel.Contents.AddPath, "Add starts aimed at the locker");

                int clientId = InstanceFinder.ClientManager.Connection.ClientId;
                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Add, 2, "Wrench"));
                Assert.AreEqual(2, storage.ItemCount, "two wrenches went in");
                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Add, 1, "Backpack"));

                ObjectContentsRow backpack = ObjectContents.Describe(locker).Single(row => row.Label.Contains("Backpack"));
                Assert.IsNotEmpty(backpack.AddPath, "a bag in the locker takes items too");
                Assert.IsNull(Edit(locker, clientId, backpack.AddPath, ObjectContentsAction.Add, 1, "Wrench"));
                Assert.IsTrue(ObjectContents.TryResolve(locker, backpack.AddPath, out AttachedContainer bag, out _));
                Assert.AreEqual(1, bag.ItemCount, "the wrench went into the bag");

                panel.Show(panel.ObjectId);
                VisualElement root = PanelRoot();
                yield return WaitFor(() => root.Query(className: "map-editor-object-contents__item").ToList().Count == 4,
                    "the panel lists both wrenches, the bag and what's in it");

                Item first = storage.Items.First(item => item != null && !ObjectContents.StoragesOf(item.gameObject).Any());
                Assert.IsNull(Edit(locker, clientId, ObjectContents.ItemPath(path, storage.PositionOf(first)), ObjectContentsAction.Remove, 0, null));
                yield return WaitFor(() => storage.ItemCount == 2, "taking one out leaves a wrench and the bag");

                Assert.AreEqual(MapEditorSandboxRules.DeniedMessage,
                    MapEditorObjectSettingsServer.ApplyContents(locker, clientId, new ObjectContentsEdit
                    {
                        Path = path, Action = (byte)ObjectContentsAction.Add, Amount = 1, AssetName = "NuclearAuthenticationDisk",
                    }, isSandboxPlayer: true));
                Assert.AreEqual(2, storage.ItemCount, "a sandbox builder can't put the disk in");

                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Empty, 0, null));
                yield return WaitFor(() => storage.ItemCount == 0, "Empty takes everything out");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => storage.ItemCount == 2, "undo puts it all back");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => storage.ItemCount == 3, "and the wrench taken out");
                Assert.IsTrue(ObjectContents.TryResolve(locker, backpack.AddPath, out bag, out _) && bag.ItemCount == 1,
                    "with the bag's own wrench");
            }
            finally
            {
                TearDownEditor();
            }
        }

        [UnityTest]
        public IEnumerator ALockersPreset_IsOnUntilSwitchedOff_AndOnlyWhatIsAddedSaves()
        {
            ChangesRoom = true;
            GameObject locker = Place("LockerEngineeringElectrical", new Vector3(LockerTile.x, 0f, LockerTile.y));
            AttachedContainer storage = ObjectContents.StoragesOf(locker).Single();
            string path = storage.SetupKey;
            int preset = ContainerStartingContents.Of(storage).Items.Count;
            yield return WaitFor(() => storage.ItemCount > 0, "a new locker comes with its type's preset");
            string packed = Listing(storage);
            Assert.AreEqual(3, Count(storage, "Multitool"));
            Assert.IsEmpty(ObjectSetup.Capture(locker), "which the map doesn't save: it is the default");

            yield return SetUpEditor(LockerTile);
            try
            {
                yield return MouseAt(LockerTile, pressed: true);
                yield return MouseAt(LockerTile, pressed: false);
                VisualElement root = PanelRoot();
                MapEditorView.SwitchRow toggle = null;
                yield return WaitFor(() => (toggle = root.Q<MapEditorView.SwitchRow>("object-contents-" + path + "-preset")) != null,
                    "the panel has the preset's switch");
                Assert.IsTrue(toggle.Value, "on by default");
                VisualElement section = root.Q("object-contents");
                Assert.Less(section.IndexOf(toggle.parent), section.IndexOf(root.Q("object-contents-list")), "above the items list");

                int clientId = InstanceFinder.ClientManager.Connection.ClientId;
                Item tool = storage.Items.First(item => item.name.StartsWith("Multitool"));
                Assert.IsNotNull(Edit(locker, clientId, ObjectContents.ItemPath(path, storage.PositionOf(tool)), ObjectContentsAction.Remove, 0, null),
                    "one of the preset's items doesn't come out on its own");

                // A cable tops up the preset's coil where there is room; either way only the added one is saved.
                int cable = Count(storage, "ElectricalCable");
                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Add, 2, "Wrench"));
                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Add, 1, "ElectricalCable"));
                int addedCable = Count(storage, "ElectricalCable") - cable;
                Assert.Greater(addedCable, 0);
                string filled = Listing(storage);
                SavedSetupEntry[] saved = ObjectSetup.Capture(locker);
                ContainerContentsSetup.SavedContents contents =
                    JsonUtility.FromJson<ContainerContentsSetup.SavedContents>(saved.Single(entry => entry.key == path).json);
                Assert.AreEqual(ContainerContentsSetup.PresetUse.On, contents.preset);
                CollectionAssert.AreEquivalent(new[] { "Wrench", "ElectricalCable" }, contents.items.Select(item => item.itemName).Distinct());
                Assert.AreEqual(addedCable, contents.items.Where(item => item.itemName == "ElectricalCable").Sum(item => item.count));

                // Loading it: the preset again, and the added items beside it.
                GameObject loaded = Place("LockerEngineeringElectrical", new Vector3(LockerTile.x + 1f, 0f, LockerTile.y));
                AttachedContainer loadedStorage = ObjectContents.StoragesOf(loaded).Single();
                Assert.IsTrue(ObjectSetup.Restore(loaded, saved));
                yield return WaitFor(() => Listing(loadedStorage) == filled, "a saved locker loads with its preset and what was added");
                Assert.IsTrue(ObjectSetup.SameSetup(saved, ObjectSetup.Capture(loaded)), "and saves the same again");

                // The switch, as a click on it: what was added stays.
                toggle = root.Q<MapEditorView.SwitchRow>("object-contents-" + path + "-preset");
                toggle.Value = false;
                yield return WaitFor(() => Count(storage, "Multitool") == 0, "switched off, the preset is gone");
                Assert.AreEqual(2, Count(storage, "Wrench"));
                Assert.AreEqual(addedCable, Count(storage, "ElectricalCable"));

                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Empty, 0, null));
                Assert.AreEqual(0, storage.ItemCount);
                Assert.IsNotEmpty(ObjectSetup.Capture(locker), "an empty locker without its preset saves that");

                Invoke("OnUndoRequested");
                yield return WaitFor(() => Count(storage, "Wrench") == 2, "undo brings back what was added");
                Invoke("OnUndoRequested");
                yield return WaitFor(() => Listing(storage) == filled, "and then the preset");

                Assert.IsNull(Edit(locker, clientId, path, ObjectContentsAction.Empty, 0, null));
                Assert.AreEqual(packed, Listing(storage), "with the preset on, Empty takes out what was added only");

                // A map from before presets: a locker its mapper filled holds just that.
                GameObject old = Place("LockerEngineeringElectrical", new Vector3(LockerTile.x - 1f, 0f, LockerTile.y));
                AttachedContainer oldStorage = ObjectContents.StoragesOf(old).Single();
                Assert.IsTrue(ObjectSetup.Restore(old, new[] { new SavedSetupEntry(path,
                    "{\"items\":[{\"id\":\"\",\"itemName\":\"Crowbar\",\"position\":{\"x\":0,\"y\":0},\"count\":1,\"setup\":[]}]}") }));
                yield return Hold(0.3f);
                Assert.AreEqual(1, oldStorage.ItemCount, "an older save's locker keeps exactly what was put in it");
                Assert.Greater(preset, 1);
            }
            finally
            {
                TearDownEditor();
            }
        }

        private static int Count(AttachedContainer storage, string asset) =>
            storage.Items.Where(item => item != null && item.name.StartsWith(asset)).Sum(item => Mathf.Max(1, item.StackCount));

        /// <summary>What a storage holds, in any order.</summary>
        private static string Listing(AttachedContainer storage) =>
            string.Join(", ", storage.Items.Where(item => item != null).GroupBy(item => item.name.Replace("(Clone)", string.Empty))
                .OrderBy(group => group.Key).Select(group => $"{group.Sum(item => Mathf.Max(1, item.StackCount))} {group.Key}"));

        private static string Edit(GameObject root, int clientId, string path, ObjectContentsAction action, int amount, string asset) =>
            MapEditorObjectSettingsServer.ApplyContents(root, clientId,
                new ObjectContentsEdit { Path = path, Action = (byte)action, Amount = amount, AssetName = asset }, isSandboxPlayer: false);

        private static GameObject Place(string tile, Vector3 at)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset(tile), at, Direction.North, true, false, false,
                out GameObject placed), $"{tile} places at {at}");
            return placed;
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
