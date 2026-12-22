using System;
using SS3D.Systems.Health;
using SS3D.Systems.Navigation;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// What decides for an <see cref="NpcActor"/> in place of the creature's brain: a bot's rules (bots.md), on the actor's own
    /// GameObject. The actor still spawns, ticks, moves and takes damage the same way; with a mind it has no senses of people,
    /// no bite, no petting and no corpse.
    /// </summary>
    public interface INpcMind
    {
        /// <summary>Server: it keeps thinking with nobody near.</summary>
        bool StaysAwake { get; }

        /// <summary>
        /// Server: whether it can open the shut door on a tile, for its paths. Null: it opens none. The same delegate for every
        /// mind with the same access, as a path grid is kept for each.
        /// </summary>
        Func<Vector2Int, bool> OpensDoor { get; }

        /// <summary>Server: false while it is switched off: a player in it can't move it either.</summary>
        bool CanMove { get; }

        void ServerStart(NpcActor actor);

        /// <summary>Server: a player took the body over; it drops what it was doing until it thinks again.</summary>
        void ServerPause();

        /// <summary>Server, a few times a second.</summary>
        NpcIntent ServerThink(in NpcSenses senses, NpcNavigator navigator);

        /// <summary>Server: something damaged it.</summary>
        void ServerHit(in CreatureHit hit);

        /// <summary>Server: it was destroyed, and is despawned right after.</summary>
        void ServerDestroyed();
    }
}
