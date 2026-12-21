using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks an outer suit heavy enough to slow its wearer (/tg/'s <c>slowdown</c> on a space suit). While worn,
    /// <see cref="EvaGearController.MovementSpeedFactor"/> scales the walk, the run and their clips by
    /// <see cref="SpeedFactor"/> (<c>armor.md</c> §3).
    /// </summary>
    public sealed class SlowdownItemExtension : MonoBehaviour
    {
        [SerializeField, Range(0.1f, 1f)]
        [Tooltip("World speed scale while the suit is worn.")]
        private float _speedFactor = HealthConstants.HardsuitSpeedFactor;

        public float SpeedFactor
        {
            get => _speedFactor;
            set => _speedFactor = value;
        }
    }
}
