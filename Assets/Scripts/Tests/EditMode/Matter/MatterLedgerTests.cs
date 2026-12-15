using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Substances;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The exchange ledger (2026-12_matter-model.md, `ledger`; Decisions 63–66) on made-up reservoirs: a short (site, reagent)
    /// scales every request on it and conserves; a refused sink debits nothing; the stage grants against its starting state;
    /// heat between two sites never overshoots and a requested heat stops at 2.7 K; over 1,000 random ticks every reagent's
    /// total over the sites and the accounts, and every joule, balances.
    /// </summary>
    public sealed class MatterLedgerTests
    {
        private const ushort Water = 0;
        private const ushort Gas = 1;
        private const int Reagents = 3;

        private FakeReservoirs _cells;
        private MatterLedger _ledger;

        [SetUp]
        public void SetUp()
        {
            _cells = new FakeReservoirs(4);
            _ledger = new MatterLedger(Reagents);
            _ledger.Bind(MatterSiteKind.Cell, _cells);
        }

        [Test]
        public void ARequestLargerThanACellHolds_IsScaled_WithTheOthersOnIt_AndConserved()
        {
            _cells.Fill(0, Gas, 10f, 300f);
            int toOne = _ledger.Post(MatterSite.Cell(0), MatterSite.Cell(1), Gas, 8f);
            int toTwo = _ledger.Post(MatterSite.Cell(0), MatterSite.Cell(2), Gas, 12f);
            double joules = _cells.TotalJoules();

            _ledger.Exchange();

            Assert.That(_ledger.Granted(toOne), Is.EqualTo(4f).Within(1e-4f));
            Assert.That(_ledger.Granted(toTwo), Is.EqualTo(6f).Within(1e-4f));
            Assert.That(_cells.Moles(0, Gas), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(_cells.Total(Gas), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(_cells.TotalJoules(), Is.EqualTo(joules).Within(joules * 1e-5f));
            Assert.That(_cells.Kelvin(2), Is.EqualTo(300f).Within(1e-3f), "the moles carry their heat");
        }

        [Test]
        public void ARefusedSink_DebitsNothing_AndTakesNoShareFromTheOthers()
        {
            _cells.Fill(0, Gas, 10f, 300f);
            _cells.Refuses(2, Gas);
            int refused = _ledger.Post(MatterSite.Cell(0), MatterSite.Cell(2), Gas, 10f);
            int taken = _ledger.Post(MatterSite.Cell(0), MatterSite.Cell(1), Gas, 10f);

            _ledger.Exchange();

            Assert.That(_ledger.Granted(refused), Is.Zero);
            Assert.That(_ledger.Granted(taken), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(_cells.Moles(2, Gas), Is.Zero);
            Assert.That(_ledger.Granted(refused + 100), Is.Zero, "an unknown ticket was granted nothing");
        }

        [Test]
        public void TheStage_GrantsAgainstItsStartingState()
        {
            _cells.Fill(0, Gas, 5f, 300f);
            _cells.Fill(1, Water, 1f, 300f);
            int intoOne = _ledger.Post(MatterSite.Cell(0), MatterSite.Cell(1), Gas, 5f);
            int outOfOne = _ledger.Post(MatterSite.Cell(1), MatterSite.Cell(2), Gas, 5f);

            _ledger.Exchange();

            Assert.That(_ledger.Granted(intoOne), Is.EqualTo(5f).Within(1e-4f));
            Assert.That(_ledger.Granted(outOfOne), Is.Zero, "cell 1 held no gas when the stage began");
            Assert.That(_cells.Moles(1, Gas), Is.EqualTo(5f).Within(1e-4f));
        }

        [Test]
        public void ExternalAccounts_NeverLimit_AndKeepTheirBalance()
        {
            _cells.Fill(0, Gas, 4f, 300f);
            _ledger.Post(MatterSite.External(MatterAccount.Metabolism), MatterSite.Cell(0), Gas, 3f);
            _ledger.Post(MatterSite.Cell(0), MatterSite.External(MatterAccount.Space), Gas, 2f);
            _ledger.Exchange();

            Assert.That(_cells.Moles(0, Gas), Is.EqualTo(5f).Within(1e-4f));
            Assert.That(_ledger.AccountMoles(MatterAccount.Metabolism, Gas), Is.EqualTo(-3d).Within(1e-4));
            Assert.That(_ledger.AccountMoles(MatterAccount.Space, Gas), Is.EqualTo(2d).Within(1e-4));
            Assert.That(_cells.Kelvin(0), Is.EqualTo(300f).Within(1e-3f), "from an account with no kelvin, at the sink's own");
        }

        [Test]
        public void ATransferAtAKelvin_BooksTheDifferenceToItsAccount()
        {
            _cells.Fill(0, Water, 2f, 350f);
            _cells.Fill(1, Gas, 1f, 300f);
            double before = _cells.TotalJoules();

            float moved = _ledger.TransferNow(MatterSite.Cell(0), MatterSite.Cell(1), Water, 1f, kelvin: 300f);

            Assert.That(moved, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(_cells.Kelvin(1), Is.EqualTo(300f).Within(1e-3f));
            double booked = _ledger.AccountJoules(MatterAccount.Structure);
            Assert.That(booked, Is.EqualTo(1f * FakeReservoirs.HeatPerMole * 50f).Within(1e-2));
            Assert.That(_cells.TotalJoules() + booked, Is.EqualTo(before).Within(before * 1e-5f));
        }

        [Test]
        public void TransferNow_MovesAtOnce_UpToWhatTheSourceHolds()
        {
            _cells.Fill(0, Water, 2f, 300f);

            Assert.That(_ledger.TransferNow(MatterSite.Cell(0), MatterSite.Cell(1), Water, 5f), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(_cells.Moles(1, Water), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(_ledger.Journal, Has.Count.EqualTo(1));
            Assert.That(_ledger.PendingCount, Is.Zero);
        }

        [Test]
        public void HeatBetweenTwoSites_NeverOvershoots_AndARequestStopsAtTwoPointSevenKelvin()
        {
            _cells.Fill(0, Gas, 1f, 1000f);
            _cells.Fill(1, Gas, 1000f, 300f);
            int link = _ledger.PostHeatLink(MatterSite.Cell(0), MatterSite.Cell(1), conductance: 1e6f, seconds: 10f);
            _ledger.Exchange();

            Assert.That(_ledger.Granted(link), Is.GreaterThan(0f));
            Assert.That(_cells.Kelvin(0), Is.GreaterThanOrEqualTo(_cells.Kelvin(1) - 1e-2f), "no overshoot");
            Assert.That(_cells.Kelvin(0), Is.EqualTo(_cells.Kelvin(1)).Within(0.01f), "a strong link settles");

            _cells.Fill(2, Gas, 1f, 10f);
            int request = _ledger.PostHeat(MatterSite.Cell(2), MatterSite.External(MatterAccount.Space), 1e6f);
            _ledger.Exchange();

            Assert.That(_cells.Kelvin(2), Is.EqualTo(MatterLedger.ColdestKelvin).Within(1e-3f));
            Assert.That(_ledger.Granted(request), Is.EqualTo((10f - MatterLedger.ColdestKelvin) * FakeReservoirs.HeatPerMole).Within(1e-2f));
            Assert.That(_ledger.AccountJoules(MatterAccount.Space), Is.EqualTo(_ledger.Granted(request)).Within(1e-2));
        }

        [Test]
        public void AnUnboundOrMissingSite_RefusesWithoutThrowing()
        {
            _cells.Fill(0, Gas, 1f, 300f);
            Assert.That(_ledger.TransferNow(MatterSite.Cell(0), MatterSite.Floor(0), Gas, 1f), Is.Zero);
            Assert.That(_ledger.TransferNow(MatterSite.Cell(0), MatterSite.Cell(9), Gas, 1f), Is.Zero);
            Assert.That(_ledger.TransferNow(MatterSite.Cell(0), MatterSite.Cell(0), Gas, 1f), Is.Zero);
            Assert.That(_cells.Moles(0, Gas), Is.EqualTo(1f));
        }

        // Decision 66: random transfers between four cells and the accounts, with heat links and requests, for 1,000 ticks:
        // per reagent, the sites plus every account's balance hold their start, and so do the joules.
        [Test]
        public void OverAThousandTicks_EveryReagentAndEveryJoule_Balance()
        {
            var random = new System.Random(5);
            for (int cell = 0; cell < 4; cell++)
            {
                _cells.Fill(cell, Water, 10f + cell, 280f + 20f * cell);
                _cells.Fill(cell, Gas, 5f, 280f + 20f * cell);
            }

            var start = new double[Reagents];
            for (ushort reagent = 0; reagent < Reagents; reagent++)
            {
                start[reagent] = _cells.Total(reagent);
            }

            double startJoules = _cells.TotalJoules();
            for (int tick = 0; tick < 1000; tick++)
            {
                for (int post = 0; post < 6; post++)
                {
                    MatterSite from = Pick(random);
                    MatterSite to = Pick(random);
                    ushort reagent = (ushort)random.Next(Reagents);
                    float moles = (float)random.NextDouble() * 6f;
                    float kelvin = random.Next(4) == 0 ? 250f + (float)random.NextDouble() * 100f : 0f;
                    if (tick % 2 == 0 && post == 0)
                    {
                        _ledger.TransferNow(from, to, reagent, moles, kelvin);
                    }
                    else
                    {
                        _ledger.Post(from, to, reagent, moles, kelvin);
                    }
                }

                _ledger.PostHeatLink(MatterSite.Cell(random.Next(4)), MatterSite.Cell(random.Next(4)), 50f, 0.2f);
                _ledger.PostHeat(Pick(random), Pick(random), (float)random.NextDouble() * 500f);
                _ledger.Exchange();
            }

            for (ushort reagent = 0; reagent < Reagents; reagent++)
            {
                double accounts = 0d;
                for (int account = 0; account < MatterSite.AccountCount; account++)
                {
                    accounts += _ledger.AccountMoles((MatterAccount)account, reagent);
                }

                Assert.That(_cells.Total(reagent) + accounts, Is.EqualTo(start[reagent]).Within(1e-3), $"reagent {reagent}");
            }

            double bookedJoules = 0d;
            for (int account = 0; account < MatterSite.AccountCount; account++)
            {
                bookedJoules += _ledger.AccountJoules((MatterAccount)account);
            }

            Assert.That(_cells.TotalJoules() + bookedJoules, Is.EqualTo(startJoules).Within(startJoules * 1e-4));
            Assert.That(_cells.Lowest(), Is.GreaterThanOrEqualTo(0f), "no site went negative");
        }

        private static MatterSite Pick(System.Random random)
        {
            int roll = random.Next(6);
            return roll < 4 ? MatterSite.Cell(roll) : MatterSite.External(roll == 4 ? MatterAccount.Space : MatterAccount.Metabolism);
        }

        /// <summary>Cells holding moles of each reagent and joules, at a fixed heat capacity a mole of anything.</summary>
        private sealed class FakeReservoirs : IMatterReservoirs
        {
            public const float HeatPerMole = 20f;

            private readonly float[,] _moles;
            private readonly float[] _joules;
            private readonly HashSet<(int, ushort)> _refused = new();

            public FakeReservoirs(int count)
            {
                _moles = new float[count, Reagents];
                _joules = new float[count];
            }

            public void Fill(int cell, ushort reagent, float moles, float kelvin)
            {
                _moles[cell, reagent] += moles;
                _joules[cell] += moles * HeatPerMole * kelvin;
            }

            public void Refuses(int cell, ushort reagent) => _refused.Add((cell, reagent));

            public float Moles(int cell, ushort reagent) => _moles[cell, reagent];

            public float Kelvin(int cell) => TryGetHeat(cell, out float kelvin, out _) ? kelvin : 0f;

            public double Total(ushort reagent)
            {
                double total = 0d;
                for (int cell = 0; cell < _joules.Length; cell++)
                {
                    total += _moles[cell, reagent];
                }

                return total;
            }

            public double TotalJoules()
            {
                double total = 0d;
                foreach (float joules in _joules)
                {
                    total += joules;
                }

                return total;
            }

            public float Lowest()
            {
                float lowest = float.MaxValue;
                for (int cell = 0; cell < _joules.Length; cell++)
                {
                    for (int reagent = 0; reagent < Reagents; reagent++)
                    {
                        lowest = System.Math.Min(lowest, _moles[cell, reagent]);
                    }
                }

                return lowest;
            }

            public float Available(int site, ushort reagent) => Valid(site) ? _moles[site, reagent] : 0f;

            public bool Accepts(int site, ushort reagent) => Valid(site) && !_refused.Contains((site, reagent));

            public float Take(int site, ushort reagent, float moles)
            {
                float joules = TryGetHeat(site, out float kelvin, out _) ? moles * HeatPerMole * kelvin : 0f;
                _moles[site, reagent] -= moles;
                _joules[site] -= joules;
                return joules;
            }

            public void Put(int site, ushort reagent, float moles, float joules)
            {
                _moles[site, reagent] += moles;
                _joules[site] += joules;
            }

            public float HeatOf(int site, ushort reagent, float moles, float kelvin) => moles * HeatPerMole * kelvin;

            public bool TryGetHeat(int site, out float kelvin, out float capacity)
            {
                kelvin = 0f;
                capacity = 0f;
                if (!Valid(site))
                {
                    return false;
                }

                for (int reagent = 0; reagent < Reagents; reagent++)
                {
                    capacity += _moles[site, reagent] * HeatPerMole;
                }

                if (capacity <= 1e-6f)
                {
                    return false;
                }

                kelvin = _joules[site] / capacity;
                return true;
            }

            public void AddHeat(int site, float joules) => _joules[site] += joules;

            private bool Valid(int site) => site >= 0 && site < _joules.Length;
        }
    }
}
