using SS3D.Core;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Something low that furniture slides up onto instead of stopping at: a conveyor belt, a mass driver. Its solid collider
    /// is on the component's own object, and <see cref="DeckSweep"/> passes over it (<see cref="DeckSteps.IsStep"/>).
    /// </summary>
    public interface IDeckStep
    {
        /// <summary>The world height of its top when <paramref name="position"/> is over it.</summary>
        bool TryGetTop(Vector3 position, out float height);
    }

    /// <summary>
    /// Something a mass driver throws besides items, people and loose furniture: a living creature (<c>NpcMover</c>). Kept
    /// here so Furniture never depends on Npc.
    /// </summary>
    public interface IFlingTarget
    {
        /// <summary>
        /// Server: throws it at planar <paramref name="velocity"/>, slowing over a floor at <paramref name="decayRate"/> a
        /// second; false when another mover owns it (a dead creature's <c>Draggable</c>).
        /// </summary>
        bool ServerFling(Vector3 velocity, float decayRate);
    }

    /// <summary>Shared deck-step raised state on a movable piece (<c>Draggable</c>), reused by any seat or vehicle on it.</summary>
    public interface IDeckRaised
    {
        bool Raised { get; }

        void SettleDeck(float seconds, float heldAt = float.NegativeInfinity);
    }

    /// <summary>
    /// Optional height above the deck or step at which a piece rests (a carp corpse's <c>CorpseHeight</c>, so its fin stays
    /// out of the floor). Kept here so Dragging never depends on Npc.
    /// </summary>
    public interface IDeckRestHeight
    {
        float DeckRestHeight { get; }
    }

    /// <summary>Where furniture stands as it is dragged, shoved or carried over an <see cref="IDeckStep"/>.</summary>
    public static class DeckSteps
    {
        /// <summary>How fast it goes up onto one and down off it, m/s.</summary>
        private const float ClimbSpeed = 3f;

        private const float Tolerance = 0.02f;

        /// <summary>A rider's root stands off the floor by less than this, metres.</summary>
        private const float HeldFrom = 0.08f;

        /// <summary>Whether <paramref name="hit"/> is the step itself, not a wall that stands on it, such as a recycler's sides.</summary>
        public static bool IsStep(Collider hit)
        {
            if (!hit.TryGetComponent(out IDeckStep step))
            {
                return false;
            }

            Bounds bounds = hit.bounds;
            return step.TryGetTop(bounds.center, out float top) && bounds.max.y <= top + Tolerance;
        }

        /// <summary>
        /// Who moves it: the server, or every peer for a ridden vehicle. Moves <paramref name="target"/> toward the height of the step under its middle, or back down to the deck once
        /// it is off. <paramref name="raised"/> is the caller's, and says it isn't down yet. It comes no lower than
        /// <paramref name="heldAt"/>, where its rider still is with the rear wheels on the step.
        /// </summary>
        public static void Settle(Transform target, ref bool raised, float seconds, float heldAt = float.NegativeInfinity)
        {
            Vector3 position = target.position;
            float rest = target.TryGetComponent(out IDeckRestHeight offset) ? offset.DeckRestHeight : 0f;
            bool over = TryGetTop(position, out float height);
            bool held = false;
            if (over)
            {
                height += rest;
            }
            else
            {
                if (!raised)
                {
                    return;
                }

                float deck = TileMaps.CentreOf(TileMaps.TileUnder(position)).y + rest;
                held = heldAt > deck + HeldFrom;
                height = held ? Mathf.Min(heldAt, position.y) : deck;
            }

            float next = Mathf.MoveTowards(position.y, height, ClimbSpeed * seconds);
            raised = over || held || !Mathf.Approximately(next, height);
            if (next != position.y)
            {
                target.position = new Vector3(position.x, next, position.z);
            }
        }

        /// <summary>Whether <paramref name="target"/> stands on a step or is still coming down, sharing <see cref="IDeckRaised"/> when present.</summary>
        public static bool IsRaised(Component target, bool fallback) =>
            target.TryGetComponent(out IDeckRaised shared) ? shared.Raised : fallback;

        /// <summary>Settles <paramref name="target"/> using its shared <see cref="IDeckRaised"/> when present, else <paramref name="fallback"/>.</summary>
        public static void SettleShared(Transform target, ref bool fallback, float seconds, float heldAt = float.NegativeInfinity)
        {
            if (target.TryGetComponent(out IDeckRaised shared))
            {
                shared.SettleDeck(seconds, heldAt);
            }
            else
            {
                Settle(target, ref fallback, seconds, heldAt);
            }
        }

        /// <summary>The height of the step under <paramref name="position"/>; false where there is none.</summary>
        public static bool TryGetTop(Vector3 position, out float height)
        {
            IReadOnlyList<IDeckStep> steps = SceneRegistry<IDeckStep>.All;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].TryGetTop(position, out height))
                {
                    return true;
                }
            }

            height = 0f;
            return false;
        }
    }
}
