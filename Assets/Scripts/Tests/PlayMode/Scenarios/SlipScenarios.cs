using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the banana peel slip (cleaning.md §3): a body moving onto a peel on the floor goes down feet first and gets
    // back up, a stored peel lying on the floor in the path slips nobody, and galoshes hold on a peel and on cleaner foam
    // but not on lube · Not cheaper because: the slip reads the
    // server's step velocity, which only real movement input on a live host produces, and the launch acts on the ragdoll's
    // physics bones
    [Category(TestCategories.Scenarios)]
    public class SlipScenarios : ScenarioFixture
    {
        /// <summary>BananaPeel.prefab.</summary>
        private const string BananaPeel = "5f42939a572362841b8336638c4e3484";

        /// <summary>ShoeGaloshes.prefab.</summary>
        private const string Galoshes = "fe6ca9a708a379d4ebfbd117f2a40468";

        /// <summary>Backpack.prefab.</summary>
        private const string Backpack = "ddaa28fac1956b2428aff1dac1d89707";

        /// <summary>The room's open floor, as in ThrowScenarios.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator MovingOntoABananaPeel_SlipsTheBody_AndAStoredPeelDoesNot()
        {
            EmptyHands(Body);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanoidLivingController living = Body.GetComponent<HumanoidLivingController>();
            Assert.IsNotNull(ragdoll, "The host's body has a ragdoll");
            Assert.IsNotNull(living, "The host's body walks");

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("SlipScenarioKeyboard");
            Item peel = null;
            Item bag = null;
            try
            {
                // Which way W walks from here (camera relative), so the peel can go in the path.
                Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
                Vector3 path = Vector3.zero;
                yield return Press(keyboard, Key.W, 0.5f, () =>
                {
                    Vector3 step = living.StepVelocity;
                    step.y = 0f;
                    if (step.sqrMagnitude > path.sqrMagnitude) path = step;
                });
                Assert.Greater(path.magnitude, 0.6f, "Holding W walks the body");
                path.Normalize();
                yield return Hold(0.5f);

                // A stored peel at floor height in the path slips nobody. A held peel can't test this: it hangs at the
                // hand, too high to stand on anyway. A container that leaves items where they lay does put one on the
                // floor; the peel goes in a bag, then out of the bag's transform onto the floor ahead, still stored.
                Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
                Vector3 start = Body.transform.position;
                bag = SubSystems.Get<ItemSubSystem>().SpawnItem(Backpack, start, Quaternion.identity);
                Hand hand = Body.GetComponent<Hands>().SelectedHand;
                Assert.IsTrue(hand.Container.AddItem(bag), "The bag goes in the active hand");
                peel = SubSystems.Get<ItemSubSystem>().SpawnItem(BananaPeel, start, Quaternion.identity);
                Assert.IsNotNull(peel.GetComponent<Slippery>(), "The peel is slippery");
                Assert.IsTrue(bag.GetComponentInChildren<AttachedContainer>().AddItem(peel), "The peel goes in the bag");
                yield return Hold(0.3f);
                peel.transform.SetParent(null, true);
                peel.transform.position = start + (path * 0.7f) + (Vector3.up * 0.05f);
                Vector3 stored = peel.transform.position;
                Assert.IsNotNull(peel.Container, "The peel is still stored");
                bool crossed = false;
                yield return Press(keyboard, Key.W, 1.2f, () =>
                {
                    crossed |= Slippery.IsOver(Body.transform.position, stored, 0.2f);
                });
                Assert.IsTrue(crossed, "The body walked over the stored peel");
                Assert.IsFalse(ragdoll.IsKnockedDown, "A peel in a container slips nobody, even lying on the floor");
                yield return Hold(0.5f);
                peel.Delete();
                peel = null;

                // A peel on the floor ahead.
                EmptyHands(Body);
                bag = null;
                Teleport(Body, start);
                peel = SubSystems.Get<ItemSubSystem>().SpawnItem(BananaPeel, start + (path * 1.2f) + (Vector3.up * 0.15f),
                    Quaternion.identity);
                yield return Hold(0.8f);
                Vector3 laid = peel.transform.position;
                Assert.Less(laid.y - start.y, 0.3f, "The peel lies on the floor");

                float highestFeet = float.NegativeInfinity;
                Transform foot = FindBone(Body.transform, "lower_leg");
                yield return Press(keyboard, Key.W, 2f, () =>
                {
                    if (ragdoll.IsKnockedDown && foot != null) highestFeet = Mathf.Max(highestFeet, foot.position.y - start.y);
                }, () => ragdoll.IsKnockedDown);
                Assert.IsTrue(ragdoll.IsKnockedDown, "Walking onto the peel slips the body");
                // The test room is small: the skid's speed says more than how far it got before a wall.
                Rigidbody peelBody = peel.GetComponent<Rigidbody>();
                float skid = 0f;
                yield return Hold(0.6f, () =>
                {
                    if (foot != null) highestFeet = Mathf.Max(highestFeet, foot.position.y - start.y);
                    Vector3 flat = peelBody.linearVelocity;
                    flat.y = 0f;
                    skid = Mathf.Max(skid, flat.magnitude);
                });
                Assert.Greater(skid, 2.5f, "The peel shoots out from under the foot");
                if (foot != null)
                {
                    // Standing, the knees sit about 0.5 m up; a topple lowers them.
                    Assert.Greater(highestFeet, 0.8f, "The feet fly up: a slip, not a topple");
                }

                Assert.IsNull(peel.Container, "The peel stays on the floor to slip the next one");
                yield return WaitFor(() => !ragdoll.IsKnockedDown && !ragdoll.IsGettingUp, "the body gets back up", 10f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                if (peel != null) peel.Delete();
                if (bag != null) bag.Delete();
            }
        }

        [UnityTest]
        public IEnumerator Galoshes_HoldOnAPeelAndFoam_ButNotOnLube()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanoidLivingController living = Body.GetComponent<HumanoidLivingController>();
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            AttachedContainer feet = Body.GetComponent<HumanInventory>().Containers.Single(worn => worn.ContainerType == ContainerType.ShoeLeft);
            foreach (Item worn in feet.Items.ToArray()) worn.Delete();
            yield return Hold(0.2f);
            Item galoshes = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Galoshes, feet);
            Assert.IsNotNull(galoshes, "The galoshes go on");

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("SlipScenarioKeyboard");
            Item peel = null;
            try
            {
                Vector3 start = new(Stand.x, Body.transform.position.y, Stand.z);
                Teleport(Body, start);
                Vector3 path = Vector3.zero;
                yield return Press(keyboard, Key.W, 0.5f, () =>
                {
                    Vector3 step = living.StepVelocity;
                    step.y = 0f;
                    if (step.sqrMagnitude > path.sqrMagnitude) path = step;
                });
                path.Normalize();
                Vector3 ahead = start + (path * 1.2f);

                // A peel is squished, not slipped on.
                Teleport(Body, start);
                peel = SubSystems.Get<ItemSubSystem>().SpawnItem(BananaPeel, ahead + (Vector3.up * 0.15f), Quaternion.identity);
                yield return Hold(0.8f);
                bool crossed = false;
                yield return Press(keyboard, Key.W, 1.5f, () => crossed |= Slippery.IsOver(Body.transform.position, peel.transform.position, 0.25f),
                    () => ragdoll.IsKnockedDown);
                Assert.IsTrue(crossed, "The body stepped on the peel");
                Assert.IsFalse(ragdoll.IsKnockedDown, "Galoshes hold on a peel");
                peel.Delete();
                peel = null;

                // Cleaner foam.
                Teleport(Body, start);
                Assert.IsTrue(CleanerFoam.ServerBurst(ahead, out _, out _, out Vector2Int[] foamed, out byte[] steps, out _), "Foam spreads");
                Vector3 last = new(foamed[^1].x, ahead.y, foamed[^1].y);
                yield return Hold(1f);
                crossed = false;
                yield return Press(keyboard, Key.W, 1.5f, () => crossed |= CleanerFoam.Covers(Body.transform.position), () => ragdoll.IsKnockedDown);
                Assert.IsTrue(crossed, "The body walked in the foam");
                Assert.IsFalse(ragdoll.IsKnockedDown, "Galoshes hold on cleaner foam");
                Teleport(Body, start);
                yield return WaitFor(() => !CleanerFoam.Covers(ahead) && !CleanerFoam.Covers(start), "the foam is gone", CleanerFoamRules.LifeSeconds + 5f);
                Assert.Greater(steps[^1], 2, "It ran further than that");
                Assert.IsTrue(CleanerFoam.Covers(last), "It goes from the middle outward");
                yield return WaitFor(() => !CleanerFoam.Covers(last), "the last of the foam is gone", (steps[^1] * CleanerFoamRules.SecondsPerTile) + 2f);

                // Lube sends them flying all the same.
                Assert.IsTrue(liquids.Moves.Pour(ahead, MatterSite.External(MatterAccount.Admin),
                    SubstancesSubSystem.IndexOf("lube"), 1f), "The lube lands");
                yield return Hold(0.5f);
                yield return Press(keyboard, Key.W, 2f, null, () => ragdoll.IsKnockedDown);
                Assert.IsTrue(ragdoll.IsKnockedDown, "Galoshes slip on lube");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                if (peel != null) peel.Delete();
            }
        }

        /// <summary>Holds <paramref name="key"/> for <paramref name="seconds"/>, or until <paramref name="until"/>.</summary>
        private static IEnumerator Press(Keyboard keyboard, Key key, float seconds, System.Action each = null,
            System.Func<bool> until = null)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            InputSystem.Update();
            keyboard.MakeCurrent();
            for (float held = 0f; held < seconds; held += Time.deltaTime)
            {
                each?.Invoke();
                if (until != null && until())
                {
                    break;
                }

                yield return null;
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }

        private static IEnumerator Hold(float seconds, System.Action each)
        {
            for (float held = 0f; held < seconds; held += Time.deltaTime)
            {
                each();
                yield return null;
            }
        }

        private static Transform FindBone(Transform root, string part)
        {
            foreach (Transform bone in root.GetComponentsInChildren<Transform>())
            {
                if (bone.name.ToLowerInvariant().Contains(part) && bone.GetComponent<Rigidbody>() != null)
                {
                    return bone;
                }
            }

            return null;
        }
    }
}
