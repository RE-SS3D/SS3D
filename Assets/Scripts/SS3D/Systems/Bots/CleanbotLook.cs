using System;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// What everyone sees of a Cleanbot's state: its sensor lit while on, its arm sweeping and brush turning while it cleans.
    /// </summary>
    public sealed class CleanbotLook : MonoBehaviour
    {
        private static readonly int Cleaning = Animator.StringToHash("Cleaning");

        [SerializeField]
        private BotControls _controls;

        [SerializeField]
        private Animator _animator;

        [Tooltip("The sensor dome: every slot takes the off material while the bot is off, so nothing on it glows.")]
        [SerializeField]
        private Renderer _light;

        [SerializeField]
        private Material _offMaterial;

        [SerializeField]
        private Transform _brush;

        [SerializeField]
        private Vector3 _brushAxis = Vector3.up;

        [SerializeField]
        private float _brushDegreesPerSecond = 720f;

        private Material[] _lit;
        private Material[] _unlit;
        private Quaternion _brushRest;
        private float _brushAngle;
        private bool _shownOn = true;

        private void Awake()
        {
            if (_light != null && _offMaterial != null)
            {
                _lit = _light.sharedMaterials;
                _unlit = new Material[_lit.Length];
                Array.Fill(_unlit, _offMaterial);
            }

            if (_brush != null)
            {
                _brushRest = _brush.localRotation;
            }
        }

        /// <summary>Late, after the Animator has posed the brush, so the spin isn't written over.</summary>
        private void LateUpdate()
        {
            if (_controls == null || !_controls.IsSpawned)
            {
                return;
            }

            if (_lit != null && _shownOn != _controls.IsOn)
            {
                _shownOn = _controls.IsOn;
                _light.sharedMaterials = _shownOn ? _lit : _unlit;
            }

            bool cleaning = _controls.IsCleaning;
            if (_animator != null)
            {
                _animator.SetBool(Cleaning, cleaning);
            }

            if (_brush != null)
            {
                if (cleaning)
                {
                    _brushAngle = (_brushAngle + _brushDegreesPerSecond * Time.deltaTime) % 360f;
                }

                _brush.localRotation = _brushRest * Quaternion.AngleAxis(_brushAngle, _brushAxis);
            }
        }
    }
}
