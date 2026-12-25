using System;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// What <see cref="RadialInteractionSubSystem"/> needs of a menu it opens: the wheel (<see cref="RadialInteractionMenuView"/>)
    /// or the row over the active hand (<see cref="HeldItemMenuView"/>). Both are click menus that take the pointer while up and
    /// report a pick or a dismissal; opening, cancelling and closing them is the subsystem's.
    /// </summary>
    public interface IInteractionMenuView
    {
        event Action CloseRequested;

        event Action<IInteraction> InteractionSelected;

        /// <summary>The menu is up: set as it is shown, cleared as it is hidden.</summary>
        bool IsShown { get; }

        /// <summary>
        /// The held button that opened the menu let go with the pointer at <paramref name="screenPosition"/>: picks what is under
        /// it, as a click there would. A category opens and the menu stays up.
        /// </summary>
        /// <returns>False when the pointer is on nothing, which picks nothing and leaves the menu to be closed.</returns>
        bool TryPickOnRelease(Vector2 screenPosition);

        /// <summary>Takes the menu down at once.</summary>
        void Hide();
    }
}
