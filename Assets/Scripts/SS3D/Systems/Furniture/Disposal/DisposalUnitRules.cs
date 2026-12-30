using SS3D.Systems.Atmospherics;
using System;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>What a step of <see cref="DisposalUnitRules"/> asks of the unit.</summary>
    [Flags]
    public enum DisposalStep : byte
    {
        None = 0,

        /// <summary>A flush has got to its sound.</summary>
        FlushSound = 1,

        /// <summary>A flush is done: what the unit holds, and its air, leave now.</summary>
        Leave = 2,
    }

    /// <summary>
    /// A disposal unit's pump, pressure, handle and flush, as /tg/'s <c>obj/machinery/disposal/bin</c> runs them
    /// (<c>process</c>, <c>flush</c>), on seconds handed in. Server only; plain so EditMode tests drive it.
    /// </summary>
    public sealed class DisposalUnitRules
    {
        /// <summary>The unit's air volume, litres (/tg/ one tile's).</summary>
        public const float VolumeLitres = 2500f;

        /// <summary>The pressure a flush needs, kPa (/tg/ <c>SEND_PRESSURE</c>, a twentieth of an atmosphere).</summary>
        public const float ReadyKpa = 0.05f * 101.325f;

        /// <summary>/tg/'s machine tick, seconds: the self-flush and the pump each act once in one.</summary>
        public const float TickSeconds = 2f;

        /// <summary>
        /// From a pulled handle on a ready unit to the flush starting, seconds, the lamps flashing meanwhile. Time to get in
        /// after pulling it (owner's number; /tg/ takes up to one tick).
        /// </summary>
        public const float HandleDelaySeconds = 3.5f;

        /// <summary>How often a loaded, ready unit flushes itself, seconds (/tg/ <c>flush_every_ticks</c>).</summary>
        public const float AutoFlushCheckSeconds = 60f;

        /// <summary>A flush from its start to what it holds leaving, seconds, and when its sound plays.</summary>
        public const float FlushSeconds = 1.5f;

        public const float FlushSoundSeconds = 1f;

        /// <summary>The share of the gap to the target the pump closes a second (/tg/ 0.05).</summary>
        private const float SharePerSecond = 0.05f;

        /// <summary>The pump aims a little over <see cref="ReadyKpa"/>, so it gets there.</summary>
        private const float Overshoot = 1.01f;

        private float _tickClock;
        private int _ticksSinceSelfFlush;
        private float _handleClock;
        private float _flushClock;
        private bool _soundDue;

        /// <summary>The air drawn in so far.</summary>
        public DisposalAir Air { get; } = new();

        public bool Charging { get; private set; }

        public bool Full { get; private set; }

        public bool Handle { get; private set; }

        public bool Flushing { get; private set; }

        /// <summary>The pressure gauge, 0 to 1.</summary>
        public float Charge01 => Full ? 1f : Mathf.Clamp01(Air.PressureKpa(VolumeLitres) / ReadyKpa);

        /// <summary>A unit that starts the round pressurized (/tg/ a mapped bin).</summary>
        public void StartReady()
        {
            Full = true;
            Charging = false;
        }

        /// <summary>The pump switch. On does nothing to a unit already at pressure.</summary>
        public void SetPump(bool on) => Charging = on && !Full;

        /// <summary>A delivery chute's flush, which waits for no handle (/tg/ <c>delivery_chute</c>). False when one is already on.</summary>
        public bool FlushNow()
        {
            if (!Full || Flushing)
            {
                return false;
            }

            StartFlush();
            return true;
        }

        /// <summary>The handle stays down until the unit can flush; it can be lifted again until a flush starts.</summary>
        public void SetHandle(bool engaged)
        {
            if (!Flushing && Handle != engaged)
            {
                Handle = engaged;
                _handleClock = 0f;
            }
        }

        /// <summary>
        /// Moves on by <paramref name="seconds"/> (half a second at most for the order of things to hold). <paramref name="loaded"/>
        /// is whether anything is inside, which is what makes the unit flush itself. Without power only the pump stops (/tg/).
        /// </summary>
        public DisposalStep Step(float seconds, bool loaded, IDisposalRoom room, bool powered = true)
        {
            _tickClock += seconds;
            bool tick = _tickClock >= TickSeconds;
            if (tick)
            {
                _tickClock -= TickSeconds;
                _ticksSinceSelfFlush++;
            }

            if (Flushing)
            {
                return StepFlush(seconds);
            }

            // A pulled handle counts down once there is pressure to flush with.
            if (Handle && Full)
            {
                _handleClock += seconds;
                if (_handleClock >= HandleDelaySeconds)
                {
                    StartFlush();
                    return DisposalStep.None;
                }
            }

            if (!tick)
            {
                return DisposalStep.None;
            }

            bool selfFlush = false;
            if (_ticksSinceSelfFlush >= AutoFlushCheckSeconds / TickSeconds)
            {
                _ticksSinceSelfFlush = 0;
                selfFlush = loaded && !Handle;
            }

            if (Full && selfFlush)
            {
                StartFlush();
                return DisposalStep.None;
            }

            if (powered)
            {
                Pump(room);
            }

            return DisposalStep.None;
        }

        private void StartFlush()
        {
            Flushing = true;
            _flushClock = 0f;
            _soundDue = true;
        }

        private DisposalStep StepFlush(float seconds)
        {
            DisposalStep step = DisposalStep.None;
            _flushClock += seconds;
            if (_soundDue && _flushClock >= FlushSoundSeconds)
            {
                _soundDue = false;
                step |= DisposalStep.FlushSound;
            }

            if (_flushClock >= FlushSeconds)
            {
                Flushing = false;
                Handle = false;
                Full = false;
                // A flush starts the pump again, even one that was switched off (/tg/ flush).
                Charging = true;
                step |= DisposalStep.Leave;
            }

            return step;
        }

        private void Pump(IDisposalRoom room)
        {
            if (!Charging)
            {
                return;
            }

            float kelvin = room.Kelvin;
            if (kelvin <= 0f)
            {
                return;
            }

            float gap = (ReadyKpa * Overshoot) - Air.PressureKpa(VolumeLitres);
            room.Draw(SharePerSecond * TickSeconds * gap * VolumeLitres / (kelvin * AtmosConstants.GasConstant), Air);
            if (Air.PressureKpa(VolumeLitres) >= ReadyKpa)
            {
                Full = true;
                Charging = false;
            }
        }
    }
}
