using Coimbra.Services.Events;
using SS3D.Systems.Entities.Events;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Server: welcomes the crew once they all have a body. Round-start spawns are spread over frames and only worn headsets
    /// hear an announcement, so one sent as the round turns Ongoing misses everyone but the first player.
    /// </summary>
    public partial class CommsSubSystem
    {
        private const string WelcomeText = "Welcome to the station crew, enjoy your stay.";

        private void ListenForRoundStartSpawns() => AddHandle(InitialPlayersSpawned.AddListener(HandleInitialPlayersSpawned));

        private void HandleInitialPlayersSpawned(ref EventContext context, in InitialPlayersSpawned e) =>
            SendAnnouncement(WelcomeText, CommsAudioTrackIds.StationWelcome, isSoundSpeech: true);
    }
}
