using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Testing;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The arithmetic behind <c>mppm:server-walking</c> (<see cref="ServerWalkingCheck"/>): an honest run stays within reach, a
    /// 1.5 m root cheat does not, and a route followed late still measures as on the route.
    /// </summary>
    public class ServerWalkingCheckTests
    {
        private const float RunSpeed = 4f;

        private static List<ServerWalkingCheck.Sample> Run(float seconds, float fps, float speed, float jumpAt = -1f, float jump = 0f)
        {
            List<ServerWalkingCheck.Sample> samples = new();
            float x = 0f;
            for (float t = 0f; t <= seconds; t += 1f / fps)
            {
                x += speed / fps;
                if (jumpAt >= 0f && t >= jumpAt)
                {
                    x += jump;
                    jumpAt = -1f;
                }

                samples.Add(new ServerWalkingCheck.Sample(t, new Vector3(x, 0f, 0f)));
            }

            return samples;
        }

        [Test]
        public void AnHonestRun_StaysWithinReach_AtAnyFrameRate([Values(30f, 60f, 144f)] float fps)
        {
            float furthest = ServerWalkingCheck.FurthestIn(Run(2f, fps, RunSpeed), ServerWalkingCheck.JumpWindowSeconds);
            Assert.LessOrEqual(furthest, ServerWalkingCheck.HonestReach(RunSpeed));
            Assert.Greater(furthest, RunSpeed * ServerWalkingCheck.JumpWindowSeconds * 0.9f, "A run covers about its speed over the window.");
        }

        [Test]
        public void ARootCheat_IsOutOfReach()
        {
            List<ServerWalkingCheck.Sample> cheat = Run(2f, 30f, 1.5f, jumpAt: 1f, jump: 1.5f);
            Assert.Greater(ServerWalkingCheck.FurthestIn(cheat, ServerWalkingCheck.JumpWindowSeconds), ServerWalkingCheck.HonestReach(RunSpeed));
        }

        [Test]
        public void ARouteFollowedLate_IsOnTheRoute_AndAStrayIsNot()
        {
            // An L-shaped walk; the server's copy samples it at 30 Hz and later, the owner every frame.
            List<ServerWalkingCheck.Sample> owner = new();
            List<ServerWalkingCheck.Sample> server = new();
            for (int i = 0; i <= 600; i++)
            {
                float t = i / 144f;
                owner.Add(new ServerWalkingCheck.Sample(t, Corner(t)));
            }

            for (int i = 0; i <= 125; i++)
            {
                float t = i / 30f;
                server.Add(new ServerWalkingCheck.Sample(t + 0.15f, Corner(t)));
            }

            Assert.Less(ServerWalkingCheck.WorstPathGap(owner, server), 0.01f);

            server[30] = new ServerWalkingCheck.Sample(server[30].Time, server[30].Position + Vector3.forward * 0.3f);
            Assert.Greater(ServerWalkingCheck.WorstPathGap(owner, server), 0.1f, "A server copy that strays from the route is seen.");
        }

        [Test]
        public void NothingToCompare_IsNoMatch()
        {
            Assert.AreEqual(float.PositiveInfinity, ServerWalkingCheck.WorstPathGap(new List<ServerWalkingCheck.Sample>(), Run(1f, 30f, 1f)));
        }

        /// <summary>Along x for two seconds at 1.5 m/s, then along z.</summary>
        private static Vector3 Corner(float t) => t < 2f ? new Vector3(1.5f * t, 0f, 0f) : new Vector3(3f, 0f, 1.5f * (t - 2f));

        [Test]
        public void RangeLag_ComparesTheServerRootWithTheOwnersOnThePacketsTick()
        {
            List<ServerWalkingCheck.Sample> owner = new()
            {
                new(0f, new Vector3(0f, 0f, 0f), 10),
                new(0.01f, new Vector3(0.05f, 0f, 0f), 10),
                new(0.03f, new Vector3(0.2f, 0f, 0f), 11),
                new(0.07f, new Vector3(0.4f, 1f, 0f), 12),
            };
            List<ServerWalkingCheck.Sample> server = new()
            {
                new(0.1f, new Vector3(0f, 0f, 0f)),
                new(0.2f, new Vector3(0f, 0f, 0f), 10),
                new(0.3f, new Vector3(0.1f, 0f, 0f), 12),
                new(0.4f, new Vector3(0.1f, 0f, 0f), 99),
            };

            (float worst, float mean, int count) = ServerWalkingCheck.RangeLag(owner, server);

            Assert.AreEqual(2, count, "Samples without a tick, or with a tick the owner never drew, are skipped.");
            Assert.AreEqual(0.3f, worst, 1e-5f, "Measured on the floor, from the last frame of the tick.");
            Assert.AreEqual(0.175f, mean, 1e-5f);
        }

        [Test]
        public void WorstShortfall_CountsOnlyAnOriginBehindTheOwner()
        {
            List<ServerWalkingCheck.Sample> owner = new();
            for (uint tick = 1; tick <= 10; tick++)
            {
                owner.Add(new ServerWalkingCheck.Sample(tick, new Vector3(tick * 0.1f, 0f, 0f), tick));
            }

            List<ServerWalkingCheck.Sample> origins = new()
            {
                new(0f, new Vector3(0.6f, 0f, 0.3f), 8),
                new(0f, new Vector3(1.5f, 0f, 0f), 9),
                new(0f, new Vector3(0f, 0f, 0f), 2),
            };

            float shortfall = ServerWalkingCheck.WorstShortfall(owner, origins);

            Assert.AreEqual(0.2f, shortfall, 1e-5f, "0.2 m behind along the walk counts; overshoot and sideways don't, nor a tick with no direction yet.");
        }
    }
}
