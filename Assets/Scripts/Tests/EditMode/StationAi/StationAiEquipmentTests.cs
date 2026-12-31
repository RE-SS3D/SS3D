using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.StationAi;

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
            AssertRefused("open", "a firelock is down across it", door => door.IsSealed = true);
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
            CollectionAssert.Contains(doors.Standing, "Doors you have bolted: Hallway to Bar.");
            door.IsLinked = false;
            Assert.AreEqual("You no longer have control of Hallway to Bar. Its state is unknown.", doors.Sense(0).Single().Text);
            Assert.AreEqual(0, doors.Sense(1).Count());
            CollectionAssert.AreEqual(new[] { "Doors you have bolted: none.", "Doors you have no control of: Hallway to Bar." }, doors.Standing);
            door.IsLinked = true;
            Assert.AreEqual("You have control of Hallway to Bar again.", doors.Sense(2).Single().Text);
        }

        [Test]
        public void AnAlarmIsNewsOnceItHolds_AndWhenItClears()
        {
            Kitchen kitchen = new();
            StationAiAlarms alarms = Started(kitchen);
            kitchen.Dangers = new[] { "high temperature", "fire alarm ringing" };
            Assert.IsEmpty(alarms.Sense(20));
            StationAiReport report = alarms.Sense(23).Single();
            Assert.AreEqual("ALARM. Kitchen: fire alarm ringing, high temperature.", report.Text);
            Assert.IsTrue(report.IsDanger);
            CollectionAssert.AreEqual(new[] { "Alarms now: Kitchen: fire alarm ringing, high temperature." }, alarms.Standing);

            kitchen.Dangers = new string[0];
            Assert.IsEmpty(alarms.Sense(26));
            Assert.IsEmpty(alarms.Sense(30), "one room's news, now and then");
            report = alarms.Sense(43).Single();
            Assert.AreEqual("Alarms in Kitchen have cleared.", report.Text);
            Assert.IsFalse(report.IsDanger);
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
            CollectionAssert.AreEqual(new[] { "Alarms now: none.", "Rooms without power, which tell you nothing: Kitchen." }, alarms.Standing);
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
                yield return new StationAiRoomReading("Kitchen", HasPower, Dangers);
            }
        }
    }
}
