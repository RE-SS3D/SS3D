using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.StructuralDamage;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a crowbar gets a body with no access through the test room's airlock once its APC is dead, and forces it shut again; a powered door doesn't offer the pry (MVP1 M12; AirLockPryInteraction, AirLockOpener.ServerPryWithoutPower) · Not cheaper because: the door's power comes from the loaded room's APC through the electricity tick, and the pry runs the held crowbar through the server interaction pipeline in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class AirlockPryScenarios : ScenarioFixture
    {
        private const string Pry = "AirLockPryInteraction";

        [UnityTest]
        public IEnumerator Crowbar_PriesTheDeadAirlockOpen_AndForcesItShut()
        {
            ChangesRoom = true;
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(door, "The test room has one airlock");
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsFalse(door.IsOpen, "The door starts closed");

            // No ID at all: prying ignores access, and nobody here can open the door by walking up.
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                jobCard.Delete();
            EmptyHands(Body);
            yield return null;
            yield return Console.Expect("spawn Crowbar hand", "spawned in hand");
            Teleport(Body, BesideDoor(door));
            yield return Hold(0.5f);

            Assert.IsNotNull(Run(door, Pry), "A powered door's motors resist the crowbar: no Pry offered");
            Assert.IsFalse(door.IsOpen, "The powered door stays shut");

            foreach (ApcController apc in Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None))
            {
                apc.GetComponent<BreakableDevice>().ServerApplyDamage(100000f, StructuralDamageSource.Blast);
            }

            yield return WaitFor(() => !door.IsPowered, "the door loses power with its APC");
            Assert.IsNotNull(Run(door, "AirLockDoorInteraction"), "A dead door can't be clicked open");

            string refusal = Run(door, Pry);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => door.IsOpen, "the crowbar pries the dead door open", 3f);

            // Longer than the 4 s auto-close: with no power nothing moves the door again.
            yield return Hold(5f);
            Assert.IsTrue(door.IsOpen, "A pried door stays open with no power");

            refusal = Run(door, Pry);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => !door.IsOpen, "the crowbar forces the open door shut", 3f);
        }

        private string Run(AirLockOpener door, string genericName) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(door.gameObject,
                door.transform.position + Vector3.up, genericName, IntentType.Help);

        /// <summary>A floor point on the main room's side of the door, one tile away from it.</summary>
        private Vector3 BesideDoor(AirLockOpener door)
        {
            Vector3 doorPosition = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorPosition.x);
            return new Vector3(doorPosition.x + towardMainRoom, Body.transform.position.y, doorPosition.z);
        }
    }
}
