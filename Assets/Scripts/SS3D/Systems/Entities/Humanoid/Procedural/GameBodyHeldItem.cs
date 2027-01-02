using Coimbra;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The active hand's item on the game's procedural body (<see cref="ProceduralGameBody"/>): its grips from
    /// <see cref="HeldItemPoseLibrary"/>, the markers the arms and the aim read (the hands' grips and, for a gun, its muzzle), and,
    /// once the arms are posed, the item moved from the inventory's placement to where the grip for what the body does puts it
    /// (aimed, thrown, pointed), and back as it leaves. Its fingers and arm turns are <see cref="GameBodyHandPoses"/>.
    /// </summary>
    internal sealed class GameBodyHeldItem
    {
        /// <summary>A hand this close to its grip on a placed item holds it there (the item is at its place); further and the item stays in the hand.</summary>
        private const float HandReachedMetres = 0.03f;

        /// <summary>A hand this far from its grip on a placed item has the item hang from it.</summary>
        private const float HandFarMetres = 0.2f;

        private readonly ProceduralHumanoidAnimator _procedural;
        private readonly Hands _hands;
        private readonly ProceduralAnimationSettings _settings;
        private readonly GameBodyHandPoses _handPoses;
        private GameObject _gripItem;
        private bool _gripLeft;
        private HeldItemPose _gripPose;
        /// <summary>The held gun's own hold for the one-handed aim from the hip, when the library has one (else its aim grip holds it there).</summary>
        private HeldItemPose _hipPose;
        /// <summary>The held item's grip while it is thrown, when the library has one for it (the hold socket's pose in the item's frame).</summary>
        private HandGrip _throwGrip;
        private bool _hasThrowGrip;
        /// <summary>The held item's grip while it is thrown from below the waist: its own, else the throw grip (so there is one whenever either is).</summary>
        private HandGrip _throwUnderGrip;
        private bool _hasThrowUnderGrip;
        /// <summary>The held item's grip while the arm points, when the library has one for it (as <see cref="_throwGrip"/> is measured).</summary>
        private HandGrip _pointGrip;
        private bool _hasPointGrip;
        private Transform _secondaryGrip;
        private Transform _muzzle;
        private Transform _gameMuzzle;
        /// <summary>
        /// The bone or root the held item is placed in when its library entry places it from the body (chest or body anchor)
        /// instead of hanging it from the hand; null when it hangs from the hand.
        /// </summary>
        private Transform _placedFrame;
        /// <summary>The holding hand's grip, as a marker in <see cref="_placedFrame"/> (so it turns with the chest before the arms read it).</summary>
        private Transform _primaryGrip;
        /// <summary>The gun's muzzle as a marker in <see cref="_placedFrame"/>: the item itself is placed after the pose, the aim needs the muzzle in it.</summary>
        private Transform _placedMuzzle;
        /// <summary>The muzzle's place in the item, in the item's own units: a drawn item grows into the hand, so metres measured as it arrives would be short.</summary>
        private Vector3 _muzzleInItemLocal;
        private Quaternion _muzzleInItemRotation;
        /// <summary>The held gun's body kick multiple (<see cref="ShotEffects.BodyKick"/>); 1 for anything else.</summary>
        private float _shotKickScale = 1f;
        /// <summary>How hard a swing of what the hand holds kicks back (<see cref="StrikeKickback.HeftOf"/>).</summary>
        private float _strikeHeft = StrikeKickback.HeftOf(MeleeWeaponProfile.Fists);
        private Transform _heldParent;
        private Vector3 _heldLocalPosition;
        private Quaternion _heldLocalRotation;
        private bool _heldMoved;
        private readonly Quaternion[][] _mirroredFingers = new Quaternion[2][];
        private readonly Quaternion[][] _mirroredFingerSources = new Quaternion[2][];

        internal GameBodyHeldItem(GameObject body, ProceduralHumanoidAnimator procedural, Hands hands, ProceduralAnimationSettings settings)
        {
            _procedural = procedural;
            _hands = hands;
            _settings = settings;
            _handPoses = new GameBodyHandPoses(body, procedural, settings);
        }

        /// <summary>The item sits at a place on the body (its aim grip's chest or body anchor) instead of hanging from the hand.</summary>
        internal bool IsPlaced => _placedFrame != null;

        /// <summary>
        /// The held item's part of the procedural state: the muzzle that aims, the grips the hands reach for and the fingers on
        /// them. <paramref name="dual"/>: a second gun is aimed with it (<see cref="GameBodyOffHandGun"/>).
        /// </summary>
        internal void FillState(ref ProceduralCombatState state, BodyAnimationSnapshot snapshot, bool dual)
        {
            // A gun in one hand, either way, hangs from that hand by its own one-handed hold (its aim grip's hand until it has one), and
            // the other hand is not on it.
            bool ranged = snapshot.CombatMode == HumanoidCombatMode.Ranged;
            bool pistolBusy = snapshot.PistolHold && snapshot.OffHandBusy;
            bool oneHand = ranged && (snapshot.OneHandedAim || pistolBusy);
            HeldItemPose hold = oneHand && _hipPose != null ? _hipPose : _gripPose;
            // Two guns aimed at once hang from their hands (neither is reached by both, nor placed from the chest), and a pistol's
            // off hand that holds something else leaves the grip (a two-handed gun's other hand is reserved).
            bool secondary = !oneHand && !dual && _gripPose != null && _gripPose.HasSecondary && _secondaryGrip != null && !pistolBusy;
            // An item placed from the body is reached by both hands, and its muzzle aims the torso from where it will sit.
            bool placed = !oneHand && !dual && _placedFrame != null && _primaryGrip != null;
            Transform gunMuzzle = placed && _placedMuzzle != null ? _placedMuzzle : (_gameMuzzle != null ? _gameMuzzle : _muzzle);
            state.Muzzle = ranged ? gunMuzzle : null;
            state.ShotKickScale = _shotKickScale;
            state.StrikeHeft = _strikeHeft;
            state.DualOffset = dual ? _handPoses.DualOffset : Vector3.zero;
            state.PrimaryGrip = placed ? _primaryGrip : null;
            state.SecondaryGrip = secondary ? _secondaryGrip : null;
            state.PrimaryFingers = hold?.PrimaryFingers;
            state.SecondaryFingers = secondary ? _gripPose.SecondaryFingers : null;
            // The second gun of a dual wield is held as the first, mirrored: its hand takes the first's finger base too.
            state.GripBaseLeft = FingerBase(true, hold, dual && !snapshot.MirrorUpperBody);
            state.GripBaseRight = FingerBase(false, hold, dual && snapshot.MirrorUpperBody);
        }

        /// <summary>Lays the item's fingers and arm turns for what the body does (<see cref="GameBodyHandPoses.Pose"/>); true when a hand was posed.</summary>
        internal bool PoseHands(GameBodyHandPoses.HandsPosed hands) => _handPoses.Pose(hands);

        /// <summary>The body goes: lets go of the item and of the point gesture.</summary>
        internal void ReleaseAll()
        {
            Release();
            _handPoses.Unsubscribe();
        }

        /// <summary>The active hand's item: its grip from the library, a second-hand grip marker on it and, for a gun, its muzzle.</summary>
        internal void Track()
        {
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            Item item = hand != null ? hand.ItemInHand : null;
            GameObject itemObject = item != null ? item.gameObject : null;
            bool left = hand != null && hand.Side == HandSide.Left;
            // By reference, as HumanoidHoldPoses: a destroyed item is not the empty hand.
            if (!ReferenceEquals(itemObject, _gripItem) || left != _gripLeft)
            {
                Release();
                _gripItem = itemObject;
                _gripLeft = left;
                if (itemObject != null)
                {
                    AdoptGrip(itemObject);
                }
            }

            PlaceSecondaryGrip();
        }

        private void AdoptGrip(GameObject itemObject)
        {
            _hasThrowGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetThrowGripByName(itemObject.name, out _throwGrip);
            _hasThrowUnderGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetThrowGripByName(itemObject.name, true, out _throwUnderGrip);
            _hasPointGrip = _settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetPointGripByName(itemObject.name, out _pointGrip);
            if (_settings.HeldItemPoses != null)
            {
                _settings.HeldItemPoses.TryGetOneHandedByName(itemObject.name, out _hipPose);
            }

            if (_settings.HeldItemPoses != null && _settings.HeldItemPoses.TryGetByName(itemObject.name, out HeldItemPose pose))
            {
                _gripPose = pose;
                Transform placed = pose.Anchor != HeldItemAnchor.PrimaryHand && _procedural != null ? HeldItemPlacement.FrameOf(pose.Anchor, _procedural.Rig) : null;
                if (placed != null)
                {
                    _placedFrame = placed;
                    _primaryGrip = new GameObject("Procedural Primary Grip").transform;
                    _primaryGrip.SetParent(placed, false);
                }

                if (pose.HasSecondary)
                {
                    _secondaryGrip = new GameObject("Procedural Secondary Grip").transform;
                    _secondaryGrip.SetParent(_placedFrame != null ? _placedFrame : itemObject.transform, false);
                }
            }

            _handPoses.Adopt(itemObject, _gripLeft, _gripPose);
            _strikeHeft = StrikeKickback.HeftOf(itemObject.TryGetComponent(out MeleeWeaponItemExtension melee)
                ? melee.Profile
                : MeleeWeaponProfile.ImprovisedFor(itemObject.transform));
            // Anything held as a gun, a gun or a tool aimed like one, is aimed from its muzzle.
            if (itemObject.TryGetComponent(out RangedItemExtension weapon))
            {
                _shotKickScale = weapon.TryGetComponent(out ShotEffects effects) ? effects.BodyKick : 1f;
                // The item's own muzzle when it has one (the procedural aim turns its forward onto the aim point); else, as
                // RangedItemExtension.GetMuzzleWorldPose, a marker 35 cm along the item's forward.
                Transform own = weapon.Muzzle;
                if (own != null && own != weapon.transform)
                {
                    _gameMuzzle = own;
                }
                else
                {
                    weapon.GetMuzzleWorldPose(out Vector3 position, out Vector3 forward);
                    _muzzle = new GameObject("Procedural Muzzle").transform;
                    _muzzle.SetParent(weapon.transform, false);
                    _muzzle.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
                }

                Transform realMuzzle = _gameMuzzle != null ? _gameMuzzle : _muzzle;
                if (_placedFrame != null && realMuzzle != null)
                {
                    // The muzzle's pose in the item: it moves with the item wherever the item is placed.
                    Transform itemTransform = itemObject.transform;
                    _muzzleInItemLocal = itemTransform.InverseTransformPoint(realMuzzle.position);
                    _muzzleInItemRotation = Quaternion.Inverse(itemTransform.rotation) * realMuzzle.rotation;
                    _placedMuzzle = new GameObject("Procedural Placed Muzzle").transform;
                    _placedMuzzle.SetParent(_placedFrame, false);
                }
            }
        }

        /// <summary>Lets go of the item: back where the inventory placed it, its markers gone.</summary>
        internal void Release()
        {
            Restore();
            _heldParent = null;
            if (_secondaryGrip != null)
            {
                _secondaryGrip.gameObject.Dispose(true);
            }

            if (_muzzle != null)
            {
                _muzzle.gameObject.Dispose(true);
            }

            if (_primaryGrip != null)
            {
                _primaryGrip.gameObject.Dispose(true);
            }

            if (_placedMuzzle != null)
            {
                _placedMuzzle.gameObject.Dispose(true);
            }

            _secondaryGrip = null;
            _primaryGrip = null;
            _placedMuzzle = null;
            _placedFrame = null;
            _muzzle = null;
            _gameMuzzle = null;
            _gripPose = null;
            _hipPose = null;
            _shotKickScale = 1f;
            _strikeHeft = StrikeKickback.HeftOf(MeleeWeaponProfile.Fists);
            _hasThrowGrip = false;
            _hasThrowUnderGrip = false;
            _hasPointGrip = false;
            _handPoses.Release();
            _gripItem = null;
            _mirroredFingers[0] = _mirroredFingers[1] = null;
            _mirroredFingerSources[0] = _mirroredFingerSources[1] = null;
        }

        /// <summary>Hangs the held item by the grip the body is in (see <c>ProceduralGameBody.PlaceHeldItem</c>); false when it has none.</summary>
        internal bool Hang()
        {
            if (_procedural == null || _procedural.Rig == null || _gripItem == null || (_gripPose == null && _hipPose == null && !_hasThrowGrip && !_hasThrowUnderGrip && !_hasPointGrip))
            {
                return false;
            }

            // A gun held in one hand (from the hip, or a pistol held out with the other hand busy) hangs from that hand, by its own
            // one-handed hold or else its aim grip's hand, whatever its aim placement is; lowered, by the hold it was aimed in.
            bool oneHand = _procedural.GunHold.GunInOneHand;
            HeldItemPose hold = oneHand && _hipPose != null ? _hipPose : _gripPose;
            float weight = hold != null ? _procedural.CombatBlend : 0f;
            float throwWeight = _hasThrowGrip || _hasThrowUnderGrip ? _procedural.ThrowWeight : 0f;
            float pointWeight = _hasPointGrip ? _handPoses.PointingWeight() : 0f;
            Transform item = _gripItem.transform;
            if ((weight <= 0f && throwWeight <= 0f && pointWeight <= 0f) || item.parent == null)
            {
                return false;
            }

            // Where the inventory placed it, to put back.
            _heldParent = item.parent;
            item.GetLocalPositionAndRotation(out _heldLocalPosition, out _heldLocalRotation);
            if (weight > 0f && _placedFrame != null && !oneHand && !_procedural.GunHold.DualWield)
            {
                // Placed from the body: the item sits at its placement in the chest's (or the root's) frame and both hands reach it.
                HeldItemPlacement.ItemInFrame(_gripPose, _procedural.Rig, _placedFrame, _gripLeft, out Vector3 placedPosition, out Quaternion placedRotation);
                Vector3 placed = _placedFrame.position + (_placedFrame.rotation * placedPosition);
                Quaternion placedTurn = _placedFrame.rotation * placedRotation;
                // A shot's kick moves the hand, not the chest the item sits on: the item and its grip kick with the hand.
                _procedural.CarryByShotKick(ref placed, ref placedTurn);
                // The hand eases onto its grip (a hold that just changed has it far off, an action such as a reload takes it away):
                // until it is there the item stays in the hand, or it would float at its place and the hand would chase it. On the
                // grip the two are the same pose.
                Transform gripHand = _gripLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
                float reached = 1f;
                if (_primaryGrip != null)
                {
                    Vector3 grip = _primaryGrip.position;
                    Quaternion gripTurn = _primaryGrip.rotation;
                    _procedural.CarryByShotKick(ref grip, ref gripTurn);
                    reached = 1f - ProceduralMath.SmoothStep(HandReachedMetres, HandFarMetres, Vector3.Distance(gripHand.position, grip));
                }

                if (reached < 1f)
                {
                    HandHangTarget(hold, gripHand, out Vector3 handPlace, out Quaternion handTurn);
                    placed = Vector3.Lerp(handPlace, placed, reached);
                    placedTurn = Quaternion.Slerp(handTurn, placedTurn, reached);
                }

                item.SetPositionAndRotation(Vector3.Lerp(item.position, placed, weight), Quaternion.Slerp(item.rotation, placedTurn, weight));
            }
            else if (weight > 0f)
            {
                Transform hand = _gripLeft ? _procedural.Rig.ArmLeft.End : _procedural.Rig.ArmRight.End;
                HandHangTarget(hold, hand, out Vector3 handPlace, out Quaternion handTurn);
                item.SetPositionAndRotation(Vector3.Lerp(item.position, handPlace, weight), Quaternion.Slerp(item.rotation, handTurn, weight));
            }

            if (throwWeight > 0f)
            {
                BlendToThrowGrips(item, throwWeight);
            }

            if (pointWeight > 0f)
            {
                BlendToGrip(item, _pointGrip, pointWeight);
            }

            _heldMoved = true;
            return true;
        }

        /// <summary>Where <paramref name="hold"/>'s primary grip puts the item when it hangs from <paramref name="hand"/> (the left hand takes the mirrored grip).</summary>
        private void HandHangTarget(HeldItemPose hold, Transform hand, out Vector3 position, out Quaternion rotation)
        {
            hold.Primary.ItemInHand(out Vector3 inHand, out Quaternion turnInHand);
            if (_gripLeft)
            {
                _procedural.Rig.MirrorInBone(hand, ref inHand, ref turnInHand);
            }

            position = hand.position + (hand.rotation * inHand);
            rotation = hand.rotation * turnInHand;
        }

        /// <summary>
        /// The held item by <paramref name="weight"/> toward where <paramref name="grip"/> puts it. A throw grip and a point grip
        /// are the hold socket's pose in the item, as a carry grip is, and the inventory hangs the item the same way
        /// (<c>ContainerItemDisplay.PlaceAtPoint</c>): a pivot at the display turned by the inverse of the grip, the item at minus
        /// the grip's place, unturned.
        /// </summary>
        private void BlendToGrip(Transform item, HandGrip grip, float weight)
        {
            GripTarget(item, grip, out Vector3 target, out Quaternion rotation);
            item.SetPositionAndRotation(Vector3.Lerp(item.position, target, weight), Quaternion.Slerp(item.rotation, rotation, weight));
        }

        /// <summary>
        /// The held item by <paramref name="weight"/> toward where a throw holds it: from above the head by the throw grip, from
        /// below the waist by the underhand grip (the throw grip when it has none of its own), the two mixed while the ready
        /// moves between them. An item with neither for one of them stays where it was placed for that one.
        /// </summary>
        private void BlendToThrowGrips(Transform item, float weight)
        {
            Vector3 over = item.position;
            Quaternion overRotation = item.rotation;
            if (_hasThrowGrip)
            {
                GripTarget(item, _throwGrip, out over, out overRotation);
            }

            Vector3 under = item.position;
            Quaternion underRotation = item.rotation;
            if (_hasThrowUnderGrip)
            {
                GripTarget(item, _throwUnderGrip, out under, out underRotation);
            }

            float above = Mathf.Clamp01(_procedural.ThrowOverFraction);
            item.SetPositionAndRotation(Vector3.Lerp(item.position, Vector3.Lerp(under, over, above), weight),
                Quaternion.Slerp(item.rotation, Quaternion.Slerp(underRotation, overRotation, above), weight));
        }

        /// <summary>Where <paramref name="grip"/> puts the held item (see <see cref="BlendToGrip"/>).</summary>
        private void GripTarget(Transform item, HandGrip grip, out Vector3 target, out Quaternion rotation)
        {
            Vector3 gripPosition = grip.Position;
            Quaternion gripRotation = grip.RotationQuaternion;
            bool isItem = _gripItem.TryGetComponent(out Item held);
            if (_gripLeft)
            {
                ContainerItemDisplay.MirrorGrip(isItem && held.MirrorGripAcrossZ, ref gripPosition, ref gripRotation);
            }

            bool pivoted = isItem && ContainerItemDisplay.TryGetPivot(held, out Transform pivot) && pivot.parent != null;
            Transform display = pivoted ? item.parent.parent : item.parent;
            Quaternion turned = Quaternion.Inverse(gripRotation);
            target = display.TransformPoint(turned * -Vector3.Scale(gripPosition, item.localScale));
            rotation = display.rotation * turned;
        }

        /// <summary>
        /// After the guns hang from their hands and the hand poses' arm turns are on the arms: the hand that holds the gun turns
        /// until <paramref name="muzzle"/> points at the aim, so a pose authored at another aim, or for a gun held on its own, does
        /// not leave it aimed up or down.
        /// </summary>
        internal void Reaim(Transform muzzle, float weight)
        {
            if (_heldMoved && _gripItem != null)
            {
                _procedural.ReaimGunHand(_gripLeft, muzzle, _gripItem.transform, weight);
            }
        }

        /// <summary>Metres from the fist to the held item's tip (<see cref="IHeldTip"/>); 0 for an item without one.</summary>
        internal float TipLength() => _gripItem != null && _gripItem.TryGetComponent(out IHeldTip held)
            ? Vector3.Distance(Fist.position, _gripItem.transform.TransformPoint(held.TipLocal)) : 0f;

        /// <summary>Half of the held item's size, metres: how far it sticks out of the fist sideways, up and ahead. Zero for no item.</summary>
        internal Vector3 HalfSize()
        {
            MeshFilter model = _gripItem != null ? _gripItem.GetComponentInChildren<MeshFilter>() : null;
            return model != null && model.sharedMesh != null ? Vector3.Scale(model.sharedMesh.bounds.extents, model.transform.lossyScale) : Vector3.zero;
        }

        /// <summary>The hand and the held item turn so the item's tip points at <paramref name="target"/>; false without one.</summary>
        internal bool PointTip(Vector3 target, float weight)
        {
            if (weight <= 0f || _gripItem == null || _gripItem.transform.parent == null || !_gripItem.TryGetComponent(out IHeldTip held))
            {
                return false;
            }

            Transform item = _gripItem.transform;
            if (!_heldMoved)
            {
                _heldParent = item.parent;
                item.GetLocalPositionAndRotation(out _heldLocalPosition, out _heldLocalRotation);
                _heldMoved = true;
            }

            HeldTip.Point(_gripLeft ? _procedural.Rig.ArmLeft : _procedural.Rig.ArmRight, Fist, item, held.TipLocal, target, weight);
            return true;
        }

        /// <summary>Where the active hand holds things.</summary>
        internal Transform Fist => _gripLeft
            ? _procedural.Rig.HoldLeft != null ? _procedural.Rig.HoldLeft : _procedural.Rig.ArmLeft.End
            : _procedural.Rig.HoldRight != null ? _procedural.Rig.HoldRight : _procedural.Rig.ArmRight.End;

        /// <summary>The held item back where the inventory placed it, if it is still there.</summary>
        internal void Restore()
        {
            if (!_heldMoved)
            {
                return;
            }

            _heldMoved = false;
            if (_gripItem != null && _gripItem.transform.parent == _heldParent)
            {
                _gripItem.transform.SetLocalPositionAndRotation(_heldLocalPosition, _heldLocalRotation);
            }
        }

        /// <summary>The second hand's grip on the item (captured right-handed; mirrored onto the right hand for a left-handed hold).</summary>
        private void PlaceSecondaryGrip()
        {
            if (_gripPose != null && _gripItem != null && _placedFrame != null)
            {
                PlacePlacedMarkers();
                return;
            }

            if (_secondaryGrip == null || _gripPose == null || _gripItem == null)
            {
                return;
            }

            Vector3 position = _gripPose.Secondary.Position;
            Quaternion rotation = _gripPose.Secondary.RotationQuaternion;
            if (_gripLeft)
            {
                _procedural.Rig.MirrorHandOnItem(_procedural.Rig.ArmRight.End, ref position, ref rotation);
            }

            Vector3 scale = _gripItem.transform.lossyScale;
            _secondaryGrip.localPosition = new Vector3(position.x / scale.x, position.y / scale.y, position.z / scale.z);
            _secondaryGrip.localRotation = rotation;
        }

        /// <summary>
        /// For an item placed from the body: both hands' grips and the muzzle, as markers in the placement's frame (the pose
        /// they will have on the item once it is placed there), so the arms and the torso aim read them where the chest is
        /// this frame. A left-handed hold mirrors the right-handed placement and grips.
        /// </summary>
        private void PlacePlacedMarkers()
        {
            ProceduralRig rig = _procedural.Rig;
            HeldItemPlacement.ItemInFrame(_gripPose, rig, _placedFrame, _gripLeft, out Vector3 itemPosition, out Quaternion itemRotation);
            Transform primaryHand = _gripLeft ? rig.ArmLeft.End : rig.ArmRight.End;
            Transform otherHand = _gripLeft ? rig.ArmRight.End : rig.ArmLeft.End;
            PlaceMarker(_primaryGrip, _gripPose.Primary, _gripLeft ? primaryHand : null, itemPosition, itemRotation);
            if (_secondaryGrip != null)
            {
                PlaceMarker(_secondaryGrip, _gripPose.Secondary, _gripLeft ? otherHand : null, itemPosition, itemRotation);
            }

            if (_placedMuzzle != null)
            {
                // In metres at the item's size this frame, as the item it sits on is.
                Vector3 muzzleInItem = Vector3.Scale(_muzzleInItemLocal, _gripItem.transform.lossyScale);
                HeldItemPlacement.OnItemInFrame(itemPosition, itemRotation, muzzleInItem, _muzzleInItemRotation, out Vector3 muzzlePosition, out Quaternion muzzleRotation);
                HeldItemPlacement.SetLocalPose(_placedMuzzle, _placedFrame, muzzlePosition, muzzleRotation);
            }
        }

        private void PlaceMarker(Transform marker, HandGrip grip, Transform mirroredHand, Vector3 itemPosition, Quaternion itemRotation)
        {
            HeldItemPlacement.GripInItem(grip, _procedural.Rig, mirroredHand, out Vector3 gripPosition, out Quaternion gripRotation);
            HeldItemPlacement.OnItemInFrame(itemPosition, itemRotation, gripPosition, gripRotation, out Vector3 position, out Quaternion rotation);
            HeldItemPlacement.SetLocalPose(marker, _placedFrame, position, rotation);
        }

        /// <summary>
        /// A hand's finger base for the grip: the item's own (captured with it, mirrored for a left-handed hold) or the library's.
        /// <paramref name="asPrimary"/>: the hand holds a second gun as the first, so it takes the base of the hand that holds the
        /// item (captured right-handed, mirrored onto the left hand), not the other hand's.
        /// </summary>
        private Quaternion[] FingerBase(bool left, HeldItemPose hold, bool asPrimary = false)
        {
            if (hold != null)
            {
                Quaternion[] own = hold.FingerBase(asPrimary || left == _gripLeft);
                if (own != null && own.Length > 0)
                {
                    return (asPrimary ? left : _gripLeft) ? MirroredFingers(own, left) : own;
                }
            }

            return _settings.HeldItemPoses != null ? _settings.HeldItemPoses.GripBase(left) : null;
        }

        private Quaternion[] MirroredFingers(Quaternion[] partner, bool left)
        {
            int slot = left ? 0 : 1;
            if (_mirroredFingerSources[slot] == partner && _mirroredFingers[slot] != null)
            {
                return _mirroredFingers[slot];
            }

            ProceduralRig rig = _procedural.Rig;
            Transform[][] fingers = left ? rig.GripFingersLeft : rig.GripFingersRight;
            if (fingers == null)
            {
                return partner;
            }

            Quaternion[] mirrored = new Quaternion[partner.Length];
            for (int f = 0; f < fingers.Length; f++)
            {
                for (int j = 0; j < fingers[f].Length; j++)
                {
                    int index = (f * HumanoidBoneNames.FingerJoints) + j;
                    if (index < partner.Length)
                    {
                        mirrored[index] = rig.MirrorLocalRotation(fingers[f][j], partner[index]);
                    }
                }
            }

            _mirroredFingerSources[slot] = partner;
            _mirroredFingers[slot] = mirrored;
            return mirrored;
        }
    }
}
