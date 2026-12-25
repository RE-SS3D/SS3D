using System;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// One body's hunger and every rule about it (hunger.md §2–§4): it builds by a point a minute, food takes it away, and a
    /// full body can't eat until it is back at neutral. Pure; <see cref="HungerController"/> keeps it on the server.
    /// </summary>
    public struct HungerState
    {
        /// <summary>As full as a body gets.</summary>
        public const int Full = -10;

        /// <summary>Where a body starts, and where a full one may eat again.</summary>
        public const int Neutral = 0;

        /// <summary>Hunger builds no further than this.</summary>
        public const int Max = 30;

        public const int SlightlyFrom = 10;
        public const int ModeratelyFrom = 20;
        public const int VeryFrom = Max;

        /// <summary>The pace of hunger. The number to retune when round lengths change (hunger.md §1).</summary>
        public const float SecondsPerPoint = 60f;

        public const float SlightlySpeedFactor = 0.95f;
        public const float ModeratelySpeedFactor = 0.9f;
        public const float VerySpeedFactor = 0.8f;

        private float _seconds;

        /// <summary><see cref="Full"/> to <see cref="Max"/>.</summary>
        public int Value { get; private set; }

        /// <summary>Ate to <see cref="Full"/> and isn't back at <see cref="Neutral"/> yet: it can't eat.</summary>
        public bool IsFull { get; private set; }

        public HungerStage Stage => StageOf(Value);

        public static HungerStage StageOf(int value) =>
            value >= VeryFrom ? HungerStage.Very
            : value >= ModeratelyFrom ? HungerStage.Moderately
            : value >= SlightlyFrom ? HungerStage.Slightly
            : HungerStage.NotHungry;

        /// <summary>World speed scale for a stage.</summary>
        public static float SpeedFactor(HungerStage stage) => stage switch
        {
            HungerStage.Slightly => SlightlySpeedFactor,
            HungerStage.Moderately => ModeratelySpeedFactor,
            HungerStage.Very => VerySpeedFactor,
            _ => 1f,
        };

        /// <summary>A body at <paramref name="value"/>, held to the scale; at <see cref="Full"/> it is full.</summary>
        public static HungerState At(int value)
        {
            int held = Math.Clamp(value, Full, Max);
            return new HungerState { Value = held, IsFull = held == Full };
        }

        /// <summary><paramref name="seconds"/> pass.</summary>
        public void Tick(float seconds)
        {
            _seconds += seconds;
            while (_seconds >= SecondsPerPoint)
            {
                _seconds -= SecondsPerPoint;
                Value = Math.Min(Max, Value + 1);
            }

            if (Value >= Neutral)
            {
                IsFull = false;
            }
        }

        /// <summary>
        /// Eats <paramref name="nutrition"/> points' worth; what would go past <see cref="Full"/> is wasted. False, changing
        /// nothing, when the body is full. The time already counted toward the next point stands.
        /// </summary>
        public bool TryEat(int nutrition)
        {
            if (IsFull)
            {
                return false;
            }

            Value = Math.Max(Full, Value - Math.Max(0, nutrition));
            IsFull = Value == Full;
            return true;
        }
    }
}
