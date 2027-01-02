using FishNet.Broadcast;
using SS3D.Systems.IdAccess;
using System;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Non-positional comms line (radio / announcement). Plain text — presentation formats from
    /// channel id + sender on each client.
    /// </summary>
    [Serializable]
    public struct CommsMessage : IBroadcast
    {
        public string ChannelId;
        public string Sender;
        public string Text;
        public CommsChannelKind Kind;

        /// <summary>
        /// Optional follow-up <c>AssetDatabases.Sounds</c> id started with the announcement banner
        /// after <see cref="CommsAudioTrackIds.StationAnnounce"/> finishes. Empty = chime then
        /// banner only (no second clip). On a private feed line it plays once as the line appears.
        /// </summary>
        public string SoundId;

        /// <summary><see cref="SoundId"/> is a recorded announcer talking, which the station voice replaces, rather than an alarm.</summary>
        public bool IsSoundSpeech;

        /// <summary>
        /// A player's announcement: the job on the ID they present, which signs the banner after their name
        /// (<see cref="AnnouncementSignature"/>). Empty with no ID, and on radio and station messages.
        /// </summary>
        public string SenderJob;

        /// <summary>The department of <see cref="SenderJob"/>, which colours it; <see cref="Department.None"/> for none.</summary>
        public Department SenderDepartment;
    }
}
