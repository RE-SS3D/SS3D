using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Emotes;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Emotes (comms.md §5a): the table, what a typed line means, which bodies can do what and how often, which arm does it, and
    /// who gets to know.
    /// </summary>
    public sealed class EmoteTests
    {
        private static IEnumerable<EmoteDefinition> Every => EmoteTable.All;

        [Test]
        public void Table_EveryIdHasOneEmoteWithALine()
        {
            IEnumerable<EmoteId> ids = Enum.GetValues(typeof(EmoteId)).Cast<EmoteId>().Where(id => id != EmoteId.None);
            CollectionAssert.AreEquivalent(ids, EmoteTable.All.Select(emote => emote.Id));
            Assert.That(EmoteTable.All.Select(emote => emote.Word), Is.Unique);
            foreach (EmoteDefinition emote in EmoteTable.All)
            {
                Assert.AreEqual(emote.Line, EmoteText.Line(emote), "no translation yet: the English line");
                Assert.That(emote.Line, Does.EndWith(".").Or.EndsWith("!"), emote.Word);
                Assert.AreNotEqual(EmoteParser.HelpWord, emote.Word);
            }
        }

        [Test]
        public void Table_UnknownNumber_IsNoEmote()
        {
            Assert.IsFalse(EmoteTable.TryGet(EmoteId.None, out _));
            Assert.IsFalse(EmoteTable.TryGet((EmoteId)200, out _));
        }

        [Test]
        public void Table_EveryRecordingIsInTheSoundsDatabase()
        {
            string database = File.ReadAllText(Path.Combine(Application.dataPath, "Content/Data/Databases/Sounds.asset"));
            foreach (EmoteDefinition emote in EmoteTable.All)
            {
                Assert.IsTrue(emote.Heard || emote.Clips.Count == 0, $"{emote.Word} has a recording but isn't heard");
                foreach (string clip in emote.Clips)
                {
                    Assert.That(database, Does.Contain(clip), emote.Word);
                }
            }
        }

        /// <summary>The wheel has room for twelve petals; a group or the number of groups may not pass it.</summary>
        [Test]
        public void Table_FitsTheWheel() =>
            Assert.That(EmoteTable.All.GroupBy(emote => emote.Group).Max(group => group.Count()), Is.LessThanOrEqualTo(12));

        [TestCase("*wave", EmoteDraft.Emote)]
        [TestCase("  *Wave  ", EmoteDraft.Emote)]
        [TestCase("*wave*", EmoteDraft.Emote)]
        [TestCase("*help", EmoteDraft.Help)]
        [TestCase("*", EmoteDraft.Help)]
        [TestCase("*dance", EmoteDraft.UnknownWord)]
        [TestCase("*wave hello", EmoteDraft.ManyWords)]
        [TestCase("wave", EmoteDraft.NotAnEmote)]
        [TestCase("2*3", EmoteDraft.NotAnEmote)]
        [TestCase("", EmoteDraft.NotAnEmote)]
        [TestCase(null, EmoteDraft.NotAnEmote)]
        public void Parse_ReadsAStarredLine(string text, EmoteDraft expected)
        {
            Assert.AreEqual(expected, EmoteParser.Parse(text, out EmoteDefinition emote, out _));
            Assert.AreEqual(expected == EmoteDraft.Emote ? EmoteId.Wave : EmoteId.None, emote?.Id ?? EmoteId.None);
            Assert.AreEqual(expected != EmoteDraft.NotAnEmote, EmoteParser.IsEmote(text), "a starred line is never said aloud");
        }

        [Test]
        public void Parse_KeepsTheUnknownWordForTheNotice()
        {
            EmoteParser.Parse("*dance", out _, out string word);
            StringAssert.Contains("*dance", EmoteText.Refusal(EmoteRefusal.Unknown, word));
        }

        // The dots go by where the line goes, as the box and the send do, not by the draft's first letter.
        [TestCase("*wav", null, TypingState.None)]
        [TestCase("/eng *wav", CommsChannelKind.Radio, TypingState.None)]
        [TestCase("/eng need a welder", CommsChannelKind.Radio, TypingState.RadioTyping)]
        [TestCase("/announce *** ATTENTION ***", CommsChannelKind.Announcement, TypingState.RadioTyping)]
        public void Draft_OfAnEmote_ShowsNoTypingDots(string draft, CommsChannelKind? kind, TypingState expected)
        {
            CommsChannel channel = null;
            if (kind.HasValue)
            {
                channel = ScriptableObject.CreateInstance<CommsChannel>();
                channel.Kind = kind.Value;
            }

            try
            {
                ComposeTargets targets = new();
                targets.Rebuild(true, false, true, System.Array.Empty<CommsChannel>());
                Assert.AreEqual(expected, new TypingReporter().Read(draft, targets.Route(draft, _ => channel), 0f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(channel);
            }
        }

        [TestCaseSource(nameof(Every))]
        public void Judge_ByTheBodysState(EmoteDefinition emote)
        {
            EmoteRefusal none = EmoteRefusal.None;
            Assert.AreEqual(none, EmoteRules.Judge(emote, Body(HealthState.Healthy)));
            Assert.AreEqual(none, EmoteRules.Judge(emote, Body(HealthState.Downed)), "lying on the floor");
            Assert.AreEqual(emote.Id == EmoteId.Gasp ? none : EmoteRefusal.Critical, EmoteRules.Judge(emote, Body(HealthState.Critical)));
            Assert.AreEqual(EmoteRefusal.Unconscious, EmoteRules.Judge(emote, Body(HealthState.Critical, isAwake: false)));
            Assert.AreEqual(EmoteRefusal.Unconscious, EmoteRules.Judge(emote, Body(HealthState.CardiacArrest)));
            Assert.AreEqual(EmoteRefusal.Unconscious, EmoteRules.Judge(emote, Body(HealthState.Dead)));
            Assert.AreEqual(emote.NeedsHands ? EmoteRefusal.HandsBound : none, EmoteRules.Judge(emote, Body(HealthState.Healthy, handsBound: true)));
            Assert.AreEqual(emote.NeedsHands ? EmoteRefusal.NoHands : none, EmoteRules.Judge(emote, Body(HealthState.Healthy, hasHands: false)));
        }

        [Test]
        public void Refusals_EachSayWhy()
        {
            foreach (EmoteRefusal refusal in Enum.GetValues(typeof(EmoteRefusal)))
            {
                Assert.AreEqual(refusal == EmoteRefusal.None, EmoteText.Refusal(refusal, "dance").Length == 0, refusal.ToString());
            }
        }

        [Test]
        public void Cooldowns_AnyHeardAndSame()
        {
            EmoteCooldowns body = new();
            Assert.IsTrue(body.TryUse(Get(EmoteId.Wave), 10f));
            Assert.IsFalse(body.TryUse(Get(EmoteId.Nod), 10.7f), "any two");
            Assert.IsTrue(body.TryUse(Get(EmoteId.Cough), 10.9f), "a refused one starts no wait");
            Assert.IsTrue(body.TryUse(Get(EmoteId.Nod), 11.8f), "a silent one doesn't wait for a heard one");
            Assert.IsFalse(body.TryUse(Get(EmoteId.Burp), 12.7f), "two heard ones");
            Assert.IsTrue(body.TryUse(Get(EmoteId.Burp), 13f));
            Assert.IsFalse(body.TryUse(Get(EmoteId.Cough), 15.8f), "the same one again");
            Assert.IsTrue(body.TryUse(Get(EmoteId.Cough), 16f));
            Assert.IsTrue(body.TryUse(Get(EmoteId.Scream), 20f));
            Assert.IsFalse(body.TryUse(Get(EmoteId.Scream), 29f));
            Assert.IsTrue(body.TryUse(Get(EmoteId.Scream), 30.1f));
        }

        [TestCase(false, true, true, AudibilityTier.Inaudible, EmoteNotice.Full, TestName = "Perception_SeenIsEnough")]
        [TestCase(false, true, false, AudibilityTier.Clear, EmoteNotice.Full, TestName = "Perception_HeardClearlyIsEnough")]
        [TestCase(false, true, false, AudibilityTier.Muffled, EmoteNotice.Unnamed, TestName = "Perception_HalfHeardNamesNobody")]
        [TestCase(false, true, true, AudibilityTier.Muffled, EmoteNotice.Full, TestName = "Perception_SeenThroughAWindowNamesThem")]
        [TestCase(false, true, false, AudibilityTier.Inaudible, EmoteNotice.Nothing, TestName = "Perception_NeitherGivesNothing")]
        [TestCase(false, false, true, AudibilityTier.Inaudible, EmoteNotice.Nothing, TestName = "Perception_UnconsciousViewerGetsNothing")]
        [TestCase(true, false, false, AudibilityTier.Inaudible, EmoteNotice.Full, TestName = "Perception_YourOwnAlwaysShows")]
        public void Perception(bool isSelf, bool isAware, bool isSeen, AudibilityTier heard, EmoteNotice expected) =>
            Assert.AreEqual(expected, EmotePerception.Judge(isSelf, isAware, isSeen, heard));

        [Test]
        public void Perception_OnlyTheUnconsciousMissWhatTheySee()
        {
            HealthSnapshot viewer = HealthSnapshot.Default;
            Assert.IsTrue(EmotePerception.IsAware(viewer));
            viewer.State = HealthState.Critical;
            Assert.IsTrue(EmotePerception.IsAware(viewer), "a critical viewer still sees");
            viewer.IsConscious = false;
            Assert.IsFalse(EmotePerception.IsAware(viewer));
            viewer = HealthSnapshot.Default;
            viewer.IsCardiacArrest = true;
            Assert.IsFalse(EmotePerception.IsAware(viewer));
            viewer = HealthSnapshot.Default;
            viewer.State = HealthState.Dead;
            Assert.IsFalse(EmotePerception.IsAware(viewer));
        }

        [Test]
        public void Arms_EmptyHandFirst_ThenTheSelectedOne()
        {
            EmoteArms.HandState empty = new(mayRise: true, isEmpty: true, isSelected: false);
            EmoteArms.HandState emptySelected = new(true, true, true);
            EmoteArms.HandState full = new(true, false, false);
            EmoteArms.HandState fullSelected = new(true, false, true);
            EmoteArms.HandState busy = new(false, true, true);
            const EmoteHow left = EmoteHow.Posed | EmoteHow.LeftArm;
            const EmoteHow right = EmoteHow.Posed;

            Assert.AreEqual(right, EmoteArms.Choose(EmoteGesture.Wave, true, empty, emptySelected));
            Assert.AreEqual(left, EmoteArms.Choose(EmoteGesture.Wave, true, emptySelected, empty));
            Assert.AreEqual(left, EmoteArms.Choose(EmoteGesture.Wave, true, empty, fullSelected));
            Assert.AreEqual(right, EmoteArms.Choose(EmoteGesture.Wave, true, full, fullSelected), "full hands wave what they hold");
            Assert.AreEqual(left, EmoteArms.Choose(EmoteGesture.Wave, true, full, busy));
            Assert.AreEqual(EmoteHow.None, EmoteArms.Choose(EmoteGesture.Wave, true, busy, busy), "only the line goes out");

            Assert.AreEqual(right, EmoteArms.Choose(EmoteGesture.Salute, true, emptySelected, empty), "the right hand salutes");
            Assert.AreEqual(left, EmoteArms.Choose(EmoteGesture.Salute, true, empty, fullSelected), "unless only the left is empty");

            Assert.AreEqual(right, EmoteArms.Choose(EmoteGesture.Clap, true, empty, emptySelected));
            Assert.AreEqual(EmoteHow.None, EmoteArms.Choose(EmoteGesture.Clap, true, full, emptySelected), "a clap takes both");

            EmoteArms.HandState gripping = new(mayRise: true, isEmpty: true, isSelected: false, isReserved: true);
            const EmoteHow shouldersOnly = EmoteHow.Posed | EmoteHow.ShouldersOnly;
            Assert.AreEqual(EmoteHow.Posed, EmoteArms.Choose(EmoteGesture.Shrug, true, empty, fullSelected));
            Assert.AreEqual(shouldersOnly, EmoteArms.Choose(EmoteGesture.Shrug, true, busy, busy), "arms that can't rise stay down");
            Assert.AreEqual(shouldersOnly, EmoteArms.Choose(EmoteGesture.Shrug, true, empty, busy), "nor does the good one shrug alone");
            Assert.AreEqual(shouldersOnly, EmoteArms.Choose(EmoteGesture.Shrug, true, gripping, fullSelected), "and a hand stays on what both hold");

            Assert.AreEqual(EmoteHow.Posed, EmoteArms.Choose(EmoteGesture.Nod, true, busy, busy));
            Assert.AreEqual(EmoteHow.None, EmoteArms.Choose(EmoteGesture.Nod, false, empty, empty), "not from the floor");
            Assert.AreEqual(EmoteHow.None, EmoteArms.Choose(EmoteGesture.None, true, empty, empty));
        }

        private static EmoteBody Body(HealthState state, bool isAwake = true, bool hasHands = true, bool handsBound = false) =>
            new(state, isAwake, hasHands, handsBound);

        private static EmoteDefinition Get(EmoteId id) =>
            EmoteTable.TryGet(id, out EmoteDefinition emote) ? emote : throw new ArgumentException(id.ToString());
    }
}
