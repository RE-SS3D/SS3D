using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A cross-fade for the arms and the guns when what the hands aim changes in a single frame while a gun is aimed: the other gun
    /// joins a dual wield or leaves it, or the aim swaps to the gun in the other hand (Swap Hands). Each of those changes which arm
    /// is reached out to which grip, which hold the item hangs by, which hand the item's hold poses turn and how the torso is turned
    /// for the aim, all at once, so the body would jump to the new pose. The last pose shown (the upper body's bones, and each held
    /// item where it sat in its hand) is kept, and the difference from the new pose, measured when it changes, fades out over
    /// <see cref="ProceduralBodySettings.GunSwitchSeconds"/> on top of the live pose (the walk and the aim go on underneath).
    /// </summary>
    internal sealed class GameBodyGunSwitch
    {
        /// <summary>A held item's pose in the hand that holds it.</summary>
        private struct HandItemPose
        {
            public Transform Item;
            public Transform Parent;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private readonly ProceduralHumanoidAnimator _procedural;
        private readonly Hands _hands;
        private readonly ProceduralAnimationSettings _settings;
        private ProceduralRig _rig;
        private Transform[] _bones;
        private Quaternion[] _shown;
        /// <summary>Each bone's offset from the live pose when the change came, in its parent's space: the pose shown before it.</summary>
        private Quaternion[] _delta;
        private readonly HandItemPose[] _shownItems = new HandItemPose[2];
        /// <summary>Each item's offset from the live pose when the change came, in its hand's space.</summary>
        private readonly HandItemPose[] _deltaItems = new HandItemPose[2];
        private readonly HandItemPose[] _livePose = new HandItemPose[2];
        private readonly bool[] _live = new bool[2];
        private readonly Transform[] _moved = new Transform[2];
        private readonly Transform[] _movedParent = new Transform[2];
        private readonly Vector3[] _movedPosition = new Vector3[2];
        private readonly Quaternion[] _movedRotation = new Quaternion[2];
        private bool _hasShown;
        private bool _shownRanged;
        private bool _shownLeft;
        private bool _shownDual;
        /// <summary>When the fade started (<see cref="Time.time"/>); negative while there is none.</summary>
        private float _start = -1f;

        internal GameBodyGunSwitch(ProceduralHumanoidAnimator procedural, Hands hands, ProceduralAnimationSettings settings)
        {
            _procedural = procedural;
            _hands = hands;
            _settings = settings;
        }

        /// <summary>
        /// The items the fade moved back where the inventory placed them. Before anything else reads or places an item this frame
        /// (the hold's own restore comes after, and puts back what it moved itself).
        /// </summary>
        internal void RestoreItems()
        {
            for (int hand = 0; hand < _moved.Length; hand++)
            {
                Transform item = _moved[hand];
                _moved[hand] = null;
                if (item != null && item.parent == _movedParent[hand])
                {
                    item.SetLocalPositionAndRotation(_movedPosition[hand], _movedRotation[hand]);
                }
            }
        }

        /// <summary>
        /// Last of the frame's posing: starts a fade when the aim changed hands or the dual wield changed (while aiming before and
        /// after), eases the arms and items from the pose shown before it, and keeps this frame's pose to fade from next time.
        /// Returns whether it changed a bone.
        /// </summary>
        internal bool Blend()
        {
            ProceduralRig rig = _procedural != null ? _procedural.Rig : null;
            if (rig == null || _hands == null)
            {
                return false;
            }

            if (_rig != rig)
            {
                _rig = rig;
                _bones = rig.UpperBodyBones();
                _shown = new Quaternion[_bones.Length];
                _delta = new Quaternion[_bones.Length];
                _hasShown = false;
                _start = -1f;
            }

            ProceduralCombatState combat = _procedural.Combat;
            bool ranged = combat.Mode == HumanoidCombatMode.Ranged;
            bool left = combat.WeaponInLeftHand;
            bool dual = combat.DualWield;
            float seconds = _settings.Body.GunSwitchSeconds;
            if (_hasShown && ranged && _shownRanged && seconds > 0.01f && (left != _shownLeft || dual != _shownDual))
            {
                MeasureOffsets(rig);
                _start = Time.time;
            }

            bool blended = false;
            if (_start >= 0f)
            {
                float progress = (Time.time - _start) / Mathf.Max(0.01f, seconds);
                if (progress >= 1f || !ranged)
                {
                    // Over, or the body left the aim (the stance's own blend takes it from there).
                    _start = -1f;
                }
                else
                {
                    FadeOffsets(rig, 1f - ProceduralMath.SmoothStep(0f, 1f, progress));
                    blended = true;
                }
            }

            KeepShown(rig, ranged, left, dual);
            return blended;
        }

        /// <summary>How far the live pose is from the one shown last frame: each bone's and each item's offset to fade out.</summary>
        private void MeasureOffsets(ProceduralRig rig)
        {
            for (int bone = 0; bone < _bones.Length; bone++)
            {
                _delta[bone] = _shown[bone] * Quaternion.Inverse(_bones[bone].localRotation);
            }

            for (int hand = 0; hand < _deltaItems.Length; hand++)
            {
                HandItemPose shown = _shownItems[hand];
                Transform item = HeldItemTransform(hand);
                _deltaItems[hand] = default;
                if (shown.Item == null || item != shown.Item || item.parent != shown.Parent)
                {
                    continue;
                }

                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                Quaternion live = Quaternion.Inverse(handBone.rotation) * item.rotation;
                _deltaItems[hand] = new HandItemPose
                {
                    Item = item,
                    Parent = item.parent,
                    Position = shown.Position - handBone.InverseTransformPoint(item.position),
                    Rotation = shown.Rotation * Quaternion.Inverse(live),
                };
            }
        }

        /// <summary>The offsets, <paramref name="remaining"/> of them left (1 when the change came, 0 when it is over), on the live pose.</summary>
        private void FadeOffsets(ProceduralRig rig, float remaining)
        {
            // Each item in its hand's space first: it was placed on the hand as the live pose has it, and the bones are about to move.
            for (int hand = 0; hand < _deltaItems.Length; hand++)
            {
                HandItemPose delta = _deltaItems[hand];
                Transform item = HeldItemTransform(hand);
                _live[hand] = false;
                if (delta.Item == null || item != delta.Item || item.parent != delta.Parent)
                {
                    continue;
                }

                // Where the inventory placed it, to put back (before anything moved it again).
                _moved[hand] = item;
                _movedParent[hand] = item.parent;
                item.GetLocalPositionAndRotation(out _movedPosition[hand], out _movedRotation[hand]);
                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                _livePose[hand] = new HandItemPose
                {
                    Item = item,
                    Position = handBone.InverseTransformPoint(item.position),
                    Rotation = Quaternion.Inverse(handBone.rotation) * item.rotation,
                };
                _live[hand] = true;
            }

            for (int bone = 0; bone < _bones.Length; bone++)
            {
                _bones[bone].localRotation = Quaternion.Slerp(Quaternion.identity, _delta[bone], remaining) * _bones[bone].localRotation;
            }

            for (int hand = 0; hand < _deltaItems.Length; hand++)
            {
                if (!_live[hand])
                {
                    continue;
                }

                HandItemPose delta = _deltaItems[hand];
                HandItemPose live = _livePose[hand];
                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                Vector3 position = live.Position + (delta.Position * remaining);
                Quaternion rotation = Quaternion.Slerp(Quaternion.identity, delta.Rotation, remaining) * live.Rotation;
                live.Item.SetPositionAndRotation(handBone.TransformPoint(position), handBone.rotation * rotation);
            }
        }

        /// <summary>This frame's final pose, which a change next frame fades from.</summary>
        private void KeepShown(ProceduralRig rig, bool ranged, bool left, bool dual)
        {
            for (int bone = 0; bone < _bones.Length; bone++)
            {
                _shown[bone] = _bones[bone].localRotation;
            }

            for (int hand = 0; hand < _shownItems.Length; hand++)
            {
                Transform item = HeldItemTransform(hand);
                if (item == null)
                {
                    _shownItems[hand] = default;
                    continue;
                }

                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                _shownItems[hand] = new HandItemPose
                {
                    Item = item,
                    Parent = item.parent,
                    Position = handBone.InverseTransformPoint(item.position),
                    Rotation = Quaternion.Inverse(handBone.rotation) * item.rotation,
                };
            }

            _shownRanged = ranged;
            _shownLeft = left;
            _shownDual = dual;
            _hasShown = true;
        }

        /// <summary>The item in the left (0) or right (1) hand.</summary>
        private Transform HeldItemTransform(int hand)
        {
            Hand held = TwoHandedWeaponRules.FindHand(_hands, hand == 0 ? HandSide.Left : HandSide.Right);
            Item item = held != null && held.Container != null ? held.ItemInHand : null;
            return item != null ? item.transform : null;
        }
    }
}
