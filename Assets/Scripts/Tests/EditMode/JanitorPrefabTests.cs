using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Containers;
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
        public void Galoshes_HaveAMeshForEachFoot()
        {
            GameObject galoshes = Load(Items + "Clothing/ShoeGaloshes.prefab");

            Assert.That(galoshes.TryGetComponent(out Galoshes _), Is.True);
            Cloth cloth = galoshes.GetComponent<Cloth>();
            Assert.That(cloth.TryGetClothMesh(ClothType.ShoeLeft, out Mesh left) && left != null, Is.True);
            Assert.That(cloth.TryGetClothMesh(ClothType.ShoeRight, out Mesh right) && right != null, Is.True);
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
