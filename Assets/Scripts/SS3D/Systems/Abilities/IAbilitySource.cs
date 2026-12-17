using System;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// Grants one ability to the player controlling it (<c>main-hud.md</c> §8a). A source registers with
    /// <see cref="AbilitySubSystem"/> on the client while the local player controls it, and unregisters when that
    /// stops. Using it is a request: the server decides what happens.
    /// </summary>
    /// <remarks>
    /// Sources are a component on what the player controls (the ghost's jump) or what such a component holds (the
    /// body's gear switches). An ability the server grants for a role is another kind, not built yet
    /// (<c>abilities.md</c>).
    /// </remarks>
    public interface IAbilitySource
    {
        AbilityDefinition Definition { get; }

        /// <summary>True while the ability's panel is open or its switch is on: the slot draws as active.</summary>
        bool IsActive { get; }

        /// <summary>True while it cannot be used (the body cannot work it): the slot draws faded.</summary>
        bool IsLocked { get; }

        /// <summary>
        /// A rebindable key of the ability's own, beside its slot's key, printed on the slot in its place; null when
        /// it has none.
        /// </summary>
        InputAction Hotkey { get; }

        /// <summary>Raised when <see cref="IsActive"/> or <see cref="IsLocked"/> changes.</summary>
        event Action StateChanged;

        /// <summary>The slot was pressed, by a key or a click. A locked ability does nothing.</summary>
        void Activate();
    }
}
