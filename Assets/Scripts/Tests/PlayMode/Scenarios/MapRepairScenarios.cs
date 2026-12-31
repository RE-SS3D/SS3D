using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Systems.Entities;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a saved map that fails the round-start check refuses a normal start, and Edit Map Anyway still starts a round on it (as Extended, with the body on the deck) so its spawns can be added in the Map Editor (creative-mode §8; a tester's map saved without spawns could never be opened again) · Not cheaper because: needs the real start sequence, template load, validation and spawn on a live host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapRepairScenarios : ScenarioFixture
    {
        private const string NoSpawnsStation = "scenario-no-spawns";

        private static string NoSpawnsFile() =>
            Paths.GetPath(GamePaths.Data, true) + PersistencePaths.StationTemplates + "/" + NoSpawnsStation + ".json";

        [UnityTearDown]
        public IEnumerator DeleteNoSpawnsStation()
        {
            if (File.Exists(NoSpawnsFile()))
                File.Delete(NoSpawnsFile());
            yield break;
        }

        [UnityTest]
        public IEnumerator MapWithoutSpawns_RefusesAStart_ThenEditMapAnywayStartsItAsExtended()
        {
            ChangesRoom = true;
            WriteNoSpawnsStation();
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            ServerSettings settings = service.Current;
            settings.Map = NoSpawnsStation;
            settings.Mode = "Secret";
            service.ApplyServerSettingsForTesting(settings);
            ServerHelpers.SetPlayerReadiness(ServerHelpers.LocalCkey, true);

            Assert.IsFalse(rounds.ServerRoundAdminAction(RoundAdminAction.EditMapAnyway, InstanceFinder.ClientManager.Connection),
                "Edit Map Anyway is only offered once a start found the map unplayable");
            ServerHelpers.ChangeRoundState(true);
            yield return WaitFor(() => rounds.CurrentStationLoadState == StationLoadState.Unplayable,
                "the start loads the map and finds it unplayable", 30f);
            Assert.AreEqual(RoundState.Stopped, rounds.CurrentRoundState, "An unplayable map never reaches the countdown");

            Assert.IsTrue(rounds.ServerRoundAdminAction(RoundAdminAction.EditMapAnyway, InstanceFinder.ClientManager.Connection),
                "Edit Map Anyway is accepted for the unplayable map");
            yield return ServerHelpers.WaitForRoundState(RoundState.WarmingUp, 30f);
            Assert.IsTrue(rounds.IsExtendedRound, "The repair round runs as Extended, without the Nuke Ops it can't support");
            rounds.CmdRoundAdminAction(RoundAdminAction.ForceStart);
            yield return ServerHelpers.EmbarkPlayer(ServerHelpers.LocalCkey, 20f);

            Entity body = HostEntity;
            Assert.IsNotNull(body, "The admin gets a body to open the Map Editor with");
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Assert.IsTrue(tiles.QueryService.TryGetOccupancy(tiles.QueryService.WorldToTile(body.transform.position, tiles.CurrentMap.MapId),
                out TileOccupancy under) && under.HasPlenum && !under.HasWall && !under.IsDoor,
                $"With no spawn markers the body starts on walkable deck, not at {body.transform.position}");
        }

        // Guards: a voted map that can't start gives way to the one before it, and the start after that doesn't run the round reset under the station still standing, which would drop its objects' registrations · Not cheaper because: it is the real start sequence that loads, refuses and loads again
        [UnityTest]
        public IEnumerator VotedMapWithoutSpawns_GivesWayToTheOneBefore_AndTheNextStartResetsNothingUnderIt()
        {
            ChangesRoom = true;
            WriteNoSpawnsStation();
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            string before = service.Current.Map;
            Assert.IsTrue(service.ServerSetVotedMap(NoSpawnsStation), "The players pick the station without spawns");
            ServerHelpers.SetPlayerReadiness(ServerHelpers.LocalCkey, true);
            ServerHelpers.ChangeRoundState(true);
            yield return WaitFor(() => service.Current.Map == before, "it can't start, and the map before it is back", 30f);
            Assert.AreEqual(RoundState.Stopped, rounds.CurrentRoundState);
            Assert.Greater(SubSystems.Get<TileSubSystem>().CurrentMap.ChunkCount, 0, "Its station is still up");

            IReadOnlyList<ResetCount> lastReset = SessionScope.LastRoundReset;
            ServerHelpers.ChangeRoundState(true);
            yield return ServerHelpers.WaitForRoundState(RoundState.WarmingUp, 60f);
            string dropped = string.Join(", ", SessionScope.LastRoundReset.Where(reset => reset.Count > 0).Select(reset => $"{reset.Name} {reset.Count}"));
            Assert.AreSame(lastReset, SessionScope.LastRoundReset, $"The next start resets nothing while that station stands: {dropped}");
            Assert.AreEqual(StationLoadState.Ready, rounds.CurrentStationLoadState);
        }

        // Guards: a map voted for while another one is loading survives that one's failure, and is an ordinary choice once a round has started on it · Not cheaper because: the start sequence has to tell the settings which map failed and which one started
        [UnityTest]
        public IEnumerator MapVotedForWhileAnotherLoads_KeepsItsTry_AndIsForgottenOnceARoundStartsOnIt()
        {
            ChangesRoom = true;
            WriteNoSpawnsStation();
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            ServerSettings settings = service.Current;
            string voted = settings.Map;
            settings.Map = NoSpawnsStation;
            service.ApplyServerSettingsForTesting(settings);
            ServerHelpers.SetPlayerReadiness(ServerHelpers.LocalCkey, true);
            ServerHelpers.ChangeRoundState(true);
            yield return WaitFor(() => rounds.CurrentStationLoadState == StationLoadState.Loading, "the admin's map is loading");
            Assert.IsTrue(service.ServerSetVotedMap(voted), "The vote closes meanwhile");
            yield return ServerHelpers.WaitForRoundState(RoundState.Stopped, 30f);
            Assert.AreEqual(voted, service.Current.Map, "The voted map wasn't the one that failed");
            Assert.AreEqual(StationLoadState.Unplayable, rounds.CurrentStationLoadState);

            ServerHelpers.ChangeRoundState(true);
            yield return ServerHelpers.WaitForRoundState(RoundState.WarmingUp, 60f);
            Assert.AreEqual(voted, rounds.StationName);
            Assert.IsFalse(service.DropVotedMap(voted), "It has had its try: if it failed now, the server would wait for an admin");
            Assert.AreEqual(voted, service.Current.Map);
        }

        // Guards: once an admin saves settings, the voted map is their choice and its failure doesn't undo it · Not cheaper because: it is the real save, from an admin's client, and the real start that fails
        [UnityTest]
        public IEnumerator VotedMapAnAdminSaved_StaysWhenItCannotStart()
        {
            ChangesRoom = true;
            WriteNoSpawnsStation();
            yield return ServerHelpers.StopRound();
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            Assert.IsTrue(service.ServerSetVotedMap(NoSpawnsStation), "The players pick the station without spawns");
            ServerSettings saved = service.Current;
            saved.RoundLengthMinutes++;
            service.CmdSaveServerSettings(saved);
            yield return WaitFor(() => service.Current.RoundLengthMinutes == saved.RoundLengthMinutes, "the admin's settings are saved");
            ServerHelpers.SetPlayerReadiness(ServerHelpers.LocalCkey, true);
            ServerHelpers.ChangeRoundState(true);
            yield return WaitFor(() => rounds.CurrentStationLoadState == StationLoadState.Loading, "it is loading");
            yield return ServerHelpers.WaitForRoundState(RoundState.Stopped, 30f);
            Assert.AreEqual(NoSpawnsStation, service.Current.Map, "The admin chose it, so it is theirs to change");
            Assert.AreEqual(StationLoadState.Unplayable, rounds.CurrentStationLoadState);
        }

        private static void WriteNoSpawnsStation()
        {
            PersistenceEnvelope envelope = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(Path.GetFullPath(RoomFixturePath)));
            PersistenceChunk spawns = envelope.chunks.Single(chunk => chunk.contributorId == "spawn-points");
            spawns.payloadJson = "{\"records\":[]}";
            File.WriteAllText(NoSpawnsFile(), JsonUtility.ToJson(envelope));
        }
    }
}
