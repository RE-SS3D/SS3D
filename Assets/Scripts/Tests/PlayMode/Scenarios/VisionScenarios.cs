using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Vision;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>What the FOV rays and wall rule do against the real wall and airlock prefabs (fov.md §2–§3).</summary>
    [Category(TestCategories.Scenarios)]
    [Category("Vision")]
    public class VisionScenarios : ScenarioFixture
    {
        // Steel wall faces at eye height, from the tile centre (VisionOccluderRecipe measures 0.216).
        private const float WallFaceFromCentre = 0.216f;

        // Guards: the wall beside a door drawn whole while the room behind it stays black (VisionOccluder arms, VisionSubSystem.IsPartOfSeenWall, systems/fov.md Rule) · Not cheaper because: it needs the real wall's arms, switched by its real connections, and the live cast
        [UnityTest]
        public IEnumerator HuggingAWall_HidesTheNextRoom_ShowsTheWallWhole()
        {
            VisionSubSystem vision = LiveVision();
            Vector3 door = TheDoor().transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - door.x);
            Vector3 throughWall = Vector3.left * towardMainRoom;
            const float wallLineToBody = 0.75f;
            const float besideDoor = 1f;
            Vector3 stand = new(door.x + (towardMainRoom * wallLineToBody), Body.transform.position.y, door.z + besideDoor);

            yield return StandAt(stand);

            Assert.AreEqual(wallLineToBody - WallFaceFromCentre, vision.DepthAlong(throughWall), 0.03f,
                "A ray through the wall stops on the face the wall draws, not the tile edge");

            float floor = Body.transform.position.y;
            float farFace = door.x - (towardMainRoom * WallFaceFromCentre);
            Assert.IsTrue(vision.IsVisible(new Vector3(farFace, floor + 1.2f, stand.z)), "The wall's far face is part of the wall, drawn whole");
            Assert.IsTrue(vision.IsVisible(new Vector3(door.x, floor + 2.5f, stand.z)), "So is its top");
            Assert.IsFalse(vision.IsVisible(new Vector3(door.x - (towardMainRoom * 0.4f), floor, stand.z)),
                "The floor just past the far face is the next room's");
            Assert.IsFalse(vision.IsVisible(new Vector3(door.x - (towardMainRoom * 1.5f), floor + 1f, stand.z)),
                "And the room behind is black");

            Transform viewpoint = Body.ViewPoint.transform;
            Vector3 originalLocalPosition = viewpoint.localPosition;
            try
            {
                // Reproduce the sight origin rising past the wall without depending on movement or furniture colliders.
                Vector3 raisedEye = viewpoint.position;
                raisedEye.y = StationBounds.CeilingHeight + 0.5f;
                viewpoint.position = raisedEye;
                yield return null;
                yield return null;

                Assert.AreEqual(wallLineToBody - WallFaceFromCentre, vision.DepthAlong(throughWall), 0.03f,
                    "A viewpoint raised above the wall still casts at station eye height");
                Assert.IsFalse(vision.IsVisible(new Vector3(door.x - (towardMainRoom * 1.5f), floor + 1f, stand.z)),
                    "Raising the viewpoint leaves the next room hidden");
            }
            finally
            {
                viewpoint.localPosition = originalLocalPosition;
            }
        }

        // Guards: examine and other gameplay asking the FOV what shows, against real walls (VisionSubSystem.IsVisible, examine.md §2) · Not cheaper because: the answer depends on the rays stopping on real wall prefabs and on the cast pose the live system stores
        [UnityTest]
        public IEnumerator PointBehindAWall_IsHidden_UntilThePlayerIsInThatRoom()
        {
            VisionSubSystem vision = LiveVision();
            Vector3 door = TheDoor().transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - door.x);
            float towardSideRoom = -towardMainRoom;
            const float besideDoor = 1f;
            Vector3 mainRoomFloor = new(door.x + towardMainRoom, 0f, door.z + besideDoor);
            Vector3 sideRoomFloor = new(door.x + towardSideRoom, 0f, door.z + besideDoor);
            float bodyHeight = Body.transform.position.y;

            yield return StandAt(new Vector3(mainRoomFloor.x, bodyHeight, mainRoomFloor.z));
            Assert.IsTrue(vision.IsVisible(mainRoomFloor + Vector3.forward), "The floor beside the player shows");
            Assert.IsFalse(vision.IsVisible(sideRoomFloor), "A wall hides the room behind it");

            yield return StandAt(new Vector3(sideRoomFloor.x, bodyHeight, sideRoomFloor.z));
            Assert.IsTrue(vision.IsVisible(sideRoomFloor + Vector3.forward), "It shows once the player stands there");
            Assert.IsFalse(vision.IsVisible(mainRoomFloor), "And the first room is hidden in turn");
        }

        // Guards: closed airlocks block sight whatever their access and an opening one reveals the room (fov.md §2, the leaves' VisionOccluder boxes) · Not cheaper because: the leaves move by the real door animation and their colliders follow on the physics step
        [UnityTest]
        public IEnumerator OpeningAnAirlock_RevealsTheRoomBehindIt()
        {
            VisionSubSystem vision = LiveVision();
            AirLockOpener door = TheDoor();
            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            float floor = Body.transform.position.y;
            const float inFrontOfTheDoor = 1.8f;
            Vector3 behindTheDoor = new(doorPosition.x - (towardMainRoom * 2f), floor + 0.5f, doorPosition.z);

            yield return StandAt(new Vector3(doorPosition.x + (towardMainRoom * inFrontOfTheDoor), floor, doorPosition.z));
            Assume.That(door.IsOpen, Is.False, "The door starts closed");
            Assert.IsFalse(vision.IsVisible(behindTheDoor), "A closed airlock hides the room behind it");
            Assert.IsTrue(vision.IsVisible(new Vector3(doorPosition.x, floor + 1.5f, doorPosition.z)), "The door itself shows");

            try
            {
                Assert.IsTrue(door.ServerDebugHoldOpen(), "The door has power to open");
                yield return WaitFor(() => door.IsOpen && !door.PanelsInMotion, "the door finishes opening", 5f);
                yield return new WaitForFixedUpdate();
                yield return Hold(0.2f);

                Assert.IsTrue(vision.IsVisible(behindTheDoor), "The room shows through the open doorway");
            }
            finally
            {
                door.ServerCloseFromInteraction();
            }

            yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "the door closes again", 5f);
        }

        // Guards: people shown whole or not at all, never cut at the edge of sight and with no shadow when hidden (VisionEntityCuller, the VisionEntity rendering layer, fov.md §4) · Not cheaper because: it needs a real spawned body, its clothes as separate items, and the live cast through a real doorway
        [UnityTest]
        public IEnumerator APersonHalfBehindAJamb_IsShownWhole_AndHiddenWhollyBehindTheWall()
        {
            VisionSubSystem vision = LiveVision();
            AirLockOpener door = TheDoor();
            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            float floor = Body.transform.position.y;

            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(doorPosition.x - (towardMainRoom * 1.5f), floor, doorPosition.z + 3f), Quaternion.identity);
            Assert.IsNotNull(dummy, "A second person spawned");

            try
            {
                Assert.IsTrue(door.ServerDebugHoldOpen(), "The door has power to open");
                yield return WaitFor(() => door.IsOpen && !door.PanelsInMotion, "the door finishes opening", 5f);
                yield return StandAt(new Vector3(doorPosition.x + (towardMainRoom * 3f), floor, doorPosition.z));
                yield return new WaitForFixedUpdate();
                yield return Hold(0.3f);

                // Where sight through the doorway ends, a metre into the side room at chest height.
                float sideX = doorPosition.x - (towardMainRoom * 1f);
                float edge = doorPosition.z;
                while (edge < doorPosition.z + 3f && vision.IsVisible(new Vector3(sideX, floor + 1f, edge)))
                    edge += 0.02f;
                Assume.That(edge, Is.LessThan(doorPosition.z + 2.9f), "Sight through the doorway ends inside the side room");

                // Its middle just out of sight, a shoulder still in it.
                Teleport(dummy, new Vector3(sideX, floor, edge + 0.1f));
                yield return Hold(0.5f);
                Assert.IsFalse(vision.IsVisible(new Vector3(sideX, floor + 1f, edge + 0.1f)), "The person's middle is out of sight");
                AssertShown(dummy, true, "A shoulder past the jamb shows the whole person");
                Assert.IsTrue(ReticleFinds(dummy), "The zone reticle names someone in sight");

                Teleport(dummy, new Vector3(sideX, floor, edge + 1.5f));
                yield return Hold(0.5f);
                AssertShown(dummy, false, "Fully behind the wall, nothing of them draws, so no shadow either");
                Assert.IsFalse(ReticleFinds(dummy), "The zone reticle doesn't give away someone out of sight");
                AssertShown(Body, true, "The player's own body always draws");
            }
            finally
            {
                door.ServerCloseFromInteraction();
            }

            yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "the door closes again", 5f);
        }

        // Guards: the default view, tiles: an open airlock shows the whole room behind it and a shut one hides it (fov.md §2) · Not cheaper because: the tiles come from the real wall and airlock prefabs and the door's live state, which VisionRoomsTests draws by hand
        [UnityTest]
        public IEnumerator TileView_AnOpenAirlockShowsTheWholeRoomBehindIt_AShutOneHidesIt()
        {
            VisionSubSystem vision = LiveVision(VisionMode.TileSight);
            AirLockOpener door = TheDoor();
            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            float floor = Body.transform.position.y;
            const float inFrontOfTheDoor = 2f;
            RectInt sideRoom = ScenarioAtmos.SideRoom;
            Vector3 behindTheDoor = new(doorPosition.x - (towardMainRoom * 2f), floor + 0.5f, doorPosition.z);
            // Off to the side of the doorway, where no straight line from your side reaches.
            Vector3 farCorner = new(sideRoom.xMax - 1, floor + 0.5f, sideRoom.yMax - 1);
            Vector3 nearFace = new(doorPosition.x + (towardMainRoom * 0.2f), floor + 1.5f, doorPosition.z);

            yield return StandAt(new Vector3(doorPosition.x + (towardMainRoom * inFrontOfTheDoor), floor, doorPosition.z));
            Assume.That(door.IsOpen, Is.False, "The door starts closed");
            Assert.IsFalse(vision.IsVisible(behindTheDoor), "A shut airlock hides the room behind it");
            Assert.IsFalse(vision.IsVisible(farCorner), "Its corners too");
            Assert.IsTrue(vision.IsVisible(nearFace), "The door's near side shows");

            try
            {
                Assert.IsTrue(door.ServerDebugHoldOpen(), "The door has power to open");
                yield return WaitFor(() => door.IsOpen && !door.PanelsInMotion, "the door finishes opening", 5f);
                yield return Hold(0.2f);

                Assert.IsTrue(vision.IsVisible(behindTheDoor), "The room shows through the open doorway");
                Assert.IsTrue(vision.IsVisible(farCorner), "All of it, past what a straight line reaches");
            }
            finally
            {
                door.ServerCloseFromInteraction();
            }

            yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "the door closes again", 5f);
            yield return Hold(0.2f);

            Assert.IsFalse(vision.IsVisible(behindTheDoor), "Shut again, the room behind is hidden");
            Assert.IsFalse(vision.IsVisible(farCorner), "Its corners too");
        }

        [TearDown]
        public void RestoreRoomView()
        {
            if (SubSystems.TryGet(out VisionSubSystem vision))
                vision.Mode = VisionMode.TileSight;
        }

        /// <summary>Whether the reticle names a zone of <paramref name="person"/>, pointed at from straight above.</summary>
        private bool ReticleFinds(Entity person)
        {
            Ray down = new(person.transform.position + (Vector3.up * 4f), Vector3.down);
            return SelfHit.TryResolveReticle(down, Body.GetComponentInChildren<HumanHealthController>(), false, out _, out _);
        }

        private static void AssertShown(Entity entity, bool shown, string message)
        {
            Renderer[] renderers = entity.GetComponentsInChildren<Renderer>(false)
                .Where(renderer => renderer.enabled && renderer is SkinnedMeshRenderer or MeshRenderer)
                .ToArray();
            Assert.IsNotEmpty(renderers, $"{entity.name} has renderers");
            int off = renderers.Count(renderer => renderer.forceRenderingOff && RendererHiding.IsHidden(renderer, RendererHiding.Reason.OutOfSight));
            if (shown)
                Assert.AreEqual(0, off, $"{message}: {off} of {renderers.Length} renderers are culled");
            else
                Assert.AreEqual(renderers.Length, off, $"{message}: {renderers.Length - off} of {renderers.Length} renderers still draw");

            if (shown && renderers.Any(renderer => (renderer.renderingLayerMask & VisionRenderingLayers.Entity) == 0))
                Assert.Fail($"{entity.name}: every renderer carries the VisionEntity rendering layer, so the mask never cuts them");
        }

        // Most cases pin the rays; the tiles' own rules are VisionRoomsTests'.
        private static VisionSubSystem LiveVision(VisionMode mode = VisionMode.LineOfSight)
        {
            VisionSubSystem vision = SubSystems.Get<VisionSubSystem>();
            Assume.That(vision != null && vision.ViewPoints.IsCreated, "FOV needs a graphics device");
            vision.Mode = mode;
            Assert.AreEqual(VisionState.Active, vision.State, "A living body sees through the FOV");
            Assert.GreaterOrEqual(VisionOccluder.Layer, 0, "The sight layer exists");
            return vision;
        }

        private static AirLockOpener TheDoor() =>
            Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();

        private IEnumerator StandAt(Vector3 position)
        {
            Teleport(Body, position);
            yield return Hold(0.4f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
        }
    }
}
