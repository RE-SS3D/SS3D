using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The one writer of <see cref="Light.enabled"/> for a light a body wears or holds (contributor-scale debt K3): the lamp says
    /// whether it is lit (<see cref="Switch"/>), <see cref="StowRegistry"/> whether its body is shut away
    /// (<see cref="SetStowed"/>), and it shines when lit and not stowed. Sits on the light's own object, added on first use.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class BodyLight : MonoBehaviour
    {
        private Light _light;
        private bool _lit;
        private bool _stowed;

        public static BodyLight Of(Light light)
        {
            if (!light.TryGetComponent(out BodyLight lamp))
            {
                lamp = light.gameObject.AddComponent<BodyLight>();
            }

            // Also on a copy of a lit item, which carries the component but not what it knew.
            if (lamp._light == null)
            {
                lamp._light = light;
                lamp._lit = light.enabled;
            }

            return lamp;
        }

        /// <summary>Whether the lamp is lit, seen or not.</summary>
        public void Switch(bool lit)
        {
            _lit = lit;
            bool shines = _lit && !_stowed;
            if (_light != null && _light.enabled != shines)
            {
                _light.enabled = shines;
            }
        }

        internal void SetStowed(bool stowed)
        {
            if (_stowed == stowed || _light == null)
            {
                return;
            }

            _stowed = stowed;
            if (stowed)
            {
                // A light on something the body carries may have a switch of its own that does not know this component.
                _lit = _light.enabled;
                _light.enabled = false;
            }
            else if (_lit)
            {
                _light.enabled = true;
            }
        }
    }
}
