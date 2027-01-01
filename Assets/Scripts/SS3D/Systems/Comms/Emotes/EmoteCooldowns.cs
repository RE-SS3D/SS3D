namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Server: how often one body may emote, as /tg/ has it (<c>/datum/emote</c>): a moment between any two, longer between two
    /// that are heard, and longest before the same heard one again (<see cref="EmoteDefinition.RepeatSeconds"/>).
    /// </summary>
    public sealed class EmoteCooldowns
    {
        public const float AnySeconds = 0.8f;
        public const float HeardSeconds = 2f;

        /// <summary>When each emote may be repeated, by its number.</summary>
        private readonly float[] _repeatAt = new float[byte.MaxValue + 1];
        private float _nextAny;
        private float _nextHeard;

        /// <summary>Whether <paramref name="emote"/> may go out at <paramref name="now"/>; if so, its waits start. A refused one starts none.</summary>
        public bool TryUse(EmoteDefinition emote, float now)
        {
            if (now < _nextAny || (emote.Heard && now < _nextHeard) || now < _repeatAt[(byte)emote.Id])
            {
                return false;
            }

            _nextAny = now + AnySeconds;
            _repeatAt[(byte)emote.Id] = now + emote.RepeatSeconds;
            if (emote.Heard)
            {
                _nextHeard = now + HeardSeconds;
            }

            return true;
        }
    }
}
