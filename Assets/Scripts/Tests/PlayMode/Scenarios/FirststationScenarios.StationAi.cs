using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    public partial class FirststationScenarios
    {
        // Guards: on the shipped map its core has power in a room it can't lock, every holopad stands in a room the station AI knows and has power, a calm station reads
        // as a few short lines, and it reads why a room is
        // dark from its APC, and its orders reach a room's vents and scrubbers (ai-cyborgs.md §3, §10) · Not cheaper
        // because: the rooms, doors, pads, APCs and vents are the map's
        [UnityTest]
        public IEnumerator TheStationAi_ReadsFirststationBriefly_AndWorksItsAir()
        {
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            IReadOnlyList<HoloPad> pads = SceneRegistry<HoloPad>.All;
            Assert.Greater(pads.Count, 50);
            foreach (HoloPad pad in pads) Assert.IsNotNull(survey.RoomOf(pad.Placed), $"the room of the pad at {pad.transform.position}");
            yield return WaitFor(() => pads.All(pad => pad.IsWorking), "every pad has power", 20f);
            yield return WaitFor(() => survey.ReadAlarms().Count(room => room.HasPower && room.Air != null) > 40, "the air alarms measure", 20f);

            Assert.AreEqual("AI Core", survey.RoomOf(survey.Core.Placed));
            Assert.IsTrue(survey.Core.HasPower, "its core has power");
            StationAiKnownDoor coreDoor = survey.Doors.Single(door => door.Room == "AI Core" || door.Other == "AI Core");
            Assert.IsTrue(coreDoor.IsOffLimits);
            StringAssert.Contains("Captain", coreDoor.OpenedBy);
            StringAssert.DoesNotContain("everyone", coreDoor.OpenedBy);

            StationAiDoors doors = new(survey.Doors);
            StationAiApcs apcs = new(survey.Rooms, survey.ReadApc);
            StationAiAlarms alarms = new(survey.ReadAlarms, survey.MeasureAir, apcs.Fault);
            StationAiAir air = new(survey.Air);
            StationAiMachines machines = new(survey.MachinesIn);
            IStationSense[] senses = { alarms, apcs, air, doors, new StationAiPower(StationAiSurvey.PowerSupply), machines };
            string now = string.Join("\n", senses.SelectMany(sense => sense.Standing));
            string About(string room) => room + ". " + string.Join(" ", senses.Select(sense => sense.About(room)).Where(about => about != null));
            Debug.Log($"[StationAi] {survey.Rooms.Count} rooms, {survey.Doors.Count} doors\nNOW\n{now}\nLOOKS\n{About("Kitchen")}\n{About("Supermatter")}\n{About("Left Wing Hallway")}");
            Assert.Less(now.Length, 1500, now);
            StringAssert.Contains("supermatter crystal", About("Supermatter"));

            StringAssert.Contains("Its APC: its breakers are on; cell ", About("Kitchen"));
            ApcController apc = ApcOf("Kitchen");
            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Off);
            yield return WaitFor(() => alarms.Standing.Any(line => line.Contains("Kitchen (the equipment breaker on its APC is off)")), "the AI reads why the Kitchen is dark", 5f);
            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Auto);
            yield return WaitFor(() => survey.ReadAlarms().Single(room => room.Room == "Kitchen") is { HasPower: true, Air: not null }, "the Kitchen has power again", 20f);

            StationAiKnownAir kitchen = survey.Air.Single(room => room.Room == "Kitchen");
            AirAlarmPresetMode usual = kitchen.Air.Mode;
            Assert.IsTrue(air.Do("Kitchen", "empty").IsDone);
            Assert.AreEqual(AirAlarmPresetMode.Panic, kitchen.Air.Mode);
            StringAssert.Contains("Kitchen (taking all the air out, by you)", air.Standing.Single());
            StringAssert.Contains("Kitchen", air.LetGo());
            Assert.AreEqual(usual, kitchen.Air.Mode);
        }

        // Guards: a round on the shipped map starts with power for 10 to 15 minutes, its generators off, and the station AI
        // doesn't read the start as a blackout (electricity.md §2) · Not cheaper because: the load, solar and batteries are
        // the map's
        [UnityTest]
        public IEnumerator Firststation_StartsWithPowerForTenToFifteenMinutes()
        {
            const float Seconds = 20f;
            StationAiPower power = new(StationAiSurvey.PowerSupply);
            ElectricitySubSystem grid = SubSystems.Get<ElectricitySubSystem>();
            Assert.IsTrue(grid.TryReadMainGrid(out float before, out float capacity, out _));
            float start = Time.time;
            while (Time.time - start < Seconds)
            {
                Assert.IsEmpty(power.Sense(Time.time - start), "no power alarm");
                yield return null;
            }

            grid.TryReadMainGrid(out float after, out _, out float made);
            float minutes = capacity * 0.25f / ((before - after) / (Time.time - start) * 60f);
            string now = string.Join(" ", power.Standing);
            Debug.Log($"[Power] {before:0.0} to {after:0.0} of {capacity:0.0} kWh, made {made:0} kW: {minutes:0.0} minutes from 25 %. {now}");
            Assert.That(minutes, Is.InRange(10f, 15f));
        }

        private static ApcController ApcOf(string room)
        {
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            Assert.IsTrue(areas.TryGetAreaApc(areas.GetAllAreas().Single(area => area.DisplayName == room).Id, out IApcChannelSource apc));
            return (ApcController)apc;
        }
    }
}
