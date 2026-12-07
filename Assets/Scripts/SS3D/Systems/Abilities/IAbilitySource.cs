using System;

namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// Grants one ability to the player controlling it (<c>main-hud.md</c> §8a). A source registers with
    /// <see cref="AbilitySubSystem"/> on the client while the local player controls it, and unregisters when that
    /// stops. Using it is a request: the server decides what happens.
    /// </summary>
    /// <remarks>
    /// Today the only source is a component on what the player controls (the ghost's jump). An ability the server
    /// grants for a role or an item is a second kind of source, not built yet (<c>abilities.md</c>).
    /// </remarks>
    public interface IAbilitySource
    {
        AbilityDefinition Definition { get; }

        /// <summary>True while the ability's own panel or mode is on: the slot draws as active.</summary>
        bool IsActive { get; }

        /// <summary>Raised when <see cref="IsActive"/> changes.</summary>
        event Action StateChanged;

        /// <summary>The slot was pressed, by its key or a click.</summary>
        void Activate();
    }
}
