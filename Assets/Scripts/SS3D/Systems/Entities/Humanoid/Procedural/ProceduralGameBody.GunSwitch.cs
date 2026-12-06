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
    public sealed partial class ProceduralGameBody
    {
        /// <summary>A held item's pose in the hand that holds it.</summary>
        private struct HandItemPose
        {
            public Transform Item;
            public Transform Parent;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private ProceduralRig _switchRig;
        private Transform[] _switchBones;
        private Quaternion[] _switchShown;
        /// <summary>Each bone's offset from the live pose when the change came, in its parent's space: the pose shown before it.</summary>
        private Quaternion[] _switchDelta;
        private readonly HandItemPose[] _switchShownItems = new HandItemPose[2];
        /// <summary>Each item's offset from the live pose when the change came, in its hand's space.</summary>
        private readonly HandItemPose[] _switchDeltaItems = new HandItemPose[2];
        private readonly HandItemPose[] _switchLivePose = new HandItemPose[2];
        private readonly bool[] _switchLive = new bool[2];
        private readonly Transform[] _switchMoved = new Transform[2];
        private readonly Transform[] _switchMovedParent = new Transform[2];
        private readonly Vector3[] _switchMovedPosition = new Vector3[2];
        private readonly Quaternion[] _switchMovedRotation = new Quaternion[2];
        private bool _hasSwitchShown;
        private bool _switchShownRanged;
        private bool _switchShownLeft;
        private bool _switchShownDual;
        /// <summary>When the fade started (<see cref="Time.time"/>); negative while there is none.</summary>
        private float _switchStart = -1f;

        /// <summary>
        /// The items the fade moved back where the inventory placed them. Before anything else reads or places an item this frame
        /// (the hold's own restore comes after, and puts back what it moved itself).
        /// </summary>
        private void RestoreSwitchedItems()
        {
            for (int hand = 0; hand < _switchMoved.Length; hand++)
            {
                Transform item = _switchMoved[hand];
                _switchMoved[hand] = null;
                if (item != null && item.parent == _switchMovedParent[hand])
                {
                    item.SetLocalPositionAndRotation(_switchMovedPosition[hand], _switchMovedRotation[hand]);
                }
            }
        }

        /// <summary>
        /// Last of the frame's posing: starts a fade when the aim changed hands or the dual wield changed (while aiming before and
        /// after), eases the arms and items from the pose shown before it, and keeps this frame's pose to fade from next time.
        /// Returns whether it changed a bone.
        /// </summary>
        private bool BlendGunSwitch()
        {
            ProceduralRig rig = _procedural != null ? _procedural.Rig : null;
            if (rig == null || _hands == null)
            {
                return false;
            }

            if (_switchRig != rig)
            {
                _switchRig = rig;
                _switchBones = rig.UpperBodyBones();
                _switchShown = new Quaternion[_switchBones.Length];
                _switchDelta = new Quaternion[_switchBones.Length];
                _hasSwitchShown = false;
                _switchStart = -1f;
            }

            ProceduralCombatState combat = _procedural.Combat;
            bool ranged = combat.Mode == HumanoidCombatMode.Ranged;
            bool left = combat.WeaponInLeftHand;
            bool dual = combat.DualWield;
            float seconds = _settings.Body.GunSwitchSeconds;
            if (_hasSwitchShown && ranged && _switchShownRanged && seconds > 0.01f && (left != _switchShownLeft || dual != _switchShownDual))
            {
                MeasureSwitchOffsets(rig);
                _switchStart = Time.time;
            }

            bool blended = false;
            if (_switchStart >= 0f)
            {
                float progress = (Time.time - _switchStart) / Mathf.Max(0.01f, seconds);
                if (progress >= 1f || !ranged)
                {
                    // Over, or the body left the aim (the stance's own blend takes it from there).
                    _switchStart = -1f;
                }
                else
                {
                    FadeSwitchOffsets(rig, 1f - ProceduralMath.SmoothStep(0f, 1f, progress));
                    blended = true;
                }
            }

            KeepShown(rig, ranged, left, dual);
            return blended;
        }

        /// <summary>How far the live pose is from the one shown last frame: each bone's and each item's offset to fade out.</summary>
        private void MeasureSwitchOffsets(ProceduralRig rig)
        {
            for (int bone = 0; bone < _switchBones.Length; bone++)
            {
                _switchDelta[bone] = _switchShown[bone] * Quaternion.Inverse(_switchBones[bone].localRotation);
            }

            for (int hand = 0; hand < _switchDeltaItems.Length; hand++)
            {
                HandItemPose shown = _switchShownItems[hand];
                Transform item = HeldItemTransform(hand);
                _switchDeltaItems[hand] = default;
                if (shown.Item == null || item != shown.Item || item.parent != shown.Parent)
                {
                    continue;
                }

                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                Quaternion live = Quaternion.Inverse(handBone.rotation) * item.rotation;
                _switchDeltaItems[hand] = new HandItemPose
                {
                    Item = item,
                    Parent = item.parent,
                    Position = shown.Position - handBone.InverseTransformPoint(item.position),
                    Rotation = shown.Rotation * Quaternion.Inverse(live),
                };
            }
        }

        /// <summary>The offsets, <paramref name="remaining"/> of them left (1 when the change came, 0 when it is over), on the live pose.</summary>
        private void FadeSwitchOffsets(ProceduralRig rig, float remaining)
        {
            // Each item in its hand's space first: it was placed on the hand as the live pose has it, and the bones are about to move.
            for (int hand = 0; hand < _switchDeltaItems.Length; hand++)
            {
                HandItemPose delta = _switchDeltaItems[hand];
                Transform item = HeldItemTransform(hand);
                _switchLive[hand] = false;
                if (delta.Item == null || item != delta.Item || item.parent != delta.Parent)
                {
                    continue;
                }

                // Where the inventory placed it, to put back (before anything moved it again).
                _switchMoved[hand] = item;
                _switchMovedParent[hand] = item.parent;
                item.GetLocalPositionAndRotation(out _switchMovedPosition[hand], out _switchMovedRotation[hand]);
                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                _switchLivePose[hand] = new HandItemPose
                {
                    Item = item,
                    Position = handBone.InverseTransformPoint(item.position),
                    Rotation = Quaternion.Inverse(handBone.rotation) * item.rotation,
                };
                _switchLive[hand] = true;
            }

            for (int bone = 0; bone < _switchBones.Length; bone++)
            {
                _switchBones[bone].localRotation = Quaternion.Slerp(Quaternion.identity, _switchDelta[bone], remaining) * _switchBones[bone].localRotation;
            }

            for (int hand = 0; hand < _switchDeltaItems.Length; hand++)
            {
                if (!_switchLive[hand])
                {
                    continue;
                }

                HandItemPose delta = _switchDeltaItems[hand];
                HandItemPose live = _switchLivePose[hand];
                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                Vector3 position = live.Position + (delta.Position * remaining);
                Quaternion rotation = Quaternion.Slerp(Quaternion.identity, delta.Rotation, remaining) * live.Rotation;
                live.Item.SetPositionAndRotation(handBone.TransformPoint(position), handBone.rotation * rotation);
            }
        }

        /// <summary>This frame's final pose, which a change next frame fades from.</summary>
        private void KeepShown(ProceduralRig rig, bool ranged, bool left, bool dual)
        {
            for (int bone = 0; bone < _switchBones.Length; bone++)
            {
                _switchShown[bone] = _switchBones[bone].localRotation;
            }

            for (int hand = 0; hand < _switchShownItems.Length; hand++)
            {
                Transform item = HeldItemTransform(hand);
                if (item == null)
                {
                    _switchShownItems[hand] = default;
                    continue;
                }

                Transform handBone = hand == 0 ? rig.ArmLeft.End : rig.ArmRight.End;
                _switchShownItems[hand] = new HandItemPose
                {
                    Item = item,
                    Parent = item.parent,
                    Position = handBone.InverseTransformPoint(item.position),
                    Rotation = Quaternion.Inverse(handBone.rotation) * item.rotation,
                };
            }

            _switchShownRanged = ranged;
            _switchShownLeft = left;
            _switchShownDual = dual;
            _hasSwitchShown = true;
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
