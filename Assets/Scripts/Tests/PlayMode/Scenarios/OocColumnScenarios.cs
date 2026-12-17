using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: in a round, out-of-character chat shows in the HUD's right-edge column (comms.md §7, ooc-column plan): one line per channel with its tag, LOOC naming the character, server notices, and an admin's persistent line; the compose box takes the OOC colour · Not cheaper because: the column hangs off the UiShell HUD layer and the server's chat routing on a live host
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

        private static string[] Tags(VisualElement lines) =>
            lines.Children().Select(row => row.Q<Label>(className: "ooc-line__tag-label").text).ToArray();

        private static VisualElement ColumnLines() =>
            SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Hud, out VisualElement hud)
                ? hud.Q("ooc-column-lines")
                : null;
    }
}
