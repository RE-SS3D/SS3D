using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The lamp of a worn helmet (<see cref="HelmetLightItemExtension"/>), shone from the wearer's head on every client while
    /// <see cref="EvaGearController.HelmetLightOn"/> says it is on. A head-mounted flashlight, weaker than the carried one
    /// (rendering-lighting.md §3, Hero tier: it needs no power): a short wide spot that fades in and out in a few hundredths of
    /// a second. It is a child of the head bone, so it points wherever the head does, and the head already turns to the spot
    /// its wearer looks at (<c>HeadLookAim</c>). It casts no shadow, as no tier turns additional-light shadows on.
    /// </summary>
    /// <remarks>
    /// Lives on the Human root, beside <see cref="EvaGearController"/> but without a RequireComponent on it: the lobby's
    /// preview body strips every NetworkBehaviour, and a hard dependency would stop that. The lamp object is made here, under
    /// the head bone, so no bone of the human model carries a prefab override. The pose below is in the head bone's space,
    /// written by <c>HelmetLightPrefabSetup</c> from where the helmet model has its lamp.
    /// </remarks>
    public sealed class HelmetLightVisuals : MonoBehaviour
    {
        private const string LampName = "HelmetLamp";

        /// <summary>The beam tips this far below the way the body faces, so it lands on the floor ahead.</summary>
        private const float PitchDownDegrees = 6f;

        [Header("Pose, in the head bone's space")]
        [SerializeField] private Vector3 _localPosition = new(0f, 0.1f, 0.12f);

        [Header("Light: a weaker spot than the flashlight (FlashlightBlue: 35, 9 m, 75°)")]
        [SerializeField] private Color _color = new(1f, 0.97f, 0.88f);
        [SerializeField, Min(0f)] private float _intensity = 20f;
        [SerializeField, Min(0.1f)] private float _range = 7f;
        [SerializeField, Range(1f, 179f)] private float _spotAngle = 80f;
        [SerializeField, Range(0f, 179f)] private float _innerSpotAngle = 45f;

        [Tooltip("Seconds to go from dark to full and back.")]
        [SerializeField, Min(0f)] private float _fadeSeconds = 0.08f;

        private EvaGearController _gear;
        private Light _light;
        private BodyLight _lamp;
        private float _level;

        /// <summary>The lamp's light, once the head bone is found; null on a body with no human rig.</summary>
        public Light Lamp => _light;

        /// <summary>The lamp is shining now: on, and not yet faded out.</summary>
        public bool IsShining => _light != null && _light.enabled;

        /// <summary>Recipe: where the lamp sits, in the head bone's space.</summary>
        public void SetPose(Vector3 localPosition)
        {
            _localPosition = localPosition;
        }

        public Vector3 LocalPosition => _localPosition;

        private void Awake()
        {
            _gear = GetComponent<EvaGearController>();
        }

        /// <summary>
        /// Makes the lamp under the head bone once the rig has one. The beam's direction is measured here from the head as
        /// the body stands (facing the body's forward, tipped <see cref="PitchDownDegrees"/> down), not from the mesh: a
        /// skinned mesh's space is not its renderer's, so a direction read off the model pointed the beam at the ceiling.
        /// </summary>
        private bool TryMakeLamp()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null)
            {
                return false;
            }

            GameObject lamp = new(LampName);
            lamp.transform.SetParent(head, false);
            lamp.transform.localPosition = _localPosition;
            Vector3 ahead = Quaternion.AngleAxis(PitchDownDegrees, transform.right) * transform.forward;
            lamp.transform.rotation = Quaternion.LookRotation(ahead, transform.up);
            _light = lamp.AddComponent<Light>();
            _light.type = LightType.Spot;
            _light.color = _color;
            _light.intensity = _intensity;
            _light.range = _range;
            _light.spotAngle = _spotAngle;
            _light.innerSpotAngle = _innerSpotAngle;
            _light.shadows = LightShadows.None;
            _lamp = BodyLight.Of(_light);
            _lamp.Switch(false);
            return true;
        }

        private void Start()
        {
            TryMakeLamp();
        }

        private void LateUpdate()
        {
            bool on = _gear != null && _gear.IsSpawned && _gear.HelmetLightOn;
            if (_light == null && (!on || !TryMakeLamp()))
            {
                return;
            }

            float target = on ? 1f : 0f;
            _level = _fadeSeconds > 0f ? Mathf.MoveTowards(_level, target, Time.deltaTime / _fadeSeconds) : target;
            bool lit = _level > 0.001f;
            _lamp.Switch(lit);
            if (lit)
            {
                _light.intensity = _intensity * _level;
            }
        }

        private void OnDisable()
        {
            if (_lamp != null)
            {
                _lamp.Switch(false);
            }

            _level = 0f;
        }
    }
}
