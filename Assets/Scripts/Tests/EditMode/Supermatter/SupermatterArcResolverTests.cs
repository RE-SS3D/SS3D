using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Supermatter;
using UnityEngine;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// Where the crystal's arcs land, against /tg/'s <c>supermatter_zap</c>, on a fake world of tiles
    /// (supermatter-engine.plan.md arcs-coils).
    /// </summary>
    public class SupermatterArcResolverTests
    {
        private static readonly SupermatterArcTarget Crystal =
            new(SupermatterArcTargetKind.Machine, "crystal", Vector2Int.zero, Vector3.zero);

        [Test]
        public void Arc_GoesToACoil_BeforeABodyOrAMachine()
        {
            var world = new FakeWorld();
            FakeCoil coil = world.AddCoil(new Vector2Int(2, 0));
            world.Add(SupermatterArcTargetKind.Living, "engineer", new Vector2Int(1, 0));
            world.Add(SupermatterArcTargetKind.Machine, "apc", new Vector2Int(0, 1));

            int coilFirst = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                var resolver = new SupermatterArcResolver();
                world.Reset();
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, 0f, new System.Random(seed));
                if (world.FirstHit == coil)
                    coilFirst++;
            }

            // The coil wins its 70% roll; failing that the body gets 20%; failing both, the coil is just another
            // machine or object, as /tg/'s fall-through allows: 0.7 + 0.3 × 0.8 × 0.5 = 82%.
            Assert.That(coilFirst, Is.InRange(150, 178));
        }

        [Test]
        public void Arc_KeepsJumpingBetweenCoils_UntilBelowTheCutoff()
        {
            var world = new FakeWorld();
            for (int i = 0; i < 4; i++)
                world.AddCoil(new Vector2Int(i - 1, 2));

            var resolver = new SupermatterArcResolver();
            resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, 0f, new System.Random(1));

            // Each coil keeps a quarter and passes three quarters on; it stops below 240 kJ, so at most
            // 1e6 → 750k → 562k → 422k → 316k is captured (four coils).
            Assert.That(world.CoilJoules, Is.GreaterThan(250_000f));
            Assert.That(world.CoilJoules, Is.LessThanOrEqualTo(1e6f * (1f - Mathf.Pow(0.75f, 4f)) + 1f));
            Assert.AreEqual(world.Hits.Count, resolver.Segments.Count);
        }

        [Test]
        public void Arc_BelowTheCutoff_GoesNowhere()
        {
            var world = new FakeWorld();
            world.AddCoil(new Vector2Int(1, 0));
            var resolver = new SupermatterArcResolver();
            resolver.Fire(world, Crystal, 3, 200_000f, 240_000f, 1500f, false, 0f, new System.Random(1));
            Assert.AreEqual(0, world.Hits.Count);
            Assert.AreEqual(0, resolver.Segments.Count);
        }

        [Test]
        public void NoCoils_ArcShocksBodiesAndHitsMachines_ForNoPower()
        {
            var world = new FakeWorld();
            world.Add(SupermatterArcTargetKind.Living, "engineer", new Vector2Int(1, 0));
            world.Add(SupermatterArcTargetKind.Machine, "apc", new Vector2Int(0, 2));

            var resolver = new SupermatterArcResolver();
            for (int seed = 0; seed < 50; seed++)
            {
                world.Reset();
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, seed * 2f, new System.Random(seed));
            }

            Assert.That(world.Shocks, Is.Not.Empty);
            Assert.That(world.Shocks, Is.All.InRange(5f, 10f), "below 7000 MeV a shock is 5–10");
            Assert.AreEqual(0f, world.CoilJoules);
        }

        [Test]
        public void GroundingRods_TakeWhatTheCoilsPassOn_SoBodiesAreSpared()
        {
            int shocks = ShocksOverManyArcs(withRods: true, out float coilJoules, out int rodHits);
            Assert.AreEqual(0, shocks, "a bolted rod always outranks a body, and an arc ends on it");
            Assert.That(rodHits, Is.GreaterThan(0));
            Assert.That(coilJoules, Is.GreaterThan(0f), "coils still outrank the rods");

            int unguarded = ShocksOverManyArcs(withRods: false, out _, out _);
            Assert.That(unguarded, Is.GreaterThan(0), "without rods the coils' leftover finds the engineer");
        }

        [Test]
        public void GroundingRod_TakesEveryArc_EvenRightAfterAHit()
        {
            var world = new FakeWorld();
            FakeRod rod = world.AddRod(new Vector2Int(1, 0));
            world.Add(SupermatterArcTargetKind.Living, "engineer", new Vector2Int(0, 1));

            var resolver = new SupermatterArcResolver();
            for (int i = 0; i < 20; i++)
            {
                world.Reset();
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, i * 0.1f, new System.Random(i));
                Assert.AreSame(rod, world.FirstHit, "/tg/ rods never sit out a second");
                Assert.AreEqual(1, world.Hits.Count, "the arc ends on the rod");
            }

            Assert.That(world.Shocks, Is.Empty);
        }

        /// <summary>Four coils round the crystal and an engineer at the window, with or without two rods.</summary>
        private static int ShocksOverManyArcs(bool withRods, out float coilJoules, out int rodHits)
        {
            var world = new FakeWorld();
            world.AddCoil(new Vector2Int(-2, -2));
            world.AddCoil(new Vector2Int(2, -2));
            world.AddCoil(new Vector2Int(-2, 2));
            world.AddCoil(new Vector2Int(2, 2));
            if (withRods)
            {
                world.AddRod(new Vector2Int(-3, 0));
                world.AddRod(new Vector2Int(3, 0));
            }

            world.Add(SupermatterArcTargetKind.Living, "engineer", new Vector2Int(0, 4));

            var resolver = new SupermatterArcResolver();
            rodHits = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                world.Reset();
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, seed * 2f, new System.Random(seed));
                foreach (object hit in world.Hits)
                {
                    if (hit is FakeRod)
                        rodHits++;
                }
            }

            coilJoules = world.CoilJoules;
            return world.Shocks.Count;
        }

        [Test]
        public void Shock_Above7000MeV_HurtsByPower()
        {
            Assert.AreEqual(30f, SupermatterArcResolver.ShockDamage(8000f, true, new System.Random(1)), 0.001f);
            Assert.AreEqual(2f, SupermatterArcResolver.CoilMultiplier(8000f));
            Assert.AreEqual(4f, SupermatterArcResolver.CoilMultiplier(9500f));
            Assert.AreEqual(1f, SupermatterArcResolver.CoilMultiplier(1500f));
        }

        [Test]
        public void HitTarget_SitsOutForASecond()
        {
            var world = new FakeWorld();
            FakeCoil coil = world.AddCoil(new Vector2Int(1, 0));
            world.Add(SupermatterArcTargetKind.Object, "chair", new Vector2Int(-1, 0));

            var resolver = new SupermatterArcResolver();
            var random = new System.Random(4);
            // Fire until the coil takes one, then fire again within the second: the coil can't be hit.
            float time = 0f;
            for (int attempt = 0; attempt < 100 && world.FirstHit != coil; attempt++)
            {
                world.Reset();
                time += 2f;
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, time, random);
            }

            Assert.AreSame(coil, world.FirstHit);

            for (int i = 0; i < 20; i++)
            {
                world.Reset();
                resolver.Fire(world, Crystal, 3, 1e6f, 240_000f, 1500f, false, time + 0.5f, random);
                Assert.AreNotSame(coil, world.FirstHit);
            }
        }

        [Test]
        public void Engine_At1500MeV_WithFourCoils_RampsToAboutAMegawatt()
        {
            // The whole chain on /tg/'s timing: power fills the arc pool every 0.5 s step, a tenth of it leaves
            // every 3 s at 1500 MeV, four coils keep their share and release it on the 0.2 s electricity tick.
            // The pool's own lag (~10 arcs, ~30 s) stacks on the coils' 25 s time constant.
            var world = new FakeWorld();
            for (int i = 0; i < 4; i++)
                world.AddCoil(new Vector2Int(i - 1, 2));

            var zaps = new SupermatterZapAccumulator();
            var resolver = new SupermatterArcResolver();
            var random = new System.Random(7);
            const float power = 1500f;
            const float rate = SupermatterConstants.BasePowerTransmissionRate;
            float clock = 0f;
            float atHalfMinute = 0f, atOneMinute = 0f, steady = 0f;
            int steadyTicks = 0;
            for (int tick = 1; tick <= 3000; tick++) // 600 s of 0.2 s electricity ticks
            {
                float time = tick * 0.2f;
                while (clock + SupermatterConstants.StepSeconds <= time + 0.001f)
                {
                    clock += SupermatterConstants.StepSeconds;
                    zaps.Step(power, rate, 0f, 300f, 300f, 100f, clock, SupermatterConstants.StepSeconds, random);
                    if (zaps.NormalZapEnergy > 0f)
                        resolver.Fire(world, Crystal, 3, zaps.NormalZapEnergy, SupermatterConstants.NormalZapCutoff, power, false, clock, random);
                }

                float watts = world.ReleaseCoils(0.2f) / 0.2f;
                if (tick == 150)
                    atHalfMinute = watts;
                if (tick == 300)
                    atOneMinute = watts;
                if (time > 400f)
                {
                    steady += watts;
                    steadyTicks++;
                }
            }

            steady /= steadyTicks;
            float arcPower = power * rate; // 1.56 MW leaves the crystal as arcs
            Assert.That(steady / arcPower, Is.InRange(0.5f, 0.7f), "four coils keep about 60% of the arcs");
            Assert.That(atHalfMinute / steady, Is.InRange(0.25f, 0.65f), "about half way at 30–45 s");
            Assert.That(atOneMinute / steady, Is.InRange(0.6f, 0.9f));
        }

        private sealed class FakeCoil
        {
            public readonly TeslaCoilAccumulator Store = new();
        }

        private sealed class FakeRod
        {
        }

        private sealed class FakeWorld : ISupermatterArcWorld
        {
            private readonly List<SupermatterArcTarget> _targets = new();

            public readonly List<object> Hits = new();
            public readonly List<float> Shocks = new();

            public object FirstHit => Hits.Count > 0 ? Hits[0] : null;

            public float CoilJoules { get; private set; }

            public FakeCoil AddCoil(Vector2Int tile)
            {
                var coil = new FakeCoil();
                Add(SupermatterArcTargetKind.Coil, coil, tile);
                return coil;
            }

            public FakeRod AddRod(Vector2Int tile)
            {
                var rod = new FakeRod();
                Add(SupermatterArcTargetKind.Rod, rod, tile);
                return rod;
            }

            public void Add(SupermatterArcTargetKind kind, object handle, Vector2Int tile) =>
                _targets.Add(new SupermatterArcTarget(kind, handle, tile, new Vector3(tile.x, 1f, tile.y)));

            public void Reset() => Hits.Clear();

            public float ReleaseCoils(float seconds)
            {
                float joules = 0f;
                foreach (SupermatterArcTarget target in _targets)
                {
                    if (target.Handle is FakeCoil coil)
                        joules += coil.Store.Release(seconds);
                }

                return joules;
            }

            public void Gather(in SupermatterArcTarget from, int range, List<SupermatterArcTarget> into)
            {
                foreach (SupermatterArcTarget target in _targets)
                {
                    if (!ReferenceEquals(target.Handle, from.Handle) && SupermatterArcWorld.Chebyshev(target.Tile, from.Tile) <= range)
                        into.Add(target);
                }
            }

            public float PressureKpa(Vector2Int tile) => 100f;

            public float ZapAct(in SupermatterArcTarget target, float joules, bool objectDamage)
            {
                Hits.Add(target.Handle);
                if (target.Handle is FakeCoil coil)
                {
                    float passed = coil.Store.Capture(joules, true);
                    CoilJoules += joules - passed;
                    return passed;
                }

                if (target.Handle is FakeRod)
                    return 0f;

                return joules * SupermatterArcWorld.ObjectPassShare;
            }

            public void Shock(in SupermatterArcTarget target, float damage)
            {
                Hits.Add(target.Handle);
                Shocks.Add(damage);
            }
        }
    }
}
