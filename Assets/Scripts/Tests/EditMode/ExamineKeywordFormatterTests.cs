using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Examine;
using UnityEngine;

namespace EditorTests
{
    public class ExamineKeywordFormatterTests
    {
        private const string TokensPath = "Assets/Content/Systems/UI/Tokens/ui-tokens.uss";

        [Test]
        public void KnownTagsBecomeColourSpans()
        {
            Assert.AreEqual(
                "Seal: <color=#f2584a>breached</color>.",
                ExamineKeywordFormatter.Format("Seal: <k=danger>breached</k>."));
            Assert.AreEqual(
                "<color=#5cd67a>powered</color>, <color=#ffbc40>panel open</color>",
                ExamineKeywordFormatter.Format("<k=good>powered</k>, <k=warn>panel open</k>"));
        }

        [Test]
        public void UnknownTagRendersPlain()
        {
            Assert.AreEqual("It is shiny.", ExamineKeywordFormatter.Format("It is <k=sparkle>shiny</k>."));
        }

        [Test]
        public void DepartmentTagTakesTheDepartmentsColour()
        {
            Assert.AreEqual("<color=#ffcc3c>Engineer</color>", ExamineKeywordFormatter.Format("<k=dept:engineering>Engineer</k>"));
            Assert.AreEqual("Clown", ExamineKeywordFormatter.Format("<k=dept:circus>Clown</k>"));
            Assert.IsTrue(ExamineKeywordFormatter.IsKnownTag("dept:engineering"));
            Assert.IsFalse(ExamineKeywordFormatter.IsKnownTag("dept:"));
        }

        /// <summary>Every tagged word the substance and item lines use has a colour.</summary>
        [Test]
        public void SubstanceAndItemWordsAreColoured()
        {
            foreach ((string key, string english) in ExamineSubstanceKeys.All.Concat(ExamineItemKeys.All))
            {
                foreach (string tag in ExamineKeywordFormatter.EnumerateTags(english))
                {
                    StringAssert.StartsWith("<color=", ExamineKeywordFormatter.Format($"<k={tag}>word</k>"), key);
                }
            }

            Assert.AreEqual("The liquid looks <color=#56b2ff>blue</color>.",
                ExamineKeywordFormatter.Format("The liquid looks <k=colour:blue>blue</k>."));
        }

        [Test]
        public void NestedTagsCloseInOrder()
        {
            Assert.AreEqual(
                "<color=#ffbc40>low and <color=#f2584a>leaking</color></color>",
                ExamineKeywordFormatter.Format("<k=warn>low and <k=danger>leaking</k></k>"));
            Assert.AreEqual(
                "a <color=#f2584a>b</color> c",
                ExamineKeywordFormatter.Format("a <k=unknown><k=danger>b</k></k> c"));
        }

        [Test]
        public void MalformedMarkupNeverLeaksTags()
        {
            Assert.AreEqual("<color=#f2584a>dead</color>", ExamineKeywordFormatter.Format("<k=danger>dead"));
            Assert.AreEqual("dead", ExamineKeywordFormatter.Format("dead</k>"));
            Assert.AreEqual("broken <k=danger", ExamineKeywordFormatter.Format("broken <k=danger"));
        }

        [Test]
        public void OtherRichTextAndPlainTextPassThrough()
        {
            Assert.AreEqual("<b>bold</b> 5 < 6", ExamineKeywordFormatter.Format("<b>bold</b> 5 < 6"));
            Assert.AreEqual(string.Empty, ExamineKeywordFormatter.Format(null));
        }

        [Test]
        public void StripTagsLeavesWordsOnly()
        {
            Assert.AreEqual(
                "He seems to be hurt and bleeding from the head.",
                ExamineKeywordFormatter.StripTags(
                    "He seems to be <k=warn>hurt</k> and <k=danger>bleeding</k> from the head."));
        }

        [Test]
        public void EnumerateTagsListsEveryTag()
        {
            CollectionAssert.AreEqual(
                new[] { "warn", "danger" },
                ExamineKeywordFormatter.EnumerateTags("<k=warn>a</k> <k=danger>b</k>").ToArray());
        }

        /// <summary>Rich text cannot read USS variables, so the formatter copies the values.</summary>
        [TestCase("--ui-ok", ExamineKeywordFormatter.GoodColor)]
        [TestCase("--ui-warn", ExamineKeywordFormatter.WarnColor)]
        [TestCase("--ui-danger", ExamineKeywordFormatter.DangerColor)]
        public void ColoursMatchStateTokens(string token, string hex)
        {
            Assert.IsTrue(ColorUtility.TryParseHtmlString(hex, out Color parsed));
            Color32 colour = parsed;
            StringAssert.Contains($"{token}: rgb({colour.r}, {colour.g}, {colour.b});", File.ReadAllText(TokensPath));
        }
    }
}
