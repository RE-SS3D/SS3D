using NUnit.Framework;
using SS3D.Systems.Furniture;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The airlock's closing rules after /tg/'s <c>door/close</c> (hacking-interface wire panel, safety and timer wires):
    /// safeties on wait for any body or furniture in the doorway; safeties off shut anyway and crush a body; the timer's
    /// fast mode shortens the wait. And the doorway test the door scans with.
    /// </summary>
    // Guards: airlock safeties, crush and timer speed (hacking-interface.md wire panel; AirlockCloseRules, AirlockDoorway.Contains) · Not cheaper because: already the cheapest tier (plain C#, one collider)
    public class AirlockCloseRulesTests
    {
        [Test]
        public void AnEmptyDoorway_Closes_WhateverTheSafeties()
        {
            Assert.That(AirlockCloseRules.Decide(true, false, false), Is.EqualTo(DoorwayClose.Close));
            Assert.That(AirlockCloseRules.Decide(false, false, false), Is.EqualTo(DoorwayClose.Close));
        }

        [Test]
        public void WithSafetiesOn_ABodyOrFurniture_HoldsTheDoor()
        {
            Assert.That(AirlockCloseRules.Decide(true, true, false), Is.EqualTo(DoorwayClose.Wait));
            Assert.That(AirlockCloseRules.Decide(true, false, true), Is.EqualTo(DoorwayClose.Wait));
        }

        [Test]
        public void WithSafetiesOff_ABodyIsCrushed_AndFurnitureIsClosedOn()
        {
            Assert.That(AirlockCloseRules.Decide(false, true, false), Is.EqualTo(DoorwayClose.Crush));
            Assert.That(AirlockCloseRules.Decide(false, true, true), Is.EqualTo(DoorwayClose.Crush));
            Assert.That(AirlockCloseRules.Decide(false, false, true), Is.EqualTo(DoorwayClose.Close));
        }

        [Test]
        public void TheCrush_IsTgsDamage_AndSs14sStun()
        {
            Assert.That(AirlockCloseRules.CrushBrute, Is.EqualTo(20f), "/tg/ DOOR_CRUSH_DAMAGE");
            Assert.That(AirlockCloseRules.CrushKnockdownSeconds, Is.EqualTo(2.4f), "SS14 DoorStunTime + OpenTimeOne");
        }

        [Test]
        public void FastClose_ShortensTheWait_ButNeverLengthensIt()
        {
            Assert.That(AirlockCloseRules.CloseDelay(4f, false), Is.EqualTo(4f));
            Assert.That(AirlockCloseRules.CloseDelay(4f, true), Is.EqualTo(AirlockCloseRules.FastCloseSeconds));
            Assert.That(AirlockCloseRules.CloseDelay(0.5f, true), Is.EqualTo(0.5f));
            Assert.That(AirlockCloseRules.FastCloseSeconds * 3f, Is.LessThan(4f), "The fast mode is plainly faster than a door's own wait");
        }

        [Test]
        public void TheDoorway_IsTheVolumeAndABodysWidth()
        {
            GameObject door = new("Door");
            try
            {
                BoxCollider volume = door.AddComponent<BoxCollider>();
                volume.size = new Vector3(1f, 2f, 0.4f);
                volume.center = new Vector3(0f, 1f, 0f);

                Assert.That(AirlockDoorway.Contains(volume, Vector3.zero), Is.True, "Standing in the middle");
                Assert.That(AirlockDoorway.Contains(volume, new Vector3(0f, 0f, 0.25f)), Is.True, "A body's width past the panels");
                Assert.That(AirlockDoorway.Contains(volume, new Vector3(0f, 0f, 0.6f)), Is.False, "A step in front of the door");
                Assert.That(AirlockDoorway.Contains(volume, new Vector3(0.7f, 0f, 0f)), Is.False, "In the wall beside it");

                // A janicart (cleaning.md §4a) facing the door from its south: its front corners are 0.37 m ahead of it.
                Vector2 corners = new(0.24f, 0.37f);
                Assert.That(AirlockDoorway.HasNoseIn(volume, new Vector3(0f, 0f, -0.45f), Quaternion.identity, corners), Is.True, "Its nose is where the leaves shut");
                Assert.That(AirlockDoorway.HasNoseIn(volume, new Vector3(0f, 0f, -0.45f), Quaternion.Euler(0f, 180f, 0f), corners), Is.False, "Facing away");
                Assert.That(AirlockDoorway.HasNoseIn(volume, new Vector3(0f, 0f, -0.6f), Quaternion.identity, corners), Is.False, "Stopped in front of it");
            }
            finally
            {
                Object.DestroyImmediate(door);
            }
        }
    }
}
