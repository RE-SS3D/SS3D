using System;
using System.IO;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// What a speech chip shows about its speaker: the department class that colours its name and edge, the name an
    /// action line opens with (a label of its own, never a rich-text tag), and that the sheet has a rule for every
    /// class the code can set.
    /// </summary>
    public class LocalSpeechChipTextTests
    {
        private const string BubbleUssPath = "Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechBubble.uss";

        [Test]
        public void DepartmentClass_IsNullForNone()
        {
            Assert.IsNull(LocalSpeechChipText.DepartmentClass(Department.None));
            Assert.IsNull(LocalSpeechChipText.DepartmentClass((Department)200));
        }

        [Test]
        public void DepartmentClass_NamesEachDepartment()
        {
            Assert.AreEqual("comms-subtitle--dept-engineering", LocalSpeechChipText.DepartmentClass(Department.Engineering));
            Assert.AreEqual("comms-subtitle--dept-command", LocalSpeechChipText.DepartmentClass(Department.Command));
        }

        [Test]
        public void SheetStylesEveryClassTheCodeCanSet()
        {
            string uss = File.ReadAllText(Path.Combine(Application.dataPath, BubbleUssPath));
            foreach (Department each in Enum.GetValues(typeof(Department)))
            {
                string cls = LocalSpeechChipText.DepartmentClass(each);
                if (cls != null)
                {
                    Assert.That(uss, Does.Contain("." + cls + " "), $"LocalSpeechBubble.uss has no rule for .{cls}");
                }
            }

            foreach (SpeechMode mode in Enum.GetValues(typeof(SpeechMode)))
            {
                foreach (AudibilityTier tier in Enum.GetValues(typeof(AudibilityTier)))
                {
                    string kind = LocalSpeechBubbleChip.IconKindFor(mode, tier);
                    if (kind != null)
                    {
                        Assert.That(uss, Does.Contain(".comms-subtitle__icon--" + kind), $"LocalSpeechBubble.uss has no icon for '{kind}'");
                    }
                }
            }
        }

        [Test]
        public void IconKindFor_SaysHowALineWasSaid()
        {
            Assert.IsNull(LocalSpeechBubbleChip.IconKindFor(SpeechMode.Speak, AudibilityTier.Clear));
            Assert.IsNull(LocalSpeechBubbleChip.IconKindFor(SpeechMode.Emote, AudibilityTier.Clear));
            Assert.AreEqual("shout", LocalSpeechBubbleChip.IconKindFor(SpeechMode.Shout, AudibilityTier.Clear));
            Assert.AreEqual("whisper", LocalSpeechBubbleChip.IconKindFor(SpeechMode.Whisper, AudibilityTier.Clear));
            Assert.AreEqual("action", LocalSpeechBubbleChip.IconKindFor(SpeechMode.Action, AudibilityTier.Clear));
            Assert.AreEqual("muffled", LocalSpeechBubbleChip.IconKindFor(SpeechMode.Speak, AudibilityTier.Muffled));
        }

        [Test]
        public void IconKindFor_AWhisperKeepsItsIconWhenMuffled()
        {
            Assert.AreEqual("whisper", LocalSpeechBubbleChip.IconKindFor(SpeechMode.Whisper, AudibilityTier.Muffled));
        }

        [Test]
        public void TrySplitActionName_SplitsTheNameOffTheFront()
        {
            Assert.IsTrue(LocalSpeechChipText.TrySplitActionName("Maria Santos waves at you.", "Maria Santos", out string name, out string rest));
            Assert.AreEqual("Maria Santos", name);
            Assert.AreEqual("waves at you.", rest);
        }

        [Test]
        public void TrySplitActionName_NeedsTheNameToOpenTheLine()
        {
            Assert.IsFalse(LocalSpeechChipText.TrySplitActionName("You wave at Maria Santos.", "Maria Santos", out string name, out string rest));
            Assert.IsNull(name);
            Assert.AreEqual("You wave at Maria Santos.", rest);
        }

        [Test]
        public void TrySplitActionName_NeedsTheNameToEndAtAWordEdge()
        {
            Assert.IsFalse(LocalSpeechChipText.TrySplitActionName("Bobby waves.", "Bob", out _, out _));
            Assert.IsTrue(LocalSpeechChipText.TrySplitActionName("Bob's wrench slips.", "Bob", out string name, out string rest));
            Assert.AreEqual("Bob", name);
            Assert.AreEqual("'s wrench slips.", rest);
        }

        [Test]
        public void TrySplitActionName_TakesTheWholeLineWhenItIsOnlyTheName()
        {
            Assert.IsTrue(LocalSpeechChipText.TrySplitActionName("Ada Vance", "Ada Vance", out string name, out string rest));
            Assert.AreEqual("Ada Vance", name);
            Assert.AreEqual(string.Empty, rest);
        }

        [Test]
        public void TrySplitActionName_LeavesAnUnknownNameAlone()
        {
            Assert.IsFalse(LocalSpeechChipText.TrySplitActionName("Someone waves.", null, out _, out _));
            Assert.IsFalse(LocalSpeechChipText.TrySplitActionName("Someone waves.", string.Empty, out _, out _));
            Assert.IsFalse(LocalSpeechChipText.TrySplitActionName(null, "Bob", out _, out _));
        }

        [Test]
        public void TrySplitActionName_KeepsMarkupInANameAsPlainText()
        {
            // A player's name can hold anything: it comes back as the label's own text, to be shown with rich text off.
            const string Name = "<color=red>Eve</color>";
            Assert.IsTrue(LocalSpeechChipText.TrySplitActionName(Name + " waves.", Name, out string name, out string rest));
            Assert.AreEqual(Name, name);
            Assert.AreEqual("waves.", rest);
        }
    }
}
