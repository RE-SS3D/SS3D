using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Cooler;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The water cooler and its jug: when each verb is offered (<see cref="WaterCoolerRules"/>), and the two prefabs as
    /// <c>WaterCoolerPrefabSetup</c> builds them: a jug that is a big open vessel of water with a liquid that fills from its mouth
    /// when it stands on its head, and a cooler whose socket takes it, packed with one on spawn.
    /// </summary>
    public sealed class WaterCoolerTests
    {
        private const string JugPath = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/WaterJug.prefab";
        private const string CoolerPath = "Assets/Content/WorldObjects/Furniture/Generic/WaterCooler.prefab";

        [Test]
        public void ARulesPlace_NeedsAFreeSocket_AJug_AndAnActingHand()
        {
            Assert.That(WaterCoolerRules.CanPlace(true, true, true), Is.True);
            Assert.That(WaterCoolerRules.CanPlace(false, true, true), Is.False, "the socket already holds one");
            Assert.That(WaterCoolerRules.CanPlace(true, false, true), Is.False, "only a jug fits");
            Assert.That(WaterCoolerRules.CanPlace(true, true, false), Is.False, "a hand that can't act");
        }

        [Test]
        public void ARulesTake_NeedsAJug_AnEmptyHand_AndAnActingHand()
        {
            Assert.That(WaterCoolerRules.CanTake(true, true, true), Is.True);
            Assert.That(WaterCoolerRules.CanTake(false, true, true), Is.False, "nothing to take");
            Assert.That(WaterCoolerRules.CanTake(true, false, true), Is.False, "the hand is full");
            Assert.That(WaterCoolerRules.CanTake(true, true, false), Is.False);
        }

        [Test]
        public void TheTap_ServesOnlyWhatPoursFromAJug()
        {
            Assert.That(WaterCoolerRules.CanServe(true, true, true), Is.True);
            Assert.That(WaterCoolerRules.CanServe(false, true, true), Is.False, "no jug");
            Assert.That(WaterCoolerRules.CanServe(true, false, true), Is.False, "a jug that doesn't give out (locked)");
            Assert.That(WaterCoolerRules.CanServe(true, true, false), Is.False, "run dry, or frozen solid");
        }

        [TestCase(50f, 18900f, 50f)]
        [TestCase(50f, 20f, 20f)]
        [TestCase(50f, 0f, 0f)]
        [TestCase(0f, 100f, 0f)]
        public void AGulp_IsTheCoolersAmount_NoMoreThanPours(float gulpMl, float looseMl, float expectedMl)
        {
            Assert.That(WaterCoolerRules.Gulp(gulpMl, looseMl), Is.EqualTo(expectedMl));
        }

        [Test]
        public void TheJug_IsABigOpenVesselOfWater_CarriedByTheNeck()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JugPath);
            Assert.That(prefab, Is.Not.Null, "WaterCoolerPrefabSetup builds it");
            Assert.That(prefab.TryGetComponent(out WaterJug _), Is.True, "the socket knows it by this");
            Assert.That(prefab.TryGetComponent(out Item item), Is.True);
            Assert.That(item.SizeClass, Is.EqualTo(SizeClass.Huge), "too big to pocket");
            Assert.That(ThrowRules.IsThrowableWeight(item.Weight), Is.True, "heavy, but it can be heaved");
            Assert.That(new SerializedObject(prefab.GetComponent<Spillable>()).FindProperty("_throwsOut").boolValue, Is.True, "its water can be thrown out");

            SubstanceContainer container = prefab.GetComponent<SubstanceContainer>();
            SerializedObject data = new(container);
            Assert.That(data.FindProperty("_defaultVolumeMl").floatValue, Is.EqualTo(18900f), "a real 5 US gallon bottle");
            Assert.That(container.Refillable && container.Drainable && container.StartsOpen, Is.True, "filled at a sink, poured from");
            Assert.That(container.Drinkable, Is.False, "the cooler serves it, nobody drinks from the bottle in hand");
            Assert.That(data.FindProperty("_initialMixture").arraySize, Is.EqualTo(1));
            SerializedProperty water = data.FindProperty("_initialMixture").GetArrayElementAtIndex(0);
            Assert.That(water.FindPropertyRelative("ReagentId").stringValue, Is.EqualTo("water"));
            Assert.That(water.FindPropertyRelative("VolumeMl").floatValue, Is.EqualTo(18900f), "it spawns full");
            int defaultIndex = data.FindProperty("_defaultStepIndex").intValue;
            Assert.That(container.TransferStepsMl.Count, Is.GreaterThan(1));
            Assert.That(container.TransferStepsMl[defaultIndex], Is.LessThan(18900), "it doesn't pour itself out in one go");
            Assert.That(prefab.TryGetComponent(out SubstanceContainerExaminable _), Is.True);
        }

        [Test]
        public void TheJugLiquid_IsTheArtsOwnMesh_CutAtTheLevel_AndFillsFromItsMouthOnItsHead()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JugPath);
            LiquidSurface surface = prefab.GetComponent<LiquidSurface>();
            Assert.That(surface, Is.Not.Null, "a jug shows its water");
            SerializedObject data = new(surface);
            Assert.That(data.FindProperty("_fillsFromMouthWhenInverted").boolValue, Is.True, "a cooler stands it on its head");
            Assert.That(data.FindProperty("_surface").objectReferenceValue, Is.Null, "no disc: the liquid has the jug's own shape");

            Renderer body = (Renderer)data.FindProperty("_body").objectReferenceValue;
            Assert.That(body, Is.Not.Null);
            Assert.That(body.sharedMaterial.shader.name, Is.EqualTo("SS3D/Station Liquid Fill"), "the shader that cuts it at the level");
            Mesh liquid = body.GetComponent<MeshFilter>().sharedMesh;
            Mesh glass = prefab.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(glass.bounds.Contains(liquid.bounds.min) && glass.bounds.Contains(liquid.bounds.max), Is.True, "inside the glass");
            Vector2 range = data.FindProperty("_bodyRange").vector2Value;
            Assert.That(range.x, Is.EqualTo(liquid.bounds.min.y).Within(1e-4f));
            Assert.That(range.y, Is.EqualTo(liquid.bounds.max.y).Within(1e-4f));

            SerializedProperty levels = data.FindProperty("_levels");
            Assert.That(levels.arraySize, Is.GreaterThan(8), "a table of how high the water stands for how much of it");
            Assert.That(levels.GetArrayElementAtIndex(0).floatValue, Is.EqualTo(0f));
            Assert.That(levels.GetArrayElementAtIndex(levels.arraySize - 1).floatValue, Is.EqualTo(1f));
            for (int i = 1; i < levels.arraySize; i++)
            {
                Assert.That(levels.GetArrayElementAtIndex(i).floatValue, Is.GreaterThanOrEqualTo(levels.GetArrayElementAtIndex(i - 1).floatValue), "more water never stands lower");
            }

            Assert.That(glass.bounds.size.y, Is.GreaterThan(glass.bounds.size.x), "taller than it is wide");
        }

        [Test]
        public void TheCooler_HasASocketForTheJug_AndIsPackedWithOne()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoolerPath);
            Assert.That(prefab.TryGetComponent(out WaterCooler cooler), Is.True);
            Assert.That(prefab.transform.Find("Jug"), Is.Null, "the modelled jug and liquid were only a picture");

            AttachedContainer slot = cooler.JugSlot;
            Assert.That(slot, Is.Not.Null);
            Assert.That(slot.Size, Is.EqualTo(new Vector2Int(1, 1)));
            Assert.That(slot.MaxSizeClass, Is.EqualTo(SizeClass.Huge), "a jug is Huge");
            Assert.That(slot.HideItems, Is.False, "the jug is seen on the cooler");
            Assert.That(new SerializedObject(slot).FindProperty("_saveContents").boolValue, Is.False, "or a loaded station would pack a second");
            Assert.That(cooler.AllowsStorageAccess, Is.False, "the jug moves only through the cooler's verbs");

            ContainerStartingContents packed = prefab.GetComponent<ContainerStartingContents>();
            Assert.That(packed, Is.Not.Null);
            Assert.That(packed.Container, Is.EqualTo(slot));
            Assert.That(packed.Items, Has.Count.EqualTo(1));
            Assert.That(AssetDatabase.GUIDToAssetPath(packed.Items[0].Id), Is.EqualTo(JugPath), "with the jug");
        }

        [Test]
        public void TheCooler_OffersItsVerbs_ThePlainClickDrinksOrFills()
        {
            GameObject instance = new("cooler", typeof(WaterCooler));
            try
            {
                var verbs = instance.GetComponent<WaterCooler>().CreateTargetInteractions(null);
                Assert.That(verbs, Has.Length.EqualTo(4));
                InteractionId[] ids = System.Array.ConvertAll(verbs, verb => verb.Id);
                Assert.That(ids, Is.EquivalentTo(new[]
                {
                    InteractionId.Of<PlaceWaterJugInteraction>(), InteractionId.Of<TakeWaterJugInteraction>(),
                    InteractionId.Of<FillFromCoolerInteraction>(), InteractionId.Of<DrinkFromCoolerInteraction>(),
                }));

                var fill = System.Array.Find(verbs, verb => verb is FillFromCoolerInteraction);
                var drink = System.Array.Find(verbs, verb => verb is DrinkFromCoolerInteraction);
                Assert.That(fill.Priority, Is.GreaterThan(drink.Priority), "a cup in hand is filled, an empty hand drinks");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
