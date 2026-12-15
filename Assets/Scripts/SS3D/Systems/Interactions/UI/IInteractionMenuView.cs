using System;
using SS3D.Interactions.Interfaces;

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

        /// <summary>The menu is up: set as it is shown, cleared as its hide starts (before the animation ends).</summary>
        bool IsShown { get; }

        void Hide(Action onComplete = null);
    }
}
