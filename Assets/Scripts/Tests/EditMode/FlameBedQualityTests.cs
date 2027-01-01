using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class FlameBedQualityTests
    {
        private int _level;
        private GameObject _parent;

        [SetUp]
        public void SetUp()
        {
            _level = QualitySettings.GetQualityLevel();
            _parent = new GameObject("Fire");
        }

        [TearDown]
        public void TearDown()
        {
            QualitySettings.SetQualityLevel(_level, false);
            Object.DestroyImmediate(_parent);
        }

        [Test]
        public void OnlyLowTakesFewerStepsThroughAFire()
        {
            Vector4 low = SamplingAt("Low");
            Vector4 medium = SamplingAt("Medium");
            Assert.That(low.x, Is.LessThan(medium.x), "steps per metre");
            Assert.That(low.z, Is.LessThan(medium.z), "most steps");
            Assert.That(SamplingAt("High"), Is.EqualTo(medium));
            Assert.That(SamplingAt("Ultra"), Is.EqualTo(medium));
        }

        private Vector4 SamplingAt(string quality)
        {
            int level = System.Array.IndexOf(QualitySettings.names, quality);
            Assert.That(level, Is.GreaterThanOrEqualTo(0), quality);
            QualitySettings.SetQualityLevel(level, false);
            FlameBed bed = FlameBed.Create(_parent.transform, quality, 0f);
            bed.TryRestart(Vector3.zero, 10f);
            bed.Burn(Vector3.zero, 0.7f, 0.72f);
            bed.Show(Vector2.zero);
            return bed.GetComponent<MeshRenderer>().sharedMaterial.GetVector("_Sampling");
        }
    }
}
