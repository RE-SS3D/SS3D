using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Gravity;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// Moving in zero gravity (Documents/archive/plans/drag-and-zero-g.plan.md, M15): a knockdown over open space gets up floating,
    /// wind pushes a floating body but never floors it, a floating body pushes off a structure back onto the deck, a
    /// throw pushes the thrower, and station structures count as reach while lockers, items and bodies don't.
    /// </summary>
    public partial class EnvironmentScenarios
    {
        /// <summary>Open space well away from the test room (AirlockFloorScenarios uses the same spot and clears it).</summary>
        private static readonly Vector3 OpenSpace = new(40f, 0f, 40f);

        private const string WrenchAsset = "772da386eb7b01745913050fee544c32";
        private const string HardsuitAsset = "e5e035169e67c766b8bc119007b84634";
        private const string OxygenTankAsset = "5479411218b869144b7d09d6db6dc58e";

        // Guards: a wind/blast knockdown that runs out over open space gets up into Floating instead of ragdolling forever, and keeps drifting the way the ragdoll did (R2; Ragdoll.MayRecoverFromKnockdown, ZeroGravityRules.WindKnockdownRecovery; the server hands its hips' drift to the step's coast, body network state P5.3) · Not cheaper because: needs the server's knockdown timer, the server's ragdoll and the living controller's float entry on one live body
        [UnityTest]
        public IEnumerator KnockdownOverOpenSpace_GetsUpFloating()
        {
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            yield return FloatAt(OpenSpace);

            ragdoll.ServerApplyBlast(Vector3.right * 0.5f, knockdown: true);
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Collapsed, "the blast floors the floating body");
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion,
                "the knockdown runs out over open space and the body gets up", 10f);
            yield return WaitFor(() => !ragdoll.IsGettingUp && state.Snapshot.IsFloating, "it floats upright", 6f);
            Assert.AreEqual(HumanoidSupportState.Unsupported, HumanoidSpaceSupport.GetSupportAt(Body.transform.position),
                "It is still over open space");
            // The get-up hands the drift to the server's next step.
            yield return WaitFor(() => controller.CoastVelocity.x > 0.1f, "it keeps the ragdoll's drift, along the blast", 1f);
        }

        // Guards: a floating body knocked down stays at the height it floated at: the bob lets go of the hips at once, as physics keeps whatever is added to them after each step (it rose 0.64 m, 2026-12-23; FloatBob, BoneSet.Release) · Not cheaper because: the lift piles up only between live physics steps on the server's ragdoll
        [UnityTest]
        public IEnumerator FloatingBody_KnockedDown_IsNotLiftedByItsBob()
        {
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            GravitySubSystem gravity = SubSystems.Get<GravitySubSystem>();
            Assert.IsNotNull(Body.GetComponent<FloatBob>(), "The body has its bob");
            try
            {
                gravity.ServerSetGravity(false);
                yield return WaitFor(() => state.Snapshot.IsFloating, "the body floats off the deck");
                yield return Hold(1f);

                float floating = Hips();
                float highest = floating;
                Body.GetComponent<Ragdoll>().ServerKnockdown(3f);
                for (float elapsed = 0f; elapsed < 1f; elapsed += Time.deltaTime)
                {
                    yield return null;
                    highest = Mathf.Max(highest, Hips());
                }

                Assert.That(highest - floating, Is.LessThan(0.1f), "Its hips rose as it was knocked down");
            }
            finally
            {
                gravity.ServerSetGravity(true);
            }
        }

        // Guards: while Floating, wind adds to the coast and never knocks down (R3; Ragdoll.ServerApplyWind → ServerWindTarget, the movement step's BodyPushStep.Float) · Not cheaper because: the wind reaches the body's coast through the server's predicted movement step
        [UnityTest]
        public IEnumerator FloatingBody_WindPushesItAlong_NeverFloorsIt()
        {
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            yield return FloatAt(OpenSpace);

            Vector3 start = Body.transform.position;
            bool floored = false;
            float nextGust = 0f;
            for (float elapsed = 0f; elapsed < 1f; elapsed += Time.deltaTime)
            {
                if (elapsed >= nextGust)
                {
                    ragdoll.ServerApplyWind(Vector3.right * 30f);
                    nextGust += SS3D.Systems.Atmospherics.AtmosConstants.TickInterval;
                }

                floored |= ragdoll.IsKnockedDown;
                yield return null;
            }

            Assert.IsFalse(floored, "A violent gust never floors a floating body");
            Assert.That(Body.transform.position.x, Is.GreaterThan(start.x + 0.3f), "The wind carries it along");
            Assert.That(controller.CoastVelocity.x, Is.GreaterThan(0.5f), "It keeps drifting once the gust passes");
        }

        // Guards: a floating body within reach of a structure pushes off with low traction, crosses back onto the deck and stops floating; a drift within reach carries on with no keys held, and keys held against it stop it (R4, Decision 8; no friction in zero-g, owner 2026-12-20; ZeroGravityRules.TractionStep, ZeroGravityReach) · Not cheaper because: only real key input through the living controller's float branch and the tile colliders show it
        [UnityTest]
        public IEnumerator FloatingBody_PushesOffAStructure_BackOntoTheDeck()
        {
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            // W pushes along the camera's forward; put the island that way so the test needs no camera of its own.
            Vector3 forward = CameraForwardOnDeck();
            Vector3 island = OpenSpace;
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                PlaceTile("Plenum", island);
                PlaceTile("TileGrey", island);
                yield return FloatAt(island - forward * 1.3f);
                Assert.IsTrue(ZeroGravityReach.IsStructureInReach(Body.transform.position + Vector3.up),
                    "The island's edge is within reach");

                float elapsed = 0f;
                while (state.Snapshot.IsFloating && elapsed < 6f)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Assert.IsFalse(state.Snapshot.IsFloating, "Pushing off reaches the deck and the body stops floating");
                // Let the walk ease to rest: a body put out over space mid-walk coasts on with it (BodyPushStep.SetFloating).
                yield return Hold(0.5f);

                // Back over open space, coasting slowly enough to stay within reach of the island throughout.
                yield return FloatAt(island - forward * 1.3f);
                controller.ServerAddCoastImpulse(-forward * 0.5f);
                yield return Hold(0.1f);
                Vector3 drift = controller.CoastVelocity;
                Assert.That(Vector3.Dot(drift, -forward), Is.GreaterThan(0.2f), "The body coasts away from the island");
                yield return Hold(0.3f);
                Assert.That((controller.CoastVelocity - drift).magnitude, Is.LessThan(0.02f), "With no keys held nothing slows the drift, reach or not");

                elapsed = 0f;
                while (Vector3.Dot(controller.CoastVelocity, -forward) > 0f && elapsed < 1f)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                Assert.That(Vector3.Dot(controller.CoastVelocity, -forward), Is.LessThanOrEqualTo(0f), "Keys held against the drift, in reach, stop it");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                ClearTile(island, TileLayer.Plenum);
            }
        }

        // Guards: throwing while floating pushes the thrower the other way at the release frame (R6, Decision 20; CombatInteractionNetwork.ServerPushFloatingThrower → ServerAddCoastImpulse) · Not cheaper because: the push rides the live throw's release timing and the server's movement step
        [UnityTest]
        public IEnumerator FloatingThrower_IsPushedTheOtherWay()
        {
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            yield return FloatAt(OpenSpace + new Vector3(20f, 0f, 0f));
            Assert.That(controller.CoastVelocity.magnitude, Is.LessThan(0.05f), "It floats still before the throw");

            Vector3 aim = Body.transform.position + new Vector3(5f, 0f, 0f);
            Assert.IsTrue(Body.GetComponent<CombatInteractionNetwork>().TryThrowAt(aim), "A floating body can throw");
            yield return WaitFor(() => hand.ItemInHand == null, "the wrench leaves the hand", 3f);
            yield return Hold(0.2f);

            float expected = ZeroGravityRules.ThrowDeltaV(ThrowRules.ThrownWeight(wrench));
            Assert.That(controller.CoastVelocity.x, Is.LessThan(-0.5f), "The throw pushes the thrower back");
            Assert.AreEqual(expected, controller.CoastVelocity.magnitude, 0.3f, "By the weight's Δv");
            wrench.Delete();
        }

        // Guards: with the Syndicate suit's jetpack on, a body floating over open space is thrust the way the keys point, building up to its walking pace and no faster, turns to where it goes, hovers (upright, posed procedurally, no floating clip, no walking cycle), glides to a stop when the keys are let go (out of reach, where a drifting body would not), a throw does not push it back, and switched off it floats as any body and the keys do nothing again (armor §3; HumanoidLivingController.ThrustStep, BodyPushStep.Thrust, ZeroGravityRules.JetpackStep and ThrowPushesThrower, LocomotionMode.Hovering)
        [UnityTest]
        public IEnumerator FloatingBody_WithAJetpack_SteersStopsAndThrowsWithoutRecoil()
        {
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            Vector3 forward = CameraForwardOnDeck();
            AttachedContainer suitSlot = Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == ContainerType.ExoSuit);
            foreach (Item worn in suitSlot.Items.ToList())
            {
                worn.Delete();
            }

            Item suit = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(HardsuitAsset, suitSlot);
            AttachedContainer storage = Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == ContainerType.SuitStorage);
            foreach (Item stored in storage.Items.ToList())
            {
                stored.Delete();
            }

            GasTankItemExtension fuel = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(OxygenTankAsset, storage).GetComponent<GasTankItemExtension>();
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return WaitFor(() => gear.JetpackAvailable, "the suit offers its jetpack");
                gear.ServerSetJetpack(true);
                yield return WaitFor(() => gear.JetpackOn, "the jetpack comes on");
                yield return FloatAt(OpenSpace);
                float fuelBefore = fuel.Contents.TotalMoles;
                Vector3 thrustFrom = Body.transform.position;
                Assert.IsTrue(controller.JetpackThrusts, "The owner's step knows the jetpack is on");

                Assert.IsNotNull(Body.GetComponent<JetpackVisuals>(), "The recipe puts the jetpack's flames on the body");
                yield return WaitFor(() => state.Snapshot.IsHovering, "a floating body on a jetpack hovers");
                ProceduralGameBody pose = Body.GetComponent<ProceduralGameBody>();
                float firstQuarter = 0f;
                for (float elapsed = 0f; elapsed < 1f; elapsed += Time.deltaTime)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    if (elapsed < 0.25f)
                    {
                        firstQuarter = controller.CoastVelocity.magnitude;
                    }

                    yield return null;
                }

                Vector3 coast = controller.CoastVelocity;
                float thrusted = Vector3.Distance(Body.transform.position, thrustFrom);
                float burned = fuelBefore - fuel.Contents.TotalMoles;
                Assert.That(burned, Is.InRange(EvaGearController.JetpackMolesPerTile * (Mathf.Floor(thrusted) - 1f), EvaGearController.JetpackMolesPerTile * (Mathf.Floor(thrusted) + 1f)),
                    $"Thrusting burns the suit storage tank, 0.01 mol a tile (flew {thrusted:F2} m, burned {burned:F4} mol)");
                Assert.That(Vector3.Dot(coast.normalized, forward), Is.GreaterThan(0.9f), "The keys thrust the coast the way they point");
                Assert.That(firstQuarter, Is.LessThan(controller.WalkSpeed * 0.6f), "Speed builds up: a quarter second in it is not at walking pace yet");
                Assert.That(coast.magnitude, Is.EqualTo(controller.WalkSpeed).Within(0.05f), "A second of thrust reaches walking pace, and no faster");
                Assert.IsTrue(state.Snapshot.IsFloating && state.Snapshot.IsHovering, "It floats, upright and in control");
                Assert.AreEqual(0f, state.Snapshot.MovementSpeed, "No walking cycle: nothing publishes a walk");
                Assert.IsNotNull(pose, "A human body poses procedurally");
                Assert.IsTrue(pose.HidesAnimatorPose, "The procedural body poses it, arms and aim as on the deck");
                ProceduralRig rig = pose.Procedural.Rig;
                float lowestAnkle = Mathf.Min(rig.LegLeft.End.position.y, rig.LegRight.End.position.y) - Body.transform.position.y;
                Assert.That(lowestAnkle, Is.GreaterThan(0.3f), "The jetpack holds its feet off the deck");
                Assert.IsFalse(pose.Procedural.Gait.Left.IsSwinging || pose.Procedural.Gait.Right.IsSwinging, "Its legs hang: no step while it flies");
                JetpackVisuals visuals = Body.GetComponent<JetpackVisuals>();
                Assert.That(visuals.FlameLength, Is.GreaterThan(0.05f), "The thrusters burn: a flame out of each");

                Assert.That(Vector3.Dot(Body.transform.forward, forward), Is.GreaterThan(0.8f), "The body turns to where it is going");

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Vector3 released = Body.transform.position;
                yield return WaitFor(() => controller.CoastVelocity.sqrMagnitude < 0.0001f, "letting go of the keys glides it to a stop", 4f);
                Assert.That(Vector3.Distance(Body.transform.position, released), Is.GreaterThan(0.5f), "It glides on before it stops");
                Assert.IsFalse(ZeroGravityReach.IsStructureInReach(Body.transform.position + Vector3.up), "Nothing here to grab: the jetpack did the braking");

                Vector3 aim = Body.transform.position + new Vector3(5f, 0f, 0f);
                Assert.IsTrue(Body.GetComponent<CombatInteractionNetwork>().TryThrowAt(aim), "A floating body can throw");
                yield return WaitFor(() => hand.ItemInHand == null, "the wrench leaves the hand", 3f);
                yield return Hold(0.3f);
                Assert.That(controller.CoastVelocity.magnitude, Is.LessThan(0.05f), "The jetpack's stabilizers take the throw's recoil");

                gear.ServerSetJetpack(false);
                yield return WaitFor(() => !controller.JetpackThrusts, "the jetpack goes off");
                yield return WaitFor(() => state.Snapshot.IsFloating && !state.Snapshot.IsHovering, "off, it floats as any body does");
                Assert.AreEqual(0f, visuals.FlameLength, "Off, the thrusters go out");
                for (float elapsed = 0f; elapsed < 0.5f; elapsed += Time.deltaTime)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    yield return null;
                }

                Assert.That(controller.CoastVelocity.magnitude, Is.LessThan(0.05f), "Off, out of reach, the keys do nothing again: the old drift is back");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                wrench.Delete();
                suit.Delete();
            }
        }

        // Guards: station structures count as reach and things that move don't (R5, Decision 46; ZeroGravityReach on the Default and Walls layers) · Not cheaper because: the layers and PlacedTileObject parents come from the real tile prefabs
        [UnityTest]
        public IEnumerator Structures_CountAsReach_LockersItemsAndBodiesDoNot()
        {
            string[] structures = { "SteelWall", "SteelWindow", "SteelGirder", "CivillianAirlock", "Lattice", "Plenum" };
            Vector3[] spots = new Vector3[structures.Length];
            Vector3 lockerSpot = OpenSpace + new Vector3(0f, 0f, 12f);
            Item wrench = null;
            try
            {
                for (int i = 0; i < structures.Length; i++)
                {
                    spots[i] = OpenSpace + new Vector3(i * 4f, 0f, 6f);
                    if (structures[i] != "Plenum" && structures[i] != "Lattice")
                    {
                        PlaceTile("Plenum", spots[i]);
                    }

                    PlaceTile(structures[i], spots[i]);
                }

                PlaceTile("Locker", lockerSpot);
                wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, OpenSpace + new Vector3(0f, 0.2f, 18f), Quaternion.identity);
                Teleport(Body, OpenSpace + new Vector3(0f, Body.transform.position.y, 24f));
                yield return Hold(0.5f);

                for (int i = 0; i < structures.Length; i++)
                {
                    // Beside the structure's tile, over the next (empty) tile, at body-centre height.
                    Assert.IsTrue(ZeroGravityReach.IsStructureInReach(spots[i] + new Vector3(1.2f, 0.9f, 0f)),
                        $"{structures[i]} is within reach 1.2 m away");
                    Assert.IsFalse(ZeroGravityReach.IsStructureInReach(spots[i] + new Vector3(0f, 0.9f, -3f)),
                        $"{structures[i]} is out of reach 3 m away");
                }

                Assert.IsFalse(ZeroGravityReach.IsStructureInReach(lockerSpot + new Vector3(1.2f, 0.9f, 0f)), "A locker is not reach");
                Assert.IsFalse(ZeroGravityReach.IsStructureInReach(wrench.transform.position + new Vector3(0.5f, 0.5f, 0f)), "An item is not reach");
                Assert.IsFalse(ZeroGravityReach.IsStructureInReach(Body.transform.position + Vector3.up), "A body (its own) is not reach");
            }
            finally
            {
                if (wrench != null)
                {
                    wrench.Delete();
                }

                ClearTile(lockerSpot, TileLayer.Plenum);
                Tiles.CurrentMap.ClearTileObject(lockerSpot, ((TileObjectSo)Tiles.GetAsset("Locker")).layer, Direction.North);
                foreach (Vector3 spot in spots)
                {
                    ClearTile(spot, TileLayer.Plenum);
                }
            }
        }

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        /// <summary>Moves the body over <paramref name="position"/> (deck height kept) and waits for it to float there.</summary>
        private IEnumerator FloatAt(Vector3 position)
        {
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            Teleport(Body, new Vector3(position.x, Body.transform.position.y, position.z));
            for (float waited = 0f; !state.Snapshot.IsFloating && waited < 3f; waited += Time.deltaTime)
            {
                yield return null;
            }

            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            Assert.IsTrue(state.Snapshot.IsFloating, "The body floats over open space; it is at "
                + $"{Body.transform.position}, support {HumanoidSpaceSupport.GetSupportFor(controller, Body.transform.position)}, "
                + $"controller enabled {controller.enabled}, can move {state.Capabilities.CanMove}, owner {controller.IsOwner}, "
                + $"presentation {Body.GetComponent<Ragdoll>().Presentation}, locomotion {state.Snapshot.Locomotion}");
            yield return Hold(0.2f);
        }

        private static Vector3 CameraForwardOnDeck()
        {
            Actor camera = SubSystems.TryGet(out CameraSubSystem cameras) ? cameras.PlayerCamera : null;
            Vector3 forward = camera != null ? Vector3.Cross(camera.Right, Vector3.up).normalized : Vector3.forward;
            return forward.sqrMagnitude > 0.5f ? forward : Vector3.forward;
        }

        private static void PlaceTile(string assetName, Vector3 position)
        {
            var tile = (TileObjectSo)Tiles.GetAsset(assetName);
            Assert.IsNotNull(tile, $"{assetName} is in the tile catalog");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(tile, position, Direction.North, true, false, false, out _),
                $"{assetName} places at {position}");
        }

        /// <summary>Clearing a plenum takes everything above it along.</summary>
        private static void ClearTile(Vector3 position, TileLayer layer) =>
            Tiles.CurrentMap.ClearTileObject(position, layer, Direction.North);
    }
}
