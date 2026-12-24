using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What a held item that isn't a gun does when it is aimed: holding the right button raises it at the cursor and shows what
    /// it will do there, a click does it, and the throw key turns that (<see cref="AimedToolKey"/>). Aiming one takes the gun's
    /// Ranged stance but leaves the intent alone. How it is held and aimed (pistol or rifle hold, muzzle, the other hand on it)
    /// is not here: the item also carries a <c>RangedItemExtension</c>, as a gun does, and is only aimed with one.
    /// </summary>
    public interface IAimedTool
    {
        /// <summary>Owner: the right button started or stopped holding it aimed.</summary>
        void SetAimed(bool aimed);

        /// <summary>Server: its holder turned what it does, or, with <paramref name="flip"/>, mirrored it.</summary>
        void ServerTurn(bool flip);
    }

    /// <summary>
    /// An aimed tool that marks what it points at (the light replacer): while it is aimed, the hover outline
    /// (<see cref="InteractionOutlineDriver"/>) is green where a click would work and red where it wouldn't, in place of its own.
    /// </summary>
    public interface IAimMarker
    {
        /// <summary>Owner: whether <paramref name="hovered"/> is marked now, and if so whether a click works on it.</summary>
        bool TryMark(GameObject hovered, out bool ready);
    }
}
