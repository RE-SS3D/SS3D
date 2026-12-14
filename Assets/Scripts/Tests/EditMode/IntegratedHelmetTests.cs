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

        private static void SetSyncVar<T>(object target, string fieldName, T value)
        {
            object syncVar = target.GetType().GetField(fieldName, AnyInstance).GetValue(target);
            syncVar.GetType().GetProperty("Value", AnyInstance).SetValue(syncVar, value);
        }
    }
}
