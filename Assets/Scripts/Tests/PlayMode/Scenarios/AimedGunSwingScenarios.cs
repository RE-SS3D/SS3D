using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the server refuses a swing sent with a gun aimed (Ranged), so it does no damage, and the same swing with the gun lowered (Melee) lands · Not cheaper because: the refusal is in the server's swing RPC, read against the synced stance and the server's own hands, and the hit lands on a spawned body after the windup
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class AimedGunSwingScenarios : ScenarioFixture
    {
        private const string M4 = "b25f51097d8c9b35ba76f8697fefa2ca";
        private const string Toolbox = "264ea51d92067c14ebc6633999afac78";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>Longer than an improvised weapon's windup, so a swing the server took has landed.</summary>
        private const float SwingSeconds = 1.2f;

        // The fixture removes it again, and puts the focus settings back.
        private Mouse _mouse;

        [UnityTest]
        public IEnumerator ASwingWithTheGunAimed_IsRefused_AndTheSameSwingLowered_Lands()
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(right);
            Item gun = SubSystems.Get<ItemSubSystem>().SpawnItem(M4, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(right.Container.AddItem(gun), "the rifle goes in the hand");

            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }

            Vector3 ahead = Body.transform.position + (Body.transform.forward * 0.9f);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(ahead, Quaternion.LookRotation(-Body.transform.forward));
            HumanHealthController health = dummy.GetComponentInChildren<HumanHealthController>();
            // The intent's echo re-applies the unaimed stance, so the aim below waits for it to land.
            yield return Hold(0.5f);

            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _mouse = InputSystem.AddDevice<Mouse>("AimedGunSwingScenarioMouse");
            Func<Vector3> chest = () => dummy.transform.position + (Vector3.up * 1.2f);
            yield return SetStance(HumanoidCombatMode.Ranged);
            yield return Swing(chest);
            Assert.AreEqual(0f, Brute(health), "a swing sent with the gun aimed is refused and does nothing");

            yield return SetStance(HumanoidCombatMode.Melee);
            yield return Swing(chest);
            Assert.Greater(Brute(health), 0f, "the same swing with the gun lowered lands, so the test can see one");

            controller.RequestToggleIntent();
            EmptyHands(Body);
        }

        // Guards: a hit leaving a toolbox where it was, as it rests kinematic and only a shove used to set it loose (MeleeItemHit, ItemShove.ServerKnock) · Not cheaper because: the launch is the server's on a spawned item, and the hit finds it along the swinger's synced aim
        [UnityTest]
        public IEnumerator ASwingAtAToolbox_KnocksItAway()
        {
            EmptyHands(Body);
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }

            // At chest height, where it stays until something sets it loose.
            Vector3 ahead = Body.transform.forward;
            Vector3 place = Body.transform.position + (ahead * 0.55f) + Vector3.up;
            Item toolbox = SubSystems.Get<ItemSubSystem>().SpawnItem(Toolbox, place, Quaternion.LookRotation(ahead));
            yield return Hold(0.5f);
            Assert.Less(Vector3.Distance(place, toolbox.transform.position), 0.05f, "the toolbox rests kinematic, where it was put");

            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _mouse = InputSystem.AddDevice<Mouse>("AimedGunSwingScenarioMouse");
            // Its pivot is 11 cm short of its colliders, so a cursor there passes under the box.
            Vector3 middle = Middle(toolbox);
            yield return Swing(() => middle);
            Assert.Greater(Vector3.Dot(toolbox.transform.position - place, ahead), 0.2f, "the punch knocks it away from the puncher");

            ItemLifecycle.ServerDelete(toolbox);
            controller.RequestToggleIntent();
        }

        private IEnumerator SetStance(HumanoidCombatMode stance)
        {
            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            body.CmdSetCombatMode(stance);
            yield return WaitFor(() => body.CombatMode == stance, stance.ToString(), 2f);
        }

        /// <summary>
        /// The server's swing RPC with the cursor on <paramref name="target"/>, until the swing has landed: the owner's client keeps
        /// sending where its cursor aims while the swing runs, and the hit resolves along that.
        /// </summary>
        private IEnumerator Swing(Func<Vector3> target)
        {
            Camera camera = Camera.main;
            Assert.IsNotNull(camera, "The host has a player camera");
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            PointAt(camera, target());
            typeof(CombatInteractionNetwork).GetMethod("CmdRunMeleeSwing", Private).Invoke(combat, new object[] { SelfHit.None });
            for (float start = Time.time; Time.time - start < SwingSeconds;)
            {
                PointAt(camera, target());
                yield return null;
            }
        }

        private void PointAt(Camera camera, Vector3 target)
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = camera.WorldToScreenPoint(target) });
            InputSystem.Update();
            _mouse.MakeCurrent();
        }

        /// <summary>The middle of the item's enabled colliders; a disabled one's bounds are empty, at the origin.</summary>
        private static Vector3 Middle(Item item)
        {
            Collider[] solid = Array.FindAll(item.GetComponentsInChildren<Collider>(), collider => collider.enabled);
            Bounds bounds = solid[0].bounds;
            foreach (Collider collider in solid)
            {
                bounds.Encapsulate(collider.bounds);
            }

            return bounds.center;
        }

        private static float Brute(HumanHealthController health)
        {
            float total = 0f;
            foreach (BodyZone zone in Enum.GetValues(typeof(BodyZone)))
            {
                total += health.GetZoneBruteFraction(zone);
            }

            return total;
        }
    }
}
