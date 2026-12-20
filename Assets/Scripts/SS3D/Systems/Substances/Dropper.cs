using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Marks a vessel as a dropper (/tg/'s <c>dropper.dm</c>): a plain click draws it up when it's empty
    /// (<see cref="DrawUpInteraction"/>) and squirts its amount when it isn't (<see cref="PourIntoInteraction"/>). It is never
    /// filled any other way, so it offers no Fill from.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class Dropper : MonoBehaviour
    {
    }
}
