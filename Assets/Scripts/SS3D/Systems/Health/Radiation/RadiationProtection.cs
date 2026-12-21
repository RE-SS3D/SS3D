using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Clothing that keeps radiation out of the body parts it covers (armor.md §3, /tg/
    /// <c>TRAIT_RADIATION_PROTECTED_CLOTHING</c>). A body is safe only when worn pieces cover all seven zones together,
    /// so the radiation suit protects with its hood and not alone. The Engineering hardsuit carries it with its helmet, as
    /// /tg/'s did; the other hardsuits carry none.
    /// </summary>
    public sealed class RadiationProtection : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Body parts this piece covers.")]
        private BodyZoneMask _covers;

        public BodyZoneMask Covers
        {
            get => _covers;
            set => _covers = value;
        }
    }
}
