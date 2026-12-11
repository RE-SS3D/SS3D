using System.Globalization;
using System.Threading;
using NUnit.Framework;
using SS3D.Core;

namespace EditorTests
{
    /// <summary>
    /// The editor runs in the invariant culture on a comma-decimal machine too, so formatted numbers in tests and in the
    /// game read "12.5", never "12,5".
    /// </summary>
    public class InvariantCultureBootstrapTests
    {
        private CultureInfo _culture;
        private CultureInfo _defaultCulture;

        [SetUp]
        public void RememberCulture()
        {
            _culture = Thread.CurrentThread.CurrentCulture;
            _defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        }

        [TearDown]
        public void RestoreCulture()
        {
            Thread.CurrentThread.CurrentCulture = _culture;
            CultureInfo.DefaultThreadCurrentCulture = _defaultCulture;
        }

        [Test]
        public void TheEditor_RunsInTheInvariantCulture()
        {
            Assert.AreEqual(CultureInfo.InvariantCulture, CultureInfo.CurrentCulture);
        }

        [Test]
        public void Apply_OnACommaDecimalLocale_FormatsAndParsesWithAPoint()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.AreEqual("12,5", 12.5f.ToString("0.0"), "de-DE writes a comma before the bootstrap");

            InvariantCultureBootstrap.Apply();

            Assert.AreEqual("12.5", 12.5f.ToString("0.0"));
            Assert.AreEqual(12.5f, float.Parse("12.5"));
            Assert.AreEqual(CultureInfo.InvariantCulture, CultureInfo.DefaultThreadCurrentCulture);
        }
    }
}
