using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the banana peel slip (cleaning.md §3): a body moving onto a peel on the floor goes down feet first and gets
    // back up, and the same peel in a hand slips nobody · Not cheaper because: the slip reads the server's step velocity,
    // which only real movement input on a live host produces, and the launch acts on the ragdoll's physics bones
    [Category(TestCategories.Scenarios)]
    public class SlipScenarios : ScenarioFixture
    {
        /// <summary>BananaPeel.prefab.</summary>
        private const string BananaPeel = "5f42939a572362841b8336638c4e3484";

        /// <summary>The room's open floor, as in ThrowScenarios.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator MovingOntoABananaPeel_SlipsTheBody_AndAHeldPeelDoesNot()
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

                // A held peel: walking with it in hand slips nobody.
                Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
                Vector3 start = Body.transform.position;
                peel = SubSystems.Get<ItemSubSystem>().SpawnItem(BananaPeel, start, Quaternion.identity);
                Assert.IsNotNull(peel.GetComponent<Slippery>(), "The peel is slippery");
                Hand hand = Body.GetComponent<Hands>().SelectedHand;
                Assert.IsTrue(hand.Container.AddItem(peel), "The peel goes in the active hand");
                yield return Press(keyboard, Key.W, 0.6f);
                Assert.IsFalse(ragdoll.IsKnockedDown, "A peel in the hand slips nobody");
                yield return Hold(0.5f);

                // A peel on the floor ahead.
                EmptyHands(Body);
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
