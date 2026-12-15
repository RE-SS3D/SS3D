using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>
    /// The debug double-barrel shotgun's action (design combat.md §3, <see cref="BreakActionChambers"/>): one barrel per trigger
    /// pull, none while open or empty; breaking it open throws out spent shells and keeps live ones; shells load one at a time
    /// while open. And its hit (<see cref="ShotgunBlastRules"/>): heads and limbs come off, a tenth of hits gib.
    /// </summary>
    public sealed class BreakActionChambersTests
    {
        [Test]
        public void Loaded_IsShutWithTwoLiveShells()
        {
            BreakActionChambers loaded = BreakActionChambers.Loaded;

            Assert.IsFalse(loaded.IsOpen);
            Assert.AreEqual(ChamberState.Live, loaded[0]);
            Assert.AreEqual(ChamberState.Live, loaded[1]);
            Assert.AreEqual(2, loaded.ReadyRounds);
        }

        [Test]
        public void TryFire_FiresTheFirstBarrelThenTheSecondThenClicksDry()
        {
            BreakActionChambers state = BreakActionChambers.Loaded;

            Assert.IsTrue(state.TryFire(out state, out int first));
            Assert.AreEqual(0, first);
            Assert.AreEqual(ChamberState.Spent, state[0]);
            Assert.AreEqual(1, state.ReadyRounds);

            Assert.IsTrue(state.TryFire(out state, out int second));
            Assert.AreEqual(1, second);
            Assert.AreEqual(0, state.ReadyRounds);

            Assert.IsFalse(state.TryFire(out BreakActionChambers after, out int none));
            Assert.AreEqual(-1, none);
            Assert.AreEqual(state, after);
        }

        [Test]
        public void TryFire_WhileOpen_ClicksDryWithLiveShells()
        {
            BreakActionChambers open = BreakActionChambers.Loaded.Open(out _);

            Assert.AreEqual(0, open.ReadyRounds);
            Assert.IsFalse(open.TryFire(out BreakActionChambers after, out _));
            Assert.AreEqual(open, after);
        }

        [Test]
        public void Open_ThrowsOutSpentShellsAndKeepsLiveOnes()
        {
            BreakActionChambers state = BreakActionChambers.Loaded;
            state.TryFire(out state, out _);

            BreakActionChambers open = state.Open(out int ejected);

            Assert.IsTrue(open.IsOpen);
            Assert.AreEqual(1 << 0, ejected);
            Assert.AreEqual(ChamberState.Empty, open[0]);
            Assert.AreEqual(ChamberState.Live, open[1]);
        }

        [Test]
        public void Open_WhenAlreadyOpen_ThrowsNothingOut()
        {
            BreakActionChambers spent = new BreakActionChambers().With(0, ChamberState.Spent).With(1, ChamberState.Spent);
            BreakActionChambers open = spent.Open(out int ejected);

            Assert.AreEqual(0b11, ejected);
            Assert.AreEqual(open, open.Open(out int again));
            Assert.AreEqual(0, again);
        }

        [Test]
        public void TryLoad_FillsEmptyBarrelsOneAtATimeOnlyWhileOpen()
        {
            BreakActionChambers empty = new();
            Assert.IsFalse(empty.TryLoad(out _, out _), "shut");

            BreakActionChambers open = empty.Open(out _);
            Assert.IsTrue(open.CanLoad);
            Assert.IsTrue(open.TryLoad(out open, out int first));
            Assert.AreEqual(0, first);
            Assert.IsTrue(open.TryLoad(out open, out int second));
            Assert.AreEqual(1, second);
            Assert.IsFalse(open.CanLoad);
            Assert.IsFalse(open.TryLoad(out _, out int none), "full");
            Assert.AreEqual(-1, none);
        }

        [Test]
        public void Close_ReadiesWhatIsLoaded()
        {
            BreakActionChambers open = new BreakActionChambers().Open(out _);
            open.TryLoad(out open, out _);

            BreakActionChambers shut = open.Close();

            Assert.IsFalse(shut.IsOpen);
            Assert.AreEqual(1, shut.ReadyRounds);
            Assert.AreEqual(ChamberState.Live, shut[0]);
            Assert.AreEqual(ChamberState.Empty, shut[1]);
        }

        [Test]
        public void Packed_RoundTrips()
        {
            BreakActionChambers state = BreakActionChambers.Loaded.With(1, ChamberState.Spent).Open(out _);

            Assert.AreEqual(state, new BreakActionChambers(state.Packed));
            Assert.AreEqual(ChamberState.Live, new BreakActionChambers(state.Packed)[0]);
        }

        [TestCase(BodyZone.Head, true)]
        [TestCase(BodyZone.LeftArm, true)]
        [TestCase(BodyZone.RightArm, true)]
        [TestCase(BodyZone.LeftLeg, true)]
        [TestCase(BodyZone.RightLeg, true)]
        [TestCase(BodyZone.Chest, false)]
        [TestCase(BodyZone.Groin, false)]
        public void SeversZone_HeadAndLimbsOnly(BodyZone zone, bool severs)
        {
            Assert.AreEqual(severs, ShotgunBlastRules.SeversZone(zone));
        }

        [TestCase(0f, 0.1f, true)]
        [TestCase(0.0999f, 0.1f, true)]
        [TestCase(0.1f, 0.1f, false)]
        [TestCase(0.5f, 0.1f, false)]
        [TestCase(0f, 0f, false)]
        [TestCase(0.999f, 1f, true)]
        public void RollsGib_UnderTheChance(float roll, float chance, bool gibs)
        {
            Assert.AreEqual(gibs, ShotgunBlastRules.RollsGib(roll, chance));
        }
    }
}
