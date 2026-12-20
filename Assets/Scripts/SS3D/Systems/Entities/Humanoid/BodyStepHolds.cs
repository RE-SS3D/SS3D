#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Something in the world that a remote owner saw shut later than the server did: an opening airlock's leaves. For one
    /// body step it is made solid if, at the server tick the owner had seen when it made the input, it still blocked.
    /// </summary>
    public interface IBodyStepHold
    {
        /// <summary>Makes the hold solid for a step from <paramref name="position"/> when it blocked at <paramref name="seenTick"/>; true if it did.</summary>
        bool Begin(Vector3 position, uint seenTick);

        /// <summary>Takes the solid away again after the step.</summary>
        void End();
    }

    /// <summary>
    /// The holds a remote owner's step meets (<see cref="IBodyStepHold"/>). The owner predicts its body about a quarter second
    /// ahead of the server even with no lag (the server's input queue), but sees the world where the server was. An airlock
    /// opening while the owner ran at it let the server's copy through up to that long before the owner's leaves cleared, and
    /// the next reconcile threw the owner forward by its run over that time (1.1 m, mppm:wind-door, 2026-12-14). The owner,
    /// its replays and the server's step all hold the leaves shut as the owner saw them at the input's
    /// <see cref="BodyMoveReplicate.SeenTick"/>, so the three agree. Holds register while they may matter (Furniture).
    /// </summary>
    public static class BodyStepHolds
    {
        private static readonly List<IBodyStepHold> Holds = new();
        private static readonly List<IBodyStepHold> Active = new();

        public static void Register(IBodyStepHold hold)
        {
            if (!Holds.Contains(hold))
            {
                Holds.Add(hold);
            }
        }

        public static void Unregister(IBodyStepHold hold) => Holds.Remove(hold);

        /// <summary>Makes solid every hold that blocked a body at <paramref name="position"/> at <paramref name="seenTick"/>; true if any did.</summary>
        public static bool Begin(Vector3 position, uint seenTick)
        {
            // A step that threw left its holds solid: take them away first.
            End();
            for (int i = Holds.Count - 1; i >= 0; i--)
            {
                if (Holds[i].Begin(position, seenTick))
                {
                    Active.Add(Holds[i]);
                }
            }

            return Active.Count > 0;
        }

        public static void End()
        {
            for (int i = 0; i < Active.Count; i++)
            {
                Active[i].End();
            }

            Active.Clear();
        }
    }
}
