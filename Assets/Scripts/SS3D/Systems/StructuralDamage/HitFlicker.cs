using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// On some of the hits that rock a machine (<see cref="HitWobble"/>) its lamps cut out a few times and come back. Only a
    /// look: the machine keeps its power. Every client goes by the same roll, so all of them see the same hits do it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HitWobble))]
    [RequireComponent(typeof(ConsumerPowerVisual))]
    public sealed class HitFlicker : MonoBehaviour
    {
        /// <summary>The shortest flicker, as a share of the longest.</summary>
        private const float Shortest = 0.6f;

        /// <summary>When the lamps go out and come back, in turn, as shares of the flicker. Three times at most: more is a strobe.</summary>
        private static readonly float[] Switches = { 0f, 0.2f, 0.36f, 0.48f, 0.74f, 0.84f };

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("How many of the hits make the lamps flicker: 0 none, 1 all of them.")]
        private float _chance = 0.35f;

        [SerializeField]
        [Range(0.1f, 2f)]
        [Tooltip("How long the longest flicker lasts (seconds).")]
        private float _seconds = 0.55f;

        private HitWobble _wobble;

        private ConsumerPowerVisual _lamps;

        private float _elapsed;

        private float _length;

        /// <summary>Whether the lamps are out at <paramref name="t"/> (0 to 1) of a flicker. They end lit.</summary>
        public static bool IsOut(float t)
        {
            int passed = 0;
            while (passed < Switches.Length && t >= Switches[passed])
            {
                passed++;
            }

            return passed % 2 == 1;
        }

        private void Awake()
        {
            _wobble = GetComponent<HitWobble>();
            _lamps = GetComponent<ConsumerPowerVisual>();
            _wobble.ClientRocked += HandleRocked;
            enabled = false;
        }

        /// <summary>Runs only while they flicker.</summary>
        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed < _length)
            {
                _lamps.SetCutOut(IsOut(_elapsed / _length));
                return;
            }

            enabled = false;
        }

        private void OnDisable() => _lamps.SetCutOut(false);

        private void OnDestroy() => _wobble.ClientRocked -= HandleRocked;

        private void HandleRocked(float blow, float luck)
        {
            if (luck >= _chance)
            {
                return;
            }

            _length = _seconds * Mathf.Lerp(Shortest, 1f, luck / _chance);
            _elapsed = 0f;
            enabled = true;
        }
    }
}
