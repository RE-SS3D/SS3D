using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Which seat each body sits in, or is getting in or out of, on this peer. The seats keep it as their replicated sitter
    /// changes; the body reads it to pose (<c>ProceduralGameBody</c>) and for its seated controls.
    /// </summary>
    public static class SeatRegistry
    {
        private static readonly Dictionary<GameObject, ISeat> SeatsByBody = new();

        public static bool TryGetSeatOf(GameObject body, out ISeat seat) =>
            SeatsByBody.TryGetValue(body, out seat) && seat != null && seat.Exists;

        public static void Set(GameObject body, ISeat seat) => SeatsByBody[body] = seat;

        /// <summary>Forgets <paramref name="body"/>'s seat when it is <paramref name="seat"/>; a newer seat stays.</summary>
        public static void Clear(GameObject body, ISeat seat)
        {
            if (SeatsByBody.TryGetValue(body, out ISeat registered) && ReferenceEquals(registered, seat))
            {
                SeatsByBody.Remove(body);
            }
        }
    }
}
