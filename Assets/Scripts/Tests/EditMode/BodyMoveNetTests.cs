using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.2 (Documents/architecture/systems/body-network.md): the pure parts of predicted
    /// walking. Walking bodies drift apart instead of blocking each other (<see cref="BodySoftContact"/>,
    /// Decision 21); a late input is stood in for by the last (<see cref="ServerMoveInputs"/>); and a modified client's input
    /// is made safe before it is stepped (<see cref="BodyMoveReplicate.Sanitize"/>).
    /// </summary>
    public class BodyMoveNetTests
    {
        /// <summary>The game's tick length (30 Hz).</summary>
        private const float Tick = 1f / 30f;

        [Test]
        public void ServerInputs_LetTheKeysGo_OnceInputsAreMissingForLongerThanTheRepeat()
        {
            ServerMoveInputs inputs = new();
            BodyMoveReplicate sent = new() { Intent = Vector3.forward, Flags = BodyMoveFlags.Walks | BodyMoveFlags.Run };
            inputs.Take(sent, created: true, Tick);

            int repeats = Mathf.FloorToInt(ServerMoveInputs.RepeatSeconds / Tick);
            for (int i = 0; i < repeats; i++)
            {
                BodyMoveReplicate repeated = inputs.Take(default, created: false, Tick);
                Assert.That(repeated.Intent, Is.EqualTo(Vector3.forward), $"missing input {i + 1}: a lost packet is stood in for");
                Assert.IsTrue(repeated.Has(BodyMoveFlags.Run));
            }

            BodyMoveReplicate stopped = inputs.Take(default, created: false, Tick);
            Assert.That(stopped.Intent, Is.EqualTo(Vector3.zero), "a client that went quiet stops walking");
            Assert.IsFalse(stopped.Has(BodyMoveFlags.Run));
            Assert.IsTrue(stopped.Has(BodyMoveFlags.Walks), "it still steps: gravity, the coast and the wind move it");

            Assert.That(inputs.Take(sent, created: true, Tick).Intent, Is.EqualTo(Vector3.forward), "its next input walks again");
            Assert.That(inputs.Take(default, created: false, Tick).Intent, Is.EqualTo(Vector3.forward), "and the repeat starts over");
        }

        [Test]
        public void ServerInputs_StandIn_ATickOn_InBothCounters()
        {
            ServerMoveInputs inputs = new();
            BodyMoveReplicate sent = new() { Flags = BodyMoveFlags.Walks, MotionTick = 40 };
            sent.SetTick(100);
            inputs.Take(sent, created: true, Tick);

            BodyMoveReplicate estimated = default;
            estimated.SetTick(106);
            BodyMoveReplicate late = inputs.Take(estimated, created: false, Tick);
            Assert.That(late.GetTick(), Is.EqualTo(101u), "the owner's next tick, not FishNet's estimate");
            Assert.That(late.MotionTick, Is.EqualTo(41u), "and its motion tick with it");
            Assert.That(inputs.Take(estimated, created: false, Tick).GetTick(), Is.EqualTo(102u));
        }

        [Test]
        public void ServerInputs_SayWhenTheyStoodIn()
        {
            ServerMoveInputs inputs = new();
            inputs.Take(new BodyMoveReplicate { Flags = BodyMoveFlags.Walks }, created: true, Tick);
            Assert.IsFalse(inputs.LastWasStandIn, "the owner's own input");

            inputs.Take(default, created: false, Tick);
            Assert.IsTrue(inputs.LastWasStandIn, "a missing one is stood in for");

            inputs.Take(new BodyMoveReplicate { Flags = BodyMoveFlags.Walks }, created: true, Tick);
            Assert.IsFalse(inputs.LastWasStandIn, "the next real input");
        }

        [Test]
        public void ServerStepStamp_IsTheOwnersMotionTick_WhileItKeepsUp()
        {
            Assert.That(ServerStepMotion.Stamp(498, 500), Is.EqualTo(498u), "the aim's tick, a queue behind");
            Assert.That(ServerStepMotion.Stamp(500 - ServerStepMotion.MaxLagTicks, 500), Is.EqualTo(500 - ServerStepMotion.MaxLagTicks));
            Assert.That(ServerStepMotion.Stamp(4, 6), Is.EqualTo(4u), "right after the server starts");
        }

        [Test]
        public void ServerStepStamp_FollowsTheServer_WhenTheOwnersTickFallsBehind()
        {
            for (uint server = 500; server < 510; server++)
            {
                Assert.That(ServerStepMotion.Stamp(0, server), Is.EqualTo(server - ServerStepMotion.MaxLagTicks),
                    "a motion tick stuck at 0 would show the server's root standing in the past");
            }
        }

        /// <summary>
        /// A client that just joined, as measured: its first packets put its ticks 14 behind the server's, then quicker ones 4
        /// ahead, while the server still steps the inputs that came late. The server puts it into a locker right after.
        /// </summary>
        [TestCase(BodyRenderClock.ServerDelayTicks, TestName = "ABodyMovedAsTheOwnersOffsetDrops_IsDrawnThere_OnTheServer")]
        [TestCase(BodyRenderClock.DelayTicks, TestName = "ABodyMovedAsTheOwnersOffsetDrops_IsDrawnThere_OnAWatcher")]
        public void ABodyMovedAsTheOwnersOffsetDrops_IsDrawnThere(float delayTicks)
        {
            const uint first = 1000;
            const uint quick = first + 40;
            const uint moved = quick + 2;
            const uint queue = 3;
            Vector3 before = new(-1f, 0f, 0f);
            Vector3 locker = new(2f, 0f, -1.9f);
            ServerStepMotion step = new();
            BodyMotionBuffer buffer = new();
            BodyRenderClock clock = new() { Delay = delayTicks };
            clock.Add(buffer);
            uint drawnThere = 0;
            for (uint server = first; server < moved + 30; server++)
            {
                step.MotionOffset.ToServerTick(server < quick ? server - 14 : server + 4, server);
                buffer.Add(new BodyMotionSample
                {
                    Tick = step.NextStamp(server - 14 - queue, server, out _),
                    RootPosition = server < moved ? before : locker,
                    RootRotation = Quaternion.identity,
                });

                clock.Advance(Tick, 1f / Tick);
                buffer.Sample(clock.RenderTick, out BodyMotionSample shown);
                bool there = (shown.RootPosition - locker).sqrMagnitude < 1e-6f;
                Assert.IsFalse(there && server < moved, "not before it is moved");
                Assert.IsTrue(there || drawnThere == 0, $"drawn back where it was, {server - moved} ticks after the move");
                drawnThere = there && drawnThere == 0 ? server : drawnThere;
            }

            Assert.That(drawnThere, Is.Not.Zero, "never drawn in the locker");
            Assert.That(drawnThere - moved, Is.LessThanOrEqualTo(3u), "ticks from the move until it is drawn there");
        }

        [Test]
        public void ServerStepStamp_NeverGoesBack_WhoeverMovesTheBody()
        {
            const uint server = 1000;
            ServerStepMotion step = new();
            step.MotionOffset.ToServerTick(server - 14, server);
            Assert.That(step.NextStamp(server - 4, server, out uint madeAt), Is.EqualTo(server + 10), "an owner's step, ahead of the server");
            Assert.That(madeAt, Is.EqualTo(server + 10));

            step.MotionOffset.ToServerTick(server + 5, server + 1);
            Assert.That(step.NextStamp(server - 3, server + 1, out madeAt), Is.EqualTo(server + 10), "held as the offset drops from 14 to -4");
            Assert.That(madeAt, Is.EqualTo(server - 7), "but its aim is looked up where the input was made");

            step.Reset();
            Assert.That(step.NextStamp(null, server + 2, out _), Is.EqualTo(server + 10), "the owner left: watchers still hold what it did");
            Assert.That(step.NextStamp(null, server + 11, out _), Is.EqualTo(server + 11), "and the server's own ticks lead once they catch up");
        }

        [Test]
        public void SoftContact_PushesApart_ByTheOverlap()
        {
            Vector3 half = BodySoftContact.Push(new Vector3(0.3f, 0f, 0f), Vector3.zero, 0.6f, true);
            Vector3 full = BodySoftContact.Push(new Vector3(0.001f, 0f, 0f), Vector3.zero, 0.6f, true);

            Assert.That(half.x, Is.EqualTo(BodySoftContact.Speed * 0.5f).Within(1e-4f), "half overlapped, half speed, away");
            Assert.That(full.x, Is.EqualTo(BodySoftContact.Speed).Within(0.05f));
            Assert.That(half.y, Is.EqualTo(0f), "the push stays on the floor");
        }

        [Test]
        public void SoftContact_LeavesBodiesThatDoNotTouch()
        {
            Assert.That(BodySoftContact.Push(new Vector3(0.7f, 0f, 0f), Vector3.zero, 0.6f, true), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void SoftContact_SplitsTwoBodiesOnOneSpot_OppositeWays()
        {
            Vector3 first = BodySoftContact.Push(Vector3.zero, Vector3.zero, 0.6f, true);
            Vector3 second = BodySoftContact.Push(Vector3.zero, Vector3.zero, 0.6f, false);

            Assert.That(first.magnitude, Is.GreaterThan(0f));
            Assert.That(first + second, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ServerInputs_StandInForALateInput_WithTheLast()
        {
            ServerMoveInputs inputs = new();
            BodyMoveReplicate sent = new()
            {
                Intent = Vector3.forward,
                Flags = BodyMoveFlags.Walks,
                MotionTick = 40,
            };

            inputs.Take(sent, created: true, Tick);
            BodyMoveReplicate late = inputs.Take(default, created: false, Tick);
            BodyMoveReplicate later = inputs.Take(default, created: false, Tick);

            Assert.IsTrue(inputs.HasInput);
            Assert.That(late.Intent, Is.EqualTo(Vector3.forward), "keeps walking the way it went");
            Assert.IsTrue(late.Has(BodyMoveFlags.Walks));
            Assert.That(late.MotionTick, Is.EqualTo(41u));
            Assert.That(later.MotionTick, Is.EqualTo(42u));
        }

        [Test]
        public void ServerInputs_HaveNoInput_UntilTheOwnerSendsOne()
        {
            ServerMoveInputs inputs = new();
            inputs.Take(default, created: false, Tick);

            Assert.IsFalse(inputs.HasInput);
        }

        [TestCase(995u, 995u, TestName = "An honest seen tick is taken as it is")]
        [TestCase(0u, 1000u - BodyMoveReplicate.MaxTicksBack, TestName = "A claim to have seen nothing doesn't hold off a belt or hunger")]
        [TestCase(5000u, 1000u, TestName = "Nobody has seen what is to come")]
        public void TheServerBoundsTheSeenTick(uint claimed, uint taken) =>
            Assert.AreEqual(taken, BodyMoveReplicate.BoundSeenTick(claimed, 1000));

        [Test]
        public void Sanitize_DropsNonFiniteInput_AndHoldsTheIntentToARun()
        {
            BodyMoveReplicate nan = new() { Intent = new Vector3(float.NaN, 0f, 0f) };
            BodyMoveReplicate nanFacing = new() { FacingYaw = float.PositiveInfinity };
            BodyMoveReplicate fast = new() { Intent = new Vector3(3f, 2f, 0f), Facing = (BodyFacing)200 };

            Assert.IsFalse(nan.Sanitize());
            Assert.IsFalse(nanFacing.Sanitize());
            Assert.IsTrue(fast.Sanitize());
            Assert.That(fast.Intent.magnitude, Is.EqualTo(1f).Within(1e-5f), "no faster than a run");
            Assert.That(fast.Intent.y, Is.EqualTo(0f), "the intent stays on the floor");
            Assert.That(fast.Facing, Is.EqualTo(BodyFacing.Keep), "an unknown facing keeps the body's");
        }
    }
}
