using System.Collections.Generic;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every weapon prefab serializes the <see cref="BruteType"/> of its static profile (combat.md §2, health.md §5). A prefab
    /// written before the field existed reads Blunt, so a knife or hatchet silently stops severing. Fix drift by re-running
    /// MeleePrefabSetup and RangedPrefabSetup. Fists come from <see cref="MeleeWeaponProfile.Fists"/> in code, so hands
    /// carry nothing to audit.
    /// </summary>
    public sealed class WeaponBruteTypeAuditTests
    {
        private static readonly Dictionary<string, MeleeWeaponProfile> MeleeProfiles = new()
        {
            { "BoxCutter", MeleeWeaponProfile.KitchenKnife },
            { "Crowbar", MeleeWeaponProfile.Crowbar },
            { "FireExtinguisher", MeleeWeaponProfile.FireExtinguisher },
            { "Hatchet", MeleeWeaponProfile.Hatchet },
            { "KitchenKnife", MeleeWeaponProfile.KitchenKnife },
            { "MakeshiftSpear", MeleeWeaponProfile.MakeshiftSpear },
            { "StunBaton", MeleeWeaponProfile.StunBaton },
        };

        private static readonly Dictionary<string, RangedWeaponProfile> RangedProfiles = new()
        {
            { "M4", RangedWeaponProfile.M4 },
            { "M16A1", RangedWeaponProfile.M4 },
            { "C20R", RangedWeaponProfile.C20R },
            { "DoubleBarrelShotgun", RangedWeaponProfile.DoubleBarrelShotgun },
            { "Stechkin", RangedWeaponProfile.Stechkin },
            { "SecurityPistol", RangedWeaponProfile.SecurityPistol },
            { "Flamethrower", RangedWeaponProfile.Flamethrower },
            { "LaserRifle", RangedWeaponProfile.LaserRifle },
            { "IonRifle", RangedWeaponProfile.IonRifle },
            { "Taser", RangedWeaponProfile.Taser },
        };

        [Test]
        public void EveryWeaponPrefab_SerializesItsProfileBruteType()
        {
            var problems = new List<string>();
            int audited = 0;
            foreach (GameObject prefab in AssetAuditUtilities.AllPrefabs())
            {
                foreach (MeleeWeaponItemExtension melee in prefab.GetComponentsInChildren<MeleeWeaponItemExtension>(true))
                {
                    audited++;
                    Check(prefab, melee, MeleeProfiles.TryGetValue(prefab.name, out MeleeWeaponProfile profile)
                        ? profile.BruteType : (BruteType?)null, problems);
                }

                foreach (RangedWeaponItemExtension ranged in prefab.GetComponentsInChildren<RangedWeaponItemExtension>(true))
                {
                    audited++;
                    Check(prefab, ranged, RangedProfiles.TryGetValue(prefab.name, out RangedWeaponProfile profile)
                        ? profile.BruteType : (BruteType?)null, problems);
                }
            }

            Assert.That(audited, Is.GreaterThanOrEqualTo(MeleeProfiles.Count + RangedProfiles.Count), "every listed weapon was found");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void OnlySlashingProfiles_Sever()
        {
            foreach ((string name, MeleeWeaponProfile profile) in MeleeProfiles)
            {
                Assert.AreEqual(name is "BoxCutter" or "KitchenKnife" or "Hatchet" or "MakeshiftSpear", profile.CanSever, name);
            }

            foreach ((string name, RangedWeaponProfile profile) in RangedProfiles)
            {
                Assert.IsFalse(profile.CanSever, name);
            }

            Assert.AreEqual(BruteType.Blunt, MeleeWeaponProfile.Fists.BruteType);
            Assert.AreEqual(BruteType.Piercing, RangedWeaponProfile.Stechkin.BruteType);
        }

        private static void Check(GameObject prefab, Component weapon, BruteType? expected, List<string> problems)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            if (expected == null)
            {
                problems.Add($"{path}: a weapon prefab this audit doesn't know; add it with its static profile");
                return;
            }

            SerializedProperty property = new SerializedObject(weapon).FindProperty("_profile.BruteType");
            if (property == null)
            {
                problems.Add($"{path}: {weapon.GetType().Name} has no _profile.BruteType");
                return;
            }

            var actual = (BruteType)property.enumValueIndex;
            if (actual != expected)
            {
                problems.Add($"{path}: BruteType {actual}, its profile says {expected}. Re-run the melee/ranged prefab setup");
            }
        }
    }
}
