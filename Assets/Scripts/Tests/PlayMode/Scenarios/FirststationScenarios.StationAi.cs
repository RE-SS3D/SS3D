using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    public partial class FirststationScenarios
    {
        // Guards: on the shipped map every holopad stands in a room the station AI knows and has power, a calm station reads
        // as a few short lines, and its orders reach a room's vents and scrubbers (ai-cyborgs.md §3, §10) · Not cheaper
        // because: the rooms, doors, pads and vents are the map's
        [UnityTest]
        public IEnumerator TheStationAi_ReadsFirststationBriefly_AndWorksItsAir()
        {
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            IReadOnlyList<HoloPad> pads = SceneRegistry<HoloPad>.All;
            Assert.Greater(pads.Count, 50);
            foreach (HoloPad pad in pads) Assert.IsNotNull(survey.RoomOf(pad.Placed), $"the room of the pad at {pad.transform.position}");
            yield return WaitFor(() => pads.All(pad => pad.IsWorking), "every pad has power", 20f);
            yield return WaitFor(() => survey.ReadAlarms().Count(room => room.HasPower && room.Air != null) > 40, "the air alarms measure", 20f);

            StationAiDoors doors = new(survey.Doors);
            StationAiAlarms alarms = new(survey.ReadAlarms, survey.MeasureAir);
            StationAiAir air = new(survey.Air);
            StationAiMachines machines = new(survey.MachinesIn);
            IStationSense[] senses = { alarms, air, doors, new StationAiPower(StationAiSurvey.PowerSupply), machines };
            string now = string.Join("\n", senses.SelectMany(sense => sense.Standing));
            string About(string room) => room + ". " + string.Join(" ", senses.Select(sense => sense.About(room)).Where(about => about != null));
            Debug.Log($"[StationAi] {survey.Rooms.Count} rooms, {survey.Doors.Count} doors\nNOW\n{now}\nLOOKS\n{About("Kitchen")}\n{About("Supermatter")}\n{About("Left Wing Hallway")}");
            Assert.Less(now.Length, 1500, now);
            StringAssert.Contains("supermatter crystal", About("Supermatter"));

            StationAiKnownAir kitchen = survey.Air.Single(room => room.Room == "Kitchen");
            AirAlarmPresetMode usual = kitchen.Air.Mode;
            Assert.IsTrue(air.Do("Kitchen", "empty").IsDone);
            Assert.AreEqual(AirAlarmPresetMode.Panic, kitchen.Air.Mode);
            StringAssert.Contains("Kitchen (taking all the air out, by you)", air.Standing.Single());
            StringAssert.Contains("Kitchen", air.LetGo());
            Assert.AreEqual(usual, kitchen.Air.Mode);
        }
    }
}
