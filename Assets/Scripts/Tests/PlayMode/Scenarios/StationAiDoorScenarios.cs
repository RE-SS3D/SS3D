using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the station AI reads the test room's airlock from the map under a name, opens, bolts and unbolts it with its
    // name in the door's log, loses it when its AI wire is cut, and lets go of its bolts; a hidden room leaves its door out
    // (Documents/architecture/2026-12_station-ai.md Phase 2, StationAiSurvey, StationAiAirlock) · Not cheaper because: needs
    // a powered airlock with its wiring, and the map's rooms
    [Category(TestCategories.Scenarios)]
    public class StationAiDoorScenarios : ScenarioFixture
    {
        private const string Name = "Meridian";

        [UnityTest]
        public IEnumerator ItWorksADoor_UntilItsWireIsCut()
        {
            AirLockOpener airlock = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => airlock.IsPowered, "the door's APC powers it");
            yield return WaitFor(() => !airlock.IsOpen, "it is shut", 10f);
            StationAiSurvey survey = Survey();
            StationAiKnownDoor known = survey.Doors.Single();
            StationAiDoors doors = new(survey.Doors);

            Assert.IsTrue(doors.Do(known.Name, "open").IsDone);
            Assert.IsTrue(airlock.IsOpen);
            StringAssert.Contains(Name, airlock.GetComponent<AirLockAccessGate>().AuthLogDevice.AuthLog.GetEntriesNewestFirst()[0].RequesterName);
            yield return WaitFor(() => !airlock.IsOpen, "it shuts by itself", 15f);

            Assert.IsTrue(doors.Do(known.Name, "bolt").IsDone);
            Assert.IsTrue(airlock.IsBolted);
            Assert.IsFalse(doors.Do(known.Name, "open").IsDone, "bolted");
            Assert.IsTrue(doors.Do(known.Name, "unbolt").IsDone);
            Assert.IsFalse(airlock.IsBolted);

            MachineWiring wiring = airlock.GetComponent<MachineWiring>();
            airlock.GetComponent<MaintenancePanel>().ServerSetOpen(true);
            int wire = WireSets.For(WireKind.Airlock).ToList().FindIndex(spec => spec.Job == WireJob.Ai);
            Assert.IsTrue(wiring.ServerAct(Body, WireVerb.Cut, wire).Done);
            StringAssert.Contains("no control", doors.Do(known.Name, "open").Text);
            Assert.IsFalse(airlock.IsOpen);

            Assert.IsTrue(wiring.ServerAct(Body, WireVerb.Mend, wire).Done);
            airlock.GetComponent<MaintenancePanel>().ServerSetOpen(false);
            Assert.IsTrue(doors.Do(known.Name, "bolt").IsDone);
            doors.LetGo();
            Assert.IsFalse(airlock.IsBolted, "its bolts go with it");
        }

        [UnityTest]
        public IEnumerator AHiddenRoom_IsNowhereInWhatItKnows()
        {
            yield return null;
            AreaRecord[] rooms = SubSystems.Get<AreaSubSystem>().GetAllAreas().ToArray();
            AreaAiAccess[] before = rooms.Select(room => room.AiAccess).ToArray();
            try
            {
                foreach (AreaRecord room in rooms) room.AiAccess = AreaAiAccess.Hidden;
                StationAiSurvey survey = Survey();
                Assert.IsEmpty(survey.Rooms);
                Assert.IsEmpty(survey.Doors);
                Assert.IsEmpty(survey.ReadAlarms());
            }
            finally
            {
                for (int i = 0; i < rooms.Length; i++) rooms[i].AiAccess = before[i];
            }
        }

        private static StationAiSurvey Survey() => new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), Name);
    }
}
