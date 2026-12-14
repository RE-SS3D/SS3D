using SS3D.Systems.Tile;

namespace SS3D.Systems.Audio
{
    /// <summary>What the feet step in: bare, shod (shoes, or a sealed suit over them) or magboots holding to the deck.</summary>
    public enum FootwearKind : byte
    {
        Barefoot = 0,
        Shod = 1,
        Magboots = 2,
    }

    /// <summary>One footfall's clips, loudness (0..1) and how far it carries past the usual reach, metres.</summary>
    public readonly struct FootstepSound
    {
        public FootstepSound(string[] clips, float volume, float extraRange)
        {
            Clips = clips;
            Volume = volume;
            ExtraRange = extraRange;
        }

        public string[] Clips { get; }
        public float Volume { get; }
        public float ExtraRange { get; }
    }

    /// <summary>
    /// Picks a footfall's sound from the floor and the footwear, after /tg/station's footstep tables (<c>footsteps.dm</c>):
    /// shoes and bare feet each have a set per floor, at /tg/'s relative volume and range. Bare feet on plating or a catwalk
    /// take the hard-floor set, and grass and dirt sound the same either way. Magboots take /tg/'s heavy step everywhere
    /// (armor.md §6: they change your footsteps). Pure, for tests.
    /// </summary>
    public static class FootstepSounds
    {
        /// <summary>/tg/'s 100: plating, wood, a catwalk; the rest are quieter.</summary>
        private const float Full = 1f;
        private const float Soft = 0.75f;
        private const float Bare = 0.8f;

        /// <summary>The heavy clank clips are about 6 dB hotter and twice as long as a plating step, so play them at half.</summary>
        private const float Magboot = 0.5f;

        public static FootstepSound For(FootstepSurface surface, FootwearKind footwear)
        {
            return footwear switch
            {
                FootwearKind.Magboots => new FootstepSound(FootstepAudioTrackIds.Heavy, Magboot, 0f),
                FootwearKind.Barefoot => Barefoot(surface),
                _ => Shod(surface),
            };
        }

        private static FootstepSound Shod(FootstepSurface surface)
        {
            return surface switch
            {
                FootstepSurface.Plating => new FootstepSound(FootstepAudioTrackIds.Plating, Full, 1f),
                FootstepSurface.Wood => new FootstepSound(FootstepAudioTrackIds.Wood, Full, 0f),
                FootstepSurface.Carpet => new FootstepSound(FootstepAudioTrackIds.Carpet, Soft, -1f),
                FootstepSurface.Catwalk => new FootstepSound(FootstepAudioTrackIds.Catwalk, Full, 1f),
                FootstepSurface.Grass => new FootstepSound(FootstepAudioTrackIds.Grass, Soft, 0f),
                FootstepSurface.Sand => new FootstepSound(FootstepAudioTrackIds.Asteroid, Soft, 0f),
                _ => new FootstepSound(FootstepAudioTrackIds.Floor, Soft, -1f),
            };
        }

        private static FootstepSound Barefoot(FootstepSurface surface)
        {
            return surface switch
            {
                FootstepSurface.Wood => new FootstepSound(FootstepAudioTrackIds.WoodBarefoot, Bare, -1f),
                FootstepSurface.Carpet => new FootstepSound(FootstepAudioTrackIds.CarpetBarefoot, Soft, -2f),
                FootstepSurface.Grass => new FootstepSound(FootstepAudioTrackIds.Grass, Soft, 0f),
                FootstepSurface.Sand => new FootstepSound(FootstepAudioTrackIds.Asteroid, Soft, 0f),
                _ => new FootstepSound(FootstepAudioTrackIds.HardBarefoot, Bare, -1f),
            };
        }
    }
}
