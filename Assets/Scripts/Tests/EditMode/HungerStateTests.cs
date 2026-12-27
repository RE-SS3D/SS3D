using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Hunger's rules (hunger.md §2–§4), and that the shipped human and food carry them.</summary>
    public sealed class HungerStateTests
    {
        private const string Food = "Assets/Content/WorldObjects/Items/Consumable/Food/General/";
        private const string Human = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        [TestCase(-10, HungerStage.NotHungry, 1f)]
        [TestCase(9, HungerStage.NotHungry, 1f)]
        [TestCase(10, HungerStage.Slightly, 0.95f)]
        [TestCase(19, HungerStage.Slightly, 0.95f)]
        [TestCase(20, HungerStage.Moderately, 0.9f)]
        [TestCase(29, HungerStage.Moderately, 0.9f)]
        [TestCase(30, HungerStage.Very, 0.8f)]
        public void EachStageHasItsRangeAndSpeed(int value, HungerStage stage, float speed)
        {
            Assert.AreEqual(stage, HungerState.At(value).Stage);
            Assert.AreEqual(speed, HungerState.SpeedFactor(stage));
        }

        [Test]
        public void ItBuildsAPointAMinute_AndStopsAtVeryHungry()
        {
            HungerState state = default;
            Pass(ref state, 59);
            Assert.AreEqual(0, state.Value, "not before the minute is up");
            Pass(ref state, 1);
            Assert.AreEqual(1, state.Value);
            Pass(ref state, 29 * 60);
            Assert.AreEqual(HungerStage.Very, state.Stage, "very hungry after 30 minutes");
            Pass(ref state, 600);
            Assert.AreEqual(HungerState.Max, state.Value, "and no further");
        }

        [Test]
        public void EatingToTheEndMakesItFull_UntilItIsBackAtNeutral()
        {
            HungerState state = HungerState.At(-9);
            Assert.IsTrue(state.TryEat(5));
            Assert.AreEqual(HungerState.Full, state.Value, "the rest of the bite is wasted");
            Assert.IsTrue(state.IsFull);

            Pass(ref state, 9 * 60);
            Assert.AreEqual(-1, state.Value);
            Assert.IsFalse(state.TryEat(5), "still full just short of neutral");
            Assert.AreEqual(-1, state.Value, "a refused bite changes nothing");

            Pass(ref state, 60);
            Assert.IsTrue(state.TryEat(5), "neutral: it can eat again");
        }

        [Test]
        public void StoppingShortOfFullIsNotFull()
        {
            HungerState state = HungerState.At(1);
            Assert.IsTrue(state.TryEat(10));
            Assert.AreEqual(-9, state.Value);
            Assert.IsFalse(state.IsFull);
            Assert.IsTrue(state.TryEat(1));
            Assert.IsTrue(state.IsFull);
        }

        [Test]
        public void EatingDoesNotDelayTheNextPoint()
        {
            HungerState state = HungerState.At(10);
            Pass(ref state, 50);
            state.TryEat(5);
            Pass(ref state, 10);
            Assert.AreEqual(6, state.Value);
        }

        [TestCase("Snacks/DonkPocket.prefab", 2, 5, null)]
        [TestCase("Fruit/Banana.prefab", 2, 3, "BananaPeel")]
        [TestCase("Fruit/Apple.prefab", 2, 3, null)]
        [TestCase("Fruit/Cherry.prefab", 1, 2, null)]
        [TestCase("Fruit/Lemon.prefab", 2, 2, null)]
        [TestCase("Fruit/Lime.prefab", 2, 2, null)]
        [TestCase("Fruit/Orange.prefab", 2, 3, null)]
        [TestCase("Fruit/Pumpkin.prefab", 6, 2, null)]
        [TestCase("Grain/Baguette.prefab", 4, 4, null)]
        [TestCase("Grain/BreadLoaf.prefab", 5, 4, null)]
        [TestCase("Grain/BreadSlice.prefab", 2, 2, null)]
        [TestCase("Grain/DoughRound.prefab", 3, 2, null)]
        [TestCase("Grain/DoughFlat.prefab", 3, 2, null)]
        [TestCase("Grain/Tortilla.prefab", 2, 2, null)]
        [TestCase("Dessert/ChocolateChipCookie.prefab", 2, 2, null)]
        [TestCase("Meat/BoneloafRaw.prefab", 4, 2, "BoneloafBone")]
        [TestCase("Meat/BoneloafCooked.prefab", 4, 5, "BoneloafBone")]
        [TestCase("Meat/DrumstickRaw.prefab", 3, 2, "DrumstickBone")]
        [TestCase("Meat/DrumstickCooked.prefab", 3, 4, "DrumstickBone")]
        [TestCase("Meat/Egg.prefab", 1, 3, null)]
        [TestCase("Meat/BurgerPattyRaw.prefab", 2, 2, null)]
        [TestCase("Meat/BurgerPattyCooked.prefab", 2, 5, null)]
        [TestCase("Meat/SteakRaw.prefab", 3, 3, "SteakRawBone")]
        [TestCase("Meat/SteakCooked.prefab", 3, 7, "SteakCookedBone")]
        [TestCase("Snacks/FourNoRaisins.prefab", 3, 2, null)]
        [TestCase("Snacks/Chips.prefab", 4, 2, null)]
        [TestCase("Snacks/ChocolateBar.prefab", 4, 2, null)]
        [TestCase("Snacks/Popcorn.prefab", 8, 1, "PopcornBucket")]
        [TestCase("Snacks/SpaceFries.prefab", 4, 2, "SpaceFriesBucket")]
        [TestCase("Snacks/SpaceTwinkie.prefab", 2, 3, null)]
        [TestCase("Vegetables/Potato.prefab", 2, 2, null)]
        public void TheShippedFoodCanBeEaten(string path, int bites, int nutrition, string leftover)
        {
            EdibleItemExtension food = AssetDatabase.LoadAssetAtPath<GameObject>(Food + path).GetComponent<EdibleItemExtension>();
            Assert.IsNotNull(food, path);
            Assert.AreEqual(bites, food.Bites);
            Assert.AreEqual(nutrition, food.NutritionPerBite);
            Assert.AreEqual(leftover, food.Leftover != null ? food.Leftover.gameObject.name : null);
        }

        [TestCase("Meat/SteakRaw.prefab")]
        [TestCase("Meat/SteakCooked.prefab")]
        [TestCase("Snacks/Popcorn.prefab")]
        [TestCase("Snacks/SpaceFries.prefab")]
        public void FoodThatShrinksHasALookForEveryBiteButTheLast(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Food + path);
            EdibleItemExtension food = prefab.GetComponent<EdibleItemExtension>();
            Assert.AreEqual(food.Bites - 1, food.BittenLooks.Count);
            int last = prefab.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            foreach (Mesh look in food.BittenLooks)
            {
                Assert.Less(look.vertexCount, last, "each bite takes something away");
                last = look.vertexCount;
            }
        }

        [Test]
        public void TheDonkPocketCrumblesInItsPastrysColour_NotItsWrappers()
        {
            EdibleItemExtension food = AssetDatabase.LoadAssetAtPath<GameObject>(Food + "Snacks/DonkPocket.prefab").GetComponent<EdibleItemExtension>();
            foreach (Color32 crumb in food.CrumbColours)
            {
                Assert.Greater(crumb.r, crumb.b * 1.5f, $"{crumb} is tan");
            }
        }

        [Test]
        public void TheEggCartonHasACupForEachOfItsEggs()
        {
            GameObject carton = AssetDatabase.LoadAssetAtPath<GameObject>(Food + "Meat/EggCarton.prefab");
            AttachedContainer container = carton.GetComponentInChildren<AttachedContainer>(true);
            Assert.AreEqual(12, container.Size.x * container.Size.y);
            Assert.AreEqual(12, container.Displays.Distinct().Count(cup => cup != null));
            Assert.IsNull(container.SetupKey, "it fills itself, so its eggs aren't saved");

            Item egg = AssetDatabase.LoadAssetAtPath<Item>(Food + "Meat/Egg.prefab");
            Assert.IsNotNull(egg.transform.Find(container.GetComponent<ContainerItemDisplay>().ItemPoint), "an egg stands in its cup by this point");
        }

        [Test]
        public void TheHumanGetsHungry() =>
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(Human).GetComponent<HungerController>());

        [Test]
        public void ANewStageSetsThePace_OnceTheOwnerHasSeenItsTick()
        {
            HungerPace pace = default(HungerPace).ChangedTo(HungerStage.Slightly, 100).ChangedTo(HungerStage.Moderately, 200);
            Assert.AreEqual(HungerStage.Moderately, pace.Stage, "the HUD needn't wait");
            Assert.AreEqual(HungerStage.Slightly, pace.StageAt(199));
            Assert.AreEqual(HungerStage.Moderately, pace.StageAt(200));
        }

        [TestCase(995u, 995u, TestName = "An honest seen tick is taken as it is")]
        [TestCase(0u, 1000u - HungerPace.MaxTicksBack, TestName = "A claim to have seen nothing doesn't put off the slowdown")]
        public void TheServerBoundsTheSeenTick(uint claimed, uint taken) =>
            Assert.AreEqual(taken, HungerPace.BoundSeenTick(claimed, 1000));

        private static void Pass(ref HungerState state, int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                state.Tick(1f);
            }
        }
    }
}
