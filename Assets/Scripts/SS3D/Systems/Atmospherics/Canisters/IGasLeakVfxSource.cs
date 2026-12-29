using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Client-readable gas jet state shared by <see cref="GasCanister"/> and handheld gas tanks so
    /// <see cref="CanisterLeakVfx"/> drives directional puncture jets and burst clouds on both.
    /// </summary>
    public interface IGasLeakVfxSource
    {
        /// <summary>A flow, a hole or the burst changed: <see cref="CanisterLeakVfx"/> sleeps until this.</summary>
        event Action OnLeakChanged;

        /// <summary>Dominant gas id (<see cref="AtmosConstants"/>), or <see cref="GasCanister.NoGas"/>.</summary>
        byte Gas { get; }

        bool IsBurst { get; }

        /// <summary>0–1 valve release flow (0 on tanks without a manual release valve).</summary>
        float ValveFlow { get; }

        /// <summary>0–1 puncture/seam leak flow.</summary>
        float LeakFlow { get; }

        Transform ValveNozzle { get; }

        IReadOnlyList<CanisterHole> Holes { get; }

        /// <summary>Visual scale of particle jets (1 for canisters, smaller for handheld cylinders).</summary>
        float JetScale { get; }

        /// <summary>Local offset of the burst puff when the vessel ruptures.</summary>
        Vector3 BurstOffset { get; }
    }
}
