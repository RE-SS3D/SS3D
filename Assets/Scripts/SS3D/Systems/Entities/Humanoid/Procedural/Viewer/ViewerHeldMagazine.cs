using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A held gun's magazine copy, resting on the gun and carried by a hand during the reload, as <see cref="ReloadMagazineHandoff"/> does.</summary>
    internal readonly struct ViewerHeldMagazine
    {
        private readonly Transform _magazine;
        private readonly Vector3 _restPosition;
        private readonly Quaternion _restRotation;
        private readonly Vector3 _handPosition;
        private readonly Quaternion _handRotation;

        public ViewerHeldMagazine(GameObject prefab, Transform itemRoot)
        {
            RangedWeaponItemExtension gun = prefab != null ? prefab.GetComponent<RangedWeaponItemExtension>() : null;
            _magazine = gun != null ? ViewerHeldItem.FindInCopy(prefab, gun.Magazine, itemRoot) : null;
            _restPosition = _magazine != null ? _magazine.localPosition : Vector3.zero;
            _restRotation = _magazine != null ? _magazine.localRotation : Quaternion.identity;
            _handPosition = gun != null ? gun.MagazineHandPosition : Vector3.zero;
            _handRotation = gun != null ? gun.MagazineHandRotation : Quaternion.identity;
        }

        /// <summary>Back on the gun, then toward the hand by the reload's hand weight (negative time: not reloading).</summary>
        public void Pose(Transform leftHand, float reloadNormalizedTime)
        {
            if (_magazine == null)
            {
                return;
            }

            _magazine.SetLocalPositionAndRotation(_restPosition, _restRotation);
            float weight = leftHand != null && reloadNormalizedTime >= 0f ? ReloadMagazineHandoff.HandWeight(reloadNormalizedTime) : 0f;
            if (weight <= 0f)
            {
                return;
            }

            _magazine.SetPositionAndRotation(
                Vector3.Lerp(_magazine.position, leftHand.TransformPoint(_handPosition), weight),
                Quaternion.Slerp(_magazine.rotation, leftHand.rotation * _handRotation, weight));
        }
    }
}
