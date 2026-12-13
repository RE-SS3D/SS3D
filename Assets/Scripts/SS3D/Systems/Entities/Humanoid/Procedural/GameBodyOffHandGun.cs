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
    internal sealed class GameBodyOffHandGun
    {
        private readonly ProceduralHumanoidAnimator _procedural;
        private readonly Hands _hands;
        private readonly ProceduralAnimationSettings _settings;
        private GameObject _item;
        private bool _left;
        /// <summary>The grip the second gun hangs by: its one-handed hold for a gun held from the hip, else its aim grip.</summary>
        private HeldItemPose _hold;
        private Transform _muzzle;
        /// <summary>The muzzle marker made on a gun with none of its own (to destroy with it).</summary>
        private Transform _muzzleMarker;
        private Transform _parent;
        private Vector3 _localPosition;
        private Quaternion _localRotation;
        private bool _moved;

        internal GameBodyOffHandGun(ProceduralHumanoidAnimator procedural, Hands hands, ProceduralAnimationSettings settings)
        {
            _procedural = procedural;
            _hands = hands;
            _settings = settings;
        }

        /// <summary>Where the second gun's shots leave from (null with none): the aim turns its hand onto the aim point.</summary>
        internal Transform Muzzle => _muzzle;

        /// <summary>
        /// Two guns are aimed at once in this snapshot: a gun is wielded with one hand (a pistol aimed with the other hand busy, or a
        /// gun from the hip) and the other hand holds a second one.
        /// </summary>
        internal bool IsAimed(BodyAnimationSnapshot snapshot)
        {
            return snapshot.CombatMode == HumanoidCombatMode.Ranged && _item != null && _muzzle != null
                && (snapshot.OneHandedAim || (snapshot.PistolHold && snapshot.OffHandBusy));
        }

        /// <summary>Every frame: the gun in the other hand while the owner chose to aim two, followed as the first is (made again when it or its hand changes).</summary>
        internal void Track()
        {
            GameObject item = null;
            bool left = false;
            RangedWeaponItemExtension gun = null;
            if (_hands != null && DualWieldRules.TryGet(_hands, out _, out _, out Hand offHand, out gun))
            {
                item = gun.gameObject;
                left = offHand.Side == HandSide.Left;
            }

            if (item == _item && left == _left)
            {
                return;
            }

            Release();
            if (item == null)
            {
                return;
            }

            _item = item;
            _left = left;
            HeldItemPoseLibrary library = _settings.HeldItemPoses;
            if (library != null)
            {
                library.TryGetByName(item.name, out HeldItemPose aim);
                library.TryGetOneHandedByName(item.name, out HeldItemPose oneHanded);
                _hold = oneHanded ?? aim;
            }

            Transform own = gun.Muzzle;
            if (own != null && own != gun.transform)
            {
                _muzzle = own;
                return;
            }

            gun.GetMuzzleWorldPose(out Vector3 position, out Vector3 forward);
            _muzzleMarker = new GameObject("Procedural Off-hand Muzzle").transform;
            _muzzleMarker.SetParent(gun.transform, false);
            _muzzleMarker.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            _muzzle = _muzzleMarker;
        }

        /// <summary>After the arms are posed: the second gun hangs from its hand by its grip, as the first does when it hangs from the hand.</summary>
        internal void Hang()
        {
            if (_item == null || _hold == null || _procedural == null || _procedural.Rig == null || !_procedural.GunHold.DualWield)
            {
                return;
            }

            Transform item = _item.transform;
            float weight = _procedural.CombatBlend * _procedural.CoverWeight;
            if (weight <= 0f || item.parent == null)
            {
                return;
            }

            // Where the inventory placed it, to put back.
            _parent = item.parent;
            item.GetLocalPositionAndRotation(out _localPosition, out _localRotation);
            Transform hand = _left ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
            _hold.Primary.ItemInHand(out Vector3 position, out Quaternion rotation);
            if (_left)
            {
                _procedural.Rig.MirrorInBone(hand, ref position, ref rotation);
            }

            item.SetPositionAndRotation(Vector3.Lerp(item.position, hand.position + (hand.rotation * position), weight),
                Quaternion.Slerp(item.rotation, hand.rotation * rotation, weight));
            _moved = true;
        }

        /// <summary>
        /// Once it hangs from its hand and the hand poses' arm turns are on the arm: the hand turns until the second gun's muzzle
        /// points at the aim, as the first gun's does (<see cref="GameBodyHeldItem.Reaim"/>).
        /// </summary>
        internal void Reaim(float weight)
        {
            if (_moved && _item != null)
            {
                _procedural.ReaimGunHand(_left, _muzzle, _item.transform, weight);
            }
        }

        /// <summary>The second gun back where the inventory placed it, if it is still there.</summary>
        internal void Restore()
        {
            if (!_moved)
            {
                return;
            }

            _moved = false;
            if (_item != null && _item.transform.parent == _parent)
            {
                _item.transform.SetLocalPositionAndRotation(_localPosition, _localRotation);
            }
        }

        internal void Release()
        {
            Restore();
            if (_muzzleMarker != null)
            {
                _muzzleMarker.gameObject.Dispose(true);
            }

            _muzzleMarker = null;
            _muzzle = null;
            _hold = null;
            _item = null;
            _parent = null;
        }
    }
}
