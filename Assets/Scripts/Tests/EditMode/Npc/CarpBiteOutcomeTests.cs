using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using System.Collections.Generic;

namespace EditorTests.Npc
{
    /// <summary>
    /// What a carp's bite does to a bare body, through the same zone, wound and shock steps the server runs (the
    /// <c>ShockSimulationTests</c> body without armour). The owner agreed the numbers on 2026-12-11; if a balance change
    /// moves the count out of range, ask the owner rather than retune quietly.
    /// </summary>
    public class CarpBiteOutcomeTests
    {
        private sealed class Body
        {
            private readonly ZoneDamageState[] _zones = new ZoneDamageState[HealthConstants.ZoneCount];
            private readonly List<OrganState> _organs = new()
            {
                OrganState.Default(OrganType.Brain),
                OrganState.Default(OrganType.Heart),
                OrganState.Default(OrganType.LeftLung),
                OrganState.Default(OrganType.RightLung),
                OrganState.Default(OrganType.Liver),
            };

            private ShockState _shock = ShockState.None;

            public Body()
            {
                for (int i = 0; i < _zones.Length; i++)
                {
                    _zones[i] = ZoneDamageState.Default;
                }

                State = HealthState.Healthy;
            }

            public HealthState State { get; private set; }

            public void Bite(BodyZone zone)
            {
                MeleeWeaponProfile bite = MeleeWeaponProfile.CarpBite;
                ZoneDamageState state = _zones[(int)zone];
                WoundSeverity before = HealthSimulation.ApplyZoneHit(ref state, zone, bite.BruteDamage, bite.BurnDamage, bite.BruteType);
                _zones[(int)zone] = state;
                OrganSimulation.ApplyZoneDamageToOrgans(zone, bite.BruteDamage, bite.BurnDamage, _organs);
                _shock = ShockSimulation.AddPain(_shock, ShockSimulation.HitPain(zone, bite.BruteDamage, bite.BurnDamage, 0f, 0f,
                    before, state.Severity));
                while (_shock.IncomingPain > 0f)
                {
                    _shock = ShockSimulation.Tick(_shock, 0f);
                }

                State = HealthSimulation.BuildSnapshot(SystemicPools.Default, _zones, _organs, _shock, State).State;
            }
        }

        private static int BitesUntilDown(BodyZone zone)
        {
            Body body = new();
            for (int bite = 1; bite <= 40; bite++)
            {
                body.Bite(zone);
                if (body.State is HealthState.Downed or HealthState.Critical)
                {
                    return bite;
                }
            }

            return int.MaxValue;
        }

        [Test]
        public void ABareBodyGoesDownInFourToNineChestBites()
        {
            int bites = BitesUntilDown(BodyZone.Chest);
            UnityEngine.Debug.Log($"[Carp] Downed after {bites} chest bites");
            Assert.That(bites, Is.InRange(4, 9));
        }

        [Test]
        public void TheBiteIsAKnifeSizedSlash()
        {
            MeleeWeaponProfile bite = MeleeWeaponProfile.CarpBite;
            Assert.AreEqual(BruteType.Slash, bite.BruteType);
            Assert.AreEqual(MeleeWeaponProfile.KitchenKnife.BruteDamage, bite.BruteDamage);
            Assert.AreEqual(0f, bite.StaminaDamage);
            Assert.AreEqual(0f, bite.KnockdownSeconds);
        }
    }
}
