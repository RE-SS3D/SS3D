using NUnit.Framework;
using SS3D.Localization;
using SS3D.Tests;

namespace EditorTests
{
    public class LocalizedTextServiceTests : EditModeTest
    {
        [TearDown]
        public void TearDownServiceTests()
        {
            LocalizedTextService.ResetForTests();
        }

        [Test]
        public void GetStringReturnsEmptyForEmptyKey()
        {
            string result = LocalizedTextService.GetString(string.Empty);

            Assert.AreEqual(string.Empty, result);
        }

        [Test]
        public void EnsureInitializedCanBeCalledMultipleTimes()
        {
            LocalizedTextService.EnsureInitialized();
            LocalizedTextService.EnsureInitialized();

            Assert.Pass();
        }

        [Test]
        public void ResetForTestsAllowsReinitialization()
        {
            LocalizedTextService.EnsureInitialized();
            LocalizedTextService.ResetForTests();
            LocalizedTextService.EnsureInitialized();

            Assert.Pass();
        }

        [Test]
        public void GetFormattedStringFormatsPositionalArgument()
        {
            string result = LocalizedTextService.GetFormattedString(
                "Examine",
                "examine.identification.owner",
                new object[] { "Jane Doe" });

            Assert.AreEqual("Registered to: Jane Doe", result);
        }

        [Test]
        public void GetFormatsNamedArgument()
        {
            string result = LocalizedTextService.Get(
                "examine.identification.role",
                ("arg0", "Engineer"));

            Assert.AreEqual("Assignment: Engineer", result);
        }

        [Test]
        public void HasKeyFindsEnglishMessage()
        {
            Assert.IsTrue(LocalizedTextService.HasKey("entities.fauna.ian.name"));
            Assert.IsFalse(LocalizedTextService.HasKey("test.missing.key"));
        }

        [Test]
        public void MissingKeyReturnsMarkerInEditor()
        {
            string result = LocalizedTextService.GetString("test.missing.key");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Assert.AreEqual("[MISSING: test.missing.key]", result);
#else
            Assert.AreEqual("test.missing.key", result);
#endif
        }
    }
}
