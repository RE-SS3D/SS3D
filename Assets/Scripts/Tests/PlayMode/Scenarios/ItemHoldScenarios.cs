using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: an item held in place in the world (a C4 on a wall, the disk in the nuclear device) stays held by its named hold,
    // not by a component re-asserting kinematic every frame: the host's own pass over the item's release used to turn physics
    // back on after the hold was set, and only the next Update caught it (contributor-scale debt Phase D, D-20 and D-21). A
    // charge whose wall goes still falls (ca91e01dc, #213) · Not cheaper because: needs the real attach and load paths, the
    // host's client pass over the holder SyncVar and server physics on a live host
    [Category(TestCategories.Scenarios)]
    public class ItemHoldScenarios : ScenarioFixture
    {
        private static readonly Vector3 NorthWall = new(0f, 0f, 2f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator MountedCharge_StaysOnItsWall_WithoutItsOwnUpdate()
        {
            ChangesRoom = true;
            TimedCharge charge = null;
            yield return AttachCharge(attached => charge = attached);

            // Nothing re-asserts the mount from here: the hold alone keeps it through the host's pass over the release.
            charge.enabled = false;
            Rigidbody body = charge.GetComponent<Rigidbody>();
            Vector3 mounted = charge.transform.position;
            yield return Hold(1.5f);
            Assert.IsTrue(body.isKinematic, "The mounted charge is still held in place");
            Assert.Less(Vector3.Distance(charge.transform.position, mounted), 0.05f, "The mounted charge stays where it was stuck");
        }

        [UnityTest]
        public IEnumerator SeatedDisk_StaysInTheSlot_WithoutTheDevicesUpdate()
        {
            ChangesRoom = true;
            Nuke nuke = Object.FindFirstObjectByType<Nuke>();
            Assert.IsNotNull(nuke, "The test room has a nuclear device");
            EmptyHands(Body);
            Teleport(Body, new Vector3(nuke.transform.position.x, Body.transform.position.y, nuke.transform.position.z) + Vector3.forward);
            yield return Console.Expect("disk me", "Disk moved");
            NukeCard disk = Object.FindFirstObjectByType<NukeCard>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Assert.IsTrue(hand.Container.AddItem(disk), "The disk goes in the active hand");
            yield return Hold(0.3f);

            // Load it with the device's Update off, so nothing but the hold keeps the disk seated.
            nuke.enabled = false;
            Assert.IsTrue(nuke.ServerLoadDisk(disk), "The device takes the disk");
            Vector3 seated = disk.transform.position;
            yield return Hold(1.5f);
            Assert.IsTrue(disk.GetComponent<Rigidbody>().isKinematic, "The disk is still held in the slot");
            Assert.Less(Vector3.Distance(disk.transform.position, seated), 0.05f, "The disk stays in the slot");

            nuke.enabled = true;
            yield return Hold(0.5f);
            Assert.IsTrue(nuke.State.DiskLoaded, "The device still counts the disk as loaded");
        }

        [UnityTest]
        public IEnumerator MountedCharge_ReadsAsAnchored_UntilItsWallGoes()
        {
            ChangesRoom = true;
            TimedCharge charge = null;
            yield return AttachCharge(attached => charge = attached);
            Item item = charge.GetComponent<Item>();

            // Replicated, so a client's drag menu can tell a planted charge from a loose one.
            yield return WaitFor(() => item.Anchored, "the planted charge reads as anchored");
            Tiles.Construction.TryClearTile(Tiles.QueryService.TileToWorld(Coord(NorthWall)), TileLayer.Turf, Direction.North);
            yield return WaitFor(() => !item.Anchored, "the charge reads as loose once its wall is gone", 3f);
        }

        [UnityTest]
        public IEnumerator MountedCharge_FallsWhenItsWallIsDestroyed()
        {
            ChangesRoom = true;
            TimedCharge charge = null;
            yield return AttachCharge(attached => charge = attached);

            yield return Hold(0.5f);
            float stuckHeight = charge.transform.position.y;
            Assert.Greater(stuckHeight, 0.5f, "The charge sits on the wall, above the floor");

            Tiles.Construction.TryClearTile(Tiles.QueryService.TileToWorld(Coord(NorthWall)), TileLayer.Turf, Direction.North);
            yield return WaitFor(() => charge.transform.position.y < stuckHeight - 0.4f, "the charge falls once its wall is gone", 3f);
        }

        private static TileCoord Coord(Vector3 position) => Tiles.QueryService.WorldToTile(position, Tiles.CurrentMap.MapId);

        /// <summary>Spawns a C4 in hand and sticks it to the room's north wall through the real interaction.</summary>
        private IEnumerator AttachCharge(System.Action<TimedCharge> attached)
        {
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(NorthWall), TileLayer.Turf, Direction.North, out ITileOccupant occupant),
                "The room's north wall is there");
            var wall = (PlacedTileObject)occupant;
            EmptyHands(Body);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, 0.6f));
            yield return Console.Expect("spawn C4 hand", "spawned in hand");
            yield return Hold(0.2f);
            TimedCharge charge = Object.FindObjectsByType<TimedCharge>(FindObjectsSortMode.None).Single();

            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                wall.gameObject, new Vector3(0f, 1.1f, 1.5f), "AttachInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => charge.GetComponent<Item>().Container == null, "the charge leaves the hand for the wall");
            attached(charge);
        }
    }
}
