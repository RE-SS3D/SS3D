using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// A vessel holds what the real one does, and its model is the real one at <see cref="ModelScale"/> (substances.md, Vessel
    /// sizes; owner, 2026-12-19), so a bigger cup always holds more. The bucket and tanks are gameplay sizes and aren't here.
    /// </summary>
    public sealed class VesselScaleTests
    {
        // Held items are drawn larger than life to read from the camera; tables and bodies are real size.
        private const float ModelScale = 1.5f;

        // How far a model may stand from its scaled real height.
        private const float Tolerance = 0.08f;

        [TestCase("Functional/Storage/Substances/Beaker", 50f, 6f)]
        [TestCase("Functional/Storage/Substances/BeakerLarge", 250f, 9.5f)]
        [TestCase("Functional/Storage/Substances/DrinkingGlass", 250f, 10f)]
        [TestCase("Functional/Storage/Substances/CocktailShaker", 500f, 21.3f)]
        [TestCase("Functional/Storage/Substances/Mug", 300f, 10.2f)]
        [TestCase("Consumable/Food/Drinks/Soda/SodaCanGeneric", 330f, 11.5f)]
        [TestCase("Consumable/Food/Drinks/CaffeLatte", 350f, 8.1f)]
        [TestCase("Consumable/Food/Drinks/DukePurpleTea", 300f, 10.2f)]
        [TestCase("Consumable/Food/Drinks/HotCocoa", 300f, 10.2f)]
        [TestCase("Consumable/Food/Drinks/RobustCoffee", 470f, 15f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/ChateauDeBatonPremiumCognac", 750f, 26f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/OriginalFrenchWine", 750f, 30f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/DoublebeardBeardedSpecialWine", 750f, 30f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/Tequilla", 750f, 22f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/TanguskaTripleDistilled", 750f, 30f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/RobertRobustsCoffeeLiqueur", 750f, 26f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/MagmAle", 330f, 23f)]
        [TestCase("Consumable/Food/Drinks/Alcohol/SpaceBeer", 330f, 23f)]
        [TestCase("Functional/Tools/Medical/Dropper", 5f, 10f)]
        [TestCase("Functional/Tools/Medical/Syringe", 15f, 14f)]
        public void Vessel_HoldsTheRealAmount_AndIsTheRealSizeScaled(string path, float realMl, float realHeightCm)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/" + path + ".prefab");
            Assert.That(prefab, Is.Not.Null, path);
            SubstanceContainer container = prefab.GetComponentInChildren<SubstanceContainer>(true);
            Assert.That(new SerializedObject(container).FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(realMl), "it holds what the real one does");

            float heightCm = HeightOf(prefab) * 100f;
            float wantCm = realHeightCm * ModelScale;
            Assert.That(heightCm, Is.EqualTo(wantCm).Within(wantCm * Tolerance), $"its model is the real {realHeightCm} cm at {ModelScale}x");
        }

        // How tall its drawn meshes stand in its own space, the liquid's surface aside.
        private static float HeightOf(GameObject prefab)
        {
            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.name == "LiquidSurface")
                {
                    continue;
                }

                Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds bounds = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    float y = toRoot.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, sign)).y;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
            }

            return high - low;
        }
    }
}
