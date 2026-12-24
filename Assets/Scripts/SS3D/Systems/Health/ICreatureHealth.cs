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

        /// <summary>Server: one hit. Returns whether it landed (a corpse takes nothing).</summary>
        bool ServerApplyHit(in CreatureHit hit);

        /// <summary>Server: a blast of <paramref name="force"/> on its tile. A strong one bursts it, a corpse too.</summary>
        void ServerApplyBlast(float force, Vector3 from);

        /// <summary>Whether it can catch fire: alive, and no machine.</summary>
        bool CanBurn { get; }

        /// <summary>Server: what the fire on it took this second. No hit: it doesn't flinch.</summary>
        void ServerBurn(float amount);
    }
}
