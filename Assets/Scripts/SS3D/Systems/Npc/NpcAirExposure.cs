using System;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature that needs air (npcs.md §8): once a second it reads its tile, and while the air there is dangerous
    /// (<c>AirHazard</c> Danger: low oxygen, toxins, bad pressure or temperature, vacuum) it loses
    /// <see cref="NpcProfile.AtmosDamagePerSecond"/> for that second (/tg/ <c>basic.dm</c> <c>unsuitable_atmos_damage</c>).
    /// Timed by <c>NpcSubSystem.Now</c>, so the editor pause holds it; a sleeping creature isn't read at all.
    /// A creature that needs no air still burns in a gas fire.
    /// </summary>
    public sealed class NpcAirExposure
    {
        public const float SampleSeconds = 1f;

        private readonly float _damagePerSecond;
        private float _nextSampleAt = float.NegativeInfinity;

        public NpcAirExposure(float damagePerSecond)
        {
            _damagePerSecond = damagePerSecond;
        }

        public bool NeedsAir => _damagePerSecond > 0f;

        /// <summary>
        /// The damage to apply now: one second's worth when a sample is due and the air is dangerous, else 0. A creature
        /// that needs no air (a carp) is only hurt by fire: <paramref name="fireDamage"/> says what a second of it takes.
        /// </summary>
        public float Tick(float now, Func<bool> isDangerous, Func<float> fireDamage = null)
        {
            if ((!NeedsAir && fireDamage == null) || now < _nextSampleAt)
            {
                return 0f;
            }

            // The first read sets the rhythm; one that comes late (a creature that slept) isn't paid back.
            bool first = float.IsNegativeInfinity(_nextSampleAt);
            _nextSampleAt = now + SampleSeconds;
            if (first)
            {
                return 0f;
            }

            if (!NeedsAir)
            {
                return fireDamage() * SampleSeconds;
            }

            return isDangerous() ? _damagePerSecond * SampleSeconds : 0f;
        }
    }
}
