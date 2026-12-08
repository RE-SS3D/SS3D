using SS3D.Systems.Atmospherics;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Whether the wind floors a standing body: it must blow at <see cref="AtmosWind.KnockdownSpeed"/> for
    /// <see cref="AtmosWind.KnockdownExposureSeconds"/>, and a body that just got up has
    /// <see cref="AtmosWind.GetUpGraceSeconds"/> to get clear before it can fall again. Fed one sample per atmos
    /// tick on the server (<see cref="Ragdoll.ServerApplyWind"/>). Pure, so EditMode tests it (<c>WindFootingTests</c>).
    /// </summary>
    public struct WindFooting
    {
        private bool _inGust;
        private float _gustStart;
        private float _lastGust;
        private bool _wasDown;
        private float _lastDown;

        /// <summary>True when this sample knocks the body down; <paramref name="now"/> is the server's time.</summary>
        public bool KnocksDown(float windSpeed, float now, bool knockedDown, bool floating)
        {
            if (knockedDown)
            {
                _wasDown = true;
                _lastDown = now;
            }

            bool resting = _wasDown && now - _lastDown < AtmosWind.GetUpGraceSeconds;
            if (resting || !ZeroGravityRules.WindKnocksDown(windSpeed, knockedDown, floating))
            {
                _inGust = false;
                return false;
            }

            // A gap of more than a dropped tick between samples starts the gust over.
            if (!_inGust || now - _lastGust > AtmosWind.HoldSeconds)
            {
                _inGust = true;
                _gustStart = now;
            }

            _lastGust = now;
            if (now - _gustStart < AtmosWind.KnockdownExposureSeconds - 0.0001f)
            {
                return false;
            }

            _inGust = false;
            return true;
        }
    }
}
