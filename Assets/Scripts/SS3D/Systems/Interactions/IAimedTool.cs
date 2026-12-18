using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// A held item that isn't a gun but is aimed like a pistol: holding the right button raises it in one hand at the
    /// cursor and shows what it will do there, and the throw key turns that (<see cref="AimedToolKey"/>). Aiming one takes
    /// the gun's Ranged stance but leaves the intent alone.
    /// </summary>
    public interface IAimedTool
    {
        /// <summary>
        /// The end that points, in the item's own space, its forward the way it points. The item also needs a one-handed
        /// pose in <c>HeldItemPoses</c> that sits it in the hand as a pistol sits, or the aim wrings the wrist.
        /// </summary>
        Pose MuzzleInItem { get; }

        /// <summary>Owner: the right button started or stopped holding it aimed.</summary>
        void SetAimed(bool aimed);

        /// <summary>Server: its holder turned what it does, or, with <paramref name="flip"/>, mirrored it.</summary>
        void ServerTurn(bool flip);
    }
}
