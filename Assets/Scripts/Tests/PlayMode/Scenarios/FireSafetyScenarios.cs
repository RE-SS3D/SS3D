using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Interactions;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a pulled fire alarm shuts its area's firelock; only a crowbar pries it, and it shuts again once whoever pried it leaves; an alarm that loses power while ringing lets go, as nobody could reset it (atmospherics.md §5) · Not cheaper because: the alarm's power and area come from the loaded room's APC, and the pry runs the held crowbar through the server interaction pipeline
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Reach)]
    public class FireSafetyScenarios : ScenarioFixture
    {
        private const string Pry = "FirelockPryInteraction";

        /// <summary>The main room's north wall.</summary>
        private static readonly Vector3 AlarmWall = new(1f, 0f, 2f);

        private Firelock _firelock;
        private FireAlarmController _alarm;

        [UnityTest]
        public IEnumerator PulledAlarm_LosingItsPower_LetsTheFirelockOpen()
        {
            yield return SetOffTheAlarm();

            foreach (ApcController apc in Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None))
                apc.GetComponent<BreakableDevice>().ServerApplyDamage(100000f, StructuralDamageSource.Blast);

            yield return WaitFor(() => !_alarm.IsRinging, "the alarm falls silent with its APC");
            yield return WaitFor(() => _firelock.IsOpen, "the firelock opens again", 10f);
        }

        [UnityTest]
        public IEnumerator ShutFirelock_OnlyPriedWithACrowbar_AndShutsBehindYou()
        {
            yield return SetOffTheAlarm();
            Vector3 doorway = _firelock.transform.position;
            float side = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - doorway.x);
            Teleport(Body, new Vector3(doorway.x + side, Body.transform.position.y, doorway.z));
            yield return Hold(0.5f);

            Assert.IsNotNull(RunPry(), "Bare hands don't pry it");
            Assert.IsFalse(_firelock.IsOpen);

            yield return Console.Expect("spawn Crowbar hand", "spawned in hand");
            yield return Hold(0.5f);
            string refusal = RunPry();
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => _firelock.IsOpen, "the crowbar pries it", 3f);
            yield return Hold(2f);
            Assert.IsTrue(_firelock.IsOpen, "It stays open while they stand there");

            Teleport(Body, new Vector3(doorway.x + (side * 3f), Body.transform.position.y, doorway.z));
            yield return WaitFor(() => !_firelock.IsOpen, "it shuts behind them");
        }

        // Guards: the station AI opens a door through the firelock across it, which drops again while the alarm rings (ai-cyborgs.md §3)
        [UnityTest]
        public IEnumerator TheStationAi_OpensADoorThroughItsFirelock_WhichDropsAgain()
        {
            yield return SetOffTheAlarm();
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => !door.IsOpen, "the door is shut", 15f);
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            StationAiDoors doors = new(survey.Doors);
            StationAiDeed deed = doors.Do(survey.Doors.Single().Name, "open");
            Assert.IsTrue(deed.IsDone, deed.Text);
            StringAssert.Contains("You lifted the firelock", deed.Text);
            Assert.IsTrue(_firelock.IsOpen);
            Assert.IsTrue(door.IsOpen);
            yield return Hold(3f);
            Assert.IsTrue(_firelock.IsOpen, "long enough to walk through");
            yield return WaitFor(() => !_firelock.IsOpen, "it drops again", 15f);
        }

        /// <summary>Puts a firelock on the room's airlock and an alarm on its wall, and pulls the alarm.</summary>
        private IEnumerator SetOffTheAlarm()
        {
            ChangesRoom = true;
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the room has power");

            _firelock = Place("Firelock", door.transform.position, door.GetComponent<PlacedTileObject>().Direction).GetComponent<Firelock>();
            _alarm = Place("FireAlarm", AlarmWall, Direction.South).GetComponent<FireAlarmController>();
            yield return Hold(1.5f);
            Assert.IsTrue(_firelock.IsOpen, "Station air leaves it open");

            _alarm.Toggle();
            Assert.IsTrue(_alarm.IsRinging, "The alarm has power, so it can be pulled");
            yield return WaitFor(() => !_firelock.IsOpen, "the alarm shuts the firelock", 10f);
        }

        private static GameObject Place(string tile, Vector3 position, Direction direction)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(tile), position, direction, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        private string RunPry() => Body.GetComponent<InteractionController>().RunInteractionForTesting(_firelock.gameObject,
            _firelock.transform.position + Vector3.up, Pry, IntentType.Help);
    }
}
