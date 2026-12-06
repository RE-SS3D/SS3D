using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A second gun in the other hand: with both hands shown, a gun aimed with one hand has a twin in the free hand, held the same
    /// way mirrored and aimed at the same point, so the two together show both hands aiming (two pistols held out, or two guns
    /// from the hip). The body aims it (<see cref="ProceduralCombatState.OffHandMuzzle"/>) and the hand poses of the aim lay its
    /// fingers and arm turns on the other arm. A preview only: it does not fire, and the game has no second gun.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private GameObject _twinPivot;
        private Transform _twinRoot;
        private Transform _twinMuzzle;
        private GameObject _twinPrefab;
        private bool _twinLeft;

        /// <summary>The second gun's muzzle while two guns are aimed at once, else null.</summary>
        internal Transform TwinMuzzle => _twinMuzzle;

        /// <summary>Both hands are shown and the aimed gun is held in one: the other hand holds a second gun of the same kind.</summary>
        internal bool DualWield => _active && _edit != null && _viewer.OneHandedAim && _handsShown == ViewerHands.Both
            && Mode == ViewerHoldMode.Aim;

        /// <summary>
        /// Every frame, before the arms are posed: the twin is made when the hold calls for it and put in the other hand by the
        /// gun's own grip (the right hand's, mirrored for the left), or let go when it does not.
        /// </summary>
        private void SyncTwinGun()
        {
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            HeldItemPose held = _viewer.ItemPositioning.HeldPose;
            bool dual = DualWield && rig != null && held != null;
            _viewer.ItemPositioning.HangFromHand = dual;
            if (!dual)
            {
                DisposeTwinGun();
                return;
            }

            bool left = !WeaponLeft;
            if (_twinPivot == null || _twinPrefab != _edit.Prefab || _twinLeft != left)
            {
                DisposeTwinGun();
                Transform hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
                _twinPivot = ViewerHeldItem.Attach(_edit.Prefab, hand, left, out _twinMuzzle, out _twinRoot);
                _twinPrefab = _edit.Prefab;
                _twinLeft = left;
            }

            Transform pivot = _twinPivot.transform;
            pivot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            held.Primary.ItemInHand(out Vector3 position, out Quaternion rotation);
            if (left)
            {
                rig.MirrorInBone(pivot.parent, ref position, ref rotation);
            }

            HeldItemPlacement.SetLocalPose(_twinRoot, pivot, position, rotation);
        }

        /// <summary>
        /// After the arm turns of the hand poses are on both arms: each hand turns until its gun's muzzle points at the aim, as the
        /// game's body does it (both guns hang from their hands here, so they follow).
        /// </summary>
        private void ReaimDualGuns()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null || !DualWield || _twinMuzzle == null)
            {
                return;
            }

            float weight = Mathf.Clamp01(body.CombatBlend);
            body.ReaimGunHand(WeaponLeft, body.Combat.Muzzle, null, weight);
            body.ReaimGunHand(!WeaponLeft, _twinMuzzle, null, weight);
        }

        private void DisposeTwinGun()
        {
            _viewer.ItemPositioning.HangFromHand = false;
            if (_twinPivot != null)
            {
                _twinPivot.Dispose(true);
            }

            _twinPivot = null;
            _twinRoot = null;
            _twinMuzzle = null;
            _twinPrefab = null;
        }
    }
}
