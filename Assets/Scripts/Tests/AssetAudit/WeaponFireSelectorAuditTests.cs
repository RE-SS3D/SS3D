using System.Collections.Generic;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Only the guns with a fire selector offer "Switch to auto" (combat.md §3). A gun prefab saved before
    /// <see cref="RangedWeaponProfile.HasAutoFire"/> existed reads the component's default profile, the M4's, and so would
    /// switch to auto too: every gun prefab writes the flag, and only these have it on.
    /// </summary>
    public sealed class WeaponFireSelectorAuditTests
    {
        private static readonly HashSet<string> AutoFireGuns = new() { "M4", "C20R" };

        [Test]
        public void OnlyTheM4AndC20R_HaveAutoFire()
        {
            var problems = new List<string>();
            int audited = 0;
            foreach (GameObject prefab in AssetAuditUtilities.AllPrefabs())
            {
                foreach (RangedWeaponItemExtension ranged in prefab.GetComponentsInChildren<RangedWeaponItemExtension>(true))
                {
                    audited++;
                    bool expected = AutoFireGuns.Contains(prefab.name);
                    if (ranged.Profile.HasAutoFire != expected)
                    {
                        problems.Add($"{prefab.name}: HasAutoFire is {ranged.Profile.HasAutoFire}, expected {expected}");
                    }
                }
            }

            Assert.That(audited, Is.GreaterThanOrEqualTo(AutoFireGuns.Count), "the gun prefabs were found");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void StaticProfiles_MatchTheirPrefabs()
        {
            Assert.IsTrue(RangedWeaponProfile.M4.HasAutoFire, "M4");
            Assert.IsTrue(RangedWeaponProfile.C20R.HasAutoFire, "C20R");
            Assert.IsFalse(RangedWeaponProfile.Stechkin.HasAutoFire, "Stechkin");
            Assert.IsFalse(RangedWeaponProfile.SecurityPistol.HasAutoFire, "SecurityPistol");
            Assert.IsFalse(RangedWeaponProfile.Flamethrower.HasAutoFire, "Flamethrower");
            Assert.IsFalse(RangedWeaponProfile.LaserRifle.HasAutoFire, "LaserRifle");
            Assert.IsFalse(RangedWeaponProfile.IonRifle.HasAutoFire, "IonRifle");
            Assert.IsFalse(RangedWeaponProfile.Taser.HasAutoFire, "Taser");
        }
    }
}
