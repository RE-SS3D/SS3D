using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Shoes that hold on a wet floor at any speed (cleaning.md §3, /tg/'s <c>TRAIT_NO_SLIP_WATER</c>): water and what slips
    /// like it, not lube or a banana peel. Read by <see cref="BodySoles"/> off the pair the body wears.
    /// </summary>
    public sealed class Galoshes : MonoBehaviour
    {
    }
}
