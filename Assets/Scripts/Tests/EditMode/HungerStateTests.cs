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
        private const string Food = "Assets/Content/WorldObjects/Items/Consumable/Food/";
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

        [TestCase("General/Snacks/DonkPocket.prefab", 2, 5, null)]
        [TestCase("General/Fruit/Banana.prefab", 2, 3, "BananaPeel")]
        [TestCase("General/Fruit/Apple.prefab", 2, 3, null)]
        [TestCase("General/Fruit/Cherry.prefab", 1, 2, null)]
        [TestCase("General/Fruit/Lemon.prefab", 2, 2, null)]
        [TestCase("General/Fruit/Lime.prefab", 2, 2, null)]
        [TestCase("General/Fruit/Orange.prefab", 2, 3, null)]
        [TestCase("General/Fruit/Pumpkin.prefab", 6, 2, null)]
        [TestCase("General/Grain/Baguette.prefab", 4, 4, null)]
        [TestCase("General/Grain/BreadLoaf.prefab", 5, 4, null)]
        [TestCase("General/Grain/BreadSlice.prefab", 2, 2, null)]
        [TestCase("General/Grain/DoughRound.prefab", 3, 2, null)]
        [TestCase("General/Grain/DoughFlat.prefab", 3, 2, null)]
        [TestCase("General/Grain/Tortilla.prefab", 2, 2, null)]
        [TestCase("General/Dessert/ChocolateChipCookie.prefab", 2, 2, null)]
        [TestCase("General/Meat/BoneloafRaw.prefab", 4, 2, "BoneloafBone")]
        [TestCase("General/Meat/BoneloafCooked.prefab", 4, 5, "BoneloafBone")]
        [TestCase("General/Meat/DrumstickRaw.prefab", 3, 2, "DrumstickBone")]
        [TestCase("General/Meat/DrumstickCooked.prefab", 3, 4, "DrumstickBone")]
        [TestCase("General/Meat/Egg.prefab", 1, 3, null)]
        [TestCase("General/Meat/BurgerPattyRaw.prefab", 2, 2, null)]
        [TestCase("General/Meat/BurgerPattyCooked.prefab", 2, 5, null)]
        [TestCase("General/Meat/SteakRaw.prefab", 3, 3, "SteakRawBone")]
        [TestCase("General/Meat/SteakCooked.prefab", 3, 7, "SteakCookedBone")]
        [TestCase("General/Snacks/FourNoRaisins.prefab", 3, 2, null)]
        [TestCase("General/Snacks/Chips.prefab", 4, 2, null)]
        [TestCase("General/Snacks/ChocolateBar.prefab", 4, 2, null)]
        [TestCase("General/Snacks/Popcorn.prefab", 8, 1, "PopcornBucket")]
        [TestCase("General/Snacks/SpaceFries.prefab", 4, 2, "SpaceFriesBucket")]
        [TestCase("General/Snacks/SpaceTwinkie.prefab", 2, 3, null)]
        [TestCase("General/Vegetables/Potato.prefab", 2, 2, null)]
        [TestCase("Meals/Nachos.prefab", 4, 3, null)]
        [TestCase("Meals/NachosCheesy.prefab", 4, 4, null)]
        [TestCase("Meals/Burrito.prefab", 4, 4, null)]
        [TestCase("Meals/BurritoCheesy.prefab", 4, 5, null)]
        [TestCase("Meals/TacoCheese.prefab", 3, 4, null)]
        [TestCase("Meals/TacoVeggy.prefab", 3, 4, null)]
        [TestCase("Meals/Enchiladas.prefab", 4, 5, null)]
        [TestCase("Meals/FriedEgg.prefab", 2, 4, null)]
        [TestCase("Meals/Omellete.prefab", 3, 5, null)]
        [TestCase("Meals/OmelleteVeggie.prefab", 3, 5, null)]
        [TestCase("Meals/ScrambledEggs.prefab", 4, 3, null)]
        [TestCase("Meals/Pancake.prefab", 3, 3, null)]
        [TestCase("Meals/Waffle.prefab", 3, 3, null)]
        [TestCase("Meals/BakedPotato.prefab", 3, 3, null)]
        [TestCase("Meals/LoadedBakedPotato.prefab", 3, 5, null)]
        [TestCase("Meals/MashedPotatoes.prefab", 4, 3, null)]
        [TestCase("Meals/Dessert/ApplePie.prefab", 8, 4, "PieTin")]
        [TestCase("Meals/Dessert/ApplePieSlice.prefab", 2, 2, null)]
        [TestCase("Meals/Dessert/PieMeat.prefab", 8, 6, null)]
        [TestCase("Meals/Dessert/PieMeatSlice.prefab", 2, 3, null)]
        [TestCase("Meals/Dessert/CakeApple.prefab", 8, 4, null)]
        [TestCase("Meals/Dessert/CakeChoco.prefab", 8, 4, null)]
        [TestCase("Meals/Pasta/PastaSpaghetti.prefab", 4, 3, null)]
        [TestCase("Meals/Pasta/PastaButterNoodles.prefab", 4, 4, null)]
        [TestCase("Meals/Pasta/PastaTomatoPasta.prefab", 4, 5, null)]
        [TestCase("Meals/Pizza/PizzaMeatWhole.prefab", 4, 12, null)]
        [TestCase("Meals/Pizza/PizzaMeatThreeQuarters.prefab", 3, 12, null)]
        [TestCase("Meals/Pizza/PizzaMeatHalf.prefab", 2, 12, null)]
        [TestCase("Meals/Pizza/PizzaMeatQuarter.prefab", 1, 12, null)]
        [TestCase("Meals/Pizza/PizzaMeatSlice.prefab", 2, 3, null)]
        [TestCase("Meals/Pizza/PizzaVeggyWhole.prefab", 4, 12, null)]
        [TestCase("Meals/Pizza/PizzaVeggyThreeQuarters.prefab", 3, 12, null)]
        [TestCase("Meals/Pizza/PizzaVeggyHalf.prefab", 2, 12, null)]
        [TestCase("Meals/Pizza/PizzaVeggyQuarter.prefab", 1, 12, null)]
        [TestCase("Meals/Pizza/PizzaVeggySlice.prefab", 2, 3, null)]
        [TestCase("Meals/Pizza/PizzaMargheritaWhole.prefab", 4, 12, null)]
        [TestCase("Meals/Pizza/PizzaMargheritaThreeQuarters.prefab", 3, 12, null)]
        [TestCase("Meals/Pizza/PizzaMargheritaHalf.prefab", 2, 12, null)]
        [TestCase("Meals/Pizza/PizzaMargheritaQuarter.prefab", 1, 12, null)]
        [TestCase("Meals/Pizza/PizzaMargheritaSlice.prefab", 2, 3, null)]
        [TestCase("Meals/Salads/SaladHerb.prefab", 4, 3, null)]
        [TestCase("Meals/Salads/SaladJungleSalad.prefab", 4, 3, null)]
        [TestCase("Meals/Salads/SaladCitrusDelight.prefab", 4, 3, null)]
        [TestCase("Meals/Sandwiches/BurgerBunBottom.prefab", 1, 2, null)]
        [TestCase("Meals/Sandwiches/BurgerBunTop.prefab", 1, 2, null)]
        [TestCase("Meals/Sandwiches/BurgerBeefPatty.prefab", 2, 5, null)]
        [TestCase("Meals/Sandwiches/BurgerCheese.prefab", 1, 2, null)]
        [TestCase("Meals/Sandwiches/BurgerTomato.prefab", 1, 1, null)]
        [TestCase("Meals/Sandwiches/BurgerLettuce.prefab", 1, 1, null)]
        [TestCase("Meals/Sandwiches/RatBurgerRatPatty.prefab", 2, 5, null)]
        [TestCase("Meals/Sandwiches/Burger.prefab", 4, 5, null)]
        [TestCase("Meals/Sandwiches/RatBurger.prefab", 4, 5, null)]
        [TestCase("Meals/Sandwiches/HotDogCooked.prefab", 3, 6, null)]
        [TestCase("Meals/Sandwiches/HotDogUncooked.prefab", 3, 3, null)]
        [TestCase("Meals/Soups/SoupTomato.prefab", 4, 3, "BowlDirty")]
        [TestCase("Meals/Soups/SoupStew.prefab", 4, 5, "BowlDirty")]
        [TestCase("Meals/Soups/SoupVegetable.prefab", 4, 4, "BowlDirty")]
        [TestCase("Meals/Soups/SoupBlood.prefab", 4, 3, "BowlDirty")]
        [TestCase("Meals/Soups/SoupFrenchOnion.prefab", 4, 4, "BowlDirty")]
        [TestCase("Meals/Soups/SoupMeatball.prefab", 4, 5, "BowlDirty")]
        public void TheShippedFoodCanBeEaten(string path, int bites, int nutrition, string leftover)
        {
            EdibleItemExtension food = AssetDatabase.LoadAssetAtPath<GameObject>(Food + path).GetComponent<EdibleItemExtension>();
            Assert.IsNotNull(food, path);
            Assert.AreEqual(bites, food.Bites);
            Assert.AreEqual(nutrition, food.NutritionPerBite);
            Assert.AreEqual(leftover, food.Leftover != null ? food.Leftover.gameObject.name : null);
        }

        [TestCase("General/Meat/SteakRaw.prefab")]
        [TestCase("General/Meat/SteakCooked.prefab")]
        [TestCase("General/Snacks/Popcorn.prefab")]
        [TestCase("General/Snacks/SpaceFries.prefab")]
        [TestCase("Meals/Sandwiches/HotDogCooked.prefab")]
        [TestCase("Meals/Sandwiches/HotDogUncooked.prefab")]
        [TestCase("Meals/Pizza/PizzaMeatWhole.prefab")]
        [TestCase("Meals/Pizza/PizzaMeatThreeQuarters.prefab")]
        [TestCase("Meals/Pizza/PizzaMeatHalf.prefab")]
        [TestCase("Meals/Pizza/PizzaVeggyWhole.prefab")]
        [TestCase("Meals/Pizza/PizzaVeggyThreeQuarters.prefab")]
        [TestCase("Meals/Pizza/PizzaVeggyHalf.prefab")]
        [TestCase("Meals/Pizza/PizzaMargheritaWhole.prefab")]
        [TestCase("Meals/Pizza/PizzaMargheritaThreeQuarters.prefab")]
        [TestCase("Meals/Pizza/PizzaMargheritaHalf.prefab")]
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
            EdibleItemExtension food = AssetDatabase.LoadAssetAtPath<GameObject>(Food + "General/Snacks/DonkPocket.prefab").GetComponent<EdibleItemExtension>();
            foreach (Color32 crumb in food.CrumbColours)
            {
                Assert.Greater(crumb.r, crumb.b * 1.5f, $"{crumb} is tan");
            }
        }

        [Test]
        public void TheEggCartonHasACupForEachOfItsEggs()
        {
            GameObject carton = AssetDatabase.LoadAssetAtPath<GameObject>(Food + "General/Meat/EggCarton.prefab");
            AttachedContainer container = carton.GetComponentInChildren<AttachedContainer>(true);
            Assert.AreEqual(12, container.Size.x * container.Size.y);
            Assert.AreEqual(12, container.Displays.Distinct().Count(cup => cup != null));
            Assert.IsNull(container.SetupKey, "it fills itself, so its eggs aren't saved");

            Item egg = AssetDatabase.LoadAssetAtPath<Item>(Food + "General/Meat/Egg.prefab");
            Assert.IsNotNull(egg.transform.Find(container.GetComponent<ContainerItemDisplay>().ItemPoint), "an egg stands in its cup by this point");
        }

        [TestCase("Burger", "BurgerBeefPatty")]
        [TestCase("RatBurger", "RatBurgerRatPatty")]
        public void ABurgerIsStackedFromItsIngredients_AndIsWorthThem(string burger, string patty)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Food}Meals/Sandwiches/{burger}.prefab");
            FallsApart stack = prefab.GetComponent<FallsApart>();
            string[] parts = { "BurgerBunBottom", patty, "BurgerCheese", "BurgerTomato", "BurgerTomato", "BurgerTomato", "BurgerLettuce", "BurgerBunTop" };
            CollectionAssert.AreEqual(parts, stack.Parts.Select(part => part.Prefab.name));

            Bounds whole = prefab.GetComponent<MeshFilter>().sharedMesh.bounds;
            whole.Expand(0.03f);
            foreach (FallsApart.Part part in stack.Parts)
            {
                Bounds piece = part.Prefab.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.IsTrue(whole.Contains(part.Position + piece.min) && whole.Contains(part.Position + piece.max), $"{part.Prefab.name} stands in the burger");
            }

            EdibleItemExtension food = prefab.GetComponent<EdibleItemExtension>();
            int apart = stack.Parts.Select(part => part.Prefab.GetComponent<EdibleItemExtension>()).Sum(part => part.Bites * part.NutritionPerBite);
            Assert.AreEqual(food.Bites * food.NutritionPerBite, apart);
        }

        [TestCase(4, 8)]
        [TestCase(3, 6)]
        [TestCase(1, 2)]
        public void ABittenBurgerHasLostItsShareOfTheIngredients(int bitesLeft, int parts) =>
            Assert.AreEqual(parts, FallsApart.PartsLeft(8, bitesLeft, 4));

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
