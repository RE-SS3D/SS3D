namespace SS3D.Systems.Health
{
    /// <summary>
    /// How lines and bodies treat a creature (npcs.md §8), apart from <see cref="ICreatureHealth"/>'s damage: on the same
    /// object. Lives here so Combat and the action messages can read it without knowing who implements it.
    /// </summary>
    public interface ICreatureTraits
    {
        /// <summary>An unarmed hit on it is a kick, not a punch: a pet.</summary>
        bool KickedUnarmed { get; }

        /// <summary>Its name is a proper name (Ian): lines name it bare, not with "the".</summary>
        bool HasProperName { get; }

        /// <summary>People bump into it while it lives. A rat isn't: it runs between feet (npcs.md §8).</summary>
        bool IsSolid { get; }
    }
}
