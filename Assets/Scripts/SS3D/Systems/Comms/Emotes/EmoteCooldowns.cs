namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Server: how often one body may emote (comms.md §5a): one short wait between any two, heard or not. /tg/ (<c>/datum/emote</c>)
    /// waits longer after a heard one, which players read as lag.
    /// </summary>
    public sealed class EmoteCooldowns
    {
        public const float AnySeconds = 0.8f;

        private float _nextAny;

        /// <summary>Whether an emote may go out at <paramref name="now"/>; if so, the wait starts. A refused one starts none.</summary>
        public bool TryUse(float now)
        {
            if (now < _nextAny)
            {
                return false;
            }

            _nextAny = now + AnySeconds;
            return true;
        }
    }
}
