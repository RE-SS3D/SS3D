using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A living target that isn't a person: one health pool, no body zones (npcs.md §2). Weapons find it through
    /// <see cref="ZoneTargetResolver.TryResolveLivingTarget"/>, the blast through <c>SceneRegistry&lt;ICreatureHealth&gt;</c>.
    /// Lives here so Combat and StructuralDamage can hit creatures without knowing who implements them.
    /// </summary>
    public interface ICreatureHealth
    {
        bool IsDead { get; }

        /// <summary>Where the blast looks for it, and where shots and swings measure to.</summary>
        Transform Root { get; }

        /// <summary>An unarmed hit on it is a kick, not a punch: a pet (npcs.md §8).</summary>
        bool KickedUnarmed { get; }

        /// <summary>Its name is a proper name (Ian): lines name it bare, not with "the".</summary>
        bool HasProperName { get; }

        /// <summary>People bump into it while it lives. A rat isn't: it runs between feet (npcs.md §8).</summary>
        bool IsSolid { get; }

        /// <summary>Server: one hit. Returns whether it landed (a corpse takes nothing).</summary>
        bool ServerApplyHit(in CreatureHit hit);
    }
}
