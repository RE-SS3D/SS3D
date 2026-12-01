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

            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Ooc, player, oocMuted: false, isDead: false));
            Assert.AreEqual(OocRefusal.Muted, OocChatRules.CanPost(OocChannel.Ooc, player, oocMuted: true, isDead: false));
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Ooc, admin, oocMuted: true, isDead: false), "admins can say why");
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Looc, player, oocMuted: true, isDead: false), "LOOC isn't muted");
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Dead, player, oocMuted: true, isDead: true), "nor dead chat");

            Assert.AreEqual(OocRefusal.NotDead, OocChatRules.CanPost(OocChannel.Dead, player, false, isDead: false));
            Assert.AreEqual(OocRefusal.None, OocChatRules.CanPost(OocChannel.Dead, admin, false, isDead: false));
            Assert.AreEqual(OocRefusal.DeadCannotLooc, OocChatRules.CanPost(OocChannel.Looc, player, false, isDead: true));
            Assert.AreEqual(OocRefusal.NoAccess, OocChatRules.CanPost(OocChannel.Admin, player, false, false));
            Assert.IsNull(OocChatRules.RefusalNotice(OocRefusal.NoAccess), "a non-admin probing admin chat gets no answer");
            StringAssert.Contains("muted", OocChatRules.RefusalNotice(OocRefusal.Muted));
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
            Assert.IsTrue(column.Receive(Line(1), now: 0f, nowUnixSeconds: 1000));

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
            old.UnixSeconds = 1000;
            Assert.IsFalse(column.Receive(old, 0f, nowUnixSeconds: 1000 + OocColumnModel.LiveWindowSeconds + 1));
            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, false, null, shown);
            Assert.IsEmpty(shown, "joining mid-round doesn't flash the last 200 lines");
        }

        [Test]
        public void Column_RecallShowsTheNewestHistory_AndPersistentLinesStayUntilDismissed()
        {
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            List<OocChatMessage> log = Enumerable.Range(1, 20).Select(i => Line(i)).ToList();
            OocChatMessage fromAdmin = Line(21);
            fromAdmin.Persistent = true;
            log.Add(fromAdmin);
            Assert.IsTrue(column.Receive(fromAdmin, 0f, 1000));

            column.Collect(100f, recalled: true, log, shown);
            Assert.AreEqual(1 + OocColumnModel.RecallLines, shown.Count);
            Assert.IsTrue(shown[0].Persistent, "the admin's message stays on top");
            Assert.AreEqual(20 - OocColumnModel.RecallLines + 1, shown[1].Message.Id, "the newest lines, oldest first");
            Assert.AreEqual(20, shown[shown.Count - 1].Message.Id);

            column.Collect(1000f, recalled: false, log, shown);
            Assert.AreEqual(1, shown.Count, "a persistent line doesn't fade");
            column.Dismiss(21);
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
        public void ComposeTargets_TabOrder_SpeechRadiosThenOoc()
        {
            CommsChannel eng = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: true, new[] { eng });

            Assert.AreEqual(5, targets.Count, "speech, one radio, OOC, LOOC, ADMIN");
            Assert.IsNull(targets.CurrentRadio);
            Assert.IsNull(targets.CurrentOoc, "opens on local speech");
            targets.Cycle(1);
            Assert.AreSame(eng, targets.CurrentRadio);
            targets.Cycle(1);
            Assert.AreEqual(OocChannel.Ooc, targets.CurrentOoc);
            targets.Cycle(-3);
            Assert.AreEqual(OocChannel.Admin, targets.CurrentOoc, "Shift+Tab wraps backwards");
            UnityEngine.Object.DestroyImmediate(eng);
        }

        [Test]
        public void ComposeTargets_Ghost_GetsDeadAndOocOnly()
        {
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: false, ghost: true, admin: false, null);
            targets.Select(null);

            Assert.AreEqual(2, targets.Count);
            Assert.AreEqual(OocChannel.Dead, targets.CurrentOoc, "no voice: opens on dead chat");
            targets.Select(OocChannel.Looc);
            Assert.AreEqual(OocChannel.Dead, targets.CurrentOoc, "no LOOC for ghosts");
        }

        [Test]
        public void ComposeTargets_Route_WordsBeatTheTabSelection()
        {
            CommsChannel eng = UnityEngine.ScriptableObject.CreateInstance<CommsChannel>();
            ComposeTargets targets = new();
            targets.Rebuild(canSpeak: true, ghost: false, admin: false, new[] { eng });
            System.Func<string, CommsChannel> radioWord = token => token == "eng" ? eng : null;

            targets.Select(OocChannel.Looc);
            ComposeRoute route = targets.Route("/ooc hi all", radioWord);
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

        private static OocChatMessage Line(long id) => new() { Id = id, Channel = OocChannel.Ooc, Sender = "x", Text = $"line {id}", UnixSeconds = 1000 };
    }
}
