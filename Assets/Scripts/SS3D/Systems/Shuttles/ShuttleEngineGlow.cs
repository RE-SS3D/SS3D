using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// The burn in a shuttle engine's cone, on every client: low while it flies in ordinary space, building up as it charges
    /// for a jump, full in hyperspace. It follows the <see cref="ShuttleDrive"/> of the grid the engine is built on; one
    /// built on the station stays dark.
    /// </summary>
    public sealed class ShuttleEngineGlow : MonoBehaviour
    {
        private const float ThrustLevel = 0.3f;
        private const float EaseSeconds = 0.5f;

        /// <summary>The haze round the flame, against the flame itself.</summary>
        private const float HaloWidth = 1.35f;
        private const float HaloIntensity = 0.35f;

        [Tooltip("The middle of each cone's throat, where its flame starts, in the engine's own space. The cones open forward.")]
        [SerializeField] private Vector3[] _throats;
        [Tooltip("The flame's radius at the throat, and its length at a full burn, metres.")]
        [SerializeField] private float _radius = 0.17f;
        [SerializeField] private float _length = 1f;
        [SerializeField] private float _intensity = 2.5f;

        private ShuttleDrive _drive;

        /// <summary>A flame and its haze for each throat; made on first use.</summary>
        private MeshRenderer[] _flames;
        private MaterialPropertyBlock _block;

        /// <summary>How hard it burns now, 0–1, as this client shows it.</summary>
        public float Level { get; private set; }

        private void OnEnable() => FindDrive();

        private void OnTransformParentChanged() => FindDrive();

        private void FindDrive() =>
            _drive = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null ? GetComponentInParent<ShuttleDrive>() : null;

        private void Update()
        {
            ShuttleDriveState state = _drive != null ? _drive.State : ShuttleDriveState.Off;
            if (state == ShuttleDriveState.Off && Level <= 0f)
            {
                return;
            }

            float target = state switch
            {
                ShuttleDriveState.Off => 0f,
                ShuttleDriveState.Thrust => ThrustLevel,
                _ => 1f,
            };
            float seconds = state == ShuttleDriveState.Charging ? ShuttleDrive.ChargeSeconds : EaseSeconds;
            Level = Mathf.MoveTowards(Level, target, Time.deltaTime / seconds);
            Burn();
        }

        private void Burn()
        {
            if (_flames == null)
            {
                _block = new MaterialPropertyBlock();
                _flames = new MeshRenderer[_throats.Length * 2];
                for (int i = 0; i < _throats.Length; i++)
                {
                    _flames[i * 2] = FlameCone.Create(transform, "EngineFlame");
                    _flames[(i * 2) + 1] = FlameCone.Create(transform, "EngineHaze");
                }
            }

            for (int i = 0; i < _throats.Length; i++)
            {
                Burn(_flames[i * 2], _throats[i], 1f, 1f, core: 1f);
                Burn(_flames[(i * 2) + 1], _throats[i], HaloWidth, HaloIntensity, core: 0f);
            }
        }

        private void Burn(MeshRenderer cone, Vector3 throat, float width, float brightness, float core)
        {
            cone.gameObject.SetActive(Level > 0f);
            cone.transform.localPosition = throat;
            float radius = _radius * width * Mathf.Lerp(0.6f, 1f, Level);
            cone.transform.localScale = new Vector3(radius, radius, _length * Mathf.Lerp(0.3f, 1f, Level));
            FlameCone.Feed(cone, _block, _intensity * brightness * Level, core);
        }
    }
}
