using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks an outer suit with a jetpack built into it (the classic /tg/station Syndicate hardsuit). While the suit is worn,
    /// <see cref="EvaGearController"/> offers the jetpack switch on the ability bar; while it is on and the body floats over
    /// open space, the wearer steers with thrust instead of drifting (<c>armor.md</c> §3).
    /// </summary>
    public sealed class JetpackItemExtension : MonoBehaviour
    {
    }
}
