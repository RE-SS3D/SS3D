using UnityEngine;

namespace SS3D.Systems.Entities.Shoving
{
    /// <summary>
    /// Something a shove can move: a body (<c>BodyShove</c>), a loose item (<c>ItemShove</c>) or unbolted furniture
    /// (<c>FurnitureShove</c>). Each is a small object its owner builds and hands to <see cref="ShoveInteraction"/>, so the
    /// owner (an <c>Item</c>, a <c>Draggable</c>) doesn't grow, and this folder doesn't depend on theirs.
    /// </summary>
    public interface IShoveTarget
    {
        /// <summary>What moves; the shove pushes away from the shover toward this.</summary>
        Transform Root { get; }

        /// <summary>
        /// Whether <paramref name="shover"/> may shove it now (not itself, not on a rope, loose, unbolted). The client asks
        /// to offer the entry; the server asks again before it runs.
        /// </summary>
        bool CanBeShovedBy(Transform shover);

        /// <summary>Server: shoves it along <paramref name="direction"/> (flat, unit length), away from <paramref name="shover"/>.</summary>
        void ServerShove(Transform shover, Vector3 direction);
    }
}
