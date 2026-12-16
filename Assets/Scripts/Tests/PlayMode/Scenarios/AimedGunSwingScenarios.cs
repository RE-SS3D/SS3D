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
            yield return SetStance(HumanoidCombatMode.Ranged);
            yield return Swing(dummy);
            Assert.AreEqual(0f, Brute(health), "a swing sent with the gun aimed is refused and does nothing");

            yield return SetStance(HumanoidCombatMode.Melee);
            yield return Swing(dummy);
            Assert.Greater(Brute(health), 0f, "the same swing with the gun lowered lands, so the test can see one");

            controller.RequestToggleIntent();
            EmptyHands(Body);
        }

        private IEnumerator SetStance(HumanoidCombatMode stance)
        {
            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            body.CmdSetCombatMode(stance);
            yield return WaitFor(() => body.CombatMode == stance, stance.ToString(), 2f);
        }

        /// <summary>
        /// The server's swing RPC with the cursor on the dummy's chest, until the swing has landed: the owner's client keeps
        /// sending where its cursor aims while the swing runs, and the hit resolves along that.
        /// </summary>
        private IEnumerator Swing(Entity dummy)
        {
            Camera camera = Camera.main;
            Assert.IsNotNull(camera, "The host has a player camera");
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            PointAt(camera, dummy);
            typeof(CombatInteractionNetwork).GetMethod("CmdRunMeleeSwing", Private).Invoke(combat, null);
            for (float start = Time.time; Time.time - start < SwingSeconds;)
            {
                PointAt(camera, dummy);
                yield return null;
            }
        }

        private void PointAt(Camera camera, Entity dummy)
        {
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = camera.WorldToScreenPoint(dummy.transform.position + (Vector3.up * 1.2f)) });
            InputSystem.Update();
            _mouse.MakeCurrent();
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
