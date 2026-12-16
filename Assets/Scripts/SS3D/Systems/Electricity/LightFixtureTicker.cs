using System.Collections.Generic;
using SS3D.Core;
using SS3D.Logging;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Server: the little a station's light fixtures need each electricity tick. A fixture works out its light when something
    /// that decides it changes (<see cref="LightPower"/>). Only those running on their own cell tick, until it is flat. The rest
    /// take turns being checked again, so a change nobody announced shows within <see cref="RecheckTicks"/> ticks.
    /// </summary>
    internal sealed class LightFixtureTicker
    {
        /// <summary>Ticks it takes to check every fixture again (5 s).</summary>
        public const int RecheckTicks = 25;

        private int _turn;

        public void Tick()
        {
            _turn = (_turn + 1) % RecheckTicks;
            IReadOnlyList<LightPower> fixtures = SceneRegistry<LightPower>.All;
            for (int i = 0; i < fixtures.Count; i++)
            {
                LightPower fixture = fixtures[i];
                if (fixture == null || !fixture.IsServerInitialized)
                {
                    continue;
                }

                if (fixture.IsOnEmergencyCell)
                {
                    fixture.ServerRunOnCell();
                }

                if (i % RecheckTicks == _turn && fixture.ServerRecheck())
                {
                    // A change that should announce itself: see LightPower's handlers.
                    Log.Warning(fixture, "Light was out of date until its recheck, now {visual}", Logs.ServerOnly, fixture.Visual);
                }
            }
        }
    }
}
