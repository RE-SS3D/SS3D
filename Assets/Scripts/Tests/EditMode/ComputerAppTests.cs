using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet.Managing;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using SS3D.UI.Computers;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// The app system (pda.md §3): every app is whole, /tg/'s rules for storage, access and power hold, and an app that exists
    /// only here, in the test assembly, can be installed, opened, worked and removed without a line changed anywhere else.
    /// </summary>
    public class ComputerAppTests
    {
        private const string Identification = "Assets/Content/WorldObjects/Items/Functional/Generic/Identification/";
        private const string Cell = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCell.prefab";

        private readonly List<Object> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _objects.Where(made => made != null))
            {
                Object.DestroyImmediate(made);
            }

            _objects.Clear();
        }

        [Test]
        public void EveryApp_HasBothHalves_AnIconAndItsOwnPlace()
        {
            string[] ids = ComputerAppCatalog.All.Select(app => app.Id).ToArray();
            CollectionAssert.IsNotEmpty(ids);
            CollectionAssert.AllItemsAreUnique(ids);
            CollectionAssert.AreEquivalent(ids, RealIds(ComputerAppHalves<ComputerApp>.Ids), "each app has a server half, and each half an app");
            CollectionAssert.AreEquivalent(ids, RealIds(ComputerAppHalves<ComputerAppView>.Ids), "each app has a view, and each view an app");
            foreach (ComputerAppDefinition app in ComputerAppCatalog.All)
            {
                Assert.IsNotNull(app.Icon, app.Id + " has an icon");
                Assert.IsNotEmpty(app.DisplayName, app.Id);
                Assert.AreEqual(ComputerKinds.None, app.ComesWith & ~app.RunsOn, app.Id + " comes only with devices it works on");
                Assert.IsTrue(!app.IsSystem || app.ComesWith == app.RunsOn, app.Id + " is part of the system, so every device it works on has it");
            }

            CollectionAssert.AllItemsAreUnique(ComputerAppCatalog.All.Select(app => app.HomePlace).Where(at => at != null));
        }

        [TestCase(ComputerKinds.Pda, ComputerStorage.PdaCapacity)]
        [TestCase(ComputerKinds.Computer, ComputerStorage.LargeCapacity)]
        public void WhatADeviceComesWith_FitsOnIt(ComputerKinds kind, int capacity)
        {
            ComputerStorage storage = new(kind, capacity);
            foreach (ComputerAppDefinition app in ComputerAppCatalog.ComingWith(kind))
            {
                Assert.AreEqual(ComputerInstallRefusal.None, storage.Install(app), app.Id);
            }
        }

        [Test]
        public void Storage_RefusesASecondCopy_TheWrongDevice_AndWhatDoesNotFit()
        {
            ComputerStorage storage = new(ComputerKinds.Pda, 10);
            ComputerAppDefinition six = App("six", size: 6);
            ComputerAppDefinition four = App("four", size: 4);
            Assert.AreEqual(ComputerInstallRefusal.None, storage.Install(six));
            Assert.AreEqual(ComputerInstallRefusal.AlreadyInstalled, storage.Install(six));
            Assert.AreEqual(ComputerInstallRefusal.NotForThisDevice, storage.Install(App("desk", size: 1, runsOn: ComputerKinds.Computer)));
            Assert.AreEqual(ComputerInstallRefusal.NoSpace, storage.Install(App("five", size: 5)));
            Assert.AreEqual(ComputerInstallRefusal.None, storage.Install(four), "exactly what is left");
            Assert.AreEqual(0, storage.Free);
            Assert.IsTrue(storage.Remove("six"));
            Assert.IsFalse(storage.Remove("six"));
            Assert.AreEqual(6, storage.Free);
            storage.Install(App("base", size: 0, system: true));
            Assert.IsFalse(storage.Remove("base"), "part of the system");
        }

        [Test]
        public void AnyOneOfTheLevels_IsEnough()
        {
            ComputerAppDefinition app = App("locked", download: AccessLevel.Medical | AccessLevel.Command, run: AccessLevel.Security);
            Assert.IsFalse(ComputerAppAccess.MayDownload(app, AccessMask.None));
            Assert.IsTrue(ComputerAppAccess.MayDownload(app, new AccessMask(AccessLevel.Command)));
            Assert.IsFalse(ComputerAppAccess.MayRun(app, new AccessMask(AccessLevel.Command)));
            Assert.IsTrue(ComputerAppAccess.MayRun(app, new AccessMask(AccessLevel.Security)));
            Assert.IsTrue(ComputerAppAccess.MayRun(App("open"), AccessMask.None));
        }

        // /tg/ computer_power.dm: base_active_power_usage 2 W, ×1.1 with the light, plus the open program's power_cell_use.
        [Test]
        public void Power_IsWhatItIsOnTg()
        {
            ComputerAppDefinition app = App("app");
            Assert.AreEqual(2f, ComputerPower.Watts(false, null), 1e-4f);
            Assert.AreEqual(2.2f, ComputerPower.Watts(true, null), 1e-4f);
            Assert.AreEqual(4f, ComputerPower.Watts(false, app), 1e-4f);
            Assert.AreEqual(4.2f, ComputerPower.Watts(true, app), 1e-4f);
            Assert.AreEqual(10000f / 3600f / 1000f, ComputerPower.Kwh(2f, 5000f), 1e-6f, "a 10 kJ cell lasts 83 minutes idle");
        }

        [TestCase(0, "12:00")]
        [TestCase(59, "12:00")]
        [TestCase(3660, "13:01")]
        [TestCase(12 * 3600, "00:00")]
        public void StationClock_BeginsAtNoon(int seconds, string time) => Assert.AreEqual(time, StationClock.At(seconds));

        [Test]
        public void Snapshot_ArrivesAsItWasSent()
        {
            ComputerSnapshot sent = new()
            {
                InterfaceId = "computer", DeviceName = "PDA", Kind = ComputerKinds.Pda, HasCard = true, UserName = "Ana", UserJob = "Doctor",
                UserDepartment = "Medical", Theme = 3, Muted = true, LightOn = false, LightColour = 4, Charge = ComputerSnapshot.NoCell,
                HasSignal = true, Starting = false, Apps = new[] { "notes", "settings" }, News = new[] { false, true }, OpenApp = "notes", Opening = 6, AppData = new byte[] { 1, 0, 255 },
            };
            Writer writer = new();
            writer.WriteComputerSnapshot(sent);
            ComputerSnapshot got = new Reader(writer.GetArraySegment(), (NetworkManager)null).ReadComputerSnapshot();

            foreach (System.Reflection.FieldInfo field in typeof(ComputerSnapshot).GetFields().Where(field => !field.IsLiteral && field.Name != nameof(sent.Bridge)))
            {
                Assert.AreEqual(field.GetValue(sent), field.GetValue(got), field.Name);
            }
        }

        [Test]
        public void Notes_AreSaved_Overwritten_AndDeleted_WithinTheirLimits()
        {
            NotesApp notes = new();
            notes.Input(new ComputerInput(NotesApp.Save, NotesApp.NewNote, "first"));
            notes.Input(new ComputerInput(NotesApp.Save, 99, "second"));
            notes.Input(new ComputerInput(NotesApp.Save, 1, "first, longer"));
            notes.Input(new ComputerInput(NotesApp.Save, 5, "   "));
            notes.Input(new ComputerInput(NotesApp.Delete, -1));
            using (BinaryReader reader = new(new MemoryStream(ComputerSnapshots.DataOf(notes))))
            {
                CollectionAssert.AreEqual(new[] { (1, "first, longer"), (2, "second") }, NotesApp.Read(reader));
            }

            notes.Input(new ComputerInput(NotesApp.Delete, 1));
            CollectionAssert.AreEqual(new[] { (2, "second") }, notes.Notes, "the others keep their ids");
            for (int i = 0; i < NotesApp.MaxNotes * 2; i++)
            {
                notes.Input(new ComputerInput(NotesApp.Save, int.MaxValue, "more"));
            }

            Assert.AreEqual(NotesApp.MaxNotes, notes.Notes.Count);
        }

        [Test]
        public void EveryJobsPda_HasRoomForItsApps()
        {
            foreach (ComputerDevice device in AssetDatabase.FindAssets("t:Prefab", new[] { Identification.TrimEnd('/') })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)).GetComponent<ComputerDevice>())
                .Where(device => device != null))
            {
                ComputerStorage storage = new(device.Kind, device.Storage.Capacity);
                foreach (ComputerAppDefinition app in ComputerAppCatalog.ComingWith(device.Kind).Concat(device.JobApps))
                {
                    Assert.IsNotNull(app, device.name);
                    Assert.AreEqual(ComputerInstallRefusal.None, storage.Install(app), $"{app.Id} on {device.name}");
                }
            }
        }

        [Test]
        public void Hub_TellsWhyAnAppCannotBeDownloaded()
        {
            ComputerDevice device = Pda();
            ComputerAppCatalog.TryGet(HubApp.AppId, out ComputerAppDefinition hub);
            device.ServerInstall(hub);
            Assert.IsTrue(device.TryGetApp(out HubApp app));
            ComputerAppDefinition desk = App("desk", runsOn: ComputerKinds.Computer);
            ComputerAppCatalog.TryGet(NotesApp.AppId, out ComputerAppDefinition notes);
            device.ServerInstall(notes);

            Assert.AreEqual(HubState.NotForThisDevice, app.StateOf(desk));
            Assert.AreEqual(HubState.Installed, app.StateOf(notes));
            Assert.AreEqual(HubState.NoSignal, app.StateOf(App("other", size: 1)), "nothing here is a station");
            Assert.IsFalse(app.Begin(App("other", size: 1)));
        }

        [Test]
        public void AConversation_KeepsTheNewestLines_AndArrivesWhole()
        {
            Conversation kept = new(new CrewRecordId(7), string.Empty, string.Empty) { Unread = true };
            for (int i = 0; i <= Conversation.MaxLines; i++)
            {
                kept.Add(i % 2 == 0, "12:00", "line " + i, "Bo Reis", "Miner");
            }

            MessagingReport sent = new() { Refusal = MessageRefusal.NotReached };
            sent.Conversations.Add(kept);
            sent.People.Add((new CrewRecordId(9), "Ana Lima", "Doctor"));
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            sent.Write(writer);
            stream.Position = 0;
            using BinaryReader reader = new(stream);
            MessagingReport got = MessagingReport.Read(reader);

            Assert.AreEqual(stream.Length, stream.Position);
            Assert.AreEqual(sent.Refusal, got.Refusal);
            CollectionAssert.AreEqual(sent.People, got.People);
            Conversation arrived = got.Conversations.Single();
            CollectionAssert.AreEqual(kept.Lines, arrived.Lines);
            Assert.AreEqual((new CrewRecordId(7), "Bo Reis", "Miner", true), (arrived.With, arrived.Name, arrived.Job, arrived.Unread));
            Assert.AreEqual(("line 1", Conversation.MaxLines), (arrived.Lines[0].Words, arrived.Lines.Count));
        }

        [Test]
        public void ADepartmentsOrders_ArriveWhole()
        {
            DepartmentOrdersReport sent = new()
            {
                Department = Department.Medical, Card = "Ana Lima", MayOrder = true, MayCancel = true, Refusal = "No", Wait = 416,
            };
            sent.Orders.Add(new DepartmentOrdersReport.Line(3, "Trauma response kit", 1, "Ana Lima", "Departmental order", DepartmentOrdersReport.Line.Free, CargoOrderState.Shipped, 45));
            sent.Orders.Add(new DepartmentOrdersReport.Line(1, "Medical supplies", 2, "Bo Reis", "Hector Duarte", 1400, CargoOrderState.Denied, 0));
            sent.Packs.Add(("trauma", "Trauma response kit", 416, "Patches", "4 patches"));
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            sent.Write(writer);
            stream.Position = 0;
            using BinaryReader reader = new(stream);
            DepartmentOrdersReport got = DepartmentOrdersReport.Read(reader);

            Assert.AreEqual(stream.Length, stream.Position);
            Assert.AreEqual((sent.Department, sent.Card, sent.MayOrder, sent.MayCancel, sent.Refusal, sent.Wait),
                (got.Department, got.Card, got.MayOrder, got.MayCancel, got.Refusal, got.Wait));
            CollectionAssert.AreEqual(sent.Orders, got.Orders);
            CollectionAssert.AreEqual(sent.Packs, got.Packs);
        }

        [Test]
        public void AComputer_IsWorkedByTheFirstThere_ThenTheNextInLine()
        {
            TurnQueue<string> turns = new();
            Assert.IsTrue(turns.Join("A"));
            Assert.IsFalse(turns.Join("B"), "B watches");
            Assert.IsFalse(turns.Join("C"));
            Assert.IsTrue(turns.Join("A"), "opening it again costs A nothing");

            Assert.IsFalse(turns.Leave("C", out _), "someone watching leaves A at it");
            Assert.IsFalse(turns.Join("C"));
            Assert.IsTrue(turns.Leave("A", out string next));
            Assert.AreEqual("B", next);
            Assert.IsFalse(turns.Join("A"), "back at the end of the line");
            Assert.IsTrue(turns.Leave("B", out next));
            Assert.AreEqual("C", next);
            Assert.IsTrue(turns.Leave("C", out next));
            Assert.AreEqual("A", next);
            Assert.IsFalse(turns.Leave("A", out _), "nobody is left");
            Assert.IsTrue(turns.Join("B"));
        }

        [TestCase(0f, 5f, "5 m north")]
        [TestCase(5f, 0f, "5 m east")]
        [TestCase(-3f, -3f, "4 m south-west")]
        [TestCase(-1f, 9f, "9 m north")]
        [TestCase(0.2f, 0.2f, "Here")]
        public void TheLocator_TellsHowFarAndWhichWay(float x, float z, string way) =>
            Assert.AreEqual(way, CustodialLocatorApp.Way(new Vector3(10f, 0f, 10f), new Vector3(10f + x, 2f, 10f + z)));

        [Test]
        public void EveryPda_IsWired()
        {
            foreach (GameObject prefab in AssetDatabase.FindAssets("t:Prefab", new[] { Identification.TrimEnd('/') })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(prefab => prefab.TryGetComponent(out DeviceSlots _)))
            {
                Assert.IsTrue(prefab.TryGetComponent(out ComputerDevice device), prefab.name);
                Assert.IsTrue(prefab.TryGetComponent(out PdaInterfaceController _), prefab.name);
                Assert.AreEqual(ComputerKinds.Pda, device.Kind, prefab.name);
                SerializedObject wired = new(device);
                Object light = wired.FindProperty("_light").objectReferenceValue;
                Assert.IsNotNull(light, prefab.name + " has its light");
                Assert.IsNotNull(new SerializedObject(light).FindProperty("_light").objectReferenceValue, prefab.name);
            }
        }

        [Test]
        public void AnAppFromAnotherAssembly_InstallsOpensWorksAndGoes()
        {
            ComputerDevice device = Pda();
            TestCounterApp.Log.Clear();
            Assert.AreEqual(ComputerInstallRefusal.None, device.ServerInstall(App(TestCounterApp.AppId, size: 3, run: AccessLevel.None)));
            Assert.IsTrue(device.TryGetApp(out TestCounterApp app), "a system can find its app on a device");
            Assert.IsFalse(device.ServerOpenApp(TestCounterApp.AppId), "not while it is off");
            Assert.IsTrue(device.ServerTurnOn());

            device.ServerInput(TestCounterApp.AppId, new ComputerInput(TestCounterApp.Add, 5));
            Assert.AreEqual(0, app.Count, "only the open app hears its screen");
            Assert.IsTrue(device.ServerOpenApp(TestCounterApp.AppId));
            int changes = 0;
            device.Changed += () => changes++;
            device.ServerInput(TestCounterApp.AppId, new ComputerInput(TestCounterApp.Add, 5));
            device.ServerInput(TestCounterApp.AppId, new ComputerInput(TestCounterApp.Add, 5, "too long"));
            device.ServerInput(NotesApp.AppId, new ComputerInput(NotesApp.Save, 0, "x"));
            Assert.AreEqual(5, app.Count);
            Assert.AreEqual(1, changes, "the screen is sent once");
            CollectionAssert.AreEqual(new byte[] { 5, 0, 0, 0 }, ComputerSnapshots.Of(device, "computer", "PDA").AppData);

            Assert.IsTrue(device.ServerRemove(TestCounterApp.AppId));
            Assert.IsNull(device.OpenApp, "it goes back home first");
            Assert.IsFalse(device.TryGetApp(out TestCounterApp _));
            CollectionAssert.AreEqual(new[] { "installed", "opened", "closed", "removed" }, TestCounterApp.Log);
        }

        [Test]
        public void Settings_WorkTheDevice_AndCannotBeRemoved()
        {
            ComputerDevice device = Pda();
            ComputerAppCatalog.TryGet(SettingsApp.AppId, out ComputerAppDefinition settings);
            device.ServerInstall(settings);
            device.ServerTurnOn();
            Assert.IsTrue(device.ServerOpenApp(SettingsApp.AppId));
            void Do(byte action, int value) => device.ServerInput(SettingsApp.AppId, new ComputerInput(action, value));

            Do(SettingsApp.SetTheme, 2);
            Do(SettingsApp.SetTheme, 200);
            Do(SettingsApp.SetMuted, 1);
            Do(SettingsApp.SetLight, 1);
            Do(SettingsApp.SetLightColour, 3);
            Do(SettingsApp.SetLightColour, -1);
            Assert.AreEqual((2, true, true, 3), (device.Theme, device.Muted, device.LightOn, device.LightColour));
            Assert.IsFalse(device.ServerRemove(SettingsApp.AppId));
            Assert.IsNotNull(device.OpenApp, "a refused removal leaves it open");

            bool sentAway = false;
            device.ShutDown += () => sentAway = true;
            Do(SettingsApp.ShutDown, 0);
            Assert.IsTrue(sentAway);
            Assert.IsFalse(device.IsOn);
        }

        [Test]
        public void ItsCellRunsDown_ItGoesDark_AndAFreshOneBringsItBack()
        {
            ComputerDevice device = Pda();
            device.ServerTurnOn();
            device.Slots.Cell.ServerSetStoredEnergyKwh(ComputerPower.Kwh(2f, 10f));
            device.ServerRun(6f);
            Assert.IsTrue(device.IsOn);
            device.ServerRun(6f);
            Assert.IsFalse(device.IsOn);
            Assert.AreEqual(0f, device.Slots.Cell.StoredEnergyKwh);
            Assert.IsFalse(device.ServerTurnOn(), "flat");

            Item flat = device.Slots.ItemIn(DeviceSlotKind.Cell);
            Object.DestroyImmediate(flat.gameObject);
            Assert.IsFalse(device.ServerTurnOn(), "no cell");
            Assert.IsNull(device.Charge);
        }

        private static IEnumerable<string> RealIds(IEnumerable<string> ids) => ids.Where(id => !id.StartsWith("test-"));

        private ComputerAppDefinition App(string id, int size = 0, ComputerKinds runsOn = ComputerKinds.Pda, bool system = false,
            AccessLevel download = AccessLevel.None, AccessLevel run = AccessLevel.None)
        {
            ComputerAppDefinition app = ScriptableObject.CreateInstance<ComputerAppDefinition>();
            _objects.Add(app);
            SerializedObject fields = new(app);
            fields.FindProperty("_id").stringValue = id;
            fields.FindProperty("_displayName").stringValue = id;
            fields.FindProperty("_size").intValue = size;
            fields.FindProperty("_runsOn").intValue = (int)runsOn;
            fields.FindProperty("_isSystem").boolValue = system;
            fields.FindProperty("_downloadAccessBits").ulongValue = (ulong)download;
            fields.FindProperty("_runAccessBits").ulongValue = (ulong)run;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return app;
        }

        /// <summary>A PDA off the network, with a full cell and no apps.</summary>
        private ComputerDevice Pda()
        {
            GameObject pda = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Identification + "PDA.prefab"));
            GameObject cell = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Cell));
            _objects.Add(pda);
            _objects.Add(cell);
            ComputerDevice device = pda.GetComponent<ComputerDevice>();
            device.Slots.Slot(DeviceSlotKind.Cell).AddItem(cell.GetComponent<Item>());
            Assert.IsNotNull(device.Slots.Cell);
            return device;
        }

        private sealed class TestCounterView : ComputerAppView
        {
            public override string Id => TestCounterApp.AppId;

            protected override void Draw(ComputerPage page) => page.AddRow(ComputerParts.Fact("Count", "0"));
        }
    }

    public sealed class TestCounterApp : ComputerApp
    {
        public const string AppId = "test-counter";
        public const byte Add = 1;

        public static readonly List<string> Log = new();

        public override string Id => AppId;

        public int Count { get; private set; }

        public override void Write(BinaryWriter data) => data.Write(Count);

        public override void Input(in ComputerInput input)
        {
            if (input.Action == Add)
            {
                Count += input.Value;
                Changed();
            }
        }

        public override void OnOpened() => Log.Add("opened");

        public override void OnClosed() => Log.Add("closed");

        protected override void OnInstalled() => Log.Add("installed");

        protected override void OnRemoved() => Log.Add("removed");
    }
}
