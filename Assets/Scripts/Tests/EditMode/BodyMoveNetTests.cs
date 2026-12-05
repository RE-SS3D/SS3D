using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.2 (Documents/architecture/2026-12_body-network-state.md): the pure parts of predicted
    /// walking. The server takes a get-up's root and drift the owner reports only around a ragdoll (<see cref="GetUpWindow"/>, P4.5),
    /// and adds the Downed fall's travel up for its step (<see cref="ServerRootMotion"/>); walking bodies drift apart instead of blocking each other (<see cref="BodySoftContact"/>,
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
        public void GetUpDrift_IsTakenOnce_AWindow()
        {
            GetUpWindow window = new();
            Assert.IsFalse(window.TakeDrift(10f), "no ragdoll, no get-up: a cheat");

            window.Open(10f);
            Assert.IsTrue(window.TakeDrift(10f));
            Assert.IsFalse(window.TakeDrift(10.1f), "a modified client sending it every tick adds it once");

            window.Open(10f + GetUpWindow.GraceSeconds + 1f);
            Assert.IsTrue(window.TakeDrift(10f + GetUpWindow.GraceSeconds + 1f), "the next ragdoll's get-up");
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

        [Test]
        public void DriftWindow_IsOpen_WhileTheBodyLies_AndForItsGrace()
        {
            GetUpWindow window = new();
            Assert.IsFalse(window.IsOpen(10f), "nothing knocked the body down: a drift is a cheat");

            window.Open(10f);
            Assert.IsTrue(window.IsOpen(10f + GetUpWindow.GraceSeconds - 0.01f), "a get-up's drift is taken after the ragdoll");
            Assert.IsFalse(window.IsOpen(10f + GetUpWindow.GraceSeconds + 0.01f), "the grace ran out");
        }

        [Test]
        public void DriftWindow_Reset_ForgetsTheGetUp()
        {
            GetUpWindow window = new();
            window.Open(10f);
            window.Reset();

            Assert.IsFalse(window.IsOpen(10f));
        }

        [Test]
        public void GetUpRoot_IsTakenOnce_AWindow_AndNotTooFar()
        {
            GetUpWindow window = new();
            Vector3 server = new(5f, 0f, 5f);
            Vector3 near = server + new Vector3(0.2f, 0f, 0f);
            Assert.IsFalse(window.TakeRoot(near, server, 10f), "no ragdoll, no get-up: a cheat");

            window.Open(10f);
            Assert.IsFalse(window.TakeRoot(server + new Vector3(GetUpWindow.MaxRootMetres + 0.1f, 0f, 0f), server, 10f), "too far");
            Assert.IsTrue(window.TakeRoot(near, server, 10f));
            window.Open(10.1f);
            Assert.IsFalse(window.TakeRoot(near, server, 10.2f), "once a window, however long it is held open");

            window.Open(10f + GetUpWindow.GraceSeconds + 1f);
            Assert.IsTrue(window.TakeRoot(near, server, 10f + GetUpWindow.GraceSeconds + 1f), "the next ragdoll's get-up");
        }

        [Test]
        public void ServerRootMotion_GivesTheTravelSinceTheLastStep_Once()
        {
            ServerRootMotion fall = new();
            fall.Add(new Vector3(0.1f, 0f, 0f));
            fall.Add(new Vector3(0.2f, 0f, 0.1f));

            Assert.That(fall.Take(), Is.EqualTo(new Vector3(0.3f, 0f, 0.1f)), "every frame's travel adds up");
            Assert.That(fall.Take(), Is.EqualTo(Vector3.zero), "and the next step starts afresh");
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
        public void ServerInputs_StandInForALateInput_WithTheLast_WithoutItsGetUp()
        {
            ServerMoveInputs inputs = new();
            BodyMoveReplicate sent = new()
            {
                Intent = Vector3.forward,
                Flags = BodyMoveFlags.Walks | BodyMoveFlags.Drift | BodyMoveFlags.GetUp,
                Drift = Vector3.right,
                MotionTick = 40,
            };

            inputs.Take(sent, created: true, Tick);
            BodyMoveReplicate late = inputs.Take(default, created: false, Tick);
            BodyMoveReplicate later = inputs.Take(default, created: false, Tick);

            Assert.IsTrue(inputs.HasInput);
            Assert.That(late.Intent, Is.EqualTo(Vector3.forward), "keeps walking the way it went");
            Assert.IsTrue(late.Has(BodyMoveFlags.Walks));
            Assert.IsFalse(late.Has(BodyMoveFlags.Drift), "a get-up's drift is taken once");
            Assert.IsFalse(late.Has(BodyMoveFlags.GetUp), "and so is its root");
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

        [Test]
        public void Sanitize_DropsNonFiniteInput_AndHoldsTheIntentToARun()
        {
            BodyMoveReplicate nan = new() { Intent = new Vector3(float.NaN, 0f, 0f) };
            BodyMoveReplicate nanDrift = new() { Drift = new Vector3(0f, 0f, float.PositiveInfinity) };
            BodyMoveReplicate fast = new() { Intent = new Vector3(3f, 2f, 0f), Facing = (BodyFacing)200 };

            Assert.IsFalse(nan.Sanitize());
            Assert.IsFalse(nanDrift.Sanitize());
            Assert.IsTrue(fast.Sanitize());
            Assert.That(fast.Intent.magnitude, Is.EqualTo(1f).Within(1e-5f), "no faster than a run");
            Assert.That(fast.Intent.y, Is.EqualTo(0f), "the intent stays on the floor");
            Assert.That(fast.Facing, Is.EqualTo(BodyFacing.Keep), "an unknown facing keeps the body's");
        }
    }
}
