using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// When an emitter fires (/tg/ <c>singularity/emitter.dm</c> <c>fire_beam</c>, stock T1 laser): the first shot
    /// comes <see cref="MaximumDelay"/> after switching on, then shots come in bursts of four, 2 s apart, with a
    /// random 2–10 s pause after each burst. A better micro laser shortens both delays (<see cref="LaserTier"/>). As in /tg/, the wait counts from the last shot whether or not there
    /// is power, so an emitter that was overdue fires as soon as its power comes back.
    /// </summary>
    public sealed class EmitterCadence
    {
        /// <summary>/tg/ <c>maximum_fire_delay</c> at T1: 12 − 2 × 1 s.</summary>
        public const float MaximumDelay = 10f;

        /// <summary>/tg/ <c>minimum_fire_delay</c> at T1: 2.4 − 0.4 × 1 s.</summary>
        public const float MinimumDelay = 2f;

        /// <summary>/tg/: the shots inside a burst, 20 deciseconds apart.</summary>
        public const float BurstDelay = 2f;

        /// <summary>/tg/: <c>shot_number < 3</c> gives a short delay, so a burst is four shots.</summary>
        public const int ShotsPerBurst = 4;

        private float _sinceLastShot;
        private float _delay = MaximumDelay;
        private int _shotNumber;
        private int _laserTier = 1;

        /// <summary>
        /// The micro laser's grade (/tg/ <c>emitter.dm</c> <c>RefreshParts</c>): the long wait is 12 − 2 × grade s and the
        /// shortest pause 2.4 − 0.4 × grade s, so grade 1 gives <see cref="MaximumDelay"/> and <see cref="MinimumDelay"/>.
        /// </summary>
        public int LaserTier
        {
            get => _laserTier;
            set => _laserTier = Mathf.Max(1, value);
        }

        public float MaxDelay => 12f - 2f * _laserTier;

        public float MinDelay => 2.4f - 0.4f * _laserTier;

        /// <summary>Seconds left before the next shot is due.</summary>
        public float UntilNextShot => Mathf.Max(0f, _delay - _sinceLastShot);

        /// <summary>/tg/ <c>set_on</c>: switching on restarts the long wait and the burst.</summary>
        public void Reset()
        {
            _sinceLastShot = 0f;
            _delay = MaxDelay;
            _shotNumber = 0;
        }

        /// <summary>
        /// Runs the clock for <paramref name="seconds"/> of an emitter that is on. True when a shot goes out now:
        /// it's due and <paramref name="canFire"/> (bolted and powered).
        /// </summary>
        public bool Advance(float seconds, bool canFire, System.Random random)
        {
            _sinceLastShot += seconds;
            // A hair of slack so 0.2 s ticks summed in floats land on the 2 s and 10 s marks.
            if (!canFire || _sinceLastShot < _delay - 0.001f)
                return false;

            _sinceLastShot = 0f;
            _delay = NextDelay(random);
            return true;
        }

        private float NextDelay(System.Random random)
        {
            if (_shotNumber < ShotsPerBurst - 1)
            {
                _shotNumber++;
                return BurstDelay;
            }

            _shotNumber = 0;
            return Mathf.Lerp(MinDelay, MaxDelay, (float)random.NextDouble());
        }
    }
}
