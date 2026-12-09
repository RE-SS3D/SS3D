using Coimbra;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The second gun of a dual wield (<see cref="DualWieldRules"/>): the gun in the hand the selected one is not. The body aims
    /// it as the first (<see cref="ProceduralCombatState.OffHandMuzzle"/>, both held out the same way, one on each side) and it
    /// hangs from its own hand by its grip in the library, mirrored for the left hand, where the first may be placed from the chest.
    /// No chest placement while two guns are aimed: the hands hold them, nothing else does.
    /// </summary>
    public sealed partial class ProceduralGameBody
    {
        private GameObject _offItem;
        private bool _offLeft;
        /// <summary>The grip the second gun hangs by: its one-handed hold for a gun held from the hip, else its aim grip.</summary>
        private HeldItemPose _offHold;
        private Transform _offMuzzle;
        /// <summary>The muzzle marker made on a gun with none of its own (to destroy with it).</summary>
        private Transform _offMuzzleMarker;
        private Transform _offParent;
        private Vector3 _offLocalPosition;
        private Quaternion _offLocalRotation;
        private bool _offMoved;

        /// <summary>
        /// Two guns are aimed at once in this snapshot: a gun is wielded with one hand (a pistol aimed with the other hand busy, or a
        /// gun from the hip) and the other hand holds a second one.
        /// </summary>
        private bool DualWielding(BodyAnimationSnapshot snapshot)
        {
            return snapshot.CombatMode == HumanoidCombatMode.Ranged && _offItem != null && _offMuzzle != null
                && (snapshot.OneHandedAim || (snapshot.PistolHold && snapshot.OffHandBusy));
        }

        /// <summary>Every frame: the gun in the other hand while the owner chose to aim two, followed as the first is (made again when it or its hand changes).</summary>
        private void TrackOffHandGun()
        {
            GameObject item = null;
            bool left = false;
            RangedWeaponItemExtension gun = null;
            if (_hands != null && DualWieldRules.TryGet(_hands, out _, out _, out Hand offHand, out gun))
            {
                item = gun.gameObject;
                left = offHand.Side == HandSide.Left;
            }

            if (item == _offItem && left == _offLeft)
            {
                return;
            }

            ReleaseOffHandGun();
            if (item == null)
            {
                return;
            }

            _offItem = item;
            _offLeft = left;
            HeldItemPoseLibrary library = _settings.HeldItemPoses;
            if (library != null)
            {
                library.TryGetByName(item.name, out HeldItemPose aim);
                library.TryGetOneHandedByName(item.name, out HeldItemPose oneHanded);
                _offHold = oneHanded ?? aim;
            }

            Transform own = gun.Muzzle;
            if (own != null && own != gun.transform)
            {
                _offMuzzle = own;
                return;
            }

            gun.GetMuzzleWorldPose(out Vector3 position, out Vector3 forward);
            _offMuzzleMarker = new GameObject("Procedural Off-hand Muzzle").transform;
            _offMuzzleMarker.SetParent(gun.transform, false);
            _offMuzzleMarker.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            _offMuzzle = _offMuzzleMarker;
        }

        /// <summary>After the arms are posed: the second gun hangs from its hand by its grip, as the first does when it hangs from the hand.</summary>
        private void HangOffHandGun()
        {
            if (_offItem == null || _offHold == null || _procedural == null || _procedural.Rig == null || !_procedural.GunHold.DualWield)
            {
                return;
            }

            Transform item = _offItem.transform;
            float weight = _procedural.CombatBlend * _procedural.CoverWeight;
            if (weight <= 0f || item.parent == null)
            {
                return;
            }

            // Where the inventory placed it, to put back.
            _offParent = item.parent;
            item.GetLocalPositionAndRotation(out _offLocalPosition, out _offLocalRotation);
            Transform hand = _offLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
            _offHold.Primary.ItemInHand(out Vector3 position, out Quaternion rotation);
            if (_offLeft)
            {
                _procedural.Rig.MirrorInBone(hand, ref position, ref rotation);
            }

            item.SetPositionAndRotation(Vector3.Lerp(item.position, hand.position + (hand.rotation * position), weight),
                Quaternion.Slerp(item.rotation, hand.rotation * rotation, weight));
            _offMoved = true;
        }

        /// <summary>
        /// After the guns hang from their hands and the hand poses' arm turns are on the arms: each hand that aims a gun alone (two
        /// guns, or a pistol held out in one hand) turns until its gun's muzzle points at the aim, so a pose authored at another aim,
        /// or for a gun held on its own, does not leave it aimed up or down.
        /// </summary>
        private void ReaimHeldGuns()
        {
            ProceduralCombatState gun = _procedural != null ? _procedural.GunHold : default;
            if (_procedural == null || _procedural.Rig == null || !(gun.DualWield || gun.PistolOneHanded))
            {
                return;
            }

            float weight = _procedural.CombatBlend * _procedural.CoverWeight;
            if (_heldMoved && _gripItem != null)
            {
                _procedural.ReaimGunHand(_gripLeft, gun.Muzzle, _gripItem.transform, weight);
            }

            if (gun.DualWield && _offMoved && _offItem != null)
            {
                _procedural.ReaimGunHand(_offLeft, _offMuzzle, _offItem.transform, weight);
            }
        }

        /// <summary>The second gun back where the inventory placed it, if it is still there.</summary>
        private void RestoreOffHandGun()
        {
            if (!_offMoved)
            {
                return;
            }

            _offMoved = false;
            if (_offItem != null && _offItem.transform.parent == _offParent)
            {
                _offItem.transform.SetLocalPositionAndRotation(_offLocalPosition, _offLocalRotation);
            }
        }

        private void ReleaseOffHandGun()
        {
            RestoreOffHandGun();
            if (_offMuzzleMarker != null)
            {
                _offMuzzleMarker.gameObject.Dispose(true);
            }

            _offMuzzleMarker = null;
            _offMuzzle = null;
            _offHold = null;
            _offItem = null;
            _offParent = null;
        }
    }
}
