using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// Throws a spent casing (<see cref="GunLitter"/>) out of a gun on each shot, from the gun's ejection socket.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class CasingEjector : MonoBehaviour
    {
        [Tooltip("Where the casing comes out (socket_bulletcases_ejection). Only its position counts, not its rotation.")]
        [SerializeField] private Transform _port;
        [SerializeField] private GunLitter _casing;
        [Tooltip("Size of the casing: 1 is the model's, 9 cm long.")]
        [SerializeField] private float _casingScale = 0.6f;
        [Tooltip("The throw in the gun's own space, metres per second: x out of its right side, y up, z along the barrel.")]
        [SerializeField] private Vector3 _ejectVelocity = new(1.5f, 1.3f, -0.3f);
        [Tooltip("How much the throw varies from shot to shot, as a share of it.")]
        [Range(0f, 0.5f)] [SerializeField] private float _variation = 0.25f;

        /// <summary>The ejection socket.</summary>
        public Transform Port => _port;

        public void Eject() => Eject(transform, _port);

        /// <summary>
        /// Ejects from <paramref name="port"/> of <paramref name="gun"/>: this gun, or a copy of its meshes (the animation viewer's).
        /// </summary>
        public void Eject(Transform gun, Transform port)
        {
            if (gun == null || port == null || _casing == null || !MuzzleFlashVfx.IsSupported)
            {
                return;
            }

            Vector3 velocity = (_ejectVelocity * Random.Range(1f - _variation, 1f + _variation))
                + (Random.insideUnitSphere * (_ejectVelocity.magnitude * _variation * 0.5f));
            GunLitter casing = Instantiate(_casing, port.position, gun.rotation);
            casing.transform.localScale *= _casingScale;
            GunLitter.Launch(casing, gun.TransformDirection(velocity));
        }
    }
}
