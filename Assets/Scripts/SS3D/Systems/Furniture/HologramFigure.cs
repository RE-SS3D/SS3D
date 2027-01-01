using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The light figure over a holopad. It flickers up out of the pad, turns to whoever it speaks to, and folds back into a
    /// line. Its object is off whenever it doesn't show, so an idle pad costs nothing.
    /// </summary>
    public sealed class HologramFigure : MonoBehaviour
    {
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int BaseColorId = Shader.PropertyToID("_Base_Color");

        private const float AppearSeconds = 0.45f;
        private const float VanishSeconds = 0.3f;
        private const float TurnSpeed = 5f;
        private const float SwayDegrees = 2f;
        /// <summary>How bright it stays in a flicker once it stands there.</summary>
        private const float SteadyDim = 0.7f;
        private const float Thinnest = 0.03f;

        [SerializeField] private MeshRenderer _renderer;
        [SerializeField] private Light _light;

        private MaterialPropertyBlock _block;
        private float _shown;
        private bool _isLeaving;
        private float _yaw;
        private float _wantedYaw;
        private float _lightIntensity = -1f;

        public bool IsShown => gameObject.activeSelf && !_isLeaving;

        public void Appear(Vector3? toward)
        {
            if (_lightIntensity < 0f) _lightIntensity = _light.intensity;
            Vector3 way = (toward ?? transform.position + transform.parent.forward) - transform.position;
            if ((way.x * way.x) + (way.z * way.z) > 0.01f) _wantedYaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            if (!gameObject.activeSelf)
            {
                _shown = 0f;
                _yaw = _wantedYaw;
            }

            _isLeaving = false;
            gameObject.SetActive(true);
            Pose();
        }

        public void Vanish() => _isLeaving = true;

        private void Update()
        {
            _shown = Mathf.Clamp01(_shown + (_isLeaving ? -Time.deltaTime / VanishSeconds : Time.deltaTime / AppearSeconds));
            if (_isLeaving && _shown <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }

            _yaw = Mathf.LerpAngle(_yaw, _wantedYaw, 1f - Mathf.Exp(-TurnSpeed * Time.deltaTime));
            Pose();
        }

        /// <summary>First a thin line grows up, then it opens; until it stands there it flickers, and now and then after.</summary>
        private void Pose()
        {
            float height = Mathf.SmoothStep(0f, 1f, _shown * 2f);
            float width = Mathf.Max(Thinnest, Mathf.SmoothStep(0f, 1f, (_shown * 2f) - 1f));
            transform.localScale = new Vector3(width, height, width);
            transform.rotation = Quaternion.Euler(0f, _yaw + (Mathf.Sin(Time.time * 0.7f) * SwayDegrees), 0f);

            float noise = Mathf.PerlinNoise(Time.time * 18f, 0.5f);
            bool isLit = _shown >= 1f ? noise > 0.12f : noise > 0.35f;
            float brightness = isLit ? 1f : _shown >= 1f ? SteadyDim : 0.3f;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(GlowId, _renderer.sharedMaterial.GetColor(GlowId) * brightness);
            _block.SetColor(BaseColorId, _renderer.sharedMaterial.GetColor(BaseColorId) * brightness);
            _renderer.SetPropertyBlock(_block);
            _light.intensity = _lightIntensity * height * brightness;
        }
    }
}
