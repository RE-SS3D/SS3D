#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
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

        /// <summary><paramref name="body"/> sits in a rolling seat and may roll it (<see cref="SeatRules.Rolls"/>).</summary>
        public static bool IsRolling(GameObject body) => TryGetSeatOf(body, out ISeat seat) && SeatRules.Rolls(seat.Phase, seat.Rolls);

        /// <summary><paramref name="body"/> sits in a fixed seat and spins it (<see cref="SeatRules.Spins"/>).</summary>
        public static bool IsSpinning(GameObject body) => TryGetSeatOf(body, out ISeat seat) && SeatRules.Spins(seat.Phase, seat.Rolls, seat.Spins);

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
