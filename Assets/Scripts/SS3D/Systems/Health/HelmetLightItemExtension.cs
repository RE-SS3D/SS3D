using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks a worn helmet with a lamp built into it (the classic /tg/station hardsuit helmet). While the helmet is on the
    /// head, <see cref="EvaGearController"/> offers the helmet light switch on the ability bar, and
    /// <see cref="HelmetLightVisuals"/> shines the lamp from the wearer's head while it is on (<c>armor.md</c> §3).
    /// </summary>
    public sealed class HelmetLightItemExtension : MonoBehaviour
    {
    }
}
