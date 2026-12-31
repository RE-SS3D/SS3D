using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>How far a body is with climbing onto furniture (catalog U45).</summary>
    public enum ClimbPhase : byte
    {
        /// <summary>Nobody climbs it.</summary>
        None = 0,

        /// <summary>On the floor at its edge, pulling themselves up.</summary>
        Climbing,

        /// <summary>On top, getting their balance back: they can't walk or use their hands yet.</summary>
        Recovering,
    }

    /// <summary>
    /// Furniture a body climbs onto (<c>Climbable</c> in Systems/Furniture), as the body's side sees it: the furniture replicates
    /// who climbs it and how far they are, so every peer poses the climb alike.
    /// </summary>
    public interface IClimbTop
    {
        /// <summary>It is there to climb: not destroyed or despawned.</summary>
        bool Exists { get; }

        ClimbPhase Phase { get; }

        /// <summary>Seconds since this peer saw the phase change.</summary>
        float PhaseElapsed { get; }

        /// <summary>How long the phase takes this climber, seconds.</summary>
        float PhaseSeconds { get; }

        ClimbSurface Surface { get; }

        /// <summary>Server: someone shoved the climber off it before they got up.</summary>
        void ServerKnockedOff(Transform shover);
    }

    /// <summary>
    /// What each body is climbing onto, or has just climbed, on this peer. The furniture keeps it as its replicated climber
    /// changes (<see cref="IClimbTop"/>).
    /// </summary>
    public static class ClimbRegistry
    {
        [RoundScoped]
        private static readonly Dictionary<GameObject, IClimbTop> TopsByBody = new();

        public static bool TryGetTopOf(GameObject body, out IClimbTop top)
        {
            top = null;
            return body != null && TopsByBody.TryGetValue(body, out top) && top != null && top.Exists;
        }

        /// <summary>It just got up and stands there until it has its balance: it neither walks nor uses its hands.</summary>
        public static bool IsRecovering(GameObject body) => TryGetTopOf(body, out IClimbTop top) && top.Phase == ClimbPhase.Recovering;

        public static void Set(GameObject body, IClimbTop top) => TopsByBody[body] = top;

        /// <summary>Forgets <paramref name="body"/>'s climb when it is onto <paramref name="top"/>; a newer one stays.</summary>
        public static void Clear(GameObject body, IClimbTop top)
        {
            // A destroyed body is still a key here.
            if (body is not null && TopsByBody.TryGetValue(body, out IClimbTop registered) && ReferenceEquals(registered, top))
            {
                TopsByBody.Remove(body);
            }
        }

        [SessionReset(StateScope.Round)]
        private static int Forget()
        {
            int found = TopsByBody.Count;
            TopsByBody.Clear();
            return found;
        }
    }
}
