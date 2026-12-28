using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Inputs;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    // Guards: in a round, out-of-character chat shows in the HUD's right-edge column (comms.md §7, ooc-column plan): one line per channel with its tag, LOOC naming the character, server notices, and an admin's persistent line; the compose box takes the OOC colour; the Controls tab lists the chat keys; the Display tab turns the chat box's key hints off · Not cheaper because: the column hangs off the UiShell HUD layer and the server's chat routing on a live host
    [Category(TestCategories.Scenarios)]
    public class OocColumnScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator Column_ShowsEachChannel_AndThePersistentLine()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            // The test host is the server owner, so it may post admin chat. It's playing a body, so dead chat starts
            // off for it (observer.md §4) until the deadchat command turns it on.
            Assert.IsTrue(comms.TryToggleAdminDeadChat(Body.Mind.player.Value.Owner, Body.Mind.player.Value.Ckey, out bool deadChatOn) && deadChatOn,
                "a playing admin can turn dead chat on for this body");
            comms.SendOoc(OocChannel.Ooc, "anyone know where the disk is kept on this map?");
            comms.SendOoc(OocChannel.Looc, "sorry, lagged");
            comms.SendOoc(OocChannel.Admin, "keep an eye on the cargo bay");
            comms.SendOoc(OocChannel.Dead, "they're about to blow the vault");
            comms.PostOocSystem(OocChannel.Ooc, "The round ends in 5 minutes.");
            // An admin's message to this player, as the admin `pm` command sends it.
            Assert.IsTrue(comms.SendAdminMessageTo(Body.Mind.player.Value.Owner, Body.Mind.player.Value.Ckey, "henk", "Please stop bolting the bridge doors."));

            VisualElement lines = null;
            // Not a count: rounds started by earlier scenarios leave notices here, and ours go by the server and back.
            string[] ours = { "OOC", "LOOC", "ADMIN", "DEAD", "SERVER", "PM" };
            yield return WaitFor(() => (lines = ColumnLines()) != null && ours.All(Tags(lines).Contains), "our six lines in the column");

            string[] tags = Tags(lines);
            string[] texts = lines.Children().Select(row => row.Q<Label>(className: "ooc-line__text").text).ToArray();
            Debug.Log("[OocColumn] lines: " + string.Join(" | ", tags.Zip(texts, (tag, text) => $"{tag} {text}")));
            // The round's own server notices may show too; each of ours shows once.
            Assert.AreEqual(1, tags.Count(tag => tag == "PM"), "the admin's message to you reads PM");
            Assert.AreEqual(1, texts.Count(text => text == "The round ends in 5 minutes."), "the server notice shows once");
            Assert.IsTrue(lines[0].ClassListContains("ooc-line--persistent"), "the admin's message sits on top");
            Assert.IsNotNull(lines[0].Q<Button>(className: "ooc-line__dismiss"), "and can be dismissed");
            Assert.IsNotNull(lines[0].Q(className: "ooc-line__reply"), "and offers a reply");
            Assert.IsNotNull(lines[0].Q(className: "ooc-icon--send"), "with the PM's icon");
            VisualElement looc = lines.Children().First(row => row.ClassListContains("ooc-line--looc"));
            string character = Body.Mind.CharacterName.Value;
            string expected = string.IsNullOrEmpty(character) ? Body.Mind.player.Value.Ckey : $"{character} ({Body.Mind.player.Value.Ckey})";
            Assert.AreEqual(expected, looc.Q<Label>(className: "ooc-line__name").text, "LOOC names the character and the account");

            // The compose box on OOC, for the same picture.
            LocalSpeechBubbleController compose = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            typeof(LocalSpeechBubbleController).GetMethod("BeginCompose", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(compose, new object[] { (OocChannel?)OocChannel.Ooc });
            yield return null;
            object view = typeof(LocalSpeechBubbleController).GetField("_view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(compose);
            TextField draft = (TextField)view.GetType().GetProperty("DraftField").GetValue(view);
            draft.value = "brb, doorbell";
            yield return Hold(0.3f);
            VisualElement focused = draft.focusController?.focusedElement as VisualElement;
            Assert.IsTrue(focused != null && (focused == draft || draft.Contains(focused)), "the box takes the typing as it opens");
            VisualElement chip = draft.parent;
            while (chip != null && !chip.ClassListContains("comms-draft")) chip = chip.parent;
            Assert.IsTrue(chip != null && chip.ClassListContains("comms-draft--ooc-ooc"), "the draft is framed in the OOC colour");

            // The screenshot is for a person to look at; a batchmode editor never reaches the end of a frame.
            if (!UnityEngine.Application.isBatchMode)
            {
                yield return new WaitForEndOfFrame();
                Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                string path = Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "ui", "ooc-column.png");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, shot.EncodeToPNG());
                Object.Destroy(shot);
                Debug.Log($"[OocColumn] screenshot: {path}");
            }

            typeof(LocalSpeechBubbleController).GetMethod("EndCompose", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(compose, new object[] { true });
        }

        // Chat's keys have a section of their own (comms.md §7), the compose box's Tab pair among them; F5 no longer does anything.
        [UnityTest]
        public IEnumerator ControlsTab_ListsTheChatKeys_AndF5IsFree()
        {
            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            KeybindRow[] rows = input.BuildKeybindRows().ToArray();
            CollectionAssert.AreEqual(
                new[] { "Local Chat", "Voice Typing", "Show OOC Chat", "Toggle IC Channels", "Toggle OOC Channels" },
                rows.Where(row => row.Group == "Chat").Select(row => row.Label).ToArray());
            Assert.IsFalse(rows.Any(row => row.Path == "<Keyboard>/f5"), "nothing is bound to F5");

            VisualElement body = new();
            Type tab = Type.GetType("SS3D.UI.SettingsPanel.SettingsControlsTab, SS3D.UI.SettingsPanel", true);
            object controls = Activator.CreateInstance(tab, SubSystems.Get<PlayerSettingsSubSystem>(), body);
            tab.GetMethod("Refresh").Invoke(controls, null);
            foreach ((string label, string key) in new[] { ("Toggle IC Channels", "Tab"), ("Toggle OOC Channels", "Shift+Tab") })
            {
                string[] texts = body.Q("bind-fixed/" + label).Query<Label>().ToList().Select(text => text.text).ToArray();
                CollectionAssert.AreEqual(new[] { label, "While chat is active", key }, texts);
            }

            yield return null;
        }

        // The column's own chips filter its channels, so the Display tab has no rows for that; it does turn the chat box's key hints off.
        [UnityTest]
        public IEnumerator DisplayTab_TurnsTheChatHintsOff_AndLeavesTheColumnFiltersToTheColumn()
        {
            PlayerSettingsSubSystem settings = SubSystems.Get<PlayerSettingsSubSystem>();
            bool before = settings.Settings.Display.ShowChatHints;
            LocalSpeechBubbleController compose = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            VisualElement host = new();
            Type panelType = Type.GetType("SS3D.UI.SettingsPanel.PlayerSettingsPanel, SS3D.UI.SettingsPanel", true);
            using IDisposable panel = (IDisposable)Activator.CreateInstance(panelType, host, new VisualElement(), settings, "Test", false);
            try
            {
                Assert.IsNotNull(host.Q("settings-oocColumnAlwaysVisible-1"), "the Display tab is open");
                Assert.IsNotNull(host.Q("settings-showChatHints-1"), "with the hints' setting");
                foreach (string gone in new[] { "Ooc", "Looc", "Dead", "Admin" })
                    Assert.IsNull(host.Q($"settings-oocColumn{gone}-0"), $"no {gone} filter row");

                typeof(LocalSpeechBubbleController).GetMethod("BeginCompose", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(compose, new object[] { null });
                SubSystems.Get<UiShellSubSystem>().TryGetLayer(UiLayer.Hud, out VisualElement hud);
                VisualElement hint = null;
                yield return WaitFor(() => (hint = hud.panel.visualTree.Q(className: "comms-draft__hint")) != null, "the chat box is built");
                foreach (bool on in new[] { true, false, true })
                {
                    settings.SetShowChatHints(on);
                    yield return WaitFor(() => hint.style.display == (on ? DisplayStyle.Flex : DisplayStyle.None), $"hints on: {on}");
                }
            }
            finally
            {
                settings.SetShowChatHints(before);
                typeof(LocalSpeechBubbleController).GetMethod("EndCompose", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(compose, new object[] { true });
            }
        }

        private static string[] Tags(VisualElement lines) =>
            lines.Children().Select(row => row.Q<Label>(className: "ooc-line__tag-label").text).ToArray();

        private static VisualElement ColumnLines() =>
            SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Hud, out VisualElement hud)
                ? hud.Q("ooc-column-lines")
                : null;
    }
}
