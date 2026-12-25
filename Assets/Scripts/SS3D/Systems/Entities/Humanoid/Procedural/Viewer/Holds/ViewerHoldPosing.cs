using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's arms, after the procedural body has posed itself: each shown arm into the hold, its socket to the
    /// hold's grip point, and the item hung from the socket by its grip (the carry hold); then each hand's fingers and arm turns
    /// in the holds the body is in, as far as it is into them, by the item's own hand poses, as the game does it. The hold
    /// gives way as the arms are taken (a throw), and a combat stance poses the arms itself. A hand not shown is left to the
    /// animation, empty. The Compare view takes the saved hold, the saved grips and the saved hold style for the hands it shows as
    /// saved.
    /// <para>
    /// Every hold has a hand pose, edited the same way. The carry hold's is the hold style's (the hold guide: arm, wrist, fingers
    /// and grip point), the preset every item held that way starts from; an item sets its own arm, wrist and fingers over it,
    /// bone by bone. Each other hold (aimed, thrown from above or below, pointed) has fingers and arm turns of the item's own,
    /// on top of what the body does, turned by how far the body is into that hold (<see cref="ProceduralGameBody"/> in the game).
    /// </para>
    /// <para>
    /// A second gun in the other hand: with both hands shown, a gun aimed with one hand has a twin in the free hand, held the
    /// same way mirrored and aimed at the same point (<see cref="ProceduralCombatState.OffHandMuzzle"/>). A preview only: it
    /// does not fire, and the game has no second gun.
    /// </para>
    /// </summary>
    internal sealed class ViewerHoldPosing
    {
        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        private GameObject _twinPivot;
        private Transform _twinRoot;
        private Transform _twinMuzzle;
        private GameObject _twinPrefab;
        private bool _twinLeft;

        // The last frame the body posed: the hold poses run every frame, the body only when time runs.
        private int _posedFrame = int.MinValue;

        internal ViewerHoldPosing(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        /// <summary>The second gun's muzzle while two guns are aimed at once, else null.</summary>
        internal Transform TwinMuzzle => _twinMuzzle;

        /// <summary>The arms in the hold: the second gun, the carry hold, the hand poses of the other holds, and both guns aimed.</summary>
        internal void Pose()
        {
            SyncTwinGun();
            PoseCarryHolds();
            PoseSituationHands();
            ReaimHeldGuns();
        }

        /// <summary>The carry hold: each shown arm into the hold style's pose and the item hung from the socket by its grip.</summary>
        private void PoseCarryHolds()
        {
            ViewerHoldEdit edit = _setup.Edit;
            ViewerHoldTarget target = _setup.Target;
            bool carrying = _setup.Stage.Carrying;
            HumanoidPointGesture point = _setup.Bench.Point;
            foreach (ViewerHoldHand hand in _setup.Bench.HandSlots)
            {
                if (hand.Socket == null)
                {
                    continue;
                }

                bool shown = target.ShowsHand(hand.Left);
                bool thrown = _viewer.Throws.InProgress && _viewer.Throws.ThrowingLeft == hand.Left;
                bool copyOn = shown && carrying && !thrown;
                if (hand.Pivot != null && hand.Pivot.activeSelf != copyOn)
                {
                    hand.Pivot.SetActive(copyOn);
                }

                if (!shown || !carrying)
                {
                    hand.Rest();
                    continue;
                }

                // As the game's hold does: an action, a readied throw or a held loop on this arm lets go of the hold by that much.
                float free = _viewer.ProceduralAnimator != null ? 1f - Mathf.Clamp01(_viewer.ProceduralAnimator.ArmTaken(hand.Left)) : 0f;
                ViewerHoldCompare compare = target.ActiveCompare;
                bool saved = compare == ViewerHoldCompare.Saved || (compare == ViewerHoldCompare.Split && hand.Left);
                HoldStyle style = saved ? edit.SavedResolvedStyle : _setup.Style;
                HoldGuide.Pose pose = saved ? _setup.Bench.HandPoses.SavedPoseOf(style) : _setup.Bench.HandPoses.PoseOf(style);
                if (pose != null && free > 0f)
                {
                    HoldGuide.Apply(pose, hand.BonesOf(pose), hand.Left, free);

                    // What this item sets over the preset (its own arm, wrist and fingers), as the game's hold lays them.
                    HoldGuide.Pose own = saved ? edit.SavedHandPoseOf(HeldItemSituation.Carry, false) : edit.HandPoseOf(HeldItemSituation.Carry, false);
                    if (own != null && own.Bones.Length > 0)
                    {
                        HoldGuide.Apply(own, hand.BonesOf(own), hand.Left, free);
                    }
                }

                HoldGuide.SocketPose(pose, hand.Left, free, hand.RestPosition, hand.RestRotation, out Vector3 position, out Quaternion rotation);
                hand.Socket.SetLocalPositionAndRotation(position, rotation);
                if (hand.Pivot != null)
                {
                    ItemGrip grip = saved ? edit.SavedGripOf(hand.Left) : edit.GripOf(hand.Left);
                    float throwing = !saved && (edit.HasOwnGrip(ViewerHoldContext.Throw) || edit.HasOwnGrip(ViewerHoldContext.ThrowUnder)) && hand.Left == target.WeaponLeft ? Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowWeight) : 0f;
                    if (throwing > 0f)
                    {
                        // The throwing hand takes the throw grip (from above, from below, or between) by the throw's weight, as the game does.
                        grip = Blend(grip, ThrowGripMix(hand.Left), throwing);
                    }

                    float pointing = !saved && edit.HasOwnGrip(ViewerHoldContext.Point) && point != null && hand.Left == (point.Side == HandSide.Left) ? Mathf.Clamp01(point.Weight) : 0f;
                    if (pointing > 0f)
                    {
                        // The pointing hand takes the point grip by how far its arm is out, as the game does.
                        grip = Blend(grip, edit.GripIn(ViewerHoldContext.Point, hand.Left), pointing);
                    }

                    ViewerHeldItem.PlaceByGrip(hand.Pivot.transform, hand.ItemRoot, grip.Position, grip.Rotation);
                }
            }
        }

        // The throw grip ----------------------------------------------------------------------------------------------------

        /// <summary>The throw grip the item leaves the hand from (the one for the throw being shown: from above or from below), or null when it is thrown from its carry grip.</summary>
        internal ItemGrip? ThrowGripFor(GameObject item, bool left)
        {
            ViewerHoldEdit edit = _setup.Edit;
            if (!_setup.Active || edit == null || edit.Prefab != item)
            {
                return null;
            }

            ViewerHoldContext hold = _setup.Stage.Mode == ViewerHoldMode.ThrowUnder ? ViewerHoldContext.ThrowUnder : ViewerHoldContext.Throw;
            return edit.HasOwnGrip(hold) || edit.HasOwnGrip(ViewerOwnGrips.FallbackOf(hold)) ? edit.GripIn(hold, left) : null;
        }

        /// <summary>
        /// While the item is readied or thrown, the item the combat stance holds sits in its throw grip by the throw's weight, as
        /// the game does it (<c>ProceduralGameBody</c>): the hold socket's pose in the item, measured as a carry grip is.
        /// </summary>
        internal void ApplyThrowGrip(Transform itemRoot, bool left, GameObject prefab)
        {
            ViewerHoldEdit edit = _setup.Edit;
            if (!_setup.Active || edit == null || edit.Prefab != prefab || !(edit.HasOwnGrip(ViewerHoldContext.Throw) || edit.HasOwnGrip(ViewerHoldContext.ThrowUnder)) || itemRoot == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            float weight = Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowWeight);
            Transform socket = _setup.Bench.SocketOf(left);
            if (weight <= 0f || socket == null)
            {
                return;
            }

            // From above the head by the throw grip, from below the waist by the underhand one, mixed as the ready moves between them.
            ItemGrip mixed = ThrowGripMix(left);
            mixed.ItemInSocket(itemRoot.localScale, out Vector3 position, out Quaternion rotation);
            itemRoot.SetPositionAndRotation(Vector3.Lerp(itemRoot.position, socket.TransformPoint(position), weight),
                Quaternion.Slerp(itemRoot.rotation, socket.rotation * rotation, weight));
        }

        /// <summary>A hand's grip while thrown, as far as the ready is from above the head (the throw grip) and from below the waist (the underhand one).</summary>
        private ItemGrip ThrowGripMix(bool left)
        {
            float above = _viewer.ProceduralAnimator != null ? Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowOverFraction) : 1f;
            return Blend(_setup.Edit.GripIn(ViewerHoldContext.ThrowUnder, left), _setup.Edit.GripIn(ViewerHoldContext.Throw, left), above);
        }

        /// <summary>A grip part of the way from one to another.</summary>
        private static ItemGrip Blend(ItemGrip from, ItemGrip to, float weight) =>
            new(Vector3.Lerp(from.Position, to.Position, weight), Quaternion.Slerp(from.Rotation, to.Rotation, weight));

        // The hand poses of the other holds ---------------------------------------------------------------------------------

        /// <summary>
        /// After the arms: each shown hand's fingers in the holds the body is in (aimed by the combat stance, thrown from above or
        /// below by the throw, pointed by the gesture), as far as the body is into them, by the item's own hand poses.
        /// </summary>
        private void PoseSituationHands()
        {
            if (_viewer.ProceduralAnimator == null)
            {
                return;
            }

            ViewerHoldTarget target = _setup.Target;
            bool twoHanded = target.OtherHandInHold;
            bool customDual = target.DualCustomShown;
            HeldItemSituation aim = WeaponAim;
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (Time.deltaTime > 0f && !body.HeldPoseThisFrame)
            {
                _posedFrame = Time.frameCount;
            }

            // On a frame the body did not pose (paused), the arms still show last frame's turns. A turn on a bone nothing touched since
            // is laid on what was under it (HoldGuide.TurnMemory), but the two guns' re-aim turns the hands after their turns, so then
            // each arm is put back as the body posed it first (a paused pair of guns turned 26 deg in 60 frames). A pistol held out in
            // one hand is re-aimed the same way (AimLayer.ReaimGunHand), and its wrist rolled round without end while paused.
            bool keepArms = target.DualWield || (target.Facts.OneHandedHold && _viewer.Stance == ViewerStance.Pistol);
            // The hand that holds the weapon first: its arm turns move the weapon that hangs from it, and the other hand reaches its
            // grip on the weapon where it is then, before the turns of its own (or it would reach for where the grip was).
            bool holdingPosed = false;
            foreach (ViewerHoldHand hand in _setup.Bench.HandSlots)
            {
                if (hand.Socket == null || !target.ShowsHand(hand.Left) || hand.Left != target.WeaponLeft)
                {
                    continue;
                }

                if (keepArms)
                {
                    hand.KeepArm(_posedFrame);
                }

                PoseSituation(hand, aim, false, SituationWeight(aim, hand.Left));
                PoseSituation(hand, HeldItemSituation.ThrowOver, false, SituationWeight(HeldItemSituation.ThrowOver, hand.Left));
                PoseSituation(hand, HeldItemSituation.ThrowUnder, false, SituationWeight(HeldItemSituation.ThrowUnder, hand.Left));

                // A point poses the arm itself, so its arm turns come inside the gesture (PointArmTurned).
                PoseSituation(hand, HeldItemSituation.Point, false, SituationWeight(HeldItemSituation.Point, hand.Left), HoldGuide.SituationBones.Fingers);
                holdingPosed = true;
            }

            // A weapon placed from the chest or the body does not move with the arm: only one that hangs from the hand has to be followed.
            // Only on a frame the body posed: a paused body (or one showing its last pose again) still has that reach under the other
            // arm's turns, and reaching again from the turned arm built the turns into the reach (a 10 deg turn showed 2).
            if (holdingPosed && twoHanded && !target.Placed && _posedFrame == Time.frameCount)
            {
                body.ReachSecondaryGrip();
            }

            foreach (ViewerHoldHand hand in _setup.Bench.HandSlots)
            {
                if (hand.Socket == null || !target.ShowsHand(hand.Left) || hand.Left == target.WeaponLeft)
                {
                    continue;
                }

                if (keepArms)
                {
                    hand.KeepArm(_posedFrame);
                }

                // The other hand has a pose of its own only in a two-handed hold; with a second gun in it, it has the gun hand's.
                if (twoHanded)
                {
                    PoseSituation(hand, HeldItemSituation.Aim, true, SituationWeight(HeldItemSituation.Aim, hand.Left));
                }
                else if (_twinRoot != null)
                {
                    PoseSituation(hand, aim, customDual, SituationWeight(aim, hand.Left));
                }
            }
        }

        /// <summary>Inside the point gesture, once it has turned the arm: the item's arm turns (upper arm, forearm, wrist) for the point, on top of the gesture's line.</summary>
        internal void PointArmTurned()
        {
            // The Actions mode points an empty hand.
            if (!_setup.Active || _setup.Edit == null)
            {
                return;
            }

            ViewerHoldTarget target = _setup.Target;
            foreach (ViewerHoldHand hand in _setup.Bench.HandSlots)
            {
                if (hand.Socket != null && target.ShowsHand(hand.Left) && hand.Left == target.WeaponLeft)
                {
                    PoseSituation(hand, HeldItemSituation.Point, false, SituationWeight(HeldItemSituation.Point, hand.Left), HoldGuide.SituationBones.Arm);
                }
            }
        }

        /// <summary>
        /// The aimed hold the weapon hand is in: in one hand the one-handed aim's pose in place of the aim's, as the game's body lays
        /// it; with two guns each hand has the pose the item sets for it, when it sets them.
        /// </summary>
        internal HeldItemSituation WeaponAim
        {
            get
            {
                ViewerHoldTarget target = _setup.Target;
                return target.DualCustomShown ? HeldItemSituation.AimDualWield
                    : target.Facts.OneHandedHold ? HeldItemSituation.AimOneHanded
                    : HeldItemSituation.Aim;
            }
        }

        /// <summary>How far the body is into a situation for a hand, 0 to 1: the weights the game's body poses the item's hand poses by.</summary>
        internal float SituationWeight(HeldItemSituation situation, bool left)
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return 0f;
            }

            switch (situation)
            {
                case HeldItemSituation.Aim:
                case HeldItemSituation.AimOneHanded:
                case HeldItemSituation.AimDualWield:
                    return Mathf.Clamp01(body.CombatBlend);
                case HeldItemSituation.ThrowOver:
                    return Mathf.Clamp01(body.ThrowWeight) * Mathf.Clamp01(body.ThrowOverFraction);
                case HeldItemSituation.ThrowUnder:
                    return Mathf.Clamp01(body.ThrowWeight) * (1f - Mathf.Clamp01(body.ThrowOverFraction));
                default:
                    HumanoidPointGesture point = _setup.Bench.Point;
                    return point != null && left == (point.Side == HandSide.Left) ? Mathf.Clamp01(point.Weight) : 0f;
            }
        }

        /// <summary>
        /// Lays the item's hand pose for <paramref name="situation"/> on a hand, <paramref name="weight"/> of the way, and keeps
        /// what the arm was under its turns (<see cref="ViewerHoldHand.RecordLaid"/>), which the arm's edits start from.
        /// </summary>
        private void PoseSituation(ViewerHoldHand hand, HeldItemSituation situation, bool other, float weight,
            HoldGuide.SituationBones which = HoldGuide.SituationBones.All)
        {
            HoldGuide.Pose pose = weight > 0f ? _setup.Edit.EffectiveHandPoseOf(situation, other) : null;
            if (pose != null && pose.Bones.Length > 0)
            {
                HoldGuide.ApplySituation(pose, hand.BonesOf(pose), hand.Left, weight, hand.Turns, which);
            }

            if (which != HoldGuide.SituationBones.Fingers)
            {
                hand.RecordLaid(situation, other, pose, weight);
            }
        }

        // The second gun ----------------------------------------------------------------------------------------------------

        /// <summary>
        /// Every frame, before the arms are posed: the twin is made when the hold calls for it and put in the other hand by the
        /// gun's own grip (the right hand's, mirrored for the left), or let go when it does not.
        /// </summary>
        private void SyncTwinGun()
        {
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            HeldItemPose held = _viewer.ItemPositioning.HeldPose;
            ViewerHoldTarget target = _setup.Target;
            bool dual = target.DualWield && rig != null && held != null;
            _viewer.ItemPositioning.HangFromHand = dual;
            if (!dual)
            {
                DisposeTwinGun();
                return;
            }

            GameObject prefab = _setup.Edit.Prefab;
            bool left = !target.WeaponLeft;
            if (_twinPivot == null || _twinPrefab != prefab || _twinLeft != left)
            {
                DisposeTwinGun();
                Transform hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
                _twinPivot = ViewerHeldItem.Attach(prefab, hand, left, out _twinMuzzle, out _twinRoot);
                _twinPrefab = prefab;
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
        /// After the arm turns of the hand poses are on the arms: each hand that aims a gun alone (two guns, or a pistol held out in
        /// one hand) turns until its gun's muzzle points at the aim, as the game's body does it (the guns hang from their hands
        /// here, so they follow; <see cref="AimLayer.ReaimGunHand"/> leaves any other hold as it is).
        /// </summary>
        private void ReaimHeldGuns()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return;
            }

            bool weaponLeft = _setup.Target.WeaponLeft;
            float weight = Mathf.Clamp01(body.CombatBlend);
            body.ReaimGunHand(weaponLeft, body.Combat.Muzzle, null, weight);
            if (_setup.Target.DualWield && _twinMuzzle != null)
            {
                body.ReaimGunHand(!weaponLeft, _twinMuzzle, null, weight);
            }
        }

        internal void DisposeTwinGun()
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
