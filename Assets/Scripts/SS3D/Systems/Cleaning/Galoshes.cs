using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Shoes that hold at any speed on water, cleaner foam and a banana peel, not on space lube or ice (cleaning.md §3, /tg/'s
    /// <c>TRAIT_NO_SLIP_WATER</c>). Read off the pair the body wears by <see cref="BodySoles"/>, which <see cref="Slippery"/> asks.
    /// </summary>
    public sealed class Galoshes : MonoBehaviour
    {
        /// <summary>Whether they hold on a floor that slips like <paramref name="slip"/>: not on lube or ice.</summary>
        public static bool HoldOn(FloorLiquidSlip slip) => slip == FloorLiquidSlip.Water;
    }
}
