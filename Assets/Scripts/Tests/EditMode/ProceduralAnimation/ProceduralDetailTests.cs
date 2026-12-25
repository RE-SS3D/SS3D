using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    // Guards: the procedural body's level of detail: full rate for the driven body and large ones, less for small and unseen
    // ones, 12 Hz without fingers on a dedicated server, and never slower than the tick on a host · Not cheaper
    // because: pure rules and camera maths
    public class ProceduralDetailTests
    {
        [Test]
        public void TheDrivenBody_AndLargeOnes_PoseEveryFrameWithFingers()
        {
            foreach (ProceduralDetail.Level level in new[]
                     {
                         ProceduralDetail.For(true, false, false, -1f),
                         ProceduralDetail.For(false, false, true, ProceduralDetail.LargeOnScreen),
                     })
            {
                Assert.AreEqual(0f, level.Interval);
                Assert.IsTrue(level.Fingers);
            }
        }

        [Test]
        public void ALargeBody_StaysOneUntilItIsClearlySmaller()
        {
            const float justUnder = ProceduralDetail.LargeOnScreen * 0.95f;
            Assert.IsTrue(ProceduralDetail.For(false, false, false, justUnder, true).Fingers);
            Assert.IsFalse(ProceduralDetail.For(false, false, false, justUnder, false).Fingers);
            Assert.IsFalse(ProceduralDetail.For(false, false, false, ProceduralDetail.LargeOnScreen * 0.8f, true).Fingers);
        }

        [Test]
        public void SmallAndUnseenBodies_PoseLess_ButAHostNeverSlowerThanTheTick()
        {
            Assert.AreEqual(ProceduralDetail.TickSeconds, ProceduralDetail.For(false, false, false, ProceduralDetail.SmallOnScreen).Interval);
            Assert.AreEqual(ProceduralDetail.SmallSeconds, ProceduralDetail.For(false, false, false, 0.01f).Interval);
            Assert.AreEqual(ProceduralDetail.UnseenSeconds, ProceduralDetail.For(false, false, false, -1f).Interval);
            Assert.AreEqual(ProceduralDetail.TickSeconds, ProceduralDetail.For(false, false, true, -1f).Interval);
        }

        [Test]
        public void ADedicatedServer_PosesTwelveTimesASecond_WithoutFingers()
        {
            ProceduralDetail.Level level = ProceduralDetail.For(false, true, true, -1f);
            Assert.AreEqual(ProceduralDetail.ServerSeconds, level.Interval);
            Assert.IsFalse(level.Fingers);
        }

        [Test]
        public void ScreenShare_ShrinksWithDistance_AndIsNegativeBehindTheCamera()
        {
            GameObject cameraObject = new("DetailCamera") { hideFlags = HideFlags.DontSave };
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.fieldOfView = 60f;
                camera.aspect = 16f / 9f;
                cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 0.9f, -10f), Quaternion.identity);
                float near = ProceduralDetail.ScreenShare(camera, Vector3.zero);
                float far = ProceduralDetail.ScreenShare(camera, new Vector3(0f, 0f, 30f));
                Assert.That(near, Is.EqualTo(1.8f / (2f * 10f * Mathf.Tan(30f * Mathf.Deg2Rad))).Within(1e-3f));
                Assert.That(far, Is.LessThan(near));
                Assert.Less(ProceduralDetail.ScreenShare(camera, new Vector3(0f, 0f, -20f)), 0f);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
