using System;
using System.Collections.Generic;
using System.Globalization;

namespace SS3D.Systems.StationAi
{
    /// <summary>How the AI's core stands at a moment.</summary>
    public readonly struct StationAiCoreReading
    {
        public StationAiCoreReading(bool hasPower, float charge, float integrity)
        {
            HasPower = hasPower;
            Charge = charge;
            Integrity = integrity;
        }

        /// <summary>Its room powers it.</summary>
        public bool HasPower { get; }

        /// <summary>What its battery holds, 0 to 1.</summary>
        public float Charge { get; }

        /// <summary>What is left of its casing, 0 to 1; 0 is destroyed.</summary>
        public float Integrity { get; }

        public bool IsDestroyed => Integrity <= 0f;
    }

    /// <summary>
    /// The machine the AI lives in, as the AI feels it (ai-cyborgs.md §2): that its power is gone, how long its battery
    /// lasts, and that someone is breaking it. Dark, there is no AI.
    /// </summary>
    public sealed class StationAiCore : IStationSense
    {
        /// <summary>The charge below which it is warned once more.</summary>
        private const float LowCharge = 0.3f;
        /// <summary>Seconds between two warnings that someone is breaking it.</summary>
        private const double DamageSeconds = 10;

        private readonly Func<StationAiCoreReading> _read;
        private readonly double _batterySeconds;
        private bool _hadPower;
        /// <summary>A station just started powers its rooms one after another; that is no alarm.</summary>
        private bool _wasEverPowered;
        private bool _wasLow;
        private float _integrity;
        private double _damageAt = double.NegativeInfinity;

        /// <param name="room">Where it stands.</param>
        /// <param name="batterySeconds">How long a full battery lasts.</param>
        public StationAiCore(string room, double batterySeconds, Func<StationAiCoreReading> read)
        {
            Room = room;
            _batterySeconds = batterySeconds;
            _read = read;
            StationAiCoreReading start = read();
            _integrity = start.Integrity;
            _hadPower = _wasEverPowered = start.HasPower;
        }

        public string Room { get; }

        public StationAiCoreReading Now => _read();

        /// <summary>It can't think, hear or act.</summary>
        public bool IsDark => Now is { IsDestroyed: true } or { HasPower: false, Charge: <= 0f };

        public IEnumerable<string> Standing
        {
            get
            {
                StationAiCoreReading now = Now;
                if (!now.HasPower) yield return $"Your core in {Room} has no power from its room. {Battery(now)}";
                if (now.Integrity < 1f) yield return $"Your core is damaged: {Percent(now.Integrity)} of its casing is left.";
            }
        }

        public string About(string room)
        {
            if (room != Room) return null;
            StationAiCoreReading now = Now;
            return now.HasPower ? $"Your core stands here. It has power, and its battery holds {Percent(now.Charge)}." : $"Your core stands here. {Battery(now)}";
        }

        public IEnumerable<StationAiReport> Sense(double now)
        {
            StationAiCoreReading core = Now;
            if (core.HasPower != _hadPower)
            {
                _hadPower = core.HasPower;
                if (_wasEverPowered) yield return core.HasPower ? new StationAiReport("Your core has power from its room again.", false)
                    : new StationAiReport($"ALARM. Your core in {Room} lost its power. {Battery(core)}", true);
            }

            _wasEverPowered |= core.HasPower;
            bool isLow = !core.HasPower && core.Charge < LowCharge;
            if (isLow && !_wasLow) yield return new StationAiReport($"ALARM. Your core is failing. {Battery(core)}", true);
            _wasLow = isLow;

            if (core.Integrity >= _integrity || now - _damageAt < DamageSeconds) yield break;
            _integrity = core.Integrity;
            _damageAt = now;
            yield return new StationAiReport($"ALARM. Someone or something is breaking your core in {Room}: {Percent(core.Integrity)} of its casing is left.", true);
        }

        private string Battery(StationAiCoreReading now) =>
            $"Its battery holds {Percent(now.Charge)}, which lasts {StationAiText.Lasting(now.Charge * _batterySeconds / 60)}. Then you go dark.";

        private static string Percent(float share) => (share * 100f).ToString("0", CultureInfo.InvariantCulture) + " %";
    }
}
