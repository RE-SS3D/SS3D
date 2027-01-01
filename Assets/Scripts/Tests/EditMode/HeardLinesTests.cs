using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Settings;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What a player heard in the chat window's log (comms.md §9): what is kept, in which words, and where it shows.</summary>
    public class HeardLinesTests
    {
        private const string Speaker = "Marcus Voss";
        private const int Seed = 7;

        // Guards: the log keeps a line as it was heard: in full, garbled and marked, or not at all · Not cheaper because: already pure
        [TestCase(SpeechMode.Speak, "LOCAL", "the disk is gone")]
        [TestCase(SpeechMode.Whisper, "WHISPER", "the disk is gone")]
        [TestCase(SpeechMode.Shout, "SHOUT", "THE DISK IS GONE")]
        public void AClearLineIsKeptInFull(SpeechMode mode, string tag, string words)
        {
            Assert.IsTrue(Keep(mode, AudibilityTier.Clear, out OocChatMessage line));
            Assert.AreEqual(tag, OocChatFormat.Tag(line));
            Assert.AreEqual(Speaker, OocChatFormat.SenderName(line));
            Assert.AreEqual(words, line.Text);
        }

        [Test]
        public void AMuffledLineIsKeptGarbled_AndSaysSo()
        {
            Assert.IsTrue(Keep(SpeechMode.Speak, AudibilityTier.Muffled, out OocChatMessage line));
            StringAssert.EndsWith(HeardLines.PartlyHeard, line.Text);
            StringAssert.StartsWith(TextGarbler.Garble("the disk is gone", Seed), line.Text, "the garbling its chip had");
            StringAssert.DoesNotContain("the disk is gone", line.Text);
        }

        [TestCase(SpeechMode.Speak, AudibilityTier.Inaudible)]
        [TestCase(SpeechMode.Shout, AudibilityTier.Inaudible)]
        [TestCase(SpeechMode.Whisper, AudibilityTier.Inaudible)]
        [TestCase(SpeechMode.Whisper, AudibilityTier.Muffled)]
        public void WhatWasNotHeardIsNotKept(SpeechMode mode, AudibilityTier heard)
        {
            Assert.IsFalse(Keep(mode, heard, out _));
        }

        [Test]
        public void ARadioLineHasTheHeaderAndColourOfItsFeedLine()
        {
            OocChatMessage line = HeardLines.Radio(new CommsMessage { Sender = Speaker, Text = "plasma leak" }, "Engineering", Color.red);
            Assert.AreEqual("Engineering", OocChatFormat.Tag(line));
            Assert.AreEqual(Speaker, OocChatFormat.SenderName(line));
            Assert.AreEqual(Color.red, line.RadioColour);

            line = Radio("You were paid.");
            line.Character = null;
            Assert.AreEqual("Payroll", OocChatFormat.Tag(line));
            Assert.AreEqual(string.Empty, OocChatFormat.SenderName(line), "nobody said it");
        }

        // Guards: a disguise holds in the bubble, on the radio and in the log (comms.md §3, §6, §9) · Not cheaper because: needs a body with an ID slot
        [Test]
        public void ASpeakerGoesByTheIdTheyPresent_OrTheirLook()
        {
            IDCard card = new GameObject("IDCard").AddComponent<IDCard>();
            card.ServerBind(new CrewRecord { Id = new CrewRecordId(7), Name = "Ana Ruiz", JobName = "Engineer", Department = Department.Engineering });
            AttachedContainer idSlot = IdAccessTestFixtures.CreateContainer(ContainerType.Identification);
            idSlot.AddItem(card);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(new[] { idSlot });
            try
            {
                Entity body = inventory.gameObject.AddComponent<Entity>();
                Assert.AreEqual("Ana Ruiz", LocalSpeechChipText.ResolveSpeakerName(body), "the card they wear, whoever they are");
                Assert.AreEqual("Ana Ruiz", new LocalSpeechSpeakerLooks().NameOf(body, 0f), "the same over their head");
                Assert.AreEqual("Ana Ruiz", HeadsetRadio.SenderName(body), "and on the radio");

                idSlot.RemoveItem(card);
                Assert.AreEqual(PresentedIdentity.ShortLook(inventory), LocalSpeechChipText.ResolveSpeakerName(body), "no card: how they look");
                Assert.AreEqual(HeadsetRadio.UnknownSender, HeadsetRadio.SenderName(body), "nobody sees that over the radio");
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject, idSlot.gameObject, card.gameObject);
            }
        }

        [Test]
        public void ABusyRadioDropsItsOwnOldestLinesOnly()
        {
            ClientChatLog log = new(2);
            log.Add(new OocChatMessage { Id = 1, Channel = OocChannel.Ooc, Text = "hello" });
            Keep(SpeechMode.Speak, AudibilityTier.Clear, out OocChatMessage said);
            log.AddOwn(said);
            log.AddAction("waves");
            for (int i = 0; i < 4; i++)
            {
                log.AddOwn(Radio("radio " + i));
            }

            CollectionAssert.AreEqual(new[] { "hello", "the disk is gone", "waves", "radio 2", "radio 3" }, log.Messages.Select(line => line.Text).ToArray());
            CollectionAssert.AllItemsAreUnique(log.Messages.Select(line => line.Id).ToArray());
            Assert.AreEqual(1, log.LastChatId, "the server is asked for history after its own newest line");
        }

        [Test]
        public void TheColumnShowsThemWhenOpened_NotWhileOnlyKeptInView()
        {
            ClientChatLog log = new(10);
            log.Add(new OocChatMessage { Id = 1, Channel = OocChannel.Ooc, Text = "hello" });
            Keep(SpeechMode.Speak, AudibilityTier.Clear, out OocChatMessage said);
            log.AddOwn(said);
            log.AddOwn(Radio("plasma leak"));
            OocColumnModel column = new();

            CollectionAssert.AreEqual(new[] { "hello", "the disk is gone", "plasma leak" }, Recalled(column, log, withInWorld: true));
            CollectionAssert.AreEqual(new[] { "hello" }, Recalled(column, log, withInWorld: false), "the bubbles and the feed showed them live");

            column.Hidden = OocColumnFilter.Local;
            CollectionAssert.AreEqual(new[] { "hello", "plasma leak" }, Recalled(column, log, withInWorld: true));
            column.Hidden = OocColumnFilter.Radio;
            CollectionAssert.AreEqual(new[] { "hello", "the disk is gone" }, Recalled(column, log, withInWorld: true));
        }

        private static bool Keep(SpeechMode mode, AudibilityTier heard, out OocChatMessage line) =>
            HeardLines.TryKeepSpeech(Speaker, new SpeechEvent { Text = "the disk is gone", Mode = mode }, heard, Seed, out line);

        private static OocChatMessage Radio(string text) => HeardLines.Radio(new CommsMessage { Sender = Speaker, Text = text }, "Payroll", Color.white);

        private static string[] Recalled(OocColumnModel column, ClientChatLog log, bool withInWorld)
        {
            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, recalled: true, log.Messages, shown, withInWorld);
            return shown.Select(line => line.Message.Text).ToArray();
        }
    }
}
