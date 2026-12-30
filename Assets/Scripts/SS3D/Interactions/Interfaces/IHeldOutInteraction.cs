using UnityEngine;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// An interaction whose hand goes to a point of its own, not to what was clicked: a light held out to the end of someone's
    /// smoke stops short of their face.
    /// </summary>
    public interface IHeldOutInteraction
    {
        /// <summary>Where the hand goes; null for the target itself.</summary>
        Vector3? HoldOutPoint { get; }
    }
}
