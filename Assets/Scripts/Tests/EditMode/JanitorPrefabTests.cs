using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The janitor's things as <c>JanitorPrefabSetup</c> sets them up (cleaning.md §3): a mop that holds liquid but isn't poured
    /// like a mug, a bucket it can be wetted in that shows what it holds and spills when knocked over, galoshes that show on the feet, and a sink to fill at.
    /// </summary>
    public sealed class JanitorPrefabTests
    {
        private const string Items = "Assets/Content/WorldObjects/Items/";

        [Test]
        public void Mop_HoldsLiquid_ButIsNotPouredByHand()
        {
            GameObject mop = Load(Items + "Functional/Tools/Custodial/Mop.prefab");

            Assert.That(mop.TryGetComponent(out Mop behaviour), Is.True);
            Assert.That(behaviour.Container.PoursByHand, Is.False);
            Assert.That(Reference(behaviour, "_visual"), Is.Not.Null, "the stroke moves its mesh");
        }

        [Test]
        public void Mop_AndBucket_LastAsLongAsTgs()
        {
            Mop mop = Load(Items + "Functional/Tools/Custodial/Mop.prefab").GetComponent<Mop>();
            float bucketMl = new SerializedObject(Load(Items + "Functional/Storage/Substances/Bucket.prefab").GetComponent<SubstanceContainer>())
                .FindProperty("_defaultVolumeMl").floatValue;
            float mopMl = new SerializedObject(mop.GetComponent<SubstanceContainer>()).FindProperty("_defaultVolumeMl").floatValue;

            Assert.That(mopMl / mop.TileMl, Is.EqualTo(15f).Within(0.01f), "tiles a soaked mop does: max_reagent_volume");
            Assert.That(Mop.TilesPerDip, Is.EqualTo(5), "tiles a dip is good for");
            Assert.That(bucketMl / mop.TileMl, Is.EqualTo(70f).Within(2f), "tiles a full bucket does: its 70 units");
        }

        [Test]
        public void Bucket_WetsAMop_AndShowsWhatItHoldsOnceItHoldsSomething()
        {
            GameObject bucket = Load(Items + "Functional/Storage/Substances/Bucket.prefab");

            Assert.That(bucket.TryGetComponent(out MopBucket _), Is.True);
            Assert.That(bucket.GetComponent<SubstanceContainer>().PoursByHand, Is.True);

            LiquidSurface surface = bucket.GetComponentInChildren<LiquidSurface>(true);
            Assert.That(surface, Is.Not.Null);
            Assert.That(Reference(surface, "_container"), Is.Not.Null);
            Renderer liquid = (Renderer)Reference(surface, "_surface");
            Assert.That(liquid, Is.Not.Null);
            Assert.That(liquid.gameObject.activeSelf, Is.False, "or it is in the empty bucket's icon");
        }

        [Test]
        public void Bucket_SpillsFromItsRim()
        {
            GameObject bucket = Load(Items + "Functional/Storage/Substances/Bucket.prefab");

            Assert.That(bucket.TryGetComponent(out Spillable spillable), Is.True);
            Vector3 mouth = new SerializedObject(spillable).FindProperty("_mouth").vector3Value;
            Assert.That(mouth.y, Is.GreaterThan(0.1f), "its rim, not its foot");
        }

        [Test]
        public void AnOpenVessel_IsPutDownByAClick_AndEmptiedOnlyFromTheMenu(
            [Values("Bucket", "WaterJug", "Beaker", "BeakerLarge", "BottleEZNutriment", "Mug", "DrinkingGlass", "SodaCanGeneric", "RobustCoffee")]
            string vessel)
        {
            string path = AssetDatabase.FindAssets(vessel + " t:Prefab", new[] { Items.TrimEnd('/') }).Select(AssetDatabase.GUIDToAssetPath)
                .Single(found => found.EndsWith("/" + vessel + ".prefab"));
            GameObject prefab = Load(path);

            Assert.That(prefab.TryGetComponent(out Item _) && prefab.TryGetComponent(out IPutDownByClick held) && held.PutDownByClick, Is.True,
                "a click on the floor sets it down");
            Assert.That(new ThrowOutInteraction(), Is.InstanceOf<IMenuOnlyInteraction>(), "and never empties it");
            Assert.That(new PourOutInteraction(), Is.InstanceOf<IMenuOnlyInteraction>());
        }

        [Test]
        public void Galoshes_HaveAMeshForEachFoot()
        {
            GameObject galoshes = Load(Items + "Clothing/ShoeGaloshes.prefab");

            Assert.That(galoshes.TryGetComponent(out Galoshes _), Is.True);
            Cloth cloth = galoshes.GetComponent<Cloth>();
            Assert.That(cloth.TryGetClothMesh(ClothType.ShoeLeft, out Mesh left) && left != null, Is.True);
            Assert.That(cloth.TryGetClothMesh(ClothType.ShoeRight, out Mesh right) && right != null, Is.True);
        }

        [Test]
        public void SprayBottle_ComesFullOfSpaceCleaner_AndCanBeRefilled()
        {
            GameObject bottle = Load(Items + "Functional/Storage/Substances/SpaceCleaner.prefab");

            Assert.That(bottle.TryGetComponent(out SprayBottle _), Is.True);
            Assert.That(bottle.TryGetComponent(out Spillable _), Is.False, "a spray bottle has a lid on");
            SubstanceContainer container = bottle.GetComponent<SubstanceContainer>();
            Assert.That(container.PoursByHand, Is.True);
            Assert.That(container.TransferStepsMl, Is.EqualTo(new[] { 2, 5 }));
            Assert.That(bottle.GetComponent<ITankFilled>().TankFillMl, Is.EqualTo(50f), "not a squirt a click");
            Assert.That(Reference(bottle.GetComponent<LiquidSurface>(), "_body"), Is.Not.Null, "its level shows");
        }

        [TestCase("Functional/Storage/Substances/SpaceCleaner.prefab")]
        [TestCase("Functional/Tools/Custodial/LightReplacer.prefab")]
        [TestCase("Functional/Tools/Logistics/UniversalScanner.prefab")]
        [TestCase("Functional/Tools/Logistics/HandLabeler.prefab")]
        public void AimedTool_IsHeldOutAsAPistol(string path)
        {
            GameObject tool = Load(Items + path);
            HeldItemPoseLibrary poses = AssetDatabase.LoadAssetAtPath<HeldItemPoseLibrary>("Assets/Content/WorldObjects/Entities/Humanoids/Human/HeldItemPoses.asset");

            Assert.That(tool.TryGetComponent(out IAimedTool _), Is.True);
            RangedItemExtension held = tool.GetComponent<RangedItemExtension>();
            Assert.That(held.HoldStyle, Is.EqualTo(WeaponHoldStyle.Pistol));
            Assert.That(held.Muzzle, Is.Not.Null.And.Not.EqualTo(tool.transform));
            Assert.That(poses.TryGetOneHanded(tool, out _), Is.True, "raised, it sits in the hand by a grip of its own");
            Assert.That(poses.GetHandPose(tool, HeldItemSituation.Aim, false), Is.Not.Null, "and the fingers close on it");
        }

        [Test]
        public void Sink_IsOne()
        {
            Assert.That(Load("Assets/Content/WorldObjects/Furniture/Generic/Sink.prefab").TryGetComponent(out Sink _), Is.True);
        }

        private static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab;
        }

        private static Object Reference(Object component, string field)
        {
            SerializedProperty property = new SerializedObject(component).FindProperty(field);
            Assert.That(property, Is.Not.Null, field);
            return property.objectReferenceValue;
        }
    }
}
