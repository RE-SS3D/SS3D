using System;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// What a jukebox is playing, synced as one value so a client never sees the song change apart from its start.
    /// Every client plays from this, so power loss, song changes and late observers all land on the server's state.
    /// </summary>
    public struct JukeboxPlayback : IEquatable<JukeboxPlayback>
    {
        public bool IsOn;

        /// <summary>Index into the jukebox's song list.</summary>
        public int Song;

        /// <summary>Server tick the current song started on, so a late observer joins it partway through.</summary>
        public uint StartTick;

        public JukeboxPlayback(bool isOn, int song, uint startTick)
        {
            IsOn = isOn;
            Song = song;
            StartTick = startTick;
        }

        public JukeboxPlayback Stopped() => new(false, Song, StartTick);

        /// <summary>The next song in a list of <paramref name="songCount"/>, starting now.</summary>
        public JukeboxPlayback NextSong(int songCount, uint nowTick) =>
            new(IsOn, songCount > 0 ? (Song + 1) % songCount : 0, nowTick);

        public bool Equals(JukeboxPlayback other) =>
            IsOn == other.IsOn && Song == other.Song && StartTick == other.StartTick;

        public override bool Equals(object obj) => obj is JukeboxPlayback other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(IsOn, Song, StartTick);
    }
}
