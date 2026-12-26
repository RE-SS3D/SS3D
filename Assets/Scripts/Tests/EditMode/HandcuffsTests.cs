using System.Linq;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    // Guards: handcuffs' rules and content (main-hud.md §7, expected-content-station.md SEC3) · Not cheaper because: it is
    // already plain EditMode
    public sealed class HandcuffsTests
    {
        private const string Prefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Security/Handcuffs.prefab";
        private const string Loadout = "Assets/Content/Data/Roles/Loadouts/SecurityLoadout.asset";

        [Test]
        public void Prefab_IsASmallItemThatCuffs()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.IsNotNull(prefab, Prefab);
            Assert.IsTrue(prefab.TryGetComponent(out Handcuffs _), "It carries Handcuffs");
            Assert.AreEqual(SizeClass.Small, prefab.GetComponent<Item>().SizeClass, "It fits a pocket");
            Assert.AreEqual(SS3D.Data.Generated.Items.Handcuffs, AssetDatabase.AssetPathToGUID(Prefab), "The id the release spawns");
        }

        [Test]
        public void SecurityOfficer_CarriesAPairInAPocket()
        {
            RoleLoadout loadout = AssetDatabase.LoadAssetAtPath<RoleLoadout>(Loadout);
            Assert.IsTrue(loadout.PocketAssets.Any(asset => asset != null && asset.Id == SS3D.Data.Generated.Items.Handcuffs));
        }

        [Test]
        public void Timings_AreTgs()
        {
            Assert.AreEqual(4f, CuffInteraction.Seconds);
            Assert.AreEqual(60f, StruggleInteraction.Seconds);
        }

        [Test]
        public void ReleaseAndStruggle_AreMenuOnly_SoAClickStillSearches()
        {
            Assert.IsInstanceOf<IMenuOnlyInteraction>(new UncuffInteraction(null));
            Assert.IsInstanceOf<IMenuOnlyInteraction>(new StruggleInteraction(null));
            Assert.IsNotInstanceOf<IMenuOnlyInteraction>(new CuffInteraction());
        }

        [Test]
        public void Struggle_NeedsNoHand_AndIsNotStoppedByDamage()
        {
            StruggleInteraction struggle = new(null);
            Assert.IsInstanceOf<IHandsFreeInteraction>(struggle);
            Assert.IsFalse(struggle.CancelOnDamage);
        }

        [Test]
        public void EveryLine_HasEnglish_AndBeingCuffedOutranksRoutineOnes()
        {
            string[] keys =
            {
                CuffInteraction.Trying, CuffInteraction.Done, UncuffInteraction.Trying, UncuffInteraction.Done,
                StruggleInteraction.Trying, StruggleInteraction.Done,
            };
            foreach (string key in keys)
            {
                Assert.IsNotNull(ActionMessageKeys.EnglishFor(key), key);
            }

            Assert.IsTrue(ActionMessageKeys.IsHostile(CuffInteraction.Trying));
            Assert.IsFalse(ActionMessageKeys.IsHostile(UncuffInteraction.Trying));
        }

        [Test]
        public void Wrists_MeetBehindTheBack()
        {
            Vector3 left = HumanoidCuffedPose.WristOffset(-1f, 1f, 0f);
            Vector3 right = HumanoidCuffedPose.WristOffset(1f, 1f, 0f);
            Assert.Less(left.z, 0f, "Behind the hips");
            Assert.AreEqual(left.z, right.z, 1e-5f);
            Assert.AreEqual(-left.x, right.x, 1e-5f, "A chain's length either side of the middle");
        }
    }
}
