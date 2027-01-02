using System.Collections;
using System.Linq;
using System.Reflection;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.UI.MainHud;
using SS3D.UI.MainHud.Components;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the health tick makes a body hungrier, a hungry body's gait slows and its HUD warns, food is eaten in bites from the hand and is gone after the last, a banana leaves its peel in the hand, and a full body is refused and keeps its food, and bites, gulps and fullness are heard, a click on food already eaten is refused without kicking its player, and food destroyed before the body is posed again leaves the hand in no hold (hunger.md §2–§5) · Not cheaper because: crosses the health tick, the synced stage, the HUD, the server interaction pipeline, the food prefabs and item spawning into a live hand
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Hunger)]
    public class HungerScenarios : ScenarioFixture
    {
        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private HungerController Hunger => Body.GetComponent<HungerController>();

        private static AlertSeverity Alert => SubSystems.Get<MainHudSubSystem>().ShownAlerts.Hunger;

        [UnityTest]
        public IEnumerator GettingHungry_SlowsTheBodyAndWarnsItsPlayer()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            HumanoidLivingController movement = Body.GetComponent<HumanoidLivingController>();
            Hunger.ServerSet(9);
            yield return null;
            Assert.AreEqual(1f, movement.HungerSpeedFactor);
            Assert.AreEqual(AlertSeverity.None, Alert);

            for (int second = 0; second < 60; second++)
            {
                health.TickHealth();
            }

            yield return null;
            Assert.AreEqual(HungerStage.Slightly, Hunger.Stage, "a minute of health ticks is a point");
            Assert.AreEqual(HungerState.SlightlySpeedFactor, movement.HungerSpeedFactor);
            Assert.AreEqual(AlertSeverity.Warning, Alert, "a healthy body's HUD still warns");

            yield return Console.Expect($"hunger {ServerHelpers.LocalCkey} 30", "30");
            yield return null;
            Assert.AreEqual(HungerState.VerySpeedFactor, movement.LocomotionPlaybackRate, 0.001f, "the gait slows with the body");
            Assert.AreEqual(AlertSeverity.Critical, Alert);

            Hunger.ServerSet(20);
            yield return null;
            Assert.AreEqual(AlertSeverity.Serious, Alert);
            Hunger.ServerSet(-9);
            yield return null;
            Assert.AreEqual(AlertSeverity.None, Alert, "nearly full shows nothing");

            yield return HealFully();
            Assert.AreEqual(HungerState.Neutral, Hunger.ServerValue, "a full heal feeds it");
        }

        [UnityTest]
        public IEnumerator Food_IsEatenInBites_UntilTheBodyIsFull()
        {
            Hunger.ServerSet(12);
            EdibleItemExtension pocket = HoldFood(Items.DonkPocket);
            yield return Hold(0.3f);
            float facing = Body.transform.eulerAngles.y;
            yield return Eat(pocket);
            yield return WaitFor(() => Hunger.ServerValue == 7, "a bite takes five points");
            Assert.AreEqual(1, pocket.BitesLeft);
            EatingCrumbs crumbs = Body.GetComponent<EatingCrumbs>();
            yield return WaitFor(() => crumbs.Dropped > 0, "crumbs fall from the mouth");
            yield return WaitFor(() => CrumbsOnTheFloor() > 0, "and land on the floor");
            Assert.AreEqual(0f, Mathf.DeltaAngle(facing, Body.transform.eulerAngles.y), 1f, "eating doesn't turn the body");
            yield return WaitFor(() => Heard("Eat"), "it is heard chewing");
            Assert.IsFalse(Heard("Burp"), "only a full body burps");
            Assert.AreEqual(HungerStage.NotHungry, Hunger.Stage);
            yield return Eat(pocket);
            yield return WaitFor(() => Hand.ItemInHand == null, "the last bite uses it up");
            Assert.AreEqual(2, Hunger.ServerValue);

            Hunger.ServerSet(3);
            EdibleItemExtension banana = HoldFood(Items.Banana);
            yield return Eat(banana);
            yield return WaitFor(() => Hunger.ServerValue == 0, "a bite of banana takes three points");
            yield return Eat(banana);
            yield return WaitFor(() => Hunger.ServerValue == -3, "and so does the next");
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.name.StartsWith("BananaPeel"), "a banana leaves its peel in the hand");

            Hunger.ServerSet(-8);
            pocket = HoldFood(Items.DonkPocket);
            yield return Eat(pocket);
            yield return WaitFor(() => Hunger.IsFull, "it eats until full");
            yield return null;
            Assert.AreEqual(AlertSeverity.Good, Alert, "the HUD shows it is full");
            yield return WaitFor(() => Heard("Burp"), "a full body burps");
            yield return Hold(2.6f);
            int dropped = crumbs.Dropped;
            Silence();
            yield return Eat(pocket);
            yield return Hold(1f);
            Assert.AreEqual(1, pocket.BitesLeft, "a refused bite is kept");
            Assert.AreEqual(dropped, crumbs.Dropped, "and drops no crumbs");
            Assert.IsFalse(Heard("Eat"), "and makes no sound");
            Assert.AreEqual(HungerState.Full, Hunger.ServerValue);
            EmptyHands(Body);
        }

        /// <summary>
        /// With a high ping a second click leaves for the server before the client learns the food is gone, and arrives there
        /// with no target: an exception in the RPC kicked the player (playtest 2026-12-29, a banana).
        /// </summary>
        [UnityTest]
        public IEnumerator ClickOnFoodAlreadyEaten_IsRefused_AndKeepsThePlayer()
        {
            Hunger.ServerSet(3);
            uint eat = InteractionId.Of<EatInteraction>().Value;
            Send(Body.GetComponent<InteractionController>(), "CmdRunInventoryInteraction", null, Hand.gameObject, eat, 0);
            yield return Hold(0.5f);

            // The Editor never kicks its own host, so what fails this test on a throwing command is the exception FishNet logs.
            EdibleItemExtension pocket = HoldFood(Items.DonkPocket);
            yield return Eat(pocket);
            yield return WaitFor(() => pocket.BitesLeft == 1, "and can still eat");
            EmptyHands(Body);
        }

        /// <summary>
        /// A client hears in one message that the food is despawned and that the hand let it go, and may not pose the body until the
        /// food is destroyed: the hand then held its grip on nothing (#2139). A host poses in between, so this destroys the food first.
        /// </summary>
        [UnityTest]
        public IEnumerator FoodDestroyedBeforeTheBodyIsPosedAgain_LeavesNoHold()
        {
            HumanoidHoldPoses holds = Body.GetComponent<HumanoidHoldPoses>();
            Item food = HoldFood(Items.DonkPocket).GetComponent<Item>();
            yield return WaitFor(() => holds.Playing(Hand.Side) != HoldStyle.None, "the hand holds the food");
            InstanceFinder.ServerManager.Despawn(food.gameObject);
            yield return WaitFor(() => food == null, "the food is destroyed");
            typeof(AttachedContainer).GetMethod("ServerForgetDeleted", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(Hand.Container, new object[] { food });
            Assert.IsTrue(Hand.Container.Empty, "and the hand lets it go");
            yield return WaitFor(() => holds.Playing(Hand.Side) == HoldStyle.None, "the empty hand lets go of its hold");
        }

        /// <summary>Calls the owner's command as its click does, so it goes through FishNet's reader on the server.</summary>
        private static void Send(Component on, string command, params object[] arguments) =>
            on.GetType().GetMethod(command, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(on, arguments);

        [UnityTest]
        public IEnumerator Drinking_IsHeard()
        {
            EmptyHands(Body);
            Item can = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.SodaCanCola, Body.transform.position, Quaternion.identity);
            SubstanceContainer vessel = can.GetComponent<SubstanceContainer>();
            yield return null;
            vessel.ServerOpen();
            Silence();
            Assert.Greater(Body.GetComponentInChildren<IIngestor>().ServerIngestFrom(vessel, 25f), 0f);
            yield return WaitFor(() => Heard("Drink"), "a gulp is heard");
            can.Delete();
        }

        private int CrumbsOnTheFloor()
        {
            ParticleSystem emitter = Body.transform.Find("Crumbs").GetComponent<ParticleSystem>();
            ParticleSystem.Particle[] crumbs = new ParticleSystem.Particle[emitter.main.maxParticles];
            return crumbs.Take(emitter.GetParticles(crumbs))
                .Count(crumb => Mathf.Abs(crumb.position.y - Body.transform.position.y) < 0.05f && crumb.velocity.magnitude < 0.5f);
        }

        // A pooled source keeps its clip after it has played.
        private static bool Heard(string clip) =>
            Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(source => source.clip != null && source.clip.name.StartsWith(clip));

        private static void Silence()
        {
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(source => source.clip != null && (source.clip.name.StartsWith("Eat") || source.clip.name.StartsWith("Drink"))))
            {
                source.clip = null;
            }
        }

        private EdibleItemExtension HoldFood(string itemId)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Hand.Container.AddItem(item), $"{itemId} goes in the hand");
            return item.GetComponent<EdibleItemExtension>();
        }

        private IEnumerator Eat(EdibleItemExtension food)
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = controller.RunInteractionForTesting(food.gameObject, food.transform.position, nameof(EatInteraction), IntentType.Help);
                if (refusal == null)
                {
                    yield return null;
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
