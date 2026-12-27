using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>Server: a handheld pressure vessel that its holes push about (<see cref="PunctureJets"/>).</summary>
    public interface IPunctureJet
    {
        Rigidbody JetBody { get; }

        /// <summary>What it weighs: every item's rigidbody has a mass of one.</summary>
        float JetKilograms { get; }

        /// <summary>Pressure inside over the room's; zero once it is burst or empty.</summary>
        float GaugeKpa { get; }

        IReadOnlyList<CanisterHole> Holes { get; }
    }
}
