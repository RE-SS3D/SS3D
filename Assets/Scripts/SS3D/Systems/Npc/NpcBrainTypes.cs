using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    public enum NpcBrainState : byte
    {
        Idle = 0,
        Wander = 1,
        Chase = 2,
        Search = 3,
        Stunned = 4,
        Dead = 5,

        /// <summary>Badly hurt: swims away from danger and heals before it hunts again (npcs.md §3).</summary>
        Flee = 6,
    }

    /// <summary>The numbers a brain decides with (from <see cref="NpcProfile"/>; metres, 1 tile = 1 m).</summary>
    public struct NpcBrainSettings
    {
        public float VisionRange;
        public float LeashRange;
        public float WanderRadius;
        public float BiteReach;

        /// <summary>Flees at or below this share of its health; hunts again once whole.</summary>
        public float FleeBelow;

        /// <summary>How far from danger it swims when fleeing: /tg/ <c>DEFAULT_BASIC_FLEE_DISTANCE</c> (9 tiles).</summary>
        public const float FleeDistance = 9f;

        /// <summary>How long it looks where it last saw its target, or where a hit came from (npcs.md §3).</summary>
        public const float SearchSeconds = 3f;

        /// <summary>How long a target it found no way to is left alone.</summary>
        public const float UnreachableSeconds = 10f;

        public const float MinIdleSeconds = 3f;
        public const float MaxIdleSeconds = 6f;

        /// <summary>Close enough to a goal to call it reached.</summary>
        public const float ArriveDistance = 0.6f;
    }

    /// <summary>A valid person the creature can see now (alive, conscious, in sight and in range).</summary>
    public readonly struct NpcSeenTarget
    {
        public readonly int Id;
        public readonly Vector3 Position;

        public NpcSeenTarget(int id, Vector3 position)
        {
            Id = id;
            Position = position;
        }
    }

    /// <summary>What the creature knows this tick, gathered by <see cref="NpcPerception"/> and the mover.</summary>
    public struct NpcSenses
    {
        public float Now;
        public Vector3 Position;
        public bool IsDead;
        public bool IsStunned;

        /// <summary>Share of its health it has lost: 0 unhurt, 1 dead.</summary>
        public float HealthLost;

        /// <summary>Valid targets in sight, any order.</summary>
        public IReadOnlyList<NpcSeenTarget> Seen;

        /// <summary>Whether the current target still counts at all (alive, conscious, spawned), seen or not.</summary>
        public bool TargetStillValid;

        /// <summary>The current target's position when it is still valid, seen or not (for the leash).</summary>
        public Vector3 TargetPosition;

        /// <summary>A hit since the last tick, and where from.</summary>
        public bool WasHit;
        public Vector3 HitFrom;

        /// <summary>The mover found no way to the current goal since the last tick.</summary>
        public bool PathFailed;

        /// <summary>It waits at a door or window to bite through: a search for someone behind it doesn't time out.</summary>
        public bool Breaking;
    }

    /// <summary>What the brain wants this tick. The mover and the bite act on it; a player could make one later (observer.md §9).</summary>
    public struct NpcIntent
    {
        public NpcBrainState State;

        /// <summary>Hold still when false.</summary>
        public bool HasGoal;
        public Vector3 Goal;

        /// <summary>Chase speed rather than cruise.</summary>
        public bool Hurry;

        /// <summary>The person it's after, or -1.</summary>
        public int TargetId;

        /// <summary>The target is seen and within reach: bite when the cooldown allows.</summary>
        public bool WantsBite;

        /// <summary>It just picked a new target: gnash (npcs.md §1, readable before dangerous).</summary>
        public bool Aggro;
    }
}
