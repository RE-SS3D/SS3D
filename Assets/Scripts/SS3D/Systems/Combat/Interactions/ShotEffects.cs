using SS3D.Core;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// What a gun's shot does besides its tracer and casing: the jolt and shake of the shooter's own view, how hard it kicks the
    /// shooter's body, the light the muzzle flash
    /// throws, the dent round the holes it leaves (<see cref="BulletHoleDent"/>) and whether they glow while they cool
    /// (<see cref="BulletHoleGlow"/>). Presentation only. A gun without it has no kick, the flash's own small light and cold,
    /// flat holes. The values are read at each shot.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class ShotEffects : MonoBehaviour
    {
        [Header("Camera kick")]
        [Tooltip("How far the shooter's view jumps back from a shot, in percent of the camera's distance, so it looks the same at any zoom. 0 is none.")]
        [Range(0f, 5f)] [SerializeField] private float _cameraKick = 0.8f;
        [Tooltip("How long the view takes to settle, in seconds.")]
        [Range(0.02f, 0.5f)] [SerializeField] private float _cameraKickSeconds = 0.12f;
        [Tooltip("How far the shooter's view shakes from a shot, in metres. 0 is none (most guns).")]
        [Range(0f, 0.3f)] [SerializeField] private float _cameraShake;
        [Tooltip("How long the shake lasts, in seconds.")]
        [Range(0.02f, 0.5f)] [SerializeField] private float _cameraShakeSeconds = 0.15f;

        [Header("Body kick")]
        [Tooltip("The shooter's body recoil per shot, as a multiple of the stance's own (ProceduralBodySettings): 1 is a rifle's or pistol's.")]
        [Range(0.5f, 5f)] [SerializeField] private float _bodyKick = 1f;

        [Header("Muzzle light")]
        [SerializeField] private Color _lightColor = new(1f, 0.82f, 0.45f);
        [Tooltip("0 is no light.")]
        [Range(0f, 20f)] [SerializeField] private float _lightIntensity = 3f;
        [Tooltip("How far the light reaches, in metres.")]
        [Range(0.5f, 10f)] [SerializeField] private float _lightRange = 3.5f;
        [Range(0.02f, 0.3f)] [SerializeField] private float _lightSeconds = 0.08f;

        [Header("Dent")]
        [Tooltip("How strongly the dent round a hole is shaded. 0 makes no dent: the hole is the flat decal.")]
        [Range(0f, 1f)] [SerializeField] private float _dent = 0.9f;
        [Tooltip("The dent's width, in widths of the hole.")]
        [Range(1f, 4f)] [SerializeField] private float _dentSize = 1.5f;
        [Tooltip("How far the torn rim stands out of the surface, in metres.")]
        [Range(0.005f, 0.2f)] [SerializeField] private float _dentHeight = 0.05f;
        [Tooltip("How much the rim leans toward where the shot came from. 0 stands square on the surface.")]
        [Range(0f, 1f)] [SerializeField] private float _dentLean = 1f;
        [Tooltip("The dent's cross section, from its middle (left) to its outer edge (right): 0 is the surface, 1 the full height. End at 0.")]
        [SerializeField] private AnimationCurve _dentProfile = DefaultDentProfile();

        [Header("Hot bullet holes")]
        [Tooltip("The holes this gun leaves glow, then cool to black.")]
        [SerializeField] private bool _hotHoles;
        [SerializeField] private Color _hotColor = new(1f, 0.42f, 0.06f);
        [Tooltip("How long a hole takes to go cold, in seconds.")]
        [Range(0.5f, 20f)] [SerializeField] private float _coolSeconds = 3f;

        /// <summary>The shooter's body recoil per shot, as a multiple of the stance's own (1 for most guns).</summary>
        public float BodyKick => _bodyKick;

        public Color LightColor => _lightColor;

        public float LightIntensity => _lightIntensity;

        public float LightRange => _lightRange;

        public float LightSeconds => _lightSeconds;

        public float Dent => _dent;

        public float DentSize => _dentSize;

        public float DentHeight => _dentHeight;

        public float DentLean => _dentLean;

        public AnimationCurve DentProfile => _dentProfile;

        public bool HotHoles => _hotHoles;

        public Color HotColor => _hotColor;

        public float CoolSeconds => _coolSeconds;

        /// <summary>
        /// Jolts this client's view back from a shot toward <paramref name="shot"/>, and shakes it when the gun asks for a shake: for
        /// the shooter's own client only.
        /// </summary>
        public void KickCamera(Vector3 shot)
        {
            if (SceneRegistry<CameraFollow>.Count == 0)
            {
                return;
            }

            CameraFollow follow = SceneRegistry<CameraFollow>.All[0];
            shot.y = 0f;
            if (_cameraKick > 0f && shot.sqrMagnitude > 0.0001f)
            {
                follow.AddKick(-shot.normalized, _cameraKick * 0.01f, _cameraKickSeconds);
            }

            follow.AddImpulse(_cameraShake, _cameraShakeSeconds);
        }

        // A shuttlecock without its feathers: a low rounded middle, a smooth rim round it, flaring out down to the surface.
        private static AnimationCurve DefaultDentProfile() => new(
            new Keyframe(0f, 0.05f, 0f, 0f), new Keyframe(0.3f, 0.18f, 1.5f, 1.5f), new Keyframe(0.52f, 1f, 0f, 0f),
            new Keyframe(0.74f, 0.34f, -2.2f, -2.2f), new Keyframe(1f, 0f, 0f, 0f));
    }
}
