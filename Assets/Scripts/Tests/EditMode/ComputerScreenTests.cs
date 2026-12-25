using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.UI.Computers;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>The PDA's screen on the layout the game opens: what each tap asks of the device, and what it never asks.</summary>
    public sealed class ComputerScreenTests : IComputerBridge
    {
        private readonly List<string> _asked = new();
        private EditorWindow _window;
        private ComputerBinder _binder;
        private bool _closed;

        private VisualElement Root => _window.rootVisualElement;

        void IComputerBridge.OpenApp(string id) => _asked.Add("open " + id);

        void IComputerBridge.Input(string app, byte action, int value, string text) => _asked.Add($"{app} {action} {value} {text}".TrimEnd());

        [SetUp]
        public void SetUp()
        {
            _asked.Clear();
            _closed = false;
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            Resources.Load<VisualTreeAsset>(ComputerUi.TemplatePath).CloneTree(Root);
            _binder = new ComputerBinder(Root);
            _binder.CloseRequested += () => _closed = true;
        }

        [TearDown]
        public void TearDown()
        {
            _binder.Disconnect();
            _window.Close();
        }

        // Guards: a rule Unity can't read drops the whole sheet, and the screen shows blank while every other test here passes
        [Test]
        public void StyleSheets_AreAllReadable()
        {
            string layout = AssetDatabase.GetAssetPath(Resources.Load<VisualTreeAsset>(ComputerUi.TemplatePath));
            StyleSheet[] sheets = AssetDatabase.GetDependencies(layout, true).Where(path => path.EndsWith(".uss", StringComparison.Ordinal))
                .Select(AssetDatabase.LoadAssetAtPath<StyleSheet>).ToArray();
            Assert.IsNotEmpty(sheets);
            CollectionAssert.IsEmpty(sheets.Where(sheet => sheet.importedWithErrors).Select(sheet => sheet.name));
        }

        // Guards: the PDA's window drifting from the SMES's again, as when it had a frame of its own (PR 2015)
        [Test]
        public void ItsWindow_WearsTheSmesFrame()
        {
            const string frame = "Assets/Content/Systems/UI/MachineInterface/Components/DeviceFrame.uss";
            foreach (string path in new[] { MachineUiAssetPaths.SmesTemplate, AssetDatabase.GetAssetPath(Resources.Load<VisualTreeAsset>(ComputerUi.TemplatePath)) })
            {
                VisualElement window = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path).CloneTree();
                Assert.IsTrue(window.Q<DiegeticDeviceShell>().ClassListContains("diegetic-device-shell--framed"), path);
                CollectionAssert.Contains(AssetDatabase.GetDependencies(path, true), frame, path);
            }
        }

        [Test]
        public void Home_ShowsTheInstalledApps_AndExitCloses()
        {
            Show(string.Empty);
            CollectionAssert.AreEquivalent(new[] { "Notes", "Settings", "Manifest" }, Root.Query<Label>(className: "pda-app__name").ToList().Select(l => l.text));
            Tap("Notes");
            CollectionAssert.AreEqual(new[] { "open notes" }, _asked);
            Tap("Exit");
            Assert.IsTrue(_closed);
        }

        [Test]
        public void Note_IsSavedOnlyByItsButton_WhichShowsOnceItChanged()
        {
            Show(NotesApp.AppId, Notes("Buy milk\nand eggs"));
            Tap("Buy milk");
            Assert.IsFalse(Shown("Save"), "nothing changed yet");
            Type("Buy bread");
            Assert.IsTrue(Shown("Save"));
            Show(NotesApp.AppId, Notes("Buy milk\nand eggs", "another"), charge: 40);
            Assert.AreEqual("Buy bread", Root.Q<TextField>().value, "what arrives meanwhile leaves the page alone");
            Tap("Back");
            CollectionAssert.IsEmpty(_asked, "Back saves nothing");

            Tap("Buy milk");
            Assert.AreEqual("Buy milk\nand eggs", Root.Q<TextField>().value);
            Type("Buy bread");
            Tap("Save");
            Tap("New note");
            Type("Third");
            Tap("Save");
            CollectionAssert.AreEqual(new[] { $"notes {NotesApp.Save} 1 Buy bread", $"notes {NotesApp.Save} 0 Third" }, _asked);
            Assert.IsNull(Root.Q<TextField>(), "saving goes back to the list");
            Tap("Back");
            Assert.AreEqual("open", _asked.Last().Trim());
        }

        [Test]
        public void AComputersEditor_KeepsWhatIsHalfWritten_AndSavesEachNoteOnce()
        {
            Show(NotesApp.AppId, Notes((1, "One"), (2, "Two")), kind: ComputerKinds.Computer);
            Assert.AreEqual("One", Root.Q<TextField>().value);
            Assert.IsFalse(Shown("Save"));
            Type("One, longer");
            Show(NotesApp.AppId, Notes((1, "One"), (3, "Three")), kind: ComputerKinds.Computer);
            Assert.AreEqual("One, longer", Root.Q<TextField>().value);
            Tap("File");
            Assert.IsTrue(Shown("Three") && !Shown("Two"));
            Tap("New");
            Type("Mine");
            Tap("Save");
            CollectionAssert.AreEqual(new[] { $"notes {NotesApp.Save} 1 One, longer", $"notes {NotesApp.Save} 0 Mine" }, _asked);

            Show(NotesApp.AppId, Notes((1, "One, longer"), (3, "Three"), (4, "Mine")), kind: ComputerKinds.Computer);
            Assert.IsFalse(Shown("Save"), "all of it is saved");
            Tap("File");
            Assert.AreEqual(1, Root.Query<Label>().ToList().Count(label => label.text == "Mine"), "and is there once");
        }

        [Test]
        public void DeletingANote_AndShuttingDown_AskFirst()
        {
            Show(NotesApp.AppId, Notes("One"));
            Tap("One");
            Tap("Delete");
            CollectionAssert.IsEmpty(_asked);
            Tap("Tap again to delete");
            CollectionAssert.AreEqual(new[] { $"notes {NotesApp.Delete} 1" }, _asked);

            _asked.Clear();
            Show(SettingsApp.AppId, Levels());
            Tap("Shut down");
            CollectionAssert.IsEmpty(_asked);
            Tap("Tap again to shut down");
            CollectionAssert.AreEqual(new[] { $"settings {SettingsApp.ShutDown} 0" }, _asked);
        }

        [Test]
        public void Settings_PagesAskForTheirOwnSwitch()
        {
            Show(SettingsApp.AppId, Levels("Medical", "Crew"));
            Tap("Theme");
            Tap("Retro");
            Tap("Back");
            Tap("Light");
            Tap("Light on");
            Tap("Green");
            Tap("Back");
            Tap("Alerts");
            Tap("Muted");
            Tap("Back");
            Tap("ID card");
            Assert.IsTrue(Shown("Medical") && Shown("Crew"));
            Tap("Eject card");
            CollectionAssert.AreEqual(new[]
            {
                $"settings {SettingsApp.SetTheme} 2", $"settings {SettingsApp.SetLight} 1", $"settings {SettingsApp.SetLightColour} 3",
                $"settings {SettingsApp.SetMuted} 1", $"settings {SettingsApp.EjectCard} 0",
            }, _asked);
        }

        [TestCase(ComputerKinds.Pda, "Tap again to remove")]
        [TestCase(ComputerKinds.Computer, "Click again to remove")]
        public void ARunningDownload_LeavesAQuestionStanding(ComputerKinds kind, string question)
        {
            Show(HubApp.AppId, Hub(10), kind: kind);
            Tap("On this device");
            Tap("Notes");
            Tap("Remove");
            Show(HubApp.AppId, Hub(11), charge: 40, kind: kind);
            Assert.IsTrue(Shown(question));
            Tap(question);
            CollectionAssert.AreEqual(new[] { $"hub {HubApp.Remove} 0 notes" }, _asked);
        }

        [TestCase(ComputerKinds.Pda)]
        [TestCase(ComputerKinds.Computer)]
        public void WhatArrivesWhileSomethingIsPressed_WaitsForIt(ComputerKinds kind)
        {
            Show(HubApp.AppId, Hub(10), kind: kind);
            Tap("On this device");
            Label name = Find("Notes");
            Show(HubApp.AppId, Hub(11), kind: kind);
            Assert.IsNull(name.panel, "with nothing pressed the page is drawn again");

            name = Find("Notes");
            Press(name);
            Show(HubApp.AppId, Hub(12), kind: kind);
            Assert.IsNotNull(name.panel);
        }

        // Guards: the next person at a computer finding the last one's messages and half-written words, when the cards were swapped in one go (PR 2015)
        [TestCase(ComputerKinds.Pda)]
        [TestCase(ComputerKinds.Computer)]
        public void AnotherCard_FindsNothingOfTheLastOnes(ComputerKinds kind)
        {
            Show(MessagingApp.AppId, Messages("bring plasma"), kind: kind);
            ReadBo(kind);
            Assert.IsTrue(Shown("bring plasma"));
            Type("and hurry");
            Show(MessagingApp.AppId, Messages("bring plasma", "on my way"), kind: kind);
            Assert.AreEqual("and hurry", Root.Q<TextField>().value, "more of the same leaves the page alone");

            Show(MessagingApp.AppId, Messages("who is this?", "Cy", "never mind"), kind: kind, opening: 1);
            ReadBo(kind);
            Assert.IsTrue(Shown("who is this?") && Shown("never mind"));
            Assert.IsFalse(Shown("bring plasma") || Shown("on my way"));
            Assert.IsEmpty(Root.Q<TextField>().value);

            Show(PayApp.AppId, Account("Ana Lima"), kind: kind);
            Tap("Send credits");
            Type("Bo Reis");
            Show(PayApp.AppId, Account("Cy Dale"), kind: kind, opening: 1);
            Assert.IsNull(Root.Q<TextField>(), "a transfer that was being filled in isn't theirs to send");
        }

        private static byte[] Messages(params string[] lines)
        {
            Conversation bo = new(new CrewRecordId(7), string.Empty, string.Empty);
            Array.ForEach(lines, line => bo.Add(true, "12:00", line, "Bo Reis", "Miner"));
            MessagingReport report = new();
            report.Conversations.Add(bo);
            return Bytes(report.Write);
        }

        private static byte[] Account(string holder) => Bytes(new PayReport { HasAccount = true, Holder = holder, Number = 1234, Balance = 50 }.Write);

        private static byte[] Bytes(Action<BinaryWriter> write)
        {
            using MemoryStream stream = new();
            using (BinaryWriter writer = new(stream))
            {
                write(writer);
            }

            return stream.ToArray();
        }

        /// <summary>A computer shows the newest conversation by itself.</summary>
        private void ReadBo(ComputerKinds kind)
        {
            if (kind == ComputerKinds.Pda)
            {
                Tap("Bo Reis");
            }
        }

        private static byte[] Hub(int percent)
        {
            HubReport hub = new() { Capacity = 64, Used = 10, Free = 44, Downloading = "atmos", Percent = percent };
            hub.Set("atmos", HubState.Downloading);
            hub.Set(NotesApp.AppId, HubState.Installed);
            return Bytes(hub.Write);
        }

        private static void Press(VisualElement under)
        {
            using PointerDownEvent press = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = 1 });
            press.target = under;
            under.SendEvent(press);
        }

        private static byte[] Notes(params string[] notes) => Notes(notes.Select((note, at) => (at + 1, note)).ToArray());

        private static byte[] Notes(params (int Id, string Text)[] notes)
        {
            using MemoryStream stream = new();
            using (BinaryWriter writer = new(stream))
            {
                writer.Write((byte)notes.Length);
                foreach ((int id, string text) in notes)
                {
                    writer.Write(id);
                    writer.Write(text);
                }
            }

            return stream.ToArray();
        }

        private static byte[] Levels(params string[] levels) => Strings(levels);

        private static byte[] Strings(string[] all)
        {
            using MemoryStream stream = new();
            using (BinaryWriter writer = new(stream))
            {
                writer.Write((byte)all.Length);
                Array.ForEach(all, writer.Write);
            }

            return stream.ToArray();
        }

        private void Show(string app, byte[] data = null, int charge = 90, ComputerKinds kind = ComputerKinds.Pda, int opening = 0) => _binder.Bind(new ComputerViewModel(new ComputerSnapshot
        {
            InterfaceId = ComputerUi.InterfaceId, DeviceName = "PDA", Kind = kind, HasCard = true, UserName = "Ana Lima",
            UserJob = "Doctor", UserDepartment = "Medical", Charge = charge, HasSignal = true, Apps = new[] { "notes", "settings", "manifest" },
            OpenApp = app, Opening = opening, AppData = data ?? Array.Empty<byte>(), Bridge = this,
        }));

        private bool Shown(string text) => Find(text) is { } label && Hidden(label) == false;

        private Label Find(string text) => Root.Query<Label>().Where(label => label.text == text && !label.ClassListContains("wt-glow")).ToList().LastOrDefault();

        private static bool Hidden(VisualElement element)
        {
            for (VisualElement at = element; at != null; at = at.parent)
            {
                if (at.ClassListContains("is-gone"))
                {
                    return true;
                }
            }

            return false;
        }

        private void Tap(string text)
        {
            Label label = Find(text);
            Assert.IsNotNull(label, text + " is on the screen");
            label.GetFirstAncestorOfType<ComputerTap>().Tap();
        }

        private void Type(string text) => Root.Q<TextField>().value = text;
    }
}
