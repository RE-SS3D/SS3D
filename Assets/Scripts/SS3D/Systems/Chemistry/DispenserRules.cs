using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>A reagent dispenser's arithmetic (/tg/ <c>chem_dispenser.dm</c>), apart from the machine so it tests offline.</summary>
    public static class DispenserRules
    {
        /// <summary>mL a press pours: the vessel's pour amount, or the room it has left; 0 when it is full.</summary>
        public static float PourMl(float stepMl, float roomMl)
        {
            float pour = Mathf.Min(Mathf.Max(0f, stepMl), Mathf.Max(0f, roomMl));
            return pour > SubstanceConstants.VolumeEpsilonMl ? pour : 0f;
        }

        /// <summary>mL <paramref name="chargeJoules"/> pays for at <paramref name="joulesPerMl"/>.</summary>
        public static float AffordableMl(float chargeJoules, float joulesPerMl) =>
            joulesPerMl > 0f ? Mathf.Max(0f, chargeJoules) / joulesPerMl : float.PositiveInfinity;

        /// <summary>The store after <paramref name="seconds"/> of refilling at <paramref name="watts"/>, never past full.</summary>
        public static float Recharged(float chargeJoules, float storeJoules, float watts, float seconds) =>
            Mathf.Min(storeJoules, Mathf.Max(0f, chargeJoules) + Mathf.Max(0f, watts) * Mathf.Max(0f, seconds));

        /// <summary>Whether the store is short of full, so the machine draws its in-use load to refill it.</summary>
        public static bool NeedsCharge(float chargeJoules, float storeJoules) => chargeJoules < storeJoules;
    }
}
