using System.Collections;
using NUnit.Framework;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: UI hung on the world is placed after everything that moves a body or the camera this frame, so speech chips,
    // progress rings and labels don't shake along a walk · Not cheaper because: it is the order of Play Mode's player loop
    public class ScreenProjectorTests
    {
        /// <summary>Moves the body and the camera in the last LateUpdate of the frame.</summary>
        [DefaultExecutionOrder(32000)]
        private sealed class Walker : MonoBehaviour
        {
            public Camera Camera;

            /// <summary>The frame it last moved in, and where that frame draws the body.</summary>
            public int Frame { get; private set; }

            public Vector2 Drawn { get; private set; }

            private void LateUpdate()
            {
                transform.position += new Vector3(0.13f, 0f, 0.07f);
                Camera.transform.position += new Vector3(0.05f, 0f, -0.02f);
                Frame = Time.frameCount;
                Drawn = Camera.WorldToScreenPoint(transform.position);
            }
        }

        [UnityTest]
        public IEnumerator Placement_SeesTheBodyAndCameraWhereTheFrameDrawsThem()
        {
            GameObject eye = new("Projector test camera", typeof(Camera));
            GameObject body = new("Projector test body");
            try
            {
                Camera camera = eye.GetComponent<Camera>();
                eye.transform.position = new Vector3(0f, 0f, -10f);
                Walker walker = body.AddComponent<Walker>();
                walker.Camera = camera;

                int placed = 0;
                int late = 0;
                ScreenProjector.EachFrame(walker, screen =>
                {
                    placed++;
                    Assert.IsTrue(screen.TryProject(camera, body.transform.position, out Vector2 at));

                    // Asked as it places: a frame later, UI placed too early has caught up with where the body was.
                    if (walker.Frame == Time.frameCount && Vector2.Distance(walker.Drawn, at) < 0.01f)
                    {
                        late++;
                    }
                });

                for (int frame = 0; frame < 6; frame++)
                {
                    yield return null;
                }

                Assert.GreaterOrEqual(placed, 5, "placed every frame");
                Assert.AreEqual(placed, late, "each time after the body and camera moved, where the frame draws the body");

                walker.enabled = false;
                yield return null;
                int stopped = placed;
                yield return null;
                Assert.AreEqual(stopped, placed, "a disabled owner places nothing");
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(eye);
            }
        }
    }
}
