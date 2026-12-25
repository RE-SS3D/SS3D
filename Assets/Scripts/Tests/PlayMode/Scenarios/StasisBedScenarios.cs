using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Medical;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a stasis bed takes a lying or dragged body, stops its health once someone shuts the powered cover, leaves the
    // patient no way out but opening it first, lets nobody reach through it, and gives them back (design health.md §6) · Not cheaper because: crosses the prefab, the drag and interaction paths, body stowing, area
    // power and the health tick in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public class StasisBedScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator DraggedPatient_GoesOnTheBed_AndBleedsOnlyWhileItIsOpen()
        {
            ChangesRoom = true;
            StasisBed bed = Place();
            Teleport(Body, Beside(bed, 0.5f));
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Beside(bed, 1.4f), Quaternion.identity);
            yield return Hold(1f);
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            health.ApplyDamage(BodyZone.LeftLeg, 40f, 0f, bruteType: BruteType.Slash);
            yield return WaitFor(() => health.Snapshot.IsBleeding, "the dummy bleeds");
            yield return Hold(1.2f);

            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => bed.IsOpen, "the cover opens");
            yield return Use(dummy.gameObject, "DragInteraction");
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            yield return Use(bed.gameObject, "StasisBedPlaceInteraction");
            yield return WaitFor(() => bed.Occupant == dummy.NetworkObject, "the dummy goes on the bed", 6f);
            Assert.IsTrue(bed.IsOpen, "The cover waits for someone to shut it");
            Assert.IsFalse(StowRegistry.IsInStasis(dummy.gameObject), "No stasis under an open cover");
            Assert.IsFalse(drag.Dragged, "The drag ends");
            yield return WaitFor(() => bed.Powered, "the room's APC powers the bed");
            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => !bed.IsOpen, "the cover shuts");
            Assert.IsTrue(StowRegistry.IsInStasis(dummy.gameObject));
            Refused(dummy.gameObject, "DragInteraction");
            Refused(dummy.gameObject, "SearchInteraction");
            Assert.IsFalse(Body.GetComponent<Hands>().SelectedHand.CanInteract(dummy.gameObject), "Nothing is taken off them");
            Assert.Less(Flat(dummy.transform.position - bed.transform.position).magnitude, 1f, "Held at the bed");

            yield return Hold(0.5f);
            float held = health.Snapshot.Pools.BloodVolumeRatio;
            float stained = Stains(dummy);
            Assert.Greater(stained, 0f, "The wound stained the clothes over it");
            yield return Hold(3f);
            Assert.AreEqual(held, health.Snapshot.Pools.BloodVolumeRatio, 0.00001f, "No blood is lost in stasis");
            Assert.AreEqual(stained, Stains(dummy), "Nor does any soak into the clothes");

            yield return Use(bed.gameObject, "OpenMachineInterfaceInteraction");
            MachineInterfaceSubSystem panels = SubSystems.Get<MachineInterfaceSubSystem>();
            yield return WaitFor(() => panels.IsOpen, "the readout opens", 3f);
            yield return Hold(1f);
            StringAssert.Contains("In stasis", PanelText("subtext"), "The readout says the patient is held");
            panels.Close();
            yield return WaitFor(() => !panels.IsOpen, "the readout closes", 3f);

            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => health.Snapshot.Pools.BloodVolumeRatio < held - 0.00001f, "open, it bleeds again", 6f);

            yield return Use(dummy.gameObject, "DragInteraction");
            yield return WaitFor(() => bed.Occupant == null, "dragged off the open bed");
            Assert.IsTrue(drag.Dragged, "and still dragged");
            Assert.IsFalse(StowRegistry.IsStowed(dummy.gameObject));
            yield return Use(bed.gameObject, "StasisBedPlaceInteraction");
            yield return WaitFor(() => bed.Occupant == dummy.NetworkObject, "and goes back on", 6f);

            yield return Use(bed.gameObject, "StasisBedTakeOffInteraction");
            yield return WaitFor(() => bed.Occupant == null, "the patient comes off");
            yield return Hold(0.3f);
            Assert.IsFalse(StowRegistry.IsStowed(dummy.gameObject));
        }

        private static float Stains(Entity body) => body.GetComponent<ClothesDisplayer>().ServerShownClothes()
            .Where(shown => shown.Item != null).Select(shown => shown.Item.GetComponent<ClothSoot>())
            .Where(cloth => cloth != null).Distinct().Sum(cloth => cloth.ServerStains.Sum());

        [UnityTest]
        public IEnumerator LyingDown_AndHoldingRun_GetsBackUp()
        {
            ChangesRoom = true;
            StasisBed bed = Place();
            Teleport(Body, Beside(bed, 0.5f));
            yield return Hold(0.5f);

            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => bed.IsOpen, "the cover opens");
            yield return Use(bed.gameObject, "StasisBedLieInteraction");
            yield return WaitFor(() => bed.Occupant == Body.NetworkObject, "the body lies down");
            Assert.IsTrue(bed.IsOpen, "The cover stays open");
            Refused(bed.gameObject, "OpenMachineInterfaceInteraction");
            yield return Hold(1f);

            Transform hips = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            Transform head = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Vector3 lyingHips = bed.transform.InverseTransformPoint(hips.position);
            Vector3 lyingHead = bed.transform.InverseTransformPoint(head.position);
            Assert.That(lyingHips.y, Is.InRange(0.4f, 0.75f), "The hips rest on the mattress");
            Assert.That(lyingHead.y, Is.InRange(0.4f, 0.85f), "and so does the head");
            Assert.Less(lyingHead.z, lyingHips.z - 0.4f, "with the head at the hood end");
            Animator animator = Body.GetComponentInChildren<Animator>();
            Assert.AreEqual(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y,
                animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y, 0.03f, "Flat on their back, not rolled");

            // The patient reaches up and shuts the cover; after that their hands are no use. They open it, then get up.
            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => !bed.IsOpen, "the patient shuts the cover");
            Assert.IsTrue(StowRegistry.IsUnderCover(Body.gameObject));
            Refused(bed.gameObject, "StasisBedCoverInteraction");
            Refused(bed.gameObject, "OpenMachineInterfaceInteraction");
            Refused(bed.gameObject, "StasisBedGetUpInteraction");
            yield return Use(bed.gameObject, "StasisBedPushOpenInteraction");
            yield return WaitFor(() => bed.IsOpen, "the patient pushes the cover open");
            Assert.AreEqual(Body.NetworkObject, bed.Occupant, "and stays lying");
            Assert.IsFalse(StowRegistry.IsUnderCover(Body.gameObject));
            yield return Use(bed.gameObject, "StasisBedGetUpInteraction");
            yield return WaitFor(() => bed.Occupant == null, "then gets up");
            yield return Hold(1f);

            yield return Use(bed.gameObject, "StasisBedLieInteraction");
            yield return WaitFor(() => bed.Occupant == Body.NetworkObject, "lies down again");
            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => !bed.IsOpen, "and shuts the cover");
            yield return HoldRunUntil(() => bed.IsOpen);
            Assert.AreEqual(Body.NetworkObject, bed.Occupant, "Holding run opens the cover first");
            yield return Hold(0.5f);
            yield return HoldRunUntil(() => bed.Occupant == null);
            Assert.IsNull(bed.Occupant, "Holding run gets up");
            Assert.IsTrue(bed.IsOpen, "and leaves the cover open");
            yield return Hold(1f);
            Assert.IsFalse(StowRegistry.IsStowed(Body.gameObject));
            Assert.Greater(hips.position.y - bed.transform.position.y, 0.7f, "Standing again");
        }

        // health.md §6: a Downed patient is awake and keeps their hands, so the shut cover doesn't trap them.
        [UnityTest]
        public IEnumerator DownedPatient_CanStillOpenAndGetOff()
        {
            ChangesRoom = true;
            StasisBed bed = Place();
            Teleport(Body, Beside(bed, 0.5f));
            yield return Hold(0.5f);
            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => bed.IsOpen, "the cover opens");
            yield return Use(bed.gameObject, "StasisBedLieInteraction");
            yield return WaitFor(() => bed.Occupant == Body.NetworkObject, "the body lies down");

            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            health.ApplyDamage(BodyZone.LeftLeg, 80f, 0f, bruteType: BruteType.Blunt);
            health.ApplyDamage(BodyZone.RightLeg, 80f, 0f, bruteType: BruteType.Blunt);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, "both legs broken, the patient is Downed", 12f);

            yield return Use(bed.gameObject, "StasisBedCoverInteraction");
            yield return WaitFor(() => !bed.IsOpen, "the patient shuts the cover");
            yield return Use(bed.gameObject, "StasisBedPushOpenInteraction");
            yield return WaitFor(() => bed.IsOpen, "and pushes it open again");
            yield return Use(bed.gameObject, "StasisBedGetUpInteraction");
            yield return WaitFor(() => bed.Occupant == null, "then gets off the bed");
        }

        /// <summary>Holds the run key, Space, on a keyboard of its own until <paramref name="done"/>, 3 s at most.</summary>
        private static IEnumerator HoldRunUntil(System.Func<bool> done)
        {
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("StasisBedScenarioKeyboard");
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                InputSystem.Update();
                float start = Time.time;
                while (!done() && Time.time - start < 3f)
                {
                    yield return null;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        private static string PanelText(string name) => Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
            .Select(document => document.rootVisualElement?.Q<Label>(name))
            .First(label => label != null).text;

        /// <summary>A bed near the middle of the main room.</summary>
        internal static StasisBed Place()
        {
            TileObjectSo so = (TileObjectSo)Tiles.GetAsset("SleeperBed");
            Assert.IsNotNull(so);
            RectInt room = ScenarioAtmos.MainRoom;
            Vector2 middle = room.center;
            for (int dz = 0; dz < room.height / 2; dz++)
            {
                for (int dx = 0; dx < room.width / 2; dx++)
                {
                    Vector3 cell = new(Mathf.Floor(middle.x) + dx, 0f, Mathf.Floor(middle.y) + dz);
                    if (Tiles.CurrentMap.PlaceTileObject(so, cell, Direction.South, true, false, false, out GameObject placed))
                    {
                        return placed.GetComponent<StasisBed>();
                    }
                }
            }

            Assert.Fail("No free cell for a stasis bed");
            return null;
        }

        /// <summary>A spot in reach beside the bed, <paramref name="along"/> metres from its head end.</summary>
        private Vector3 Beside(StasisBed bed, float along)
        {
            Vector3 spot = bed.transform.TransformPoint(new Vector3(1f, 0f, along));
            spot.y = Body.transform.position.y;
            return spot;
        }

        private IEnumerator Use(GameObject target, string verb)
        {
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target,
                target.transform.position + (Vector3.up * 0.4f), verb, IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return null;
        }

        private void Refused(GameObject target, string verb)
        {
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target,
                target.transform.position + (Vector3.up * 0.4f), verb, IntentType.Help);
            Assert.IsNotNull(refusal, $"The patient is not offered {verb}");
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
