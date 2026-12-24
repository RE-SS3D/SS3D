using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>A floating body's legs hang under it as it drifts, with no step (<see cref="FloatPose"/>), and it lands on its feet.</summary>
    public class FloatPoseTests
    {
        private const float Lands = 2f;

        [Test]
        public void Floating_LegsHangStillUnderTheDriftingBody_AndLandingPlantsThem()
        {
            using ProceduralBodyProbe probe = new();
            int landings = 0;
            float strayed = 0f;
            Vector3? hung = null;
            bool subscribed = false;
            float now = 0f;
            ProceduralBodyProbe.Recording recording = probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Drift",
                Seconds = 4f,
                Input = _ => Vector2.up,
                FloatsAt = time => time < Lands,
                Observe = (time, body) =>
                {
                    now = time;
                    if (!subscribed)
                    {
                        body.FootLanded += _ => landings += now < Lands - 0.05f ? 1 : 0;
                        subscribed = true;
                    }

                    if (time > 1f && time < Lands)
                    {
                        Vector3 ankle = body.Rig.ToRootSpace(body.Rig.LegLeft.End.position);
                        hung ??= ankle;
                        strayed = Mathf.Max(strayed, Vector3.Distance(hung.Value, ankle));
                    }
                },
            });
            Assert.That(landings, Is.Zero, "No step lands while floating");
            Assert.That(strayed, Is.LessThan(0.03f), "The foot keeps its place under the drifting body (the idle sway aside)");
            Assert.That(recording.Frames.Exists(frame => frame.Time > Lands + 0.5f && frame.SwingLeft), "Back on the deck, it walks");
        }
    }
}
