using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Where the procedural body's held item sits: the item placed and its grips marked every frame by the grip data in the viewer's
    /// copy of the <see cref="HeldItemPoseLibrary"/>, as the game's body places it. An item with no grip is first captured from the
    /// Animator twin holding it (its own clip places the item on the body and both hands on the item, fingers included). The body holds
    /// the same captured stance (<see cref="ViewerStanceCapture"/>), so the item hangs from the primary hand as the twin's does and
    /// the secondary hand reaches its grip; an item can instead be placed from the chest or the body root, with both hands
    /// reaching their grips. The grips are edited in the Item holds mode (<see cref="ViewerHoldSetup"/>); here they can only be
    /// captured again.
    /// </summary>
    public sealed class ViewerHeldPlacement : IViewerDocument
    {
        /// <summary>Seconds the twin holds a new item before its grip is captured (its clip has settled by then).</summary>
        private const float CaptureSettleSeconds = 2f;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerHeldPlacement(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private HeldItemPose _heldPose;
        /// <summary>The item's entry for the two-handed aim (the one <see cref="_heldPose"/> is unless the one-handed aim is shown).</summary>
        private HeldItemPose _aimPose;
        /// <summary>The item's entry for the one-handed aim (a pistol held out, any other gun from the hip): the library's, made from the aim grip's hand the first time the gun is shown in one hand.</summary>
        private HeldItemPose _hipPose;
        private bool _oneHanded;
        private GameObject _heldPrefab;
        private Transform _heldItemRoot;
        private Transform _primaryGrip;
        private Transform _secondaryGrip;
        private Transform _primaryHand;
        private bool _primaryHandLeft;
        private float _holdStartTime;
        private readonly Quaternion[][] _mirroredFingerSources = new Quaternion[2][];
        private readonly Quaternion[][] _mirroredFingers = new Quaternion[2][];

        /// <summary>The twin's copy of the held item's root, whose hold is captured.</summary>
        internal Transform TwinItemRoot { get; set; }

        /// <summary>The procedural body's held item (the copy's root), or null.</summary>
        public Transform HeldItemRoot => _heldItemRoot;

        /// <summary>The prefab the procedural body holds, or null.</summary>
        public GameObject HeldItemPrefab => _heldPrefab;

        /// <summary>The library entry for the held item, or null: its two-handed aim's, or its one-handed aim's while that is shown (<see cref="OneHanded"/>).</summary>
        public HeldItemPose HeldPose => _heldPose;

        /// <summary>
        /// The gun is shown held in one hand (from the hip, or a pistol held out): its entry for that is the pose placed and edited
        /// (it always hangs from the primary hand, whatever the two-handed aim's anchor is). A gun without one gets an entry of its own
        /// in the library the first time it is shown so, starting as the hand holds the aim grip, and apart from the two-handed aim's from
        /// then on.
        /// </summary>
        internal bool OneHanded
        {
            get => _oneHanded;
            set
            {
                if (_oneHanded == value)
                {
                    return;
                }

                _oneHanded = value;
                if (_aimPose != null)
                {
                    _heldPose = value ? OneHandedEntry() : _aimPose;
                    Apply();
                }
            }
        }

        private HeldItemPose OneHandedEntry()
        {
            if (_hipPose != null)
            {
                return _hipPose;
            }

            if (_viewer.HeldItemPoses != null && _viewer.HeldItemPoses.TryGetOneHanded(_heldPrefab, out HeldItemPose own))
            {
                return _hipPose = own;
            }

            // Not set yet: it starts as the hand holds the aim grip, so the gun looks the same until it is moved, and is the
            // library's own entry from here on (so a later edit of the two-handed grip does not carry over to it).
            _hipPose = new HeldItemPose
            {
                Item = _heldPrefab,
                Anchor = HeldItemAnchor.PrimaryHand,
                Primary = _aimPose.Primary,
                HasSecondary = false,
                CapturedFromAnimation = true,
                PrimaryFingers = _aimPose.PrimaryFingers != null ? JsonUtility.FromJson<HandShape>(JsonUtility.ToJson(_aimPose.PrimaryFingers)) : new HandShape(),
                PrimaryFingerBase = _aimPose.PrimaryFingerBase != null ? (Quaternion[])_aimPose.PrimaryFingerBase.Clone() : new Quaternion[0],
            };
            if (_viewer.HeldItemPoses != null)
            {
                _viewer.HeldItemPoses.AddOneHanded(_hipPose);
                MarkHeldItemPosesDirty();
            }

            return _hipPose;
        }

        /// <summary>The hand bone holding the item.</summary>
        public Transform PrimaryHand => _primaryHand;

        /// <summary>The item is in the left hand (its primary hand).</summary>
        public bool PrimaryHandLeft => _primaryHandLeft;

        /// <summary>The procedural body's chest bone (what a chest-anchored item is placed from).</summary>
        public Transform ChestBone => _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null ? _viewer.ProceduralAnimator.Rig.Chest : null;

        /// <summary>
        /// The held item hangs from its hand by its grip, whatever its anchor is: with a second gun in the other hand both guns
        /// are reached by the arms, in the same hold, and neither is placed from the chest.
        /// </summary>
        internal bool HangFromHand { get; set; }

        /// <summary>The frame the held item is placed in: the chest, the body's root, or null when it hangs from the hand.</summary>
        public Transform PlacementFrame => _heldPose == null || HangFromHand ? null : FrameFor(_heldPose.Anchor);

        /// <summary>The frame an item anchored at <paramref name="anchor"/> is placed in: the chest, the body's root, or null (hung from the hand).</summary>
        public Transform FrameFor(HeldItemAnchor anchor) => anchor switch
        {
            HeldItemAnchor.Chest => ChestBone,
            HeldItemAnchor.Body => _viewer.Procedural != null ? _viewer.Procedural.transform : null,
            _ => null,
        };

        /// <summary>The marker on the item where the primary hand's bone goes.</summary>
        public Transform PrimaryGrip => _primaryGrip;

        /// <summary>The marker on the item where the other hand's bone goes (active while the grip has a secondary hand).</summary>
        public Transform SecondaryGrip => _secondaryGrip;

        /// <summary>
        /// Copies the Animator twin's hold of the current item: the item's pose on the chest, both hands' bones on the
        /// item, and both hands' finger rotations. The item then hangs from the primary hand; the finger shapes start again from zero.
        /// </summary>
        public bool CaptureFromTwin()
        {
            // Grips are kept right-handed (a left-handed hold mirrors them): capture with the item in the right hand.
            // (The twin has no hold to copy for a gun aimed with one hand.)
            if (_heldPose == null || _heldPose != _aimPose || TwinItemRoot == null || _viewer.Twin.Body == null || _primaryHandLeft)
            {
                return false;
            }

            bool left = _primaryHandLeft;
            Transform chest = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Chest);
            Transform hand = ViewerScene.FindDeep(_viewer.Twin.Body.transform, left ? HumanoidBoneNames.HandLeft : HumanoidBoneNames.HandRight);
            Transform otherHand = ViewerScene.FindDeep(_viewer.Twin.Body.transform, left ? HumanoidBoneNames.HandRight : HumanoidBoneNames.HandLeft);
            if (chest == null || hand == null || otherHand == null)
            {
                return false;
            }

            ViewerItemKind kind = ViewerHeldItem.KindOf(_heldPrefab);
            // The armed stances are the twin's own poses (standing and moving), so the arm already carries the hand
            // where the twin's goes: the item hangs from the hand as the twin's does. The chest placement is kept for
            // switching the anchor in the Item holds mode.
            _heldPose.Anchor = HeldItemAnchor.PrimaryHand;
            _heldPose.ItemPlacement = HeldItemPlacement.PoseIn(chest, TwinItemRoot.position, TwinItemRoot.rotation);
            _heldPose.Primary = HeldItemPlacement.PoseIn(TwinItemRoot, hand.position, hand.rotation);
            _heldPose.Secondary = HeldItemPlacement.PoseIn(TwinItemRoot, otherHand.position, otherHand.rotation);
            _heldPose.HasSecondary = kind == ViewerItemKind.Rifle || (kind == ViewerItemKind.Pistol && !_viewer.Loadout.OffHandBusy);
            _heldPose.PrimaryFingerBase = ReadFingers(left);
            _heldPose.SecondaryFingerBase = ReadFingers(!left);
            _heldPose.PrimaryFingers = new HandShape();
            _heldPose.SecondaryFingers = new HandShape();
            _heldPose.CapturedFromAnimation = true;
            MarkHeldItemPosesDirty();
            Apply();
            return true;
        }

        /// <summary>Takes the twin's current finger rotations for one hand as the library-wide grip base (items without their own).</summary>
        public void CaptureGripBaseFromTwin(bool left)
        {
            Quaternion[] joints = ReadFingers(left);
            if (_viewer.HeldItemPoses == null || joints == null)
            {
                return;
            }

            _viewer.HeldItemPoses.SetGripBase(left, joints);
            MarkHeldItemPosesDirty();
        }

        /// <summary>Writes the whole working copy of the held item poses into the asset: every item's grip and the grip bases (a capture of all of them).</summary>
        public void SaveAllHeldItemPoses()
        {
            if (_viewer.PoseStore != null && !_viewer.PoseStore.SaveAll(out string error))
            {
                UnityEngine.Debug.LogWarning($"[ViewerHeldPlacement] Not saved: {error}.");
            }
        }

        public string Title => "captured grips";

        /// <summary>How many items' grips were captured again and are not saved.</summary>
        public int DirtyCount() => _viewer.PoseStore != null ? _viewer.PoseStore.CapturedCount : 0;

        /// <summary>Writes the captured items' grips from the viewer's working copy into the asset; other items' edits stay unsaved.</summary>
        public void SaveAll(List<string> failed)
        {
            foreach (GameObject item in _viewer.PoseStore.Captured())
            {
                if (!_viewer.PoseStore.SaveItem(item, out string error))
                {
                    failed.Add($"{item.name}'s captured grip: {error}");
                }
            }
        }

        /// <summary>The captures are in the viewer's working copy: nothing the game reads has them until they are saved.</summary>
        public void Close() => _viewer.PoseStore?.ForgetCaptures();

        private Quaternion[] ReadFingers(bool left)
        {
            if (_viewer.Twin.Body == null)
            {
                return null;
            }

            Quaternion[] joints = new Quaternion[HeldItemPoseLibrary.GripBaseJoints];
            string[] fingers = HumanoidBoneNames.GripFingers;
            for (int f = 0; f < fingers.Length; f++)
            {
                for (int j = 0; j < HumanoidBoneNames.FingerJoints; j++)
                {
                    Transform joint = ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.FingerJoint(fingers[f], j + 1, left));
                    if (joint == null)
                    {
                        return null;
                    }

                    joints[(f * 3) + j] = joint.localRotation;
                }
            }

            return joints;
        }

        private void MarkHeldItemPosesDirty()
        {
            if (_viewer.HeldItemPoses != null)
            {
                UnityEditor.EditorUtility.SetDirty(_viewer.HeldItemPoses);
            }
        }

        internal void Clear()
        {
            _heldPose = null;
            _aimPose = null;
            _hipPose = null;
            _heldPrefab = null;
            _heldItemRoot = null;
            _primaryGrip = null;
            _secondaryGrip = null;
            _primaryHand = null;
            TwinItemRoot = null;
        }

        /// <summary>
        /// Takes over the procedural copy for the grip data: an item without an entry gets one (from where the game
        /// places it, until the twin's hold is captured). Returns what to destroy to let go.
        /// </summary>
        internal GameObject Adopt(GameObject prefab, GameObject pivot, Transform itemRoot, bool leftHand)
        {
            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            if (_viewer.HeldItemPoses == null || rig == null)
            {
                return pivot;
            }

            Transform hand = leftHand ? rig.ArmLeft.End : rig.ArmRight.End;
            if (!_viewer.HeldItemPoses.TryGet(prefab, out HeldItemPose pose))
            {
                pose = _viewer.HeldItemPoses.Add(new HeldItemPose
                {
                    Item = prefab,
                    Anchor = HeldItemAnchor.PrimaryHand,
                    Primary = HeldItemPlacement.PoseIn(itemRoot, hand.position, hand.rotation),
                });
                MarkHeldItemPosesDirty();
            }

            itemRoot.SetParent(hand, true);
            pivot.Dispose(true);
            _primaryGrip = new GameObject("Primary Grip").transform;
            _primaryGrip.SetParent(itemRoot, false);
            _secondaryGrip = new GameObject("Secondary Grip").transform;
            _secondaryGrip.SetParent(itemRoot, false);
            _heldItemRoot = itemRoot;
            _aimPose = pose;
            _hipPose = null;
            _heldPrefab = prefab;
            _heldPose = _oneHanded ? OneHandedEntry() : pose;
            _primaryHand = hand;
            _primaryHandLeft = leftHand;
            _holdStartTime = Time.time;
            Apply();
            return itemRoot.gameObject;
        }

        /// <summary>Places the held item and its grip markers from the (live) grip data; captures a new item's grip once the twin has settled.</summary>
        internal void Apply()
        {
            if (_heldPose == null || _heldItemRoot == null || _primaryHand == null)
            {
                return;
            }

            // The grips are the right hand's (captured and edited right-handed); the left hand holds them mirrored.
            if (!_heldPose.CapturedFromAnimation && !_primaryHandLeft && TwinItemRoot != null && Time.time - _holdStartTime > CaptureSettleSeconds)
            {
                CaptureFromTwin();
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            bool mirror = _primaryHandLeft && rig != null;
            Transform frame = PlacementFrame;
            Vector3 itemPosition;
            Quaternion itemRotation;
            if (frame != null)
            {
                HeldItemPlacement.ItemInFrame(_heldPose, rig, frame, mirror, out itemPosition, out itemRotation);
            }
            else
            {
                frame = _primaryHand;
                _heldPose.Primary.ItemInHand(out itemPosition, out itemRotation);
                if (mirror)
                {
                    rig.MirrorInBone(_primaryHand, ref itemPosition, ref itemRotation);
                }
            }

            if (_heldItemRoot.parent != frame)
            {
                _heldItemRoot.SetParent(frame, false);
            }

            HeldItemPlacement.SetLocalPose(_heldItemRoot, frame, itemPosition, itemRotation);
            PlaceGripMarker(_primaryGrip, _heldPose.Primary, mirror ? _primaryHand : null);
            _secondaryGrip.gameObject.SetActive(_heldPose.HasSecondary);
            PlaceGripMarker(_secondaryGrip, _heldPose.Secondary, mirror ? OtherHand : null);
            // A readied or thrown item sits in its throw grip, whatever stance holds it (the Item holds mode's throw).
            _viewer.Workbench.Holds.Posing.ApplyThrowGrip(_heldItemRoot, _primaryHandLeft, _heldPrefab);
        }

        /// <summary>
        /// After the body is posed: an item placed from the body kicks with the hand that holds it, as the game's body places it.
        /// <see cref="Apply"/> puts it back before the next pose, so its grips and muzzle are read without the kick.
        /// </summary>
        internal void FollowShotKick()
        {
            if (_heldPose == null || _heldItemRoot == null || _primaryHand == null || PlacementFrame == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            Vector3 position = _heldItemRoot.position;
            Quaternion rotation = _heldItemRoot.rotation;
            _viewer.ProceduralAnimator.CarryByShotKick(ref position, ref rotation);
            _heldItemRoot.SetPositionAndRotation(position, rotation);
        }

        /// <summary>The procedural body's hand bone that does not hold the item.</summary>
        internal Transform OtherHand
        {
            get
            {
                ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
                return rig == null ? null : _primaryHandLeft ? rig.ArmRight.End : rig.ArmLeft.End;
            }
        }

        /// <summary>A grip marker on the item, where a round puts the hand; mirrored onto <paramref name="mirroredHand"/> when the item is held left-handed.</summary>
        private void PlaceGripMarker(Transform marker, HandGrip grip, Transform mirroredHand)
        {
            HeldItemPlacement.GripInItem(grip, _viewer.ProceduralAnimator.Rig, mirroredHand, out Vector3 position, out Quaternion rotation);
            HeldItemPlacement.SetLocalPose(marker, _heldItemRoot, position, rotation);
        }

        /// <summary>
        /// The finger base for a hand: the item's own (captured with it) or the library's. <paramref name="asPrimary"/>: the hand holds
        /// a second gun as the first, so it takes the base of the hand that holds the item (captured right-handed, mirrored onto the
        /// left hand), not the other hand's.
        /// </summary>
        internal Quaternion[] FingerBaseFor(bool left, bool asPrimary = false)
        {
            if (_heldPose != null)
            {
                Quaternion[] own = _heldPose.FingerBase(asPrimary || left == _primaryHandLeft);
                if (own != null)
                {
                    // Captured right-handed: held left-handed, each hand takes the other hand's joints, mirrored.
                    return (asPrimary ? left : _primaryHandLeft) ? MirroredFingers(own, left) : own;
                }
            }

            return _viewer.HeldItemPoses != null ? _viewer.HeldItemPoses.GripBase(left) : null;
        }

        private Quaternion[] MirroredFingers(Quaternion[] partner, bool left)
        {
            int slot = left ? 0 : 1;
            if (_mirroredFingerSources[slot] == partner && _mirroredFingers[slot] != null)
            {
                return _mirroredFingers[slot];
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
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
                    mirrored[index] = rig.MirrorLocalRotation(fingers[f][j], partner[index]);
                }
            }

            _mirroredFingerSources[slot] = partner;
            _mirroredFingers[slot] = mirrored;
            return mirrored;
        }

        /// <summary>The panel's Held item section: whose grip is shown, and taking it again from the twin.</summary>
        internal void DrawSection()
        {
            if (_heldPose == null)
            {
                GUILayout.Label("Pick Melee, Rifle or Pistol and a weapon to hold it.", ViewerGui.SmallLabel());
                return;
            }

            string source = _heldPose.CapturedFromAnimation ? "captured from the twin's animation" : "from the game's attachment (capturing...)";
            GUILayout.Label($"{_heldPrefab.name}: {source}. Its grips are edited in the Item holds mode.", ViewerGui.SmallLabel());
            GUI.enabled = !_primaryHandLeft && !_oneHanded;
            if (GUILayout.Button("Capture its grip from the twin again") && CaptureFromTwin())
            {
                _viewer.PoseStore?.MarkCaptured(_heldPrefab);
            }

            int captured = DirtyCount();
            GUI.enabled = captured > 0;
            if (GUILayout.Button(captured > 0 ? $"Save the captured grips ({captured})" : "Save the captured grips"))
            {
                List<string> failed = new();
                SaveAll(failed);
                if (failed.Count > 0)
                {
                    _viewer.Workbench.Say($"Not saved: {string.Join("; ", failed)}", ViewerStatusKind.Error);
                }
            }

            GUI.enabled = true;
        }
    }
}
