using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Permissions;
using SS3D.Systems.Comms;

namespace EditorTests
{
    public class OocChatTests
    {
        [Test]
        public void TryNormalize_RejectsBlank()
        {
            Assert.IsFalse(OocChatRules.TryNormalize(null, out _));
            Assert.IsFalse(OocChatRules.TryNormalize(" \n\t ", out _));
            Assert.IsFalse(OocChatRules.TryNormalize("\u0001\u0002", out _));
        }

        [Test]
        public void TryNormalize_CollapsesWhitespaceAndControls()
        {
            Assert.IsTrue(OocChatRules.TryNormalize("  hello\r\n\tthere \u0007 crew  ", out string text));
            Assert.AreEqual("hello there crew", text);
        }

        [Test]
        public void TryNormalize_ClampsLength()
        {
            Assert.IsTrue(OocChatRules.TryNormalize(new string('a', OocChatRules.MaxLength + 50), out string text));
            Assert.AreEqual(OocChatRules.MaxLength, text.Length);
        }

        [Test]
        public void IsValidChannel_RejectsUnknownValues()
        {
            Assert.IsTrue(OocChatRules.IsValidChannel(OocChannel.Admin));
            Assert.IsFalse(OocChatRules.IsValidChannel((OocChannel)42));
            Assert.IsFalse(OocChatRules.IsValidChannel(OocChannel.Action), "action lines are the client's own; nobody can send one");
            Assert.IsFalse(OocChatRules.IsValidChannel(OocChannel.Local), "nor words somebody is meant to have said");
            Assert.IsFalse(OocChatRules.IsValidChannel(OocChannel.Radio));
        }

        [Test]
        public void KeepsHistory_ExcludesLoocAndDeadChat()
        {
            Assert.IsTrue(OocChatRules.KeepsHistory(OocChannel.Ooc));
            Assert.IsTrue(OocChatRules.KeepsHistory(OocChannel.Admin));
            Assert.IsFalse(OocChatRules.KeepsHistory(OocChannel.Looc));
            Assert.IsFalse(OocChatRules.KeepsHistory(OocChannel.Dead), "a replay would show the living what the dead said");
        }

        // Guards: round-config.md §2 OOC mute and comms.md §7 channel access, as the server enforces them · Not cheaper because: already pure
        [Test]
        public void CanPost_MuteStopsOnlyNonAdminOoc_AndDeadChatIsForTheDead()
        {
            const ServerRoleTypes player = ServerRoleTypes.None;
            const ServerRoleTypes admin = ServerRoleTypes.Administrator;

            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Ooc, player, oocMuted: false, isDead: false, readsDeadChat: false));
            Assert.AreEqual(OocRefusal.Muted, OocChatRules.CanPost(OocChannel.Ooc, player, oocMuted: true, isDead: false, readsDeadChat: false));
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Ooc, admin, oocMuted: true, isDead: false, readsDeadChat: false), "admins can say why");
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Looc, player, oocMuted: true, isDead: false, readsDeadChat: false), "LOOC isn't muted");
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Dead, player, oocMuted: true, isDead: true, readsDeadChat: true), "nor dead chat");

            Assert.AreEqual(OocRefusal.NotDead, OocChatRules.CanPost(OocChannel.Dead, player, false, isDead: false, readsDeadChat: false));
            Assert.AreEqual(OocRefusal.NotDead, OocChatRules.CanPost(OocChannel.Dead, admin, false, isDead: false, readsDeadChat: false), "a playing admin with it off");
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Dead, admin, false, isDead: false, readsDeadChat: true));
            Assert.AreEqual(OocRefusal.DeadCannotLooc, OocChatRules.CanPost(OocChannel.Looc, player, false, isDead: true, readsDeadChat: true));
            Assert.AreEqual(OocRefusal.NoAccess, OocChatRules.CanPost(OocChannel.Admin, player, false, false, false));
            Assert.IsNull(OocChatRules.RefusalNotice(OocRefusal.NoAccess), "a non-admin probing admin chat gets no answer");
            StringAssert.Contains("muted", OocChatRules.RefusalNotice(OocRefusal.Muted));
        }

        // Guards: observer.md §4: an admin's dead chat turns off the moment they play a living body, and turning it on lasts that body only (owner, 2026-12-01) · Not cheaper because: already pure
        [Test]
        public void DeadChat_OffForPlayingAdmins_UntilTurnedOnForThatBody()
        {
            Assert.IsTrue(OocChatRules.ReadsDeadChat(isDead: true, admin: false, playingLivingBody: false, turnedOnForThisBody: false), "ghosts and observers");
            Assert.IsFalse(OocChatRules.ReadsDeadChat(false, admin: false, playingLivingBody: true, turnedOnForThisBody: false), "the living");
            Assert.IsTrue(OocChatRules.ReadsDeadChat(false, admin: true, playingLivingBody: false, turnedOnForThisBody: false), "an admin not playing");
            Assert.IsFalse(OocChatRules.ReadsDeadChat(false, admin: true, playingLivingBody: true, turnedOnForThisBody: false), "an admin playing: off");
            Assert.IsTrue(OocChatRules.ReadsDeadChat(false, admin: true, playingLivingBody: true, turnedOnForThisBody: true), "unless they turned it on");

            AdminDeadChat toggles = new();
            object firstBody = new(), secondBody = new();
            Assert.IsTrue(toggles.Toggle("henk", firstBody));
            Assert.IsTrue(toggles.IsOn("henk", firstBody));
            Assert.IsFalse(toggles.IsOn("henk", secondBody), "a new body starts with it off");
            Assert.IsFalse(toggles.IsOn("john", firstBody), "it's one admin's choice");
            Assert.IsFalse(toggles.Toggle("henk", firstBody), "toggling again turns it off");
            Assert.IsFalse(toggles.IsOn("henk", firstBody));
        }

        // Guards: comms.md §7 names: the account for OOC, admin and dead chat; "Character (account)" for LOOC · Not cheaper because: already pure
        [Test]
        public void Format_TagsAndNamesPerChannel()
        {
            Assert.AreEqual("OOC", OocChatFormat.Tag(OocChannel.Ooc));
            Assert.AreEqual("LOOC", OocChatFormat.Tag(OocChannel.Looc));
            Assert.AreEqual("DEAD", OocChatFormat.Tag(OocChannel.Dead));
            Assert.AreEqual("ADMIN", OocChatFormat.Tag(OocChannel.Admin));
            Assert.AreEqual("dead", OocChatFormat.ClassSuffix(OocChannel.Dead));

            OocChatMessage ooc = new() { Channel = OocChannel.Ooc, Sender = "henk", Character = "Marcus Voss" };
            Assert.AreEqual("henk", OocChatFormat.SenderName(ooc), "OOC never names the character");
            OocChatMessage looc = new() { Channel = OocChannel.Looc, Sender = "henk", Character = "Marcus Voss" };
            Assert.AreEqual("Marcus Voss (henk)", OocChatFormat.SenderName(looc));
            looc.Character = "";
            Assert.AreEqual("henk", OocChatFormat.SenderName(looc), "no character: just the account");
            OocChatMessage dead = new() { Channel = OocChannel.Dead, Sender = "henk", Character = "Marcus Voss" };
            Assert.AreEqual("Marcus Voss", OocChatFormat.SenderName(dead), "dead chat names the character the ghost joined as");
            dead.Character = "";
            Assert.AreEqual("henk", OocChatFormat.SenderName(dead), "an observer who never joined: the account");
            Assert.AreEqual("", OocChatFormat.SenderName(new OocChatMessage { IsSystem = true, Sender = "" }));
        }

        [Test]
        public void Format_ComposeWordsPickAChannel()
        {
            Assert.IsTrue(OocChatFormat.TryParseComposeWord("ooc", out OocChannel channel));
            Assert.AreEqual(OocChannel.Ooc, channel);
            Assert.IsTrue(OocChatFormat.TryParseComposeWord("/LOOC", out channel));
            Assert.AreEqual(OocChannel.Looc, channel);
            Assert.IsTrue(OocChatFormat.TryParseComposeWord("dsay", out channel));
            Assert.AreEqual(OocChannel.Dead, channel);
            Assert.IsTrue(OocChatFormat.TryParseComposeWord("asay", out channel));
            Assert.AreEqual(OocChannel.Admin, channel);
            Assert.IsFalse(OocChatFormat.TryParseComposeWord("eng", out _), "radio words stay the radio's");
        }

        // Guards: the column is quiet when idle (comms.md §7): new lines show, fade and go; recall shows history · Not cheaper because: already pure
        [Test]
        public void Column_FreshLinesFadeAndGo()
        {
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            Assert.IsTrue(column.Receive(Line(1), now: 0f));

            column.Collect(1f, recalled: false, log: null, shown);
            Assert.AreEqual(1, shown.Count);
            Assert.AreEqual(1f, shown[0].Opacity);

            column.Collect(OocColumnModel.ShowSeconds + (OocColumnModel.FadeSeconds / 2f), false, null, shown);
            Assert.AreEqual(0.5f, shown[0].Opacity, 0.01f, "half way through the fade");

            column.Collect(OocColumnModel.ShowSeconds + OocColumnModel.FadeSeconds + 0.1f, false, null, shown);
            Assert.IsEmpty(shown, "empty when idle");
        }

        [Test]
        public void Column_HistoryReplayGoesToTheLogNotTheColumn()
        {
            OocColumnModel column = new();
            OocChatMessage old = Line(1);
            old.Replay = true;
            Assert.IsFalse(column.Receive(old, 0f));
            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, false, null, shown);
            Assert.IsEmpty(shown, "joining mid-round doesn't flash the last 200 lines");
        }

        // Guards: a player whose PC clock runs ahead of the server's still sees live lines (review of #1585) · Not cheaper because: already pure
        [Test]
        public void Column_LiveLineShows_WhateverTheClientClockSays()
        {
            OocColumnModel column = new();
            OocChatMessage live = Line(1);
            // Stamped by a server whose clock is a minute behind this player's: still live, since only Replay says otherwise.
            live.UnixSeconds = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
            Assert.IsTrue(column.Receive(live, 0f));
            List<OocColumnModel.Shown> shown = new();
            column.Collect(1f, false, null, shown);
            Assert.AreEqual(1, shown.Count);
        }

        [Test]
        public void Column_RecallShowsTheNewestHistory_AndPersistentLinesStayUntilDismissed()
        {
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            int count = OocColumnModel.RecallLines + 2;
            List<OocChatMessage> log = Enumerable.Range(1, count).Select(i => Line(i)).ToList();
            OocChatMessage fromAdmin = Line(count + 1);
            fromAdmin.Persistent = true;
            log.Add(fromAdmin);
            Assert.IsTrue(column.Receive(fromAdmin, 0f));

            column.Collect(100f, recalled: true, log, shown);
            Assert.AreEqual(1 + OocColumnModel.RecallLines, shown.Count);
            Assert.IsTrue(shown[0].Pinned, "the admin's message stays on top");
            Assert.AreEqual(count - OocColumnModel.RecallLines + 1, shown[1].Message.Id, "the newest lines, oldest first");
            Assert.AreEqual(count, shown[shown.Count - 1].Message.Id);

            column.Collect(1000f, recalled: false, log, shown);
            Assert.AreEqual(1, shown.Count, "a persistent line doesn't fade");
            column.Dismiss(count + 1);
            column.Collect(1000f, false, log, shown);
            Assert.IsEmpty(shown);
        }

        [Test]
        public void RateLimiter_BlocksBurstUntilWindowPasses()
        {
            OocRateLimiter limiter = new();
            for (int i = 0; i < OocRateLimiter.MaxMessages; i++)
                Assert.IsTrue(limiter.TryConsume("alice", 0f + i * 0.1f));

            Assert.IsFalse(limiter.TryConsume("alice", 1f));
            Assert.IsTrue(limiter.TryConsume("bob", 1f), "Limits are per sender");
            Assert.IsTrue(limiter.TryConsume("alice", OocRateLimiter.WindowSeconds + 0.01f));
        }

        [Test]
        public void History_DropsOldestBeyondCapacity()
        {
            OocChatHistory history = new(3);
            for (long id = 1; id <= 5; id++) Assert.IsTrue(history.Add(Line(id)));

            CollectionAssert.AreEqual(new long[] { 3, 4, 5 }, history.Messages.Select(m => m.Id).ToArray());
            Assert.AreEqual(5, history.LastId);
        }

        [Test]
        public void History_ReplayAfterLiveLinesStaysOrderedAndDeduped()
        {
            OocChatHistory history = new(10);
            history.Add(Line(4));
            history.Add(Line(5));

            // The history replay arrives after live lines that were broadcast first.
            foreach (long id in new long[] { 1, 2, 3, 4 }) history.Add(Line(id));

            CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4, 5 }, history.Messages.Select(m => m.Id).ToArray());
            Assert.IsFalse(history.Add(Line(5)), "Duplicate id is ignored");
        }

        [Test]
        public void History_FullLogIgnoresOlderReplay()
        {
            OocChatHistory history = new(2);
            history.Add(Line(8));
            history.Add(Line(9));

            Assert.IsFalse(history.Add(Line(1)));
            CollectionAssert.AreEqual(new long[] { 8, 9 }, history.Messages.Select(m => m.Id).ToArray());
        }

        [Test]
        public void ComposeTargets_TabStaysInCharacter_ShiftTabStaysOut()
        {
            CommsChannel gen = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            CommsChannel eng = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: true, new[] { gen, eng });

            Assert.AreEqual(6, targets.Count, "speech, two radios, OOC, LOOC, ADMIN");
            Assert.IsNull(targets.CurrentRadio);
            Assert.IsNull(targets.CurrentOoc, "opens on local speech");

            targets.Cycle(outOfCharacter: false);
            Assert.AreSame(gen, targets.CurrentRadio);
            targets.Cycle(outOfCharacter: false);
            Assert.AreSame(eng, targets.CurrentRadio);
            targets.Cycle(outOfCharacter: false);
            Assert.AreEqual(0, targets.Index, "Tab wraps to local speech, never into OOC");

            targets.Cycle(outOfCharacter: false);
            targets.Cycle(outOfCharacter: true);
            Assert.AreEqual(OocChannel.Ooc, targets.CurrentOoc, "from a radio, Shift+Tab opens its own list");
            targets.Cycle(outOfCharacter: true);
            Assert.AreEqual(OocChannel.Looc, targets.CurrentOoc);
            targets.Cycle(outOfCharacter: true);
            Assert.AreEqual(OocChannel.Admin, targets.CurrentOoc);
            targets.Cycle(outOfCharacter: true);
            Assert.AreEqual(OocChannel.Ooc, targets.CurrentOoc, "Shift+Tab wraps within OOC");

            targets.Cycle(outOfCharacter: false);
            Assert.AreEqual(0, targets.Index, "from OOC, Tab goes back to local speech");
            UnityEngine.Object.DestroyImmediate(gen);
            UnityEngine.Object.DestroyImmediate(eng);
        }

        [Test]
        public void ComposeTargets_Ghost_BothKeysStepOutOfCharacter()
        {
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: false, ghost: true, admin: false, null);

            targets.Cycle(outOfCharacter: false);
            Assert.AreEqual(OocChannel.Ooc, targets.CurrentOoc, "nothing in character to pick: Tab still works");
            targets.Cycle(outOfCharacter: true);
            Assert.AreEqual(OocChannel.Help, targets.CurrentOoc);
            targets.Cycle(outOfCharacter: false);
            Assert.AreEqual(OocChannel.Dead, targets.CurrentOoc);
        }

        [Test]
        public void ComposeBox_RadioTakesItsChannelsColour_AndLetsItGo()
        {
            UnityEngine.UIElements.VisualElement root = new();
            SS3D.Systems.Comms.UI.LocalSpeechBubbleView view = new(null);
            view.Attach(root);
            UnityEngine.UIElements.Label name = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(root, className: "comms-draft__name");
            UnityEngine.UIElements.VisualElement box = name.parent.parent;

            foreach (UnityEngine.Color colour in new[] { UnityEngine.Color.red, UnityEngine.Color.green })
            {
                view.ShowDraft(0f, 0f, null, SpeechMode.Speak, "Security", radioColour: colour);
                Assert.AreEqual("Security", name.text, "the full name, as written");
                Assert.AreEqual(UnityEngine.TextAnchor.MiddleCenter, name.style.unityTextAlign.value, "centred, as Local is");
                Assert.AreEqual(colour, name.style.color.value);
                Assert.AreEqual(colour, box.style.borderLeftColor.value);
            }

            view.ShowDraft(0f, 0f, null, SpeechMode.Speak);
            Assert.AreNotEqual(UnityEngine.Color.green, name.style.color.value, "local speech keeps its own colour");
            Assert.AreEqual(UnityEngine.UIElements.StyleKeyword.Null, box.style.borderLeftColor.keyword);
            view.Detach();
        }

        [Test]
        public void ComposeBox_NamesBothTabKeys_OnEveryChannel()
        {
            UnityEngine.UIElements.VisualElement root = new();
            SS3D.Systems.Comms.UI.LocalSpeechBubbleView view = new(null);
            view.Attach(root);
            UnityEngine.UIElements.VisualElement hint = UnityEngine.UIElements.UQueryExtensions.Q(root, className: "comms-draft__hint");
            string text = string.Join(" ", hint.Children().Select(item => ((UnityEngine.UIElements.Label)item).text));
            Assert.AreEqual("Tab IC Channels Shift+Tab OOC Channels", text);

            System.Action[] channels =
            {
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak),
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak, "Security", radioColour: UnityEngine.Color.red),
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak, isAnnouncement: true),
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak, ooc: OocChannel.Ooc),
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak, ooc: OocChannel.Dead),
                () => view.ShowDraft(0f, 0f, null, SpeechMode.Speak, ooc: OocChannel.Ooc, oocMuted: true),
            };
            foreach (System.Action show in channels)
            {
                show();
                for (UnityEngine.UIElements.VisualElement e = hint; e != root; e = e.parent)
                {
                    Assert.AreNotEqual(UnityEngine.UIElements.DisplayStyle.None, e.style.display.value);
                }
            }

            view.Detach();
        }

        // An empty in-character box is narrower than the hint, and a label is never measured wider than its row.
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ComposeBox_KeyHintsFitTheirCaps_UnderANarrowBox()
        {
            UnityEditor.EditorWindow window = UnityEngine.ScriptableObject.CreateInstance<UnityEditor.EditorWindow>();
            SS3D.Systems.Comms.UI.LocalSpeechBubbleView view = new(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(
                "Assets/Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechBubble.uss"));
            try
            {
                window.position = new UnityEngine.Rect(50f, 50f, 800f, 400f);
                // Editor windows default to the advanced text system, which can't use the game's baked fonts.
                view.Attach(window.rootVisualElement);
                UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.TextElement>(window.rootVisualElement)
                    .ForEach(text => text.style.unityTextGenerator = UnityEngine.TextGeneratorType.Standard);
                window.Show();
                view.ShowDraft(400f, 200f, null, SpeechMode.Speak);
                UnityEngine.UIElements.VisualElement hint = UnityEngine.UIElements.UQueryExtensions.Q(window.rootVisualElement, className: "comms-draft__hint");
                for (int i = 0; i < 20 && !(hint[0].layout.width > 0f); i++)
                {
                    window.Repaint();
                    yield return null;
                }

                Assert.Less(hint.parent.layout.width, 100f, "the box is the narrow one");
                foreach (UnityEngine.UIElements.VisualElement item in hint.Children())
                {
                    var label = (UnityEngine.UIElements.Label)item;
                    float text = label.MeasureTextSize(label.text, 0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined,
                        0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined).x;
                    Assert.Greater(text, 0f);
                    Assert.GreaterOrEqual(label.contentRect.width, text - 1f, $"{label.text} fits");
                }

                float middle = (hint[0].worldBound.xMin + hint[hint.childCount - 1].worldBound.xMax) / 2f;
                Assert.AreEqual(400f, middle, 1f, "centred on the box");

                // The boxes' edges differ (3 px on the left in character, 2 px all round out of it); the hint must not move.
                UnityEngine.Vector2 local = hint[0].worldBound.position;
                System.Action[] others =
                {
                    () => view.ShowDraft(400f, 200f, null, SpeechMode.Speak, "Security", radioColour: UnityEngine.Color.red),
                    () => view.ShowDraft(400f, 200f, null, SpeechMode.Speak, ooc: OocChannel.Ooc),
                    () => view.ShowDraft(400f, 200f, null, SpeechMode.Speak, ooc: OocChannel.Looc),
                };
                foreach (System.Action show in others)
                {
                    show();
                    for (int i = 0; i < 5; i++)
                    {
                        window.Repaint();
                        yield return null;
                    }

                    Assert.Less(UnityEngine.Vector2.Distance(local, hint[0].worldBound.position), 0.6f,
                        $"the hint stays put: {local} then {hint[0].worldBound.position}");
                }
            }
            finally
            {
                view.Detach();
                window.Close();
            }
        }

        [Test]
        public void ComposeTargets_Ghost_GetsDeadOocAndAdminHelp()
        {
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: false, ghost: true, admin: false, null);
            targets.Select(null);

            Assert.AreEqual(3, targets.Count, "DEAD, OOC, AHELP");
            Assert.AreEqual(OocChannel.Dead, targets.CurrentOoc, "no voice: opens on dead chat");
            targets.Select(OocChannel.Looc);
            Assert.AreEqual(OocChannel.Dead, targets.CurrentOoc, "no LOOC for ghosts");
        }

        [Test]
        public void ComposeTargets_Ghost_CanAnnounceButNotUseRadio()
        {
            CommsChannel eng = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            CommsChannel alerts = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            alerts.Kind = CommsChannelKind.Announcement;
            System.Func<string, CommsChannel> radioWord = token => token == "eng" ? eng : token == "announce" ? alerts : null;
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: false, ghost: true, admin: true, null);

            ComposeRoute route = targets.Route("/announce Shuttle inbound", radioWord);
            Assert.AreSame(alerts, route.Radio);
            Assert.IsNull(route.Ooc);
            Assert.AreEqual("Shuttle inbound", route.Body);
            Assert.IsNull(targets.Route("/eng hello", radioWord).Radio, "a ghost has no radio");
            UnityEngine.Object.DestroyImmediate(eng);
            UnityEngine.Object.DestroyImmediate(alerts);
        }

        [Test]
        public void ComposeTargets_Route_WordsBeatTheTabSelection()
        {
            CommsChannel eng = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: false, new[] { eng });
            System.Func<string, CommsChannel> radioWord = token => token == "eng" ? eng : null;

            targets.Select(OocChannel.Looc);
            ComposeRoute route = targets.Route(" /ooc hi all", radioWord);
            Assert.AreEqual(OocChannel.Ooc, route.Ooc);
            Assert.AreEqual("hi all", route.Body);

            route = targets.Route("/eng need a welder", radioWord);
            Assert.IsNull(route.Ooc, "a radio word beats an out-of-character selection");
            Assert.AreSame(eng, route.Radio);

            route = targets.Route("brb", radioWord);
            Assert.AreEqual(OocChannel.Looc, route.Ooc);
            Assert.AreEqual("brb", route.Body);

            targets.Select(null);
            route = targets.Route("hello", radioWord);
            Assert.IsNull(route.Ooc);
            Assert.IsNull(route.Radio, "local speech");
            UnityEngine.Object.DestroyImmediate(eng);
        }

        // Guards: comms.md §5's radio keys open the channel they name, :h the headset's own department, and a line meant for a radio is never said aloud · Not cheaper because: already pure
        [TestCase("Engineering", ";hello", "Public")]
        [TestCase("Engineering", "  ;hello", "Public")]
        [TestCase("Engineering", ":c hello", "Command")]
        [TestCase("Engineering", ":h hello", "Engineering")]
        [TestCase("Command,Engineering", ":h hello", "Engineering")]
        [TestCase("Command,Engineering,Medical", ":h hello", "Command")]
        [TestCase("", ":h hello", "Public")]
        [TestCase("none", ":h hello", "Public")]
        [TestCase("Engineering", ":x hello", null)]
        [TestCase("Engineering", ":) hello", null)]
        public void ComposeTargets_RadioKeys_OpenTheirChannel(string carried, string draft, string expected)
        {
            CommsChannel general = Radio("Public", CommsChannel.GeneralKey, 0);
            CommsChannel command = Radio("Command", CommsChannel.CommandKey, 10);
            CommsChannel engineering = Radio("Engineering", ":e", 50);
            CommsChannel medical = Radio("Medical", ":m", 50);
            CommsChannel[] all = { general, command, engineering, medical };
            CommsChannel[] worn = carried == "none"
                ? System.Array.Empty<CommsChannel>()
                : System.Array.FindAll(all, channel => channel == general || System.Array.IndexOf(carried.Split(','), channel.name) >= 0);
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: false, worn);

            ComposeRoute route = targets.Route(draft, word => System.Array.Find(all, channel => channel.AnswersTo(word)));
            Assert.AreEqual(expected, route.Radio != null ? route.Radio.name : null);
            Assert.AreEqual(expected != null ? "hello" : draft, route.Body);
            Assert.IsNull(route.Ooc);
            foreach (CommsChannel channel in all) UnityEngine.Object.DestroyImmediate(channel);
        }

        [Test]
        public void ComposeTargets_RadioKeys_AreWordsOutOfCharacter()
        {
            CommsChannel general = Radio("Public", CommsChannel.GeneralKey, 0);
            System.Func<string, CommsChannel> radioWord = word => general.AnswersTo(word) ? general : null;
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: false, new[] { general });
            targets.Select(OocChannel.Ooc);
            ComposeRoute route = targets.Route(";) good one", radioWord);
            Assert.AreEqual(OocChannel.Ooc, route.Ooc, "a smile in OOC stays there");
            Assert.AreEqual(";) good one", route.Body);

            targets.Rebuild(canSpeak: false, ghost: true, admin: false, null);
            targets.Select(null);
            route = targets.Route(";help", radioWord);
            Assert.AreEqual(OocChannel.Dead, route.Ooc, "a ghost has no radio");
            Assert.AreEqual(";help", route.Body);
            UnityEngine.Object.DestroyImmediate(general);
        }

        private static CommsChannel Radio(string name, string key, int order)
        {
            CommsChannel channel = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            channel.name = name;
            channel.ComposeKey = key;
            channel.ComposeOrder = order;
            return channel;
        }

        [Test]
        public void Column_FilteredChannelsStayOut_ButNoticesAndAdminMessagesShow()
        {
            OocColumnModel column = new() { Hidden = SS3D.Systems.Settings.OocColumnFilter.Ooc | SS3D.Systems.Settings.OocColumnFilter.Admin };
            List<OocColumnModel.Shown> shown = new();
            OocChatMessage ooc = Line(1);
            OocChatMessage looc = new() { Id = 2, Channel = OocChannel.Looc, Sender = "x", Text = "brb", UnixSeconds = 1000 };
            OocChatMessage adminChat = new() { Id = 3, Channel = OocChannel.Admin, Sender = "henk", Text = "eyes on cargo", UnixSeconds = 1000 };
            OocChatMessage notice = new() { Id = 4, Channel = OocChannel.Ooc, IsSystem = true, Text = "OOC is muted.", UnixSeconds = 1000 };
            OocChatMessage toYou = new() { Id = 5, Channel = OocChannel.Admin, Sender = "henk", Text = "stop that", UnixSeconds = 1000, Persistent = true };

            Assert.IsFalse(column.Receive(ooc, 0f), "filtered OOC doesn't flash up");
            Assert.IsTrue(column.Receive(looc, 0f));
            Assert.IsFalse(column.Receive(adminChat, 0f), "filtered admin chat doesn't flash up");
            Assert.IsTrue(column.Receive(notice, 0f), "server notices can't be filtered");
            Assert.IsTrue(column.Receive(toYou, 0f), "an admin's message to you can't be filtered");

            column.Collect(1f, true, new[] { ooc, looc, adminChat, notice }, shown);
            CollectionAssert.AreEqual(new long[] { 5, 2, 4 }, shown.Select(line => line.Message.Id).ToArray(), "recall skips filtered channels too");

            column.Hidden = SS3D.Systems.Settings.OocColumnFilter.None;
            column.Collect(1f, true, new[] { ooc, looc, adminChat, notice }, shown);
            Assert.AreEqual(5, shown.Count, "unfiltering brings them back");
        }

        [Test]
        public void Column_DismissedAdminMessage_ComesBackAsHistory()
        {
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            OocChatMessage toYou = new() { Id = 7, Channel = OocChannel.Admin, Sender = "henk", Text = "stop that", UnixSeconds = 1000, Persistent = true };
            OocChatMessage ooc = Line(8);
            column.Receive(toYou, 0f);
            column.Receive(ooc, 0f);
            OocChatMessage[] log = { toYou, ooc };

            column.Collect(1f, true, log, shown);
            CollectionAssert.AreEqual(new long[] { 7, 8 }, shown.Select(line => line.Message.Id).ToArray(), "pinned once, not again from the log");

            Assert.IsTrue(shown[0].Pinned);

            column.Dismiss(7);
            column.Collect(1f, false, log, shown);
            CollectionAssert.AreEqual(new long[] { 8 }, shown.Select(line => line.Message.Id).ToArray(), "gone from the live column");
            column.Collect(1f, true, log, shown);
            CollectionAssert.AreEqual(new long[] { 7, 8 }, shown.Select(line => line.Message.Id).ToArray(), "but in the expanded history");
            Assert.IsFalse(shown[0].Pinned, "as an ordinary line, not pinned again");
            Assert.IsFalse(column.Receive(toYou, 2f), "nor does the same message arriving again");
        }

        [Test]
        public void AdminHelp_PmReadsAsPm_AndAhelpAsAhelp()
        {
            OocChatMessage pm = new() { Channel = OocChannel.Help, Sender = "henk", Recipient = "bob", Text = "hi" };
            OocChatMessage ahelp = new() { Channel = OocChannel.Help, Sender = "bob", Text = "stuck in a wall" };
            Assert.AreEqual("PM", OocChatFormat.Tag(pm));
            Assert.AreEqual("henk → bob", OocChatFormat.SenderName(pm));
            Assert.AreEqual("AHELP", OocChatFormat.Tag(ahelp));
            Assert.AreEqual("bob", OocChatFormat.SenderName(ahelp));
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Help, ServerRoleTypes.None, oocMuted: true, isDead: true, readsDeadChat: true),
                "admin help is never muted, and ghosts can use it");
        }

        [Test]
        public void ComposeTargets_Pm_RoutesToOnePlayer()
        {
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: true, null);
            ComposeRoute route = targets.Route("/pm bob  please stop", null);
            Assert.AreEqual(OocChannel.Help, route.Ooc);
            Assert.AreEqual("bob", route.Target);
            Assert.AreEqual("please stop", route.Body);

            route = targets.Route("/ahelp how do I open this", null);
            Assert.AreEqual(OocChannel.Help, route.Ooc);
            Assert.IsNull(route.Target, "/ahelp goes to every admin");
        }

        // Guards: an admin's /pm typed in the lobby or Escape Chat tab reaches one player, never everyone as OOC (review of #1585) · Not cheaper because: already pure
        [Test]
        public void ChatTab_SlashWordsRouteAsInTheRound()
        {
            ComposeRoute route = ComposeTargets.RouteChatTab(OocChannel.Ooc, "/pm bob hi");
            Assert.AreEqual(OocChannel.Help, route.Ooc);
            Assert.AreEqual("bob", route.Target);
            Assert.AreEqual("hi", route.Body);

            route = ComposeTargets.RouteChatTab(OocChannel.Ooc, "/ahelp someone bolted us in");
            Assert.AreEqual(OocChannel.Help, route.Ooc);
            Assert.IsNull(route.Target);
            Assert.AreEqual("someone bolted us in", route.Body);

            route = ComposeTargets.RouteChatTab(OocChannel.Ooc, "/looc sorry");
            Assert.AreEqual(OocChannel.Looc, route.Ooc);

            route = ComposeTargets.RouteChatTab(OocChannel.Admin, "plain line");
            Assert.AreEqual(OocChannel.Admin, route.Ooc, "no slash word: the tab's own channel");
            Assert.AreEqual("plain line", route.Body);

            route = ComposeTargets.RouteChatTab(OocChannel.Ooc, "/bug the door is stuck");
            Assert.AreEqual(OocChannel.Ooc, route.Ooc, "/bug isn't a channel word");
            Assert.AreEqual("/bug the door is stuck", route.Body, "so it reaches the server's bug command whole");
        }

        private static OocChatMessage Line(long id) => new() { Id = id, Channel = OocChannel.Ooc, Sender = "x", Text = $"line {id}", UnixSeconds = 1000 };
    }
}
