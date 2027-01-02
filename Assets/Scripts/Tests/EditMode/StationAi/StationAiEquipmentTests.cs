using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.StationAi;
using UnityEditor;
using UnityEngine;

namespace EditorTests.StationAi
{
    /// <summary>What the station AI's doors are called, what stops it working them, and which alarms are news (station-ai effort, Phase 2).</summary>
    public class StationAiEquipmentTests
    {
        [Test]
        public void DoorsAreNamedByTheirRooms_AndToldApartBySide()
        {
            string[] names = StationAiDoorNames.For(new[]
            {
                new StationAiDoorPlace("Medbay", "Hallway", 0, 0),
                new StationAiDoorPlace("Maintenance", "Hallway", 5, 9),
                new StationAiDoorPlace("Hallway", "Maintenance", 6, -9),
                new StationAiDoorPlace("Cargo Bay", null, 10, 1),
                new StationAiDoorPlace("Cargo Bay", null, 20, 0),
                new StationAiDoorPlace("Cargo Bay", null, 30, 1),
                new StationAiDoorPlace("Prison", "Prison", 0, 0),
            });
            CollectionAssert.AreEqual(new[]
            {
                "Hallway to Medbay", "Hallway to Maintenance, north", "Hallway to Maintenance, south",
                "Cargo Bay to outside, west", "Cargo Bay to outside, middle", "Cargo Bay to outside, east", "Prison inner door",
            }, names);
        }

        [Test]
        public void ManyDoorsOfOneName_AllDiffer()
        {
            string[] names = StationAiDoorNames.For(Enumerable.Range(0, 6).Select(i => new StationAiDoorPlace("Dock", null, i, i % 2)).ToList());
            CollectionAssert.AllItemsAreUnique(names);
            Assert.AreEqual("Dock to outside, number 2 from the west", names[1]);
        }

        [Test]
        public void EveryReasonADoorWontMove_IsSaid()
        {
            AssertRefused("open", "it is bolted", door => door.IsBolted = true);
            AssertRefused("open", "it is welded shut", door => door.IsWelded = true);
            AssertRefused("open", "the firelock across it did not lift", door => door.IsSealed = door.IsStuck = true);
            AssertRefused("open", "it has no power", door => door.HasPower = false);
            AssertRefused("bolt", "its bolts do not answer", door => door.BoltsAnswer = false);
            AssertRefused("close", "something is in the doorway; it will close when that moves", door => door.IsOpen = door.IsBlocked = true);
            AssertRefused("bolt", "something is in the doorway; it will close when that moves", door => door.IsOpen = door.IsBlocked = true);
        }

        [Test]
        public void AnUnknownDoorOrDeed_DoesNothing()
        {
            FakeDoor door = new();
            StationAiDoors doors = Doors(door);
            Assert.IsFalse(doors.Do("Syndicate dock", "open").IsDone);
            Assert.IsFalse(doors.Do("Hallway to Bar", "electrify").IsDone);
            Assert.IsFalse(doors.Do(null, null).IsDone);
            Assert.AreEqual(0, door.Uses);
        }

        [Test]
        public void BoltsItDidntDrop_ArentItsToLift()
        {
            FakeDoor door = new() { IsBolted = true };
            StationAiDoors doors = Doors(door);
            Assert.IsTrue(doors.Do("Hallway to Bar", "bolt").IsDone);
            Assert.IsNull(doors.LetGo());
            Assert.IsTrue(door.IsBolted);
        }

        [Test]
        public void ItHearsThatItLostADoor_AndListsIt()
        {
            FakeDoor door = new();
            StationAiDoors doors = Doors(door);
            doors.Do("Hallway to Bar", "bolt");
            CollectionAssert.Contains(doors.Standing, "Doors open or bolted now: Hallway to Bar (bolted by you).");
            door.IsLinked = false;
            Assert.AreEqual("You no longer have control of Hallway to Bar. Its state is unknown.", doors.Sense(0).Single().Text);
            Assert.AreEqual(0, doors.Sense(1).Count());
            CollectionAssert.AreEqual(new[] { "Doors open or bolted now: none that you know of.", "Doors you have no control of, so their state is unknown: Hallway to Bar." }, doors.Standing);
            door.IsLinked = true;
            Assert.AreEqual("You have control of Hallway to Bar again.", doors.Sense(2).Single().Text);
        }

        [Test]
        public void EveryOpenOrBoltedDoorIsListed_AndWhoseBoltsTheyAre()
        {
            FakeDoor mine = new(), theirs = new() { IsBolted = true }, open = new() { IsOpen = true }, stuck = new() { IsOpen = true, IsBolted = true };
            StationAiDoors doors = new(new[]
            {
                new StationAiKnownDoor("A", "everyone", false, mine), new StationAiKnownDoor("B", "everyone", true, theirs),
                new StationAiKnownDoor("C", "everyone", false, open), new StationAiKnownDoor("D", "everyone", false, stuck),
                new StationAiKnownDoor("E", "everyone", false, new FakeDoor()),
            });
            doors.Do("A", "bolt");
            CollectionAssert.AreEqual(new[] { "Doors open or bolted now: A (bolted by you); B (bolted, not by you); C (open); D (open and bolted, not by you)." }, doors.Standing);
            Assert.IsEmpty(doors.Sense(0), "the list is no news");
        }

        [Test]
        public void ADoorItCantRead_IsUnknownAndNeverShut()
        {
            FakeDoor cut = new() { IsBolted = true, IsLinked = false }, dark = new() { IsOpen = true, HasPower = false }, offLimits = new() { IsLinked = false };
            StationAiDoors doors = new(new[]
            {
                new StationAiKnownDoor("A", "everyone", false, cut), new StationAiKnownDoor("B", "everyone", false, dark),
                new StationAiKnownDoor("C", "everyone", true, offLimits),
            });
            CollectionAssert.AreEqual(new[]
            {
                "Doors open or bolted now: none that you know of.",
                "Doors you have no control of, so their state is unknown: A; C.", "Doors without power, so their state is unknown: B.",
            }, doors.Standing);
        }

        [Test]
        public void RoomsThatArentNormalAreListedWithReadings_AndUnreadOnesAsUnknown()
        {
            StationAiRoomReading[] rooms =
            {
                new("Bar", true, new string[0], new string[0]), new("Dock", true, new string[0], null),
                new("Kitchen", true, new string[0], new[] { "high temperature" }), new("Science", false, new string[0], null),
            };
            StationAiAlarms alarms = new(() => rooms, room => room == "Kitchen" ? "101 kPa, 412 °C" : null);
            Assert.IsEmpty(alarms.Sense(0));
            CollectionAssert.AreEqual(new[]
            {
                "Rooms in trouble now: Kitchen (high temperature).", "Rooms without power, so nothing there reports: Science.",
                "Rooms where nothing measures the air: Dock.",
            }, alarms.Standing);
            Assert.AreEqual("Trouble: high temperature. The air: 101 kPa, 412 °C.", alarms.About("Kitchen"), "the figures wait for a look");
            Assert.AreEqual("No alarm rings. Nothing there measures the air.", alarms.About("Dock"));
            Assert.AreEqual("It has no power, so its alarms report nothing.", alarms.About("Science"));
            Assert.IsNull(alarms.About("Attic"));

            rooms[2] = new StationAiRoomReading("Kitchen", true, new string[0], new string[0]);
            CollectionAssert.Contains(alarms.Standing, "Rooms in trouble now: none that you know of.", "read as it is asked");
            Assert.IsEmpty(alarms.Sense(100).ToList(), "and no news");
        }

        [Test]
        public void AnAlarmIsNewsOnceItHolds_AndWhenItClears()
        {
            Kitchen kitchen = new();
            StationAiAlarms alarms = Started(kitchen);
            kitchen.Dangers = new[] { "plasma in the air", "high temperature" };
            Assert.IsEmpty(alarms.Sense(20));
            StationAiReport report = alarms.Sense(23).Single();
            Assert.AreEqual("ALARM. Kitchen: high temperature, plasma in the air.", report.Text);
            Assert.IsTrue(report.IsDanger);
            CollectionAssert.Contains(alarms.Standing, "Rooms in trouble now: Kitchen (high temperature, plasma in the air).");

            kitchen.Dangers = new string[0];
            Assert.IsEmpty(alarms.Sense(26));
            Assert.IsEmpty(alarms.Sense(30), "one room's news, now and then");
            report = alarms.Sense(43).Single();
            Assert.AreEqual("Alarms in Kitchen have cleared.", report.Text);
            Assert.IsFalse(report.IsDanger);
        }

        [Test]
        public void AFireAlarmIsNewsAtOnce_ButNotEachTimeSomeonePullsIt()
        {
            Kitchen kitchen = new();
            StationAiAlarms alarms = Started(kitchen);
            kitchen.Dangers = new[] { "low oxygen" };
            Assert.IsEmpty(alarms.Sense(20));
            Assert.AreEqual("ALARM. Kitchen: low oxygen.", alarms.Sense(23).Single().Text);

            kitchen.Dangers = new[] { "low oxygen", StationAiAlarms.FireAlarm };
            StationAiReport report = alarms.Sense(24).Single();
            Assert.AreEqual("ALARM. Kitchen: fire alarm ringing, low oxygen.", report.Text, "news of the air doesn't hold it up");
            Assert.IsTrue(report.IsDanger);

            int news = 0;
            for (int now = 25; now < 85; now++)
            {
                kitchen.Dangers = now % 2 == 0 ? new[] { StationAiAlarms.FireAlarm } : new string[0];
                news += alarms.Sense(now).Count(told => told.IsDanger);
            }

            Assert.LessOrEqual(news, 3, "once in 20 seconds");
        }

        [Test]
        public void ThreeRoomsBurningOrAirlessAreTheWholeStationsDanger_OnceAndNotTheOnesThatAlwaysWere()
        {
            Dictionary<string, string[]> dangers = new() { ["Bar"] = new string[0], ["Dock"] = new string[0], ["Kitchen"] = new string[0], ["Vault"] = new[] { StationAiAlarms.LostAir } };
            StationAiAlarms alarms = new(() => dangers.Select(room => new StationAiRoomReading(room.Key, true, room.Value, new string[0])).ToList());
            StationAiAnnouncements announcements = new(alarms, () => null, _ => false);
            List<StationAiReport> Sense(double now)
            {
                alarms.Sense(now).ToList();
                return announcements.Sense(now).ToList();
            }

            for (int i = 0; i < 12; i++) Assert.IsEmpty(Sense(i));
            dangers["Bar"] = dangers["Dock"] = new[] { StationAiAlarms.FireAlarm };
            Assert.IsEmpty(Sense(20), "the vault never had air");
            Assert.IsNotNull(announcements.Take(new string[0], 20));
            dangers["Kitchen"] = new[] { StationAiAlarms.FireAlarm };
            StringAssert.Contains("Fire or lost air in 3 rooms at once: Bar; Dock; Kitchen.", Sense(21).Single().Text);
            Assert.IsEmpty(Sense(22));
            Assert.IsNull(announcements.Take(new string[0], 23));
            Assert.IsNotNull(announcements.Take(new string[0], 24), "said once");
        }

        [Test]
        public void ADarkRoomSaysNothing_NotThatAllIsWell()
        {
            Kitchen kitchen = new() { Dangers = new[] { "low pressure" } };
            StationAiAlarms alarms = Started(kitchen);
            Assert.IsEmpty(alarms.Sense(15), "what held as the round began is no news");
            kitchen.HasPower = false;
            kitchen.Dangers = new string[0];
            alarms.Sense(20).ToList();
            Assert.AreEqual("ALARM. Kitchen has lost power. Nothing in it reports to you.", alarms.Sense(23).Single().Text);
            CollectionAssert.AreEqual(new[] { "Rooms in trouble now: none that you know of.", "Rooms without power, so nothing there reports: Kitchen." }, alarms.Standing);

            StationAiAlarms told = new(kitchen.Read, fault: _ => "its APC doesn't answer");
            CollectionAssert.Contains(told.Standing, "Rooms without power, so nothing there reports: Kitchen (its APC doesn't answer).");
        }

        /// <summary>An operative's spawn marks an enemy base, and the AI must never be told of one.</summary>
        [TestCase("Firststation", "Unknown", "Armory", "Captain's Quarters")]
        [TestCase("classic-ministation", "Syndicate storage;Syndicate staging;Syndicate maintenance;Syndicate office;Syndicate dock")]
        public void AStationHidesItsEnemysRooms(string station, string hidden, params string[] offLimits)
        {
            // Saved inside a string: \" and \u0027 are the room list's own quotes and apostrophes.
            string json = File.ReadAllText($"Builds/Game/Data/StationTemplates/{station}.json").Replace("\\\"", "\"").Replace("\\u0027", "'");
            Dictionary<string, string> marks = new();
            foreach (Match room in Regex.Matches(json, "\"displayName\":\"([^\"]*)\"(?:(?!\"displayName).)*?\"aiAccess\":(\\d)")) marks[room.Groups[1].Value] = room.Groups[2].Value;
            foreach (string room in offLimits) Assert.AreEqual("1", marks[room], room);
            foreach (string room in hidden.Split(';')) Assert.AreEqual("2", marks[room], room);
            foreach (Match room in Regex.Matches(json, "\"displayName\":\"([^\"]*Syndicate[^\"]*)\"")) Assert.AreEqual("2", marks[room.Groups[1].Value], room.Groups[1].Value);
        }

        [Test]
        public void WhatNoCameraSeesIsUnseen_NotAbsent()
        {
            FakeEyes eyes = new();
            StationAiCameras cameras = new(eyes, new[] { "Kitchen", "Medbay", "Storage" });
            Assert.IsEmpty(cameras.Standing);
            Assert.AreEqual("Medbay. You see nobody there, but a camera doesn't cover every corner.", cameras.Look("medbay"));
            Assert.AreEqual("Kitchen has no camera. You cannot see who is there.", cameras.Look("Kitchen"));

            eyes.People.Add(new StationAiSighting(null, "Ana Reyes", "Kitchen", "Hallway to Kitchen", "Doctor"));
            eyes.People.Add(new StationAiSighting(null, "Milo Finch (as Ana Reyes)", "Medbay", null, ""));
            Assert.AreEqual("Kitchen has no camera. You see: Ana Reyes (by Hallway to Kitchen, Doctor).", cameras.Look("Kitchen"), "seen from across the way");
            Assert.AreEqual("You see: Ana Reyes (by Hallway to Kitchen, Doctor), in Kitchen; Milo Finch (as Ana Reyes) (away from the doors), in Medbay.", cameras.Look("Ana Reyes"));

            eyes.Hung[0] = new StationAiCameraReading("Medbay", true, false);
            eyes.People.Clear();
            Assert.AreEqual("Medbay: its cameras are out. You cannot see who is there.", cameras.Look("Medbay"));
            CollectionAssert.AreEqual(new[] { "Rooms whose cameras are all out: Medbay." }, cameras.Standing);
        }

        [Test]
        public void ADeadCameraIsNews_ALostPowerIsNot()
        {
            FakeEyes eyes = new();
            eyes.Hung.Add(new StationAiCameraReading("Medbay", true, true));
            StationAiCameras cameras = new(eyes, new[] { "Medbay", "Storage" });
            Assert.IsEmpty(cameras.Sense(0));
            eyes.Hung[1] = new StationAiCameraReading("Storage", true, false);
            Assert.IsEmpty(cameras.Sense(1), "the power alarm tells of that");

            eyes.Hung[0] = new StationAiCameraReading("Medbay", false, false);
            StationAiReport report = cameras.Sense(2).Single();
            Assert.AreEqual("A camera in Medbay went dead. 1 of 2 there are whole.", report.Text);
            Assert.IsFalse(report.IsDanger, "it doesn't wake it");
            eyes.Hung[0] = new StationAiCameraReading("Medbay", true, true);
            Assert.IsEmpty(cameras.Sense(3), "cut and mended over and over is told of now and then");
            Assert.AreEqual("A camera in Medbay is back. 2 of 2 there are whole.", cameras.Sense(30).Single().Text);
        }

        [Test]
        public void WithoutCamerasItSaysNothingOfThem()
        {
            FakeEyes eyes = new();
            eyes.Hung.Clear();
            StationAiCameras cameras = new(eyes, new[] { "Medbay" });
            Assert.IsNull(cameras.Whereabouts("acc", "Ana Reyes"));
            Assert.IsEmpty(cameras.Rooms);
            Assert.IsEmpty(cameras.Standing);
        }

        [Test]
        public void OpeningADoorLiftsTheFirelockAcrossIt()
        {
            FakeDoor door = new() { IsSealed = true };
            StationAiDeed deed = Doors(door).Do("Hallway to Bar", "open");
            Assert.IsTrue(deed.IsDone);
            Assert.IsTrue(door.IsOpen);
            StringAssert.StartsWith("You opened Hallway to Bar. You lifted the firelock across it", deed.Text);
        }

        [Test]
        public void ALookAtARoomNamesItsDoors()
        {
            StationAiDoors doors = new(new[]
            {
                new StationAiKnownDoor("Bar to Hallway", "everyone", false, new FakeDoor { IsSealed = true }, "Bar", "Hallway"),
                new StationAiKnownDoor("Hallway to Medbay", "everyone", false, new FakeDoor { HasPower = false }, "Hallway", "Medbay"),
            });
            Assert.AreEqual("Doors: Bar to Hallway (shut, a firelock is down across it).", doors.About("Bar"));
            StringAssert.Contains("Hallway to Medbay (no power)", doors.About("Hallway"));
            Assert.IsNull(doors.About("Attic"));
        }

        [Test]
        public void ABlackoutIsCutShort_WithTheBurningRoomFirst()
        {
            List<StationAiRoomReading> rooms = Enumerable.Range(10, 30).Select(i => new StationAiRoomReading("Room " + i, false, new string[0], null)).ToList();
            rooms.AddRange(Enumerable.Range(10, 15).Select(i => new StationAiRoomReading("Hall " + i, true, new string[0], new[] { "low temperature" })));
            rooms.Add(new StationAiRoomReading("Workshop", true, new[] { StationAiAlarms.FireAlarm }, new string[0]));
            string[] standing = new StationAiAlarms(() => rooms).Standing.ToArray();
            StringAssert.StartsWith("Rooms in trouble now: Workshop (fire alarm ringing); Hall 10 (low temperature);", standing[0]);
            StringAssert.EndsWith("; and 7 more.", standing[0]);
            StringAssert.EndsWith("Room 18; and 21 more.", standing[1]);
        }

        [Test]
        public void ARoomsAirIsWorkedByPlainOrders_AndPutBackWhenItLeaves()
        {
            FakeAir kitchen = new(), chamber = new() { Mode = AirAlarmPresetMode.Off };
            StationAiAir air = new(new[] { new StationAiKnownAir("Kitchen", false, kitchen), new StationAiKnownAir("Chamber", false, chamber), new StationAiKnownAir("Armory", true, new FakeAir()) });
            Assert.IsEmpty(air.Standing, "a chamber that was off as the round began is as it should be");
            Assert.AreEqual("Its vents and scrubbers: normal.", air.About("Chamber"));

            Assert.IsTrue(air.Do("kitchen", "Clean").IsDone);
            Assert.AreEqual(AirAlarmPresetMode.Contaminated, kitchen.Mode);
            CollectionAssert.AreEqual(new[] { "Rooms whose air handling was changed: Kitchen (cleaning out bad gas, by you)." }, air.Standing);
            Assert.IsTrue(air.Do("Chamber", "refill").IsDone);
            kitchen.Mode = AirAlarmPresetMode.Panic;
            StringAssert.Contains("Kitchen (taking all the air out, not by you)", air.Standing.Single());

            Assert.AreEqual("The air you had changed was set back to normal: Chamber.", air.LetGo());
            Assert.AreEqual(AirAlarmPresetMode.Off, chamber.Mode);
            Assert.AreEqual(AirAlarmPresetMode.Panic, kitchen.Mode, "somebody else's order stands");
            Assert.IsNull(air.LetGo());

            Assert.IsFalse(air.Do("Armory", "empty").IsDone, "off limits");
            Assert.IsFalse(air.Do("Attic", "clean").IsDone);
            Assert.IsFalse(air.Do("Kitchen", "open").IsDone);
            kitchen.HasPower = false;
            Assert.IsFalse(air.Do("Kitchen", "normal").IsDone);
        }

        // The game's own alarm, since a fake would only repeat what the test believes of it.
        [Test]
        public void ARoomItEmptied_IsPutBack_ThoughTheAlarmLostItsPower()
        {
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Structures/WallMounts/AirAlarm.prefab"));
            try
            {
                AirAlarmController alarm = root.GetComponent<AirAlarmController>();
                BasicPowerConsumer power = root.GetComponent<BasicPowerConsumer>();
                power.PowerStatus = PowerStatus.Powered;
                StationAiAir air = new(new[] { new StationAiKnownAir("Kitchen", false, new StationAiAirAlarm(() => new[] { alarm })) });
                Assert.IsTrue(air.Do("Kitchen", "silence").IsDone);
                Assert.IsTrue(air.Do("Kitchen", "empty").IsDone);
                power.PowerStatus = PowerStatus.Inactive;
                Assert.IsFalse(air.Do("Kitchen", "refill").IsDone, "its orders still need power");
                Assert.IsNotNull(air.LetGo());
                Assert.AreEqual(AirAlarmPresetMode.Filtering, alarm.ActiveMode);
                Assert.IsTrue(alarm.WarnsOnUnsafeAir);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ARefillEndsWhenTheRoomIsFull_ButNotSomebodyElses()
        {
            FakeAir bar = new() { PressureKpa = 20f }, dock = new() { PressureKpa = 120f };
            StationAiAir air = new(new[] { new StationAiKnownAir("Bar", false, bar), new StationAiKnownAir("Dock", false, dock) });
            air.Do("Bar", "refill");
            dock.Mode = AirAlarmPresetMode.Refill;
            Assert.IsEmpty(air.Sense(1));
            Assert.AreEqual(AirAlarmPresetMode.Refill, bar.Mode);
            bar.PressureKpa = 96f;
            StationAiReport report = air.Sense(2).Single();
            Assert.AreEqual("Bar is full of air again, so its vents went back to normal.", report.Text);
            Assert.IsFalse(report.IsDanger);
            Assert.AreEqual(AirAlarmPresetMode.Filtering, bar.Mode);
            Assert.AreEqual(AirAlarmPresetMode.Refill, dock.Mode);
            Assert.IsEmpty(air.Sense(3));
        }

        private static void AssertRefused(string deed, string why, System.Action<FakeDoor> breakIt)
        {
            FakeDoor door = new();
            breakIt(door);
            StationAiDeed result = Doors(door).Do("Hallway to Bar", deed);
            Assert.IsFalse(result.IsDone);
            Assert.AreEqual($"You could not {deed} Hallway to Bar: {why}.", result.Text);
            Assert.AreEqual(0, door.Uses);
        }

        private static StationAiDoors Doors(IStationAiDoor door) => new(new[] { new StationAiKnownDoor("Hallway to Bar", "everyone", false, door) });

        private static StationAiAlarms Started(Kitchen kitchen)
        {
            StationAiAlarms alarms = new(kitchen.Read);
            for (int i = 0; i < 12; i++) Assert.IsEmpty(alarms.Sense(i));
            return alarms;
        }

        private sealed class Kitchen
        {
            public bool HasPower = true;
            public string[] Dangers = new string[0];

            public IEnumerable<StationAiRoomReading> Read()
            {
                yield return new StationAiRoomReading("Kitchen", HasPower, Dangers, new string[0]);
            }
        }
    }
}
