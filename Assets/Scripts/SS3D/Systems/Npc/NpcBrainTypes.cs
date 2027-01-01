using System.Collections.Generic;
using SS3D.Systems.Health;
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

        /// <summary>A pet or a rat runs off by local steps, from whoever hurt it or came too close (npcs.md §8).</summary>
        Scurry = 7,

        /// <summary>On its way in from outside, for a window with people near it (npcs.md §7).</summary>
        Migrate = 8,
    }

    /// <summary>How a creature treats people (npcs.md §8).</summary>
    public enum NpcTemperament : byte
    {
        /// <summary>Hunts and bites them (§3–§6): carp, hostile rat.</summary>
        Hostile = 0,

        /// <summary>Potters, and runs from anyone close or whoever hurt it; never bites (rat).</summary>
        Timid = 1,

        /// <summary>Potters about, can be petted, runs off from whoever hurts it and never bites back (Ian).</summary>
        Pet = 2,
    }

    /// <summary>One body zone a creature's bite can land on, and its weight among the profile's others.</summary>
    [System.Serializable]
    public struct NpcBiteZoneWeight
    {
        public BodyZone Zone;
        public float Weight;

        public NpcBiteZoneWeight(BodyZone zone, float weight)
        {
            Zone = zone;
            Weight = weight;
        }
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

        public NpcTemperament Temperament;

        /// <summary>Seconds a wanderer stands between wanders.</summary>
        public float MinIdleSeconds;
        public float MaxIdleSeconds;

        /// <summary>Pets: chances a second of a one-tile step, a tail-chasing spin and a bark (/tg/ <c>idle_dog</c>).</summary>
        public float StepChancePerSecond;
        public float SpinChancePerSecond;
        public float BarkChancePerSecond;

        /// <summary>How far from danger it swims when fleeing: /tg/ <c>DEFAULT_BASIC_FLEE_DISTANCE</c> (9 tiles).</summary>
        public const float FleeDistance = 9f;

        /// <summary>How long it looks where it last saw its target, or where a hit came from (npcs.md §3).</summary>
        public const float SearchSeconds = 3f;

        /// <summary>How long a target it found no way to is left alone.</summary>
        public const float UnreachableSeconds = 10f;

        public const float DefaultMinIdleSeconds = 3f;
        public const float DefaultMaxIdleSeconds = 6f;

        /// <summary>A pet that lost sight of whoever hurt it this long stops running (s).</summary>
        public const float ScurryUnseenSeconds = 3f;

        /// <summary>A rat runs from anyone this close (tiles): /tg/ mouse <c>BB_BASIC_MOB_FLEE_DISTANCE</c> 3.</summary>
        public const float TimidFleeDistance = 3f;

        /// <summary>A rat stops running once nobody has been that close for this long, or this long after a hit (s).</summary>
        public const float TimidReleaseSeconds = 1f;

        /// <summary>Who hurt it: the person in sight nearest where the hit came from, within this (m).</summary>
        public const float AttackerMatchDistance = 2f;

        /// <summary>A migrating school doesn't fit on one tile: this near is there (m).</summary>
        public const float MigrationArriveDistance = 1.5f;

        /// <summary>How often a migrating creature may find no way before it gives up.</summary>
        public const int MigrationTries = 5;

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

        /// <summary>The tiles around it, for walkers' local steps. Null for a flyer.</summary>
        public INpcArea Area;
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

        /// <summary>Step straight to <see cref="Goal"/>, a neighbouring tile, with no path search (pets and vermin).</summary>
        public bool Local;

        /// <summary>With <see cref="Local"/>: on reaching the goal, keep stepping away from <see cref="Danger"/>.</summary>
        public bool AwayFromDanger;
        public Vector3 Danger;

        /// <summary>Chase its tail once (a pet's idle).</summary>
        public bool Spin;

        /// <summary>Bark once (a pet's idle).</summary>
        public bool Bark;
    }
}
