using SS3D.Core;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// What a gun's shot does besides its tracer and casing: the jolt of the shooter's own view, the light the muzzle flash
    /// throws, and whether the holes it leaves glow while they cool (<see cref="BulletHoleGlow"/>). Presentation only. A gun
    /// without it has no kick, the flash's own small light and cold holes. The values are read at each shot.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class ShotEffects : MonoBehaviour
    {
        [Header("Camera kick")]
        [Tooltip("How far the shooter's view jumps back from a shot, in percent of the camera's distance, so it looks the same at any zoom. 0 is none.")]
        [Range(0f, 5f)] [SerializeField] private float _cameraKick = 0.8f;
        [Tooltip("How long the view takes to settle, in seconds.")]
        [Range(0.02f, 0.5f)] [SerializeField] private float _cameraKickSeconds = 0.12f;

        [Header("Muzzle light")]
        [SerializeField] private Color _lightColor = new(1f, 0.82f, 0.45f);
        [Tooltip("0 is no light.")]
        [Range(0f, 20f)] [SerializeField] private float _lightIntensity = 3f;
        [Tooltip("How far the light reaches, in metres.")]
        [Range(0.5f, 10f)] [SerializeField] private float _lightRange = 3.5f;
        [Range(0.02f, 0.3f)] [SerializeField] private float _lightSeconds = 0.08f;

        [Header("Hot bullet holes")]
        [Tooltip("The holes this gun leaves glow, then cool to black.")]
        [SerializeField] private bool _hotHoles;
        [SerializeField] private Color _hotColor = new(1f, 0.42f, 0.06f);
        [Tooltip("How long a hole takes to go cold, in seconds.")]
        [Range(0.5f, 20f)] [SerializeField] private float _coolSeconds = 3f;

        public Color LightColor => _lightColor;

        public float LightIntensity => _lightIntensity;

        public float LightRange => _lightRange;

        public float LightSeconds => _lightSeconds;

        public bool HotHoles => _hotHoles;

        public Color HotColor => _hotColor;

        public float CoolSeconds => _coolSeconds;

        /// <summary>Jolts this client's view back from a shot toward <paramref name="shot"/>: for the shooter's own client only.</summary>
        public void KickCamera(Vector3 shot)
        {
            shot.y = 0f;
            if (_cameraKick > 0f && shot.sqrMagnitude > 0.0001f && SceneRegistry<CameraFollow>.Count > 0)
            {
                SceneRegistry<CameraFollow>.All[0].AddKick(-shot.normalized, _cameraKick * 0.01f, _cameraKickSeconds);
            }
        }
    }
}
