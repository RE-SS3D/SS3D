using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the procedural body in the game (procedural humanoid animation, Phase 5 group 2): the replicated toggle puts it over
    // the live Animator and takes it off again, it draws a standing and walking body with its feet on the floor, it steps aside for
    // a state it does not cover yet (a knockdown and the get-up) and takes the body back after, and it draws a body the host does
    // not own · Not cheaper because: the toggle is a SyncVar, the procedural body runs over a networked body's live Animator, and
    // coverage reads that Animator's states
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class ProceduralBodyScenarios : ScenarioFixture
    {
        private struct Heights
        {
            public float Hips;
            public float Head;
            public float LeftFoot;
            public float RightFoot;
        }

        // Read after `yield return null`, before the Animator runs: the bones still hold the pose the last frame drew.
        // Batch mode never reaches WaitForEndOfFrame, so a scenario that waits for it hangs there.
        private static Heights Measure(Animator animator)
        {
            float root = animator.transform.position.y;
            return new Heights
            {
                Hips = animator.GetBoneTransform(HumanBodyBones.Hips).position.y - root,
                Head = animator.GetBoneTransform(HumanBodyBones.Head).position.y - root,
                LeftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y - root,
                RightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y - root,
            };
        }

        /// <summary>Takes the procedural body off (it is on by default), so what is measured next is the Animator's.</summary>
        private IEnumerator TurnOff(HumanoidBodyStateMachine state)
        {
            state.ServerSetProceduralBody(false);
            yield return WaitFor(() => state.GetComponent<ProceduralGameBody>() == null && state.GetComponent<ProceduralHumanoidAnimator>() == null,
                "the procedural body comes off");
        }

        private IEnumerator TurnOn(HumanoidBodyStateMachine state, System.Action<ProceduralGameBody> found)
        {
            state.ServerSetProceduralBody(true);
            ProceduralGameBody body = null;
            yield return WaitFor(() => (body = state.GetComponent<ProceduralGameBody>()) != null && body.Procedural != null, "the procedural body attaches");
            PosedFrames posed = new(body);
            yield return WaitFor(() => body.HidesAnimatorPose && posed.Count >= PosedFrames.Drawn, "the procedural body draws the standing body", 1f);
            found(body);
        }

        [UnityTest]
        public IEnumerator ProceduralBody_DrawsTheStandingBody_AndHandsBackToTheAnimator()
        {
            Animator animator = Body.GetComponent<Animator>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            yield return TurnOff(state);
            yield return Hold(0.5f);
            yield return null;
            Heights byAnimator = Measure(animator);

            ProceduralGameBody body = null;
            yield return TurnOn(state, found => body = found);
            Assert.IsTrue(animator.enabled, "The Animator keeps evaluating underneath (decision 48)");
            Assert.IsTrue(state.ProceduralBody, "The toggle is on");
            yield return Hold(0.5f);
            yield return null;
            Heights byProcedural = Measure(animator);
            Debug.Log($"[ProceduralBodyScenarios] standing, Animator/procedural, m over the root: hips {byAnimator.Hips:F3}/{byProcedural.Hips:F3}, "
                + $"head {byAnimator.Head:F3}/{byProcedural.Head:F3}, left foot {byAnimator.LeftFoot:F3}/{byProcedural.LeftFoot:F3}, "
                + $"right foot {byAnimator.RightFoot:F3}/{byProcedural.RightFoot:F3}");
            Assert.That(byProcedural.Hips, Is.EqualTo(byAnimator.Hips).Within(0.1f), "The procedural hips stand at the Animator's height");
            Assert.That(byProcedural.Head, Is.EqualTo(byAnimator.Head).Within(0.1f), "The procedural head stands at the Animator's height");
            Assert.That(byProcedural.LeftFoot, Is.EqualTo(byAnimator.LeftFoot).Within(0.05f), "The left foot stands on the floor");
            Assert.That(byProcedural.RightFoot, Is.EqualTo(byAnimator.RightFoot).Within(0.05f), "The right foot stands on the floor");

            yield return TurnOff(state);
            Assert.IsTrue(animator.enabled, "The Animator draws the body again");
        }

        /// <summary>How far an ankle is over the floor under it (what the procedural feet stand on).</summary>
        private static float OverFloor(Transform foot)
        {
            return Physics.Raycast(foot.position + (Vector3.up * 0.6f), Vector3.down, out RaycastHit hit, 2f, ProceduralGameBody.GroundMask, QueryTriggerInteraction.Ignore)
                ? foot.position.y - hit.point.y
                : float.PositiveInfinity;
        }

        [UnityTest]
        public IEnumerator ProceduralBody_Walks_WithAFootOnTheFloor()
        {
            Animator animator = Body.GetComponent<Animator>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            yield return TurnOn(state, _ => { });
            ProceduralGameBody body = Body.GetComponent<ProceduralGameBody>();
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightFoot);

            // The editor running this is rarely the focused window, and unfocused it drops device input.
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Vector3 start = Body.transform.position;
            int frames = 0;
            int grounded = 0;
            int covered = 0;
            PosedFrames posed = new(body);
            float travelled = 0f;
            try
            {
                // Out and back (the room's walls), measured in each leg's steady middle: the gait's start and its turnaround
                // are Phase 1's.
                float elapsed = 0f;
                Vector3 last = start;
                while (elapsed < 3.2f)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(elapsed < 1.6f ? Key.W : Key.S));
                    int posedBefore = posed.Count;
                    yield return null;
                    elapsed += Time.deltaTime;
                    travelled += Vector3.Distance(Body.transform.position, last);
                    last = Body.transform.position;
                    float leg = Mathf.Repeat(elapsed, 1.6f);
                    if (leg < 0.6f)
                    {
                        continue;
                    }

                    frames++;
                    grounded += Mathf.Min(OverFloor(left), OverFloor(right)) < 0.11f ? 1 : 0;
                    covered += body.HidesAnimatorPose && posed.Count > posedBefore ? 1 : 0;
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }

            Debug.Log($"[ProceduralBodyScenarios] walking: {travelled:F2} m, a foot down {grounded}/{frames} frames, covered {covered}/{frames}");
            Assert.That(travelled, Is.GreaterThan(1.5f), "The body walked");
            Assert.That(covered, Is.EqualTo(frames), "The procedural body drew every walking frame");
            Assert.That(grounded, Is.GreaterThanOrEqualTo(frames * 95 / 100), "A foot stays on the floor while walking");
        }

        [UnityTest]
        public IEnumerator ProceduralBody_DrawsAKnockdown_AndTheGetUpFromIt()
        {
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ProceduralGameBody body = null;
            yield return TurnOn(state, found => body = found);

            ragdoll.ServerKnockdown(1f);
            yield return WaitFor(() => body.Procedural.FloorPhase == ProceduralFloorPhase.Ragdolled, "the procedural body shows the ragdoll", 0.5f);
            Assert.IsTrue(body.HidesAnimatorPose, "The ragdoll is the procedural body's (it shows the bones as the ragdoll leaves them)");
            yield return WaitFor(() => !ragdoll.IsKnockedDown, "the body recovers", 4f);
            yield return WaitFor(() => body.Procedural.FloorPhase == ProceduralFloorPhase.GettingUp, "the procedural body plays the get-up", 1f);
            yield return WaitFor(() => !ragdoll.IsGettingUp, "the game hands control back", 4f);
            yield return WaitFor(() => body.Procedural.FloorPhase == ProceduralFloorPhase.None && body.HidesAnimatorPose, "the procedural body stands", 2f);
        }

        private const string Taser = "b35a2498ed516c0ad8a703bd70069a85";
        private const string M4 = "b25f51097d8c9b35ba76f8697fefa2ca";
        /// <summary>How far off the game's aim point the muzzle may point at a spot 1.2 m ahead, degrees.</summary>
        private const float MaxMuzzleError = 8f;

        [UnityTest]
        public IEnumerator ProceduralBody_HoldsAGunInHarm_AndAimsItWhereTheGameAims([Values(HandSide.Right, HandSide.Left)] HandSide side,
            [Values(1.3f, 0.15f)] float spotHeight)
        {
            Hands hands = Body.GetComponent<Hands>();
            Hand gunHand = TwoHandedWeaponRules.FindHand(hands, side);
            hands.ServerSelectHand(gunHand);
            Item taser = SubSystems.Get<ItemSubSystem>().SpawnItem(Taser, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(gunHand.Container.AddItem(taser), "The taser goes in the hand");
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            state.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return WaitFor(() => state.Snapshot.PistolHold, "Harm with a taser holds it as a pistol");
            // The owner aims where the mouse points: put it on a spot just ahead at chest height (inside the room), every frame.
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            Vector3 spot = Body.transform.position + (Body.transform.forward * 1.2f) + (Vector3.up * spotHeight);
            bool aiming = true;
            IEnumerator AimMouse()
            {
                while (aiming)
                {
                    Camera camera = Camera.main;
                    if (camera != null)
                    {
                        InputSystem.QueueStateEvent(mouse, new MouseState { position = camera.WorldToScreenPoint(spot) });
                    }

                    yield return null;
                }
            }

            Body.StartCoroutine(AimMouse());
            ProceduralGameBody body = null;
            yield return TurnOn(state, found => body = found);
            yield return Hold(1.3f);
            yield return null;

            Animator animator = Body.GetComponent<Animator>();
            HumanoidIkController ik = Body.GetComponent<HumanoidIkController>();
            Assert.IsTrue(ik.TryGetCombatAimPoint(out Vector3 aim), "The game aims somewhere in Harm");
            taser.GetComponent<RangedWeaponItemExtension>().GetMuzzleWorldPose(out Vector3 muzzle, out Vector3 forward);
            float aimError = Vector3.Angle(forward, aim - muzzle);
            float gripGap = Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.LeftHand).position, animator.GetBoneTransform(HumanBodyBones.RightHand).position);
            Debug.Log($"[ProceduralBodyScenarios] {side} hand pistol: muzzle {aimError:F1}° off the game's aim point (procedural's own {body.Procedural.AimErrorDegrees:F1}), aim point {Body.transform.InverseTransformPoint(aim)}, hands {gripGap:F3} m apart, covered {body.HidesAnimatorPose}");
            Assert.IsTrue(body.HidesAnimatorPose, "The procedural body draws the pistol stance");
            // An absolute bar: the Animator it replaces measured about 11° off here.
            Assert.Less(aimError, MaxMuzzleError, "The procedural body points the gun at the game's aim point");
            aiming = false;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            Assert.Greater(gripGap, 0.25f, "A pistol is held with one hand: the free other hand is not on the grip");
            EmptyHands(Body);
        }

        /// <summary>
        /// The saved M4 is held from the chest with both hands on it: in Harm it sits at its place there with the hands on its grips.
        /// A reload takes the hands off the grips, and the rifle goes with the holding hand instead of staying in the air where it was
        /// placed. (In one hand a rifle is aimed from the hip, hanging from the hand, and has no reload clip.)
        /// </summary>
        [UnityTest]
        public IEnumerator ProceduralBody_KeepsAChestHeldRifleInTheHand_ThroughAReload()
        {
            Hands hands = Body.GetComponent<Hands>();
            Hand gunHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(gunHand);
            Item rifle = SubSystems.Get<ItemSubSystem>().SpawnItem(M4, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(gunHand.Container.AddItem(rifle), "The M4 goes in the hand");
            Assert.IsTrue(hands.ServerSetTwoHandGrip(true), "The other hand goes on the M4");
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            state.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return WaitFor(() => !state.Snapshot.OffHandBusy && !state.Snapshot.OneHandedAim, "the snapshot carries both hands on the rifle");
            ProceduralGameBody body = null;
            yield return TurnOn(state, found => body = found);
            yield return Hold(1.3f);

            Transform hand = Body.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.RightHand);
            Assert.IsTrue(body.HidesAnimatorPose, "The procedural body draws the rifle stance");
            float aimed = Vector3.Distance(hand.position, rifle.transform.position);
            Body.GetComponent<HumanoidCombatController>().RequestAttack(AnimationTriggerId.Reload);
            float taken = 0f;
            float worst = 0f;
            float start = Time.time;
            while (Time.time - start < 2.5f)
            {
                yield return null;
                taken = Mathf.Max(taken, body.Procedural.ArmTaken(false));
                worst = Mathf.Max(worst, Mathf.Abs(Vector3.Distance(hand.position, rifle.transform.position) - aimed));
            }

            Debug.Log($"[ProceduralBodyScenarios] M4 reload: hand to rifle {aimed:F3} m aimed, at most {worst:F3} m off that, arm taken {taken:F2}");
            Assert.Greater(taken, 0.5f, "The reload takes the gun arm");
            Assert.Less(worst, 0.1f, "The rifle stays in the hand while the reload has the hand off its grip");
            EmptyHands(Body);
        }

        [UnityTest]
        public IEnumerator ProceduralBody_DrawsABodyTheHostDoesNotOwn()
        {
            yield return Console.Expect("spawndummy", "Combat dummy spawned");
            yield return Hold(0.5f);
            yield return Console.Expect("procedural nearest on", "drawn by the procedural body");
            HumanoidBodyStateMachine dummy = null;
            foreach (HumanoidBodyStateMachine candidate in Object.FindObjectsByType<HumanoidBodyStateMachine>(FindObjectsSortMode.None))
            {
                if (candidate.gameObject != Body.gameObject && candidate.ProceduralBody)
                {
                    dummy = candidate;
                }
            }

            Assert.IsNotNull(dummy, "The dummy's procedural body is on");
            Assert.IsFalse(dummy.IsOwner, "The host does not own the dummy");
            ProceduralGameBody body = null;
            yield return WaitFor(() => (body = dummy.GetComponent<ProceduralGameBody>()) != null && body.HidesAnimatorPose,
                "the dummy's procedural body is on", 2f);
            PosedFrames posed = new(body);
            yield return WaitFor(() => posed.Count >= PosedFrames.Drawn, "the dummy is drawn by the procedural body", 2f);
            yield return null;
            Heights heights = Measure(dummy.GetComponent<Animator>());
            Assert.That(Mathf.Min(heights.LeftFoot, heights.RightFoot), Is.LessThan(0.12f), "The dummy stands on the floor");
            yield return Console.Expect("procedural nearest off", "drawn by the Animator");
        }
    }
}
