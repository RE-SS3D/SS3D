using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Substances;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Action message pipeline rules (action-messages.md §4–§5, examine feedback Decisions 9, 12, 13).</summary>
    public class ActionMessageTests
    {
        private static readonly List<(string Listener, Vector3 Position)> Listeners = new()
        {
            ("actor", Vector3.zero),
            ("target", new Vector3(1f, 0f, 0f)),
            ("beside", new Vector3(2f, 0f, 0f)),
            ("across", new Vector3(6f, 0f, 0f)),
            ("far", new Vector3(30f, 0f, 0f)),
        };

        private static List<string> Recipients(ActionVisibility level)
        {
            List<string> recipients = new();
            ActionMessageRecipients.Select(level, Vector3.zero, "actor", "target", Listeners, recipients);
            return recipients;
        }

        [Test]
        public void PublicReachesEveryoneInHearingRangeButTheActor()
        {
            CollectionAssert.AreEquivalent(new[] { "target", "beside", "across" }, Recipients(ActionVisibility.Public));
        }

        [Test]
        public void CloseReachesOnlyATileOrTwo()
        {
            CollectionAssert.AreEquivalent(new[] { "target", "beside" }, Recipients(ActionVisibility.Close));
        }

        [Test]
        public void TargetOnlyReachesOnlyTheTarget()
        {
            CollectionAssert.AreEqual(new[] { "target" }, Recipients(ActionVisibility.TargetOnly));

            List<string> selfTargeted = new();
            ActionMessageRecipients.Select(ActionVisibility.TargetOnly, Vector3.zero, "actor", "actor", Listeners, selfTargeted);
            Assert.IsEmpty(selfTargeted, "nobody is told about their own action");

            List<string> told = new();
            ActionMessageRecipients.Select(ActionVisibility.TargetOnly, Vector3.zero, null, "actor", Listeners, told);
            CollectionAssert.AreEqual(new[] { "actor" }, told, "a line with no actor does reach them: what came of it");
        }

        [TestCase(ActionVisibility.Public)]
        [TestCase(ActionVisibility.Close)]
        public void WhatSomeoneShutAwayDoes_IsToldOnlyToWhomTheyDoItTo(ActionVisibility level)
        {
            Assert.AreEqual(level, ActionMessageRecipients.LevelFor(level, false));
            CollectionAssert.AreEqual(new[] { "target" }, Recipients(ActionMessageRecipients.LevelFor(level, true)));
        }

        [Test]
        public void LinesToldToTheActorNameNobodyAsDoingIt()
        {
            string[] lines =
            {
                ActionMessageKeys.DeviceInserted, ActionMessageKeys.DeviceSwapped, ActionMessageKeys.DeviceTakenOut,
                ActionMessageKeys.DeviceCellRemoved, ActionMessageKeys.TrashBagGathered, ActionMessageKeys.TrashBagModeAll,
                ActionMessageKeys.TrashBagModeSame, ActionMessageKeys.TrashBagModeOne, ActionMessageKeys.DisposalWelded,
                ActionMessageKeys.DisposalStopped, ActionMessageKeys.DisposalStruggle, ActionMessageKeys.WelderRefuelled,
                DispenserLines.Dispensed, InjectInteraction.IntoYourself, PillLines.Swallowed,
            };
            foreach (string key in lines)
            {
                string line = ActionMessageSubSystem.Format(key, "ACTOR", "TARGET", "cup", "25 mL");
                Assert.AreNotEqual(key, line, "it has words");
                StringAssert.DoesNotContain("ACTOR", line, key);
                StringAssert.DoesNotContain("TARGET", line, key);
            }

            StringAssert.Contains("the TARGET", ActionMessageSubSystem.Format(ActionMessageKeys.DisposalOutletAdjusted, "ACTOR", "TARGET", null));
        }

        [Test]
        public void CueIsRateLimitedPerExaminerAndTarget()
        {
            ExamineCueLimiter limiter = new(5f);
            Assert.IsTrue(limiter.TryAllow(1, 10, 0f));
            Assert.IsFalse(limiter.TryAllow(1, 10, 4.9f), "same pair inside the cooldown");
            Assert.IsTrue(limiter.TryAllow(1, 11, 1f), "another target");
            Assert.IsTrue(limiter.TryAllow(2, 10, 1f), "another examiner");
            Assert.IsTrue(limiter.TryAllow(1, 10, 5f), "after the cooldown");
        }

        [Test]
        public void LinesFormatWithViewerSideNames()
        {
            Assert.AreEqual("Marcus Voss looks you over.",
                ActionMessageSubSystem.Format(ActionMessageKeys.ExamineCue, "Marcus Voss", "Ana Ruiz", null));
            Assert.AreEqual("Unknown crew member in red hardsuit is trying to take your wrench!",
                ActionMessageSubSystem.Format(ActionMessageKeys.TakeOpen, "Unknown crew member in red hardsuit", null, "wrench"));
        }

        [Test]
        public void PointKeyNamesAPersonBareAThingWithTheAndASpotNotAtAll()
        {
            Assert.AreEqual(ActionMessageKeys.PointAtPerson, ActionMessageKeys.PointKey(hasTarget: true, targetIsPerson: true));
            Assert.AreEqual(ActionMessageKeys.PointAtThing, ActionMessageKeys.PointKey(hasTarget: true, targetIsPerson: false));
            Assert.AreEqual(ActionMessageKeys.PointAtNothing, ActionMessageKeys.PointKey(hasTarget: false, targetIsPerson: false));
            Assert.AreEqual(ActionMessageKeys.PointAtNothing, ActionMessageKeys.PointKey(hasTarget: false, targetIsPerson: true), "no target, nobody to name");
            Assert.AreEqual(ActionMessageKeys.PointAtSelf, ActionMessageKeys.PointKey(hasTarget: true, targetIsPerson: true, targetIsActor: true));
        }

        // A skeleton is dragged, thrown and crushed in the lines worded for people.
        [TestCase(GrabLines.Thrown, 1, "Ana Ruiz", "Ana Ruiz throws the human skeleton!")]
        [TestCase(ActionMessageKeys.LockerPut, 1, "Ana Ruiz", "Ana Ruiz puts the human skeleton into the locker!")]
        [TestCase(ActionMessageKeys.PointAtThing, 1, "Ana Ruiz", "Ana Ruiz is pointing at the human skeleton.")]
        [TestCase(GrabLines.Crashed, 0, "Ana Ruiz", "The human skeleton crashes into Ana Ruiz!")]
        [TestCase(ActionMessageKeys.CrushedBy, 0, "airlock", "The airlock closes on the human skeleton, crushing them!")]
        public void ASkeletonInALineForPeople_GetsItsThe_Once(string key, int place, string other, string expected)
        {
            string name = ActionMessageKeys.WithThe(key, place, "human skeleton");
            Assert.AreEqual(expected, place == 0
                ? ActionMessageSubSystem.Format(key, name, other, null)
                : ActionMessageSubSystem.Format(key, other, name, "locker"));
        }

        [Test]
        public void ThePointIsTheOnlyGestureAndColoursBothNames()
        {
            Assert.AreEqual(
                "<color=#FFC857>Marcus Voss</color> <i>is pointing at</i> <color=#6FD3F0>Ana Ruiz</color>.",
                ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtPerson, "Marcus Voss", "Ana Ruiz", null));
            Assert.AreEqual(
                "<color=#FFC857>Marcus Voss</color> <i>is pointing at the</i> <color=#6FD3F0>toolbox</color>.",
                ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtThing, "Marcus Voss", "toolbox", null));
            Assert.AreEqual(
                "<color=#FFC857>Marcus Voss</color> <i>is pointing over there</i>.",
                ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtNothing, "Marcus Voss", null, null));
            Assert.AreEqual(
                "<color=#FFC857>Marcus Voss</color> <i>is pointing at themselves</i>.",
                ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtSelf, "Marcus Voss", "Marcus Voss", null));

            foreach ((string key, _) in ActionMessageKeys.All)
            {
                bool isPoint = key is ActionMessageKeys.PointAtPerson or ActionMessageKeys.PointAtThing or ActionMessageKeys.PointAtNothing
                    or ActionMessageKeys.PointAtSelf;
                Assert.AreEqual(isPoint, ActionMessageKeys.IsGesture(key), key);
            }
        }

        [Test]
        public void APointOrAHelpingHandReadsYouForTheViewer()
        {
            Assert.IsTrue(ActionMessageKeys.NamesViewerAsYou(ActionMessageKeys.PointAtPerson));
            Assert.AreEqual(
                "<color=#FFC857>Marcus Voss</color> <i>is pointing at</i> <color=#6FD3F0>you</color>.",
                ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtPerson, "Marcus Voss", "you", null));
            Assert.IsTrue(ActionMessageKeys.NamesViewerAsYou(ActionMessageKeys.Hug));
            Assert.AreEqual("Marcus Voss gives you a hug.", ActionMessageSubSystem.Format(ActionMessageKeys.Hug, "Marcus Voss", "you", null));
            Assert.IsFalse(ActionMessageKeys.NamesViewerAsYou(ActionMessageKeys.PointAtThing));
            Assert.IsFalse(ActionMessageKeys.NamesViewerAsYou(ActionMessageKeys.ExamineCue));
        }

        [Test]
        public void ANameCannotCarryItsOwnMarkupIntoAColouredLine()
        {
            string line = ActionMessageSubSystem.FormatColoured(
                ActionMessageKeys.PointAtPerson, "<size=90>Eve", "Ana</color><size=90>", null);

            StringAssert.DoesNotContain("<size", line);
            Assert.AreEqual(2, System.Text.RegularExpressions.Regex.Matches(line, "</color>").Count, "one closing tag per name, none smuggled in");
            Assert.AreEqual("size=90Eve is pointing at Ana/colorsize=90.", ActionNameColours.Strip(line),
                "what is left of the names is plain text");
        }

        [Test]
        public void AnItemsNameCannotCarryMarkupEither()
        {
            string line = ActionMessageSubSystem.FormatColoured(ActionMessageKeys.TakeOpen, "Eve", null, "<size=90>wrench");

            Assert.AreEqual("<color=#FFC857>Eve</color> <i>is trying to take your size=90wrench</i>!", line);
            Assert.AreEqual(string.Empty, ActionNameColours.Plain(null));
        }

        [Test]
        public void ALineReadsColouredInTheFeedAndPlainInTheLog()
        {
            ActionLine line = new(ActionMessageSubSystem.FormatColoured(ActionMessageKeys.Hug, "Marcus Voss", "you", null),
                aimedAtViewer: true, hostile: false);

            Assert.AreEqual("<color=#FFC857>Marcus Voss</color> <i>gives</i> <color=#6FD3F0>you</color> <i>a hug</i>.", line.Markup);
            Assert.AreEqual("Marcus Voss gives you a hug.", line.Text);
        }

        [Test]
        public void ItalicAroundWrapsOnlyTheWordsOutsideTheNames()
        {
            Assert.AreEqual("<color=#FFC857>A</color> <i>is pointing at</i> <color=#6FD3F0>B</color>.",
                ActionNameColours.ItalicAround("<color=#FFC857>A</color> is pointing at <color=#6FD3F0>B</color>."));
            Assert.AreEqual("<i>looks over there</i>.", ActionNameColours.ItalicAround("looks over there."), "no names, the words still lean");
            Assert.AreEqual(" - ", ActionNameColours.ItalicAround(" - "), "a stretch with no letter is left alone");
            Assert.AreEqual("<color=#FFC857>A</color>", ActionNameColours.ItalicAround("<color=#FFC857>A</color>"), "a name on its own stays upright");
            Assert.AreEqual(string.Empty, ActionNameColours.ItalicAround(string.Empty));
            Assert.IsNull(ActionNameColours.ItalicAround(null));
        }

        [Test]
        public void StripTakesOutTheColourAndItalicTagsAndNothingElse()
        {
            string line = ActionMessageSubSystem.FormatColoured(ActionMessageKeys.PointAtPerson, "Marcus Voss", "Ana Ruiz", null);

            Assert.AreEqual("Marcus Voss is pointing at Ana Ruiz.", ActionNameColours.Strip(line));
            Assert.AreEqual("Marcus is 1 < 2 > 0.", ActionNameColours.Strip("Marcus is 1 < 2 > 0."), "angle brackets in text are text");
            Assert.AreEqual("a b", ActionNameColours.Strip("a <i>b</i>"), "italic tags go too");
            Assert.AreEqual("<b>bold</b>", ActionNameColours.Strip("<b>bold</b>"), "other tags are not ours to remove");
            Assert.IsNull(ActionNameColours.Strip(null));
        }

        [Test]
        public void ToggleNarratesOnlyWhenItHasAKey()
        {
            SS3D.Interactions.InteractionEvent interactionEvent = new(null, null);
            List<string> raised = new();
            void Handle(SS3D.Interactions.Interfaces.InteractionNarration narration) => raised.Add(narration.Key);
            SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated += Handle;
            try
            {
                SS3D.Interactions.ToggleInteraction silent = new();
                Assert.IsFalse(SS3D.Interactions.Interfaces.InteractionNarration.TryRaise(silent, interactionEvent));

                SS3D.Interactions.ToggleInteraction narrated = new() { NarrationKey = ActionMessageKeys.LightSwitch };
                Assert.IsTrue(SS3D.Interactions.Interfaces.InteractionNarration.TryRaise(narrated, interactionEvent));
                CollectionAssert.AreEqual(new[] { ActionMessageKeys.LightSwitch }, raised);
            }
            finally
            {
                SS3D.Interactions.Interfaces.InteractionNarration.ServerNarrated -= Handle;
            }
        }
    }
}
