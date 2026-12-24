using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: #167 reach through walls and doors, without losing the door or wall mount itself; off-camera doors moving their solid panels while idle doors stay culled; each hand of the real Human reaching from its own upper arm, not the palm it falls back to · Not cheaper because: the failures came from real prefab layouts (mounts inside the wall solid, door targets without a GameObject provider, the Human's avatar bones) that stub geometry doesn't have
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Reach)]
    public class ReachScenarios : ScenarioFixture
    {
        private Hand SelectedHand => Body.GetComponent<HumanInventory>().Hands.SelectedHand;

        [UnityTest]
        public IEnumerator Airlock_ReachableItself_BlocksBeyondUntilOpen()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsFalse(door.IsOpen, "The door starts closed");

            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            yield return StandAt(new Vector3(doorPosition.x + towardMainRoom, 0f, doorPosition.z), Vector3.left * towardMainRoom);

            Hand hand = SelectedHand;
            Vector3 beyond = new(doorPosition.x - (towardMainRoom * 0.75f), hand.InteractionOrigin.y, doorPosition.z);
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(hand, door, doorPosition + Vector3.up, Vector3.up)),
                "A shut airlock can be reached itself");
            Assert.IsFalse(InteractionExtensions.IsReachUnobstructed(hand.InteractionOrigin, beyond, null),
                "A shut airlock blocks reach past it");

            ChangesRoom = true;
            yield return Console.Expect("door open", "Opened");
            yield return WaitFor(() => door.IsOpen, "the door opens", 3f);
            yield return WaitFor(() => !door.PanelsInMotion, "the door's panels settle", 3f);
            Physics.SyncTransforms();
            Assert.IsTrue(InteractionExtensions.IsReachUnobstructed(hand.InteractionOrigin, beyond, null),
                "An open airlock leaves the doorway clear");

            yield return Console.Expect("door close", "Closed");
            yield return WaitFor(() => !door.IsOpen, "the door closes", 3f);
            yield return WaitFor(() => !door.PanelsInMotion, "the door's panels settle", 3f);
            Physics.SyncTransforms();
            Assert.IsFalse(InteractionExtensions.IsReachUnobstructed(hand.InteractionOrigin, beyond, null),
                "A closed airlock blocks reach again");
        }

        // Owner, 2026-12-10: the shut airlock inside a firelock stood between it and the hand, so a crowbar did nothing.
        [UnityTest]
        public IEnumerator Firelock_AroundAShutAirlock_CanBeReachedAndPried()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Vector3 doorPosition = door.transform.position;
            float side = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);

            ChangesRoom = true;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Firelock"), doorPosition,
                door.GetComponent<PlacedTileObject>().Direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, "A firelock goes around the airlock");
            Firelock firelock = placed.Instance.GetComponent<Firelock>();
            yield return StandAt(doorPosition + (Vector3.right * (side * 1.1f)), Vector3.left * side);

            SubSystems.Get<AtmosSubSystem>().Simulation.DebugAddMoles(
                new TileCoord(firelock.Tile.MapId, firelock.Tile.Grid + new Vector2Int((int)side, 0)), AtmosConstants.Plasma, 50f);
            // The body stands in the airlock's reach: with the firelock shut it must not open all the same.
            yield return WaitFor(() => !firelock.IsOpen, "the plasma shuts the firelock", 20f);
            yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "the airlock inside is shut", 20f);
            Physics.SyncTransforms();

            InteractionEvent pick = PickFrom(firelock.GetComponent<Selectable>(), firelock, Vector3.right * side, doorPosition + Vector3.up);
            Assert.IsTrue(InteractionExtensions.RangeCheck(pick), "A shut firelock around a shut airlock can be reached");
            Vector3 beyond = new(doorPosition.x - (side * 0.75f), SelectedHand.InteractionOrigin.y, doorPosition.z);
            Assert.IsFalse(InteractionExtensions.IsReachUnobstructed(SelectedHand.InteractionOrigin, beyond, null),
                "It still can't be reached through");

            Assert.IsTrue(firelock.ServerPry(Body), "It can be pried");
            Assert.IsTrue(firelock.IsOpen);
        }

        [UnityTest]
        public IEnumerator Airlock_IdleDoorsSleep()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            Animator animator = door.GetComponent<Animator>();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            yield return WaitFor(() => !door.PanelsInMotion && !animator.enabled, "an idle door's animator goes to sleep", 3f);
            Assert.AreEqual(AnimatorCullingMode.CullCompletely, animator.cullingMode, "An idle door is culled");

            ChangesRoom = true;
            yield return Console.Expect("door open", "Opened");
            yield return WaitFor(() => door.PanelsInMotion, "the panels start moving", 3f);
            Assert.IsTrue(animator.enabled, "A moving door is awake");
            Assert.AreEqual(AnimatorCullingMode.AlwaysAnimate, animator.cullingMode, "A moving door animates off-camera");

            yield return WaitFor(() => !door.PanelsInMotion, "the door's panels settle", 3f);
            Assert.AreEqual(AnimatorCullingMode.CullCompletely, animator.cullingMode, "A settled door is culled again");
            Assert.IsFalse(animator.enabled, "and asleep again");
        }

        [UnityTest]
        public IEnumerator WallMount_ReachableFromItsFace_NotThroughTheWall()
        {
            PlacedTileObject mount = Object.FindObjectsByType<PlacedTileObject>(FindObjectsSortMode.None)
                .Where(tile => tile.Layer is TileLayer.WallMountHigh or TileLayer.WallMountLow)
                .Where(tile => tile.GetComponentInChildren<IInteractionTarget>() != null && tile.GetComponentInChildren<Collider>() != null)
                .FirstOrDefault(tile => !Physics.CheckSphere(tile.transform.position - tile.transform.forward + Vector3.up, 0.25f,
                    LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
            Assert.IsNotNull(mount, "The test room has a wall mount with open floor behind its wall");
            Selectable selectable = mount.GetComponentInChildren<Selectable>();
            IInteractionTarget target = mount.GetComponentInChildren<IInteractionTarget>();
            Vector3 facing = mount.transform.forward;

            yield return StandAt(mount.transform.position + (facing * 0.9f), -facing);
            Vector3 aim = mount.GetComponentInChildren<Collider>().bounds.center;
            Assert.IsTrue(InteractionExtensions.RangeCheck(PickFrom(selectable, target, facing, aim)),
                "A mount can be reached from the side it faces, with the point a camera ray gives");
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(SelectedHand, target)),
                "A mount can be reached from the side it faces with no resolved point");

            yield return StandAt(mount.transform.position - (facing * 0.9f), facing);
            Assert.IsFalse(InteractionExtensions.RangeCheck(PickFrom(selectable, target, -facing, aim)),
                "A mount can't be reached through its wall");
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(SelectedHand, target)),
                "A mount can't be reached through its wall with no resolved point");
        }

        [UnityTest]
        public IEnumerator Human_EachHandReachesFromItsOwnUpperArm()
        {
            yield return Hold(0.2f);
            Animator rig = Body.GetComponentsInChildren<Animator>().SingleOrDefault(animator => animator.isHuman);
            Assert.IsNotNull(rig, "The Human has one humanoid rig");

            Hands hands = Body.GetComponent<HumanInventory>().Hands;
            Assert.AreEqual(2, hands.PlayerHands.Count, "The Human has two hands");
            foreach (Hand hand in hands.PlayerHands)
            {
                Transform upperArm = rig.GetBoneTransform(hand.Side == HandSide.Left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Assert.IsNotNull(upperArm, $"The rig has a {hand.Side} upper arm");
                Assert.That(Vector3.Distance(hand.ReachOrigin, upperArm.position), Is.LessThan(0.001f),
                    $"The {hand.Side} hand reaches from its own upper arm");
                Assert.That(Vector3.Distance(hand.ReachOrigin, hand.InteractionOrigin), Is.GreaterThan(0.1f),
                    $"The {hand.Side} hand's reach origin isn't the palm it falls back to without a rig");
            }
        }

        private InteractionEvent PickFrom(Selectable selectable, IInteractionTarget target, Vector3 side, Vector3 aim)
        {
            Vector3 eye = aim + (side * 2.5f) + (Vector3.up * 3f);
            Ray ray = new(eye, (aim - eye).normalized);
            Assert.IsTrue(SelectionTargetUtility.TryResolveInteractionPoint(ray, selectable, out Vector3 point, out Vector3 normal),
                "A camera ray resolves a point on the mount");
            return new InteractionEvent(SelectedHand, target, point, normal);
        }

        private IEnumerator StandAt(Vector3 position, Vector3 facing)
        {
            Teleport(Body, new Vector3(position.x, Body.transform.position.y, position.z));
            Body.transform.rotation = Quaternion.LookRotation(facing);
            yield return Hold(0.4f);
            Physics.SyncTransforms();
        }
    }
}
