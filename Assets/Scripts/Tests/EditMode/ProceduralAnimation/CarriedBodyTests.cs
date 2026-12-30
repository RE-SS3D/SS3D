using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A body standing still on a flying, turning shuttle stands still: the grid's way is not its own. It ran on the spot
    /// (owner, 2026-12-27), because the procedural body read its speed from where the root was in the world.
    /// </summary>
    public class CarriedBodyTests
    {
        private const float Speed = 8f;
        private const float TurnRate = 20f;

        private ProceduralBodyProbe _probe;

        [SetUp]
        public void SetUp() => _probe = new ProceduralBodyProbe();

        [TearDown]
        public void TearDown() => _probe.Dispose();

        [TestCase(true, 0f)]
        [TestCase(true, TurnRate)]
        [TestCase(false, 0f)]
        public void ABodyStandingOnAMovingGrid_TakesNoStep_OnceItIsCarried(bool carried, float turnRate)
        {
            ProceduralHumanoidAnimator body = null;
            GridFrame last = default;
            ProceduralBodyProbe.Script script = new() { Seconds = 3f, Configure = made => body = made };
            ProceduralBodyProbe.Recording run = _probe.Run(script, replay: time =>
            {
                GridFrame now = new(new Vector3(Speed * time, 0f, 0f), turnRate * time);
                if (carried)
                {
                    body.Carry(new GridShift(last, now));
                }

                last = now;
                // Off the grid's middle, so a turn takes it round too.
                return (now.PointToWorld(new Vector3(2f, 0f, 1f)), now.Yaw, true, Vector3.zero);
            });

            ProceduralBodyProbe.Frame[] frames = run.Frames.Skip(30).ToArray();
            int stepping = frames.Count(frame => frame.GaitMoving || frame.SwingLeft || frame.SwingRight);
            if (!carried)
            {
                Assert.Greater(stepping, frames.Length / 2, "Moved with nothing carrying it, the body walks: the run would show the fault");
                return;
            }

            Assert.AreEqual(0, stepping, "frames with a foot stepping");
            Vector3 first = FootInBody(frames[0]);
            float slid = frames.Max(frame => Vector3.Distance(FootInBody(frame), first));
            Assert.Less(slid, 0.02f, "The foot keeps its place under the body, metres");
        }

        private static Vector3 FootInBody(ProceduralBodyProbe.Frame frame) =>
            Quaternion.Inverse(Quaternion.Euler(0f, frame.RootYaw, 0f)) * (frame.AnkleLeft - frame.Root);
    }
}
