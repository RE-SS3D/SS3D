using System;
using System.Collections.Generic;
using System.Globalization;

namespace SS3D.Systems.StationAi
{
    /// <summary>The station's power supply, as its grid's monitor shows it.</summary>
    public readonly struct StationAiPowerReading
    {
        public StationAiPowerReading(float storedKwh, float capacityKwh, float generatedKw)
        {
            StoredKwh = storedKwh;
            CapacityKwh = capacityKwh;
            GeneratedKw = generatedKw;
        }

        /// <summary>What the large batteries (SMES) hold.</summary>
        public float StoredKwh { get; }

        /// <summary>0 when the grid has no batteries.</summary>
        public float CapacityKwh { get; }

        public float GeneratedKw { get; }
    }

    /// <summary>
    /// How much power the station has left and whether any is made, so that the AI can tell "the power will fail" from a lie.
    /// Rooms without power are <see cref="StationAiAlarms"/>'s.
    /// </summary>
    public sealed class StationAiPower : IStationSense
    {
        /// <summary>
        /// The charge, in percent, below which the batteries are news. A map with an engine to start begins at 25 %
        /// (electricity.md §2), so this leaves its Engineering most of that time before the AI raises the alarm.
        /// </summary>
        public const float LowPercent = 10f;
        /// <summary>Seconds over which it judges whether the charge rises or falls.</summary>
        public const double TrendSeconds = 60;

        private const float AgainPercent = 20f;
        private const float SteadyPercent = 0.2f;

        private readonly Func<StationAiPowerReading?> _read;
        private readonly Queue<(double At, float Percent)> _past = new();
        private bool _isLow;
        private double _now;

        /// <param name="read">Null when the station has no grid.</param>
        public StationAiPower(Func<StationAiPowerReading?> read)
        {
            _read = read;
        }

        public IEnumerable<string> Standing
        {
            get
            {
                if (_read() is not { } now)
                {
                    yield return "Power supply: nothing reports to you about it.";
                    yield break;
                }

                string made = now.GeneratedKw < 0.5f ? "Nothing generates power now" : string.Format(CultureInfo.InvariantCulture, "Generators make {0:0} kW", now.GeneratedKw);
                yield return now.CapacityKwh <= 0f ? $"Power supply: {made}. The station has no batteries." : $"Power supply: {made}. {Charge(now)}";
            }
        }

        public IEnumerable<StationAiReport> Sense(double now)
        {
            if (_read() is not { CapacityKwh: > 0f } reading) yield break;
            float percent = Percent(reading);
            _now = now;
            if (_past.Count == 0 || now - Newest() >= 5) _past.Enqueue((now, percent));
            while (_past.Count > 2 && now - _past.Peek().At > TrendSeconds) _past.Dequeue();

            if (!_isLow && percent < LowPercent)
            {
                _isLow = true;
                // Batteries that begin the round empty are how it is, not news.
                if (_past.Count > 1) yield return new StationAiReport($"The station's batteries are almost empty. {Charge(reading)}", true);
            }
            else if (_isLow && percent > AgainPercent)
            {
                _isLow = false;
                yield return new StationAiReport("The station's batteries are charging up again.", false);
            }
        }

        private static float Percent(StationAiPowerReading reading) => 100f * reading.StoredKwh / reading.CapacityKwh;

        private double Newest()
        {
            double at = 0;
            foreach ((double sampled, float _) in _past) at = sampled;
            return at;
        }

        private string Charge(StationAiPowerReading reading)
        {
            float percent = Percent(reading);
            string charge = string.Format(CultureInfo.InvariantCulture, "The station's batteries hold {0:0} % charge", percent);
            if (_past.Count < 2) return charge + ".";
            (double since, float before) = _past.Peek();
            double seconds = _now - since;
            float change = percent - before;
            if (seconds <= 0 || Math.Abs(change) < SteadyPercent) return charge + " and stay level.";
            if (change > 0) return charge + " and are filling.";
            return $"{charge} and are draining: at this rate they last {StationAiText.Lasting(percent / (-change / seconds) / 60)}.";
        }
    }
}
