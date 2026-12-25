using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EditorTests
{
    public class IntegratedHelmetTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string HardsuitPath = "Assets/Content/WorldObjects/Items/Clothing/SyndicateHardsuit.prefab";
        private const string HelmetPath = "Assets/Content/WorldObjects/Items/Clothing/SyndicateHardsuitHelmet.prefab";
        private const string OperativeLoadoutPath = "Assets/Content/Data/Roles/Loadouts/OperativeLoadout.asset";
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private Scene _scene;

        [SetUp]
        public void SetUp() => _scene = EditorSceneManager.NewPreviewScene();

        [TearDown]
        public void TearDown() => EditorSceneManager.ClosePreviewScene(_scene);

        [Test]
        public void OperativeLoadout_EquipsHardsuitAndLeavesHeadEmptyForIntegratedHelmet()
        {
            RoleLoadout loadout = AssetDatabase.LoadAssetAtPath<RoleLoadout>(OperativeLoadoutPath);
            Assert.That(loadout, Is.Not.Null);
            Assert.That(loadout.EquipmentAssets.ContainsKey(ContainerType.Head), Is.False,
                "OperativeLoadout must leave Head empty so the hardsuit deploys its integrated helmet on spawn");
            Assert.That(loadout.EquipmentAssets.TryGetValue(ContainerType.ExoSuit, out var suitRef), Is.True);
            Assert.That(suitRef.name, Is.EqualTo("SyndicateHardsuit"));

            IntegratedHelmetItemExtension integrated = AssetDatabase.LoadAssetAtPath<GameObject>(HardsuitPath)
                .GetComponent<IntegratedHelmetItemExtension>();
            Assert.That(integrated, Is.Not.Null);
            Assert.That(integrated.StartsDeployedOnLoadout, Is.True);
            Assert.That(integrated.HelmetAsset, Is.Not.Null);
            Assert.That(integrated.HelmetAsset.name, Is.EqualTo("SyndicateHardsuitHelmet"));
        }

        [Test]
        public void SuitBoundHelmet_CannotBeRemovedFromHeadContainer()
        {
            GameObject human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath), _scene);
            Item helmet = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HelmetPath), _scene))
                .GetComponent<Item>();
            AttachedContainer head = human.GetComponentsInChildren<AttachedContainer>(true)
                .First(c => c.Type == ContainerType.Head);

            Assert.That(SuitBoundItem.IsBound(helmet), Is.True);
            Assert.That(head.CanRemoveItem(helmet), Is.False);
        }

        [Test]
        public void IntegratedHelmet_CapturesDamagedIntegrityAndBreachedSealState()
        {
            IntegratedHelmetItemExtension suit = ((GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(HardsuitPath), _scene)).GetComponent<IntegratedHelmetItemExtension>();
            Item helmet = ((GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(HelmetPath), _scene)).GetComponent<Item>();

            ArmorItemExtension armor = helmet.GetComponent<ArmorItemExtension>();
            SealedGearItemExtension seal = helmet.GetComponent<SealedGearItemExtension>();
            SetSyncVar(armor, "_integrity", 37.5f);
            SetSyncVar(seal, "_breached", true);
            typeof(SealedGearItemExtension).GetField("_wear", AnyInstance).SetValue(seal, 45f);

            suit.ServerCaptureState(helmet);

            Assert.That(suit.HasSavedState, Is.True);
            Assert.That(suit.SavedIntegrity, Is.EqualTo(37.5f).Within(0.001f));
            Assert.That(suit.SavedBreached, Is.True);
            Assert.That(suit.SavedSealWear, Is.EqualTo(45f).Within(0.001f));
        }

        [Test]
        public void RedeployedHelmet_KeepsItsSootAndBlood_UntilTheSuitIsWashed()
        {
            IntegratedHelmetItemExtension suit = Spawn(HardsuitPath).GetComponent<IntegratedHelmetItemExtension>();
            ClothSoot suitMarks = suit.GetComponent<ClothSoot>();
            ClothSoot worn = Spawn(HelmetPath).GetComponent<ClothSoot>();
            worn.ClientKeepBloodOn(suitMarks);
            worn.ServerLevels[(int)BodyZone.Head] = 0.6f;
            worn.ServerStains[(int)BodyZone.Head] = 0.4f;
            worn.ClientBloodSlots(32)[0] = new Vector4(0f, 0.1f, 0.2f, 1.5f);

            suit.ServerCaptureState(worn.GetComponent<Item>());
            Object.DestroyImmediate(worn.gameObject);
            ClothSoot redeployed = Redeploy(suit, suitMarks);

            Assert.That(redeployed.ServerLevels[(int)BodyZone.Head], Is.EqualTo(0.6f), "the soot is still on it");
            Assert.That(redeployed.ServerStains[(int)BodyZone.Head], Is.EqualTo(0.4f), "and the wearer's blood");
            Assert.That(redeployed.Blood, Is.Not.Null, "and the blood");
            Assert.That(redeployed.Blood[0].w, Is.EqualTo(1.5f));
            Assert.That(suitMarks.Blood, Is.Null, "the helmet's blood doesn't show on the suit");

            Object.DestroyImmediate(redeployed.gameObject);
            suitMarks.ServerWash();
            suitMarks.ClientForgetBlood();
            ClothSoot washed = Redeploy(suit, suitMarks);
            Assert.That(washed.ServerLevels[(int)BodyZone.Head], Is.Zero, "washing the suit washes the helmet in it");
            Assert.That(washed.ServerStains[(int)BodyZone.Head], Is.Zero);
            Assert.That(washed.Blood, Is.Null);
        }

        private ClothSoot Redeploy(IntegratedHelmetItemExtension suit, ClothSoot suitMarks)
        {
            GameObject helmet = Spawn(HelmetPath);
            suit.ServerApplyState(helmet.GetComponent<Item>());
            ClothSoot marks = helmet.GetComponent<ClothSoot>();
            marks.ClientKeepBloodOn(suitMarks);
            return marks;
        }

        private GameObject Spawn(string path) =>
            (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), _scene);

        private static void SetSyncVar<T>(object target, string fieldName, T value)
        {
            object syncVar = target.GetType().GetField(fieldName, AnyInstance).GetValue(target);
            syncVar.GetType().GetProperty("Value", AnyInstance).SetValue(syncVar, value);
        }
    }
}
