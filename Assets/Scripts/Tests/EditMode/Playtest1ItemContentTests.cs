using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.Health.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Roles;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The Playtest 1 items imported from SS3D-Art (Tools/export_item_meshes.py and their prefab recipes) are
    /// registered content with their own art, and the job kits hand them out.
    /// </summary>
    public class Playtest1ItemContentTests
    {
        private const string Items = "Assets/Content/WorldObjects/Items/";

        private static GameObject Prefab(string path)
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(Items + path + ".prefab");
            Assert.IsNotNull(prefab, path);
            return prefab;
        }

        /// <summary>
        /// The gun's body mesh: on the root for a baked gun, on <c>mesh_body</c> for a pistol put together by hand from its FBX's
        /// parts (<see cref="FirearmParts"/>).
        /// </summary>
        private static MeshFilter BodyFilter(GameObject prefab)
        {
            MeshFilter filter = prefab.GetComponent<MeshFilter>();
            if (filter == null)
            {
                Transform body = prefab.transform.Find("mesh_body");
                Assert.IsNotNull(body, prefab.name + " has no mesh on its root and no mesh_body");
                filter = body.GetComponent<MeshFilter>();
            }

            Assert.IsNotNull(filter);
            return filter;
        }

        /// <summary>A mesh's bounds in the prefab root's space, wherever its object sits under the root.</summary>
        private static Bounds BoundsInRoot(GameObject prefab, MeshFilter filter)
        {
            Bounds mesh = filter.sharedMesh.bounds;
            return new Bounds(prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(mesh.center)), mesh.size);
        }

        [TestCase("Weapons/C20R", "Weapons")]
        [TestCase("Weapons/Stechkin", "Weapons")]
        [TestCase("Weapons/SecurityPistol", "Weapons")]
        [TestCase("Weapons/StunBaton", "Weapons")]
        [TestCase("Consumable/Chemical/Medications/Gauze", "Consumables/Chemical")]
        [TestCase("Functional/Tools/Medical/PortableDefibrillator", "Functional/Medical")]
        [TestCase("Consumable/Chemical/Medications/EpinephrineMedipen", "Consumables/Chemical")]
        [TestCase("Functional/Storage/Objects/SurvivalBox", "Functional/Storage")]
        public void Item_IsRegisteredWithItsOwnArt(string path, string mapFolder)
        {
            GameObject prefab = Prefab(path);
            string name = path.Substring(path.LastIndexOf('/') + 1);
            string guid = DB.AssetPathToGUID(Items + path + ".prefab");
            var database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            Assert.AreSame(prefab, database.Assets[guid], "Items database row");
            Item item = prefab.GetComponent<Item>();
            Assert.AreEqual(guid, item.Asset.Id, "The item's own reference, not its template's");
            ItemObjectSo mapItem = DB.LoadAssetAtPath<ItemObjectSo>("Assets/Content/Data/TileMap/Resources/Items/" + mapFolder + "/" + name + ".asset");
            Assert.IsNotNull(mapItem, "Map editor entry");
            Assert.AreEqual(guid, mapItem.PrefabAsset.Id);
            Mesh mesh = path.StartsWith("Weapons/") ? BodyFilter(prefab).sharedMesh : prefab.GetComponent<MeshFilter>().sharedMesh;
            StringAssert.StartsWith(name, mesh.name);
            StringAssert.StartsWith("Assets/Art/Models/", DB.GetAssetPath(mesh));
            Assert.That(mesh.bounds.size.magnitude, Is.InRange(0.15f, 1.2f), "Source units or studio geometry leaked into the export");
            Assert.Less(Quaternion.Angle(item.WorldRestRotation, prefab.transform.rotation), 0.01f, "Root rotation equals the rest pose");
            Assert.IsNotNull(item.AttachmentPoint);
            Assert.IsNotNull(prefab.GetComponent<SimpleExaminable>().GetData());
        }

        [TestCase("C20R", WeaponHoldStyle.Rifle)]
        [TestCase("Stechkin", WeaponHoldStyle.Pistol)]
        [TestCase("SecurityPistol", WeaponHoldStyle.Pistol)]
        public void Gun_CarriesItsProfileMagazineAndGrip(string name, WeaponHoldStyle hold)
        {
            GameObject prefab = Prefab("Weapons/" + name);
            RangedWeaponItemExtension weapon = prefab.GetComponent<RangedWeaponItemExtension>();
            RangedWeaponProfile code = (RangedWeaponProfile)typeof(RangedWeaponProfile).GetProperty(name).GetValue(null);
            Assert.AreEqual(hold, weapon.Profile.HoldStyle);
            Assert.AreEqual(code.MagazineSize, weapon.Profile.MagazineSize);
            Assert.AreEqual(code.BruteDamage, weapon.Profile.BruteDamage);
            Assert.AreEqual(code.RequiresBothHands, weapon.Profile.RequiresBothHands);

            // A pistol put together by hand keeps its magazine on a pivot (root_magazine) with the mesh under it, and the slide apart.
            bool byHand = prefab.GetComponent<FirearmParts>() != null;
            Assert.IsNotNull(weapon.Magazine, "The reload takes the magazine out of the grip or hands it to the left hand");
            Assert.AreEqual(byHand ? "root_magazine" : name + "Magazine", weapon.Magazine.name);
            Bounds gun = BoundsInRoot(prefab, BodyFilter(prefab));
            Bounds magazine = BoundsInRoot(prefab, weapon.Magazine.GetComponentInChildren<MeshFilter>());
            Assert.IsTrue(gun.Intersects(magazine), "The magazine is seated in the gun, where the source puts it");

            if (byHand)
            {
                Assert.That(weapon.Muzzle.localPosition.z, Is.InRange(gun.max.z - 0.001f, gun.max.z + 0.05f), "Muzzle at the barrel tip, or just past it");
            }
            else
            {
                Assert.AreEqual(gun.max.z, weapon.Muzzle.localPosition.z, 0.001f, "Muzzle at the barrel tip");
            }
            HeldItemPlacementTests.AssertBarrelFollowsTheGrip(prefab);
        }

        [TestCase("M4", FirearmSoundSet.Rifle)]
        [TestCase("C20R", FirearmSoundSet.Smg)]
        [TestCase("Stechkin", FirearmSoundSet.Pistol)]
        [TestCase("SecurityPistol", FirearmSoundSet.ServicePistol)]
        public void Gun_PlaysItsOwnSoundsFromTheSoundDatabase(string name, FirearmSoundSet set)
        {
            Assert.AreEqual(set, Prefab("Weapons/" + name).GetComponent<RangedWeaponItemExtension>().Profile.SoundSet);
            var sounds = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Sounds.asset");
            FirearmSounds clips = CombatAudioTrackIds.SoundsFor(set);
            foreach (string id in clips.Fire) Assert.IsInstanceOf<AudioClip>(sounds.Assets[id], name + " fire");
            Assert.IsInstanceOf<AudioClip>(sounds.Assets[clips.MagazineOut], name + " magazine out");
            Assert.IsInstanceOf<AudioClip>(sounds.Assets[clips.MagazineIn], name + " magazine in");
            Assert.IsInstanceOf<AudioClip>(sounds.Assets[clips.Cock], name + " cock");
        }

        [Test]
        public void EachNewGun_SoundsDifferentFromTheRifle()
        {
            string[] rifle = CombatAudioTrackIds.SoundsFor(FirearmSoundSet.Rifle).Fire;
            foreach (FirearmSoundSet set in new[] { FirearmSoundSet.Smg, FirearmSoundSet.Pistol, FirearmSoundSet.ServicePistol })
                CollectionAssert.IsEmpty(CombatAudioTrackIds.SoundsFor(set).Fire.Intersect(rifle), set.ToString());
        }

        [Test]
        public void Pistols_AreOneHanded_AndTheC20RIsNot()
        {
            Assert.IsFalse(RangedWeaponProfile.Stechkin.RequiresBothHands);
            Assert.IsFalse(RangedWeaponProfile.SecurityPistol.RequiresBothHands);
            Assert.IsTrue(RangedWeaponProfile.C20R.RequiresBothHands);
            Assert.Greater(RangedWeaponProfile.C20R.MagazineSize, RangedWeaponProfile.SecurityPistol.MagazineSize);
        }

        [Test]
        public void StunBaton_IsAContactStun_AndNotAPryingTool()
        {
            GameObject prefab = Prefab("Weapons/StunBaton");
            Assert.IsNull(prefab.GetComponent<ConstructionTool>(), "Copied from the crowbar, but it must not pry");
            MeleeWeaponProfile profile = prefab.GetComponent<MeleeWeaponItemExtension>().Profile;
            MeleeWeaponProfile code = MeleeWeaponProfile.StunBaton;
            Assert.AreEqual(code.KnockdownSeconds, profile.KnockdownSeconds);
            Assert.AreEqual(code.StaminaDamage, profile.StaminaDamage);
            Assert.Greater(profile.KnockdownSeconds, SS3D.Systems.Inventory.Restraints.CuffInteraction.Seconds, "Down long enough to be cuffed (combat.md §5)");
            Assert.Zero(MeleeWeaponProfile.Crowbar.KnockdownSeconds);
            Assert.Zero(MeleeWeaponProfile.Fists.KnockdownSeconds);
        }

        [Test]
        public void MedicalItems_CarryTheirTreatment()
        {
            Assert.IsNotNull(Prefab("Consumable/Chemical/Medications/Gauze").GetComponent<BandageItemExtension>());
            GameObject defibrillator = Prefab("Functional/Tools/Medical/PortableDefibrillator");
            Assert.IsNotNull(defibrillator.GetComponent<DefibrillatorItemExtension>());
            Assert.IsNull(Prefab("Functional/Tools/Medical/HealthScanner").GetComponent<DefibrillatorItemExtension>(),
                "The template keeps its own behaviour");
        }

        [Test]
        public void JobKits_HandOutThePlaytestGear()
        {
            RoleLoadout operative = Loadout("Operative");
            Assert.IsNull(operative.HandRightAsset, "The C20R is bought on the uplink (OperativeUplinkTests)");
            Assert.That(Storage(operative, ContainerType.Bag), Does.Contain("Stechkin"));
            RoleLoadout security = Loadout("Security");
            Assert.AreEqual("SecurityPistol", security.HandRightAsset.name);
            Assert.That(Storage(security, ContainerType.Bag), Does.Contain("StunBaton"));
            RoleLoadout doctor = Loadout("Doctor");
            Assert.That(Storage(doctor, ContainerType.Bag), Does.Contain("PortableDefibrillator"));
            Assert.That(doctor.HandLeftContents.Select(r => r.name), Does.Contain("Gauze"));
        }

        /// <summary>MVP1 M14: operatives and the Captain carry the disk pinpointer, which tracks instead of scanning.</summary>
        [Test]
        public void Pinpointer_IsInTheOperativeAndCaptainKits()
        {
            GameObject pinpointer = Prefab("Functional/Tools/Generic/Pinpointer");
            Assert.IsNotNull(pinpointer.GetComponent<Pinpointer>());
            Assert.IsNull(pinpointer.GetComponent<HealthScannerInterfaceController>(), "Copied from the scanner, but must not scan");
            Assert.IsNotNull(pinpointer.GetComponent<Item>().Asset, "Run SS3D → Inventory → Run Content Prefab Recipes");
            Assert.AreEqual(Pinpointer.AssetId, pinpointer.GetComponent<Item>().Asset.Id, "Pinpointer.AssetId is the prefab's item id");

            Assert.That(Storage(Loadout("Operative"), ContainerType.Bag), Does.Contain("Pinpointer"), "Add it to the loadout asset in the Inspector");
            Assert.That(Storage(Loadout("Captain"), ContainerType.Bag), Does.Contain("Pinpointer"), "Add it to the loadout asset in the Inspector");
        }

        private static RoleLoadout Loadout(string job) =>
            DB.LoadAssetAtPath<RoleLoadout>("Assets/Content/Data/Roles/Loadouts/" + job + "Loadout.asset");

        private static string[] Storage(RoleLoadout loadout, ContainerType slot) =>
            loadout.EquipmentContents.Single(c => c.Slot == slot).Items.Select(r => r.name).ToArray();
    }
}
