using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Actions in the viewer (Phase 3): swings played on both bodies the way the game plays them (the twin through
    /// <c>AnimationOrchestrator</c>'s parameters, the procedural body through <see cref="ProceduralCombatState"/>), a target
    /// dummy with the seven hit zones in each lane, the actions' capture from the twin and a timing check of every strike,
    /// release and contact. Throws and interactions are in their own partials.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        /// <summary>How far the keys may let the hands and the weapon's far end stray from the clip, metres.</summary>
        public const float ActionKeyTolerance = 0.02f;

        /// <summary>The controller's swing transitions: in from Any State over 0.1 s, out at 90% of the clip over 0.15 s.</summary>
        private const float SwingBlendInSeconds = 0.1f;
        private const float SwingExitTime = 0.9f;
        private const float SwingBlendOutSeconds = 0.15f;
        private const float ActionSampleRate = 60f;
        /// <summary>The dummy stands this far in front of where the bodies start, lane space.</summary>
        private const float DummyZ = 3.05f;

        [Tooltip("Actions the procedural body plays (the swings, throws and interactions), captured from the twin in the Actions section.")]
        [SerializeField] private HumanoidActionLibrary _actionLibrary;

        private int _actionSequence;
        private ProceduralAction _actionKind;
        private byte _actionVariant;
        private float _actionWindup;
        private int _nextSwingVariant;
        private float _windupOverride = -1f;
        private bool _emptyHanded;
        private bool _showDummy = true;
        private bool _strikePull = true;
        private BodyZone _dummyZone = BodyZone.Chest;
        private readonly Dictionary<BodyZone, Transform> _zonesProcedural = new();
        private readonly Dictionary<BodyZone, Transform> _zonesTwin = new();
        private GameObject _dummyProcedural;
        private GameObject _dummyTwin;
        private Transform _proceduralStrikePoint;
        private Transform _twinStrikePoint;

        private float _twinSwingStrikeTime = float.NegativeInfinity;
        private int _twinTimedState;
        private int _twinTimedLayer = UpperBodyLayer;
        private float _twinTimedMark;
        private float _twinActionStart = float.NegativeInfinity;
        private float _twinMarkCrossed = float.NegativeInfinity;
        private bool _twinTimingReach;
        private float _twinReachLastWeight;
        private float _twinReachPeakAt;
        private float _largestFrame;

        private Coroutine _actionCapture;
        private string _captureStatus;
        private Coroutine _timingCheck;
        private readonly List<string> _timingResults = new();

        public HumanoidActionLibrary ActionLibrary => _actionLibrary;

        /// <summary>Swings play in the Melee stance, with the held weapon or the fists.</summary>
        public bool CanSwing => _stance == ViewerStance.Melee && _proceduralAnimator != null && !CapturingActions && !FullBodyInteractionPlaying
            && !Staggered;

        public bool CapturingActions => _actionCapture != null;

        public bool CheckingTiming => _timingCheck != null;

        /// <summary>The held melee weapon's far end on the procedural body, null for fists or no weapon.</summary>
        public Transform ProceduralStrikePoint => _proceduralStrikePoint;

        /// <summary>The same point on the twin's copy of the weapon.</summary>
        public Transform TwinStrikePoint => _twinStrikePoint;

        /// <summary>Melee without the held item: both bodies swing their fists.</summary>
        public bool EmptyHanded
        {
            get => _emptyHanded;
            set
            {
                _heldDirty |= _emptyHanded != value;
                _emptyHanded = value;
            }
        }

        /// <summary>The swing's windup: the held weapon's profile (the fists' when empty-handed) unless overridden.</summary>
        public float CurrentWindup
        {
            get
            {
                if (_windupOverride >= 0f)
                {
                    return _windupOverride;
                }

                GameObject weapon = Weapon;
                return weapon != null && weapon.TryGetComponent(out MeleeWeaponItemExtension melee)
                    ? melee.Profile.WindupSeconds
                    : MeleeWeaponProfile.Fists.WindupSeconds;
            }
        }

        /// <summary>
        /// Swings on both bodies: <paramref name="variant"/> (or the next in the game's cycle when negative) with a windup
        /// of <paramref name="windupSeconds"/> (the weapon's when negative, natural speed when 0), quantized as the snapshot carries it.
        /// </summary>
        public void Swing(int variant = -1, float windupSeconds = -1f)
        {
            if (!CanSwing)
            {
                return;
            }

            int count = MeleeSwingAnimation.Variants.Length;
            if (variant < 0)
            {
                variant = _nextSwingVariant % count;
            }

            _nextSwingVariant = (variant + 1) % count;
            DropUnreleasedThrow();
            float windup = windupSeconds >= 0f ? windupSeconds : CurrentWindup;
            float sent = MeleeSwingAnimation.DequantizeWindup(MeleeSwingAnimation.QuantizeWindup(windup));
            _actionKind = ProceduralAction.Swing;
            _actionVariant = (byte)variant;
            _actionWindup = sent;
            _actionSequence++;
            PlayTwinSwing(variant, sent);
        }

        /// <summary>As <c>AnimationOrchestrator.PlayAttackTrigger</c>: the variant, the windup's rate, then the trigger.</summary>
        private void PlayTwinSwing(int variant, float windup)
        {
            if (_twinAnimator == null || !_twin.activeSelf || !MeleeSwingAnimation.TryGetSwing(variant, out MeleeSwingAnimation.Swing swing))
            {
                return;
            }

            float rate = MeleeSwingAnimation.ComputeWindupRate(variant, windup);
            SetTwinInt(Animations.Humanoid.AttackVariant, variant);
            SetTwinFloat(Animations.Humanoid.AttackRate, rate);
            _twinSwingStrikeTime = Time.time + (swing.StrikeSeconds / rate);
            _twinAnimator.ResetTrigger(Animations.Humanoid.AttackSwing);
            _twinAnimator.SetTrigger(Animations.Humanoid.AttackSwing);
            TimeTwinAction(Animator.StringToHash(swing.StateName), swing.StrikeSeconds / swing.LengthSeconds);
        }

        /// <summary>
        /// Starts watching for the twin's <paramref name="stateHash"/> on <paramref name="layer"/> to pass
        /// <paramref name="markNormalized"/> (its strike, release or contact).
        /// </summary>
        private void TimeTwinAction(int stateHash, float markNormalized, int layer = UpperBodyLayer)
        {
            _twinTimingReach = false;
            _twinTimedState = stateHash;
            _twinTimedLayer = layer;
            _twinTimedMark = markNormalized;
            // The Animator advances a whole frame on the frame its trigger is consumed.
            _twinActionStart = Time.time - Time.deltaTime;
            _twinMarkCrossed = float.NegativeInfinity;
        }

        /// <summary>Starts watching the twin's reach (<c>HumanoidReachIk</c>, which starts its clock this frame) for its hand's arrival.</summary>
        private void TimeTwinReach()
        {
            _twinTimedState = 0;
            _twinTimingReach = true;
            _twinReachLastWeight = 0f;
            _twinReachPeakAt = float.NegativeInfinity;
            _twinActionStart = Time.time;
            _twinMarkCrossed = float.NegativeInfinity;
        }

        /// <summary>As <c>AnimationOrchestrator.TickSwingTempo</c>: past the strike the follow-through plays at natural speed.</summary>
        private void TickTwinSwingTempo()
        {
            if (float.IsNegativeInfinity(_twinSwingStrikeTime) || Time.time < _twinSwingStrikeTime)
            {
                return;
            }

            _twinSwingStrikeTime = float.NegativeInfinity;
            SetTwinFloat(Animations.Humanoid.AttackRate, 1f);
        }

        /// <summary>After the Animator has run: notes when the twin's action passes its strike, release or contact frame.</summary>
        private void TrackTwinAction()
        {
            _largestFrame = Mathf.Max(_largestFrame, Time.deltaTime);
            if (_twinTimingReach && _twinReach != null)
            {
                // The hand arrives where the reach's weight peaks: the frame nearest it, seen once the weight falls again.
                float weight = _twinReach.Weight;
                if (weight > _twinReachLastWeight)
                {
                    _twinReachPeakAt = Time.time;
                }
                else if (weight < _twinReachLastWeight && _twinReachLastWeight > 0.5f)
                {
                    _twinMarkCrossed = _twinReachPeakAt;
                    _twinTimingReach = false;
                }

                _twinReachLastWeight = weight;
                return;
            }

            int layer = _twinTimedLayer;
            if (_twinTimedState == 0 || _twinAnimator == null || _twinAnimator.layerCount <= layer)
            {
                return;
            }

            AnimatorStateInfo state = _twinAnimator.IsInTransition(layer)
                ? _twinAnimator.GetNextAnimatorStateInfo(layer)
                : _twinAnimator.GetCurrentAnimatorStateInfo(layer);
            if (state.shortNameHash != _twinTimedState)
            {
                state = _twinAnimator.GetCurrentAnimatorStateInfo(layer);
            }

            if (state.shortNameHash == _twinTimedState && state.normalizedTime >= _twinTimedMark)
            {
                _twinMarkCrossed = Time.time;
                _twinTimedState = 0;
            }
        }

        private void DriveProceduralAction(ref ProceduralCombatState state)
        {
            state.Action = _actionKind;
            state.ActionVariant = _actionVariant;
            state.ActionSequence = _actionSequence;
            state.ActionWindup = _actionWindup;
            bool throwing = _actionKind == ProceduralAction.Throw;
            state.HasActionTarget = throwing || (_strikePull && DummyVisible);
            state.ActionTarget = throwing ? _throwTargetLane + LaneOffset(ProceduralLaneX) : ZonePoint(_zonesProcedural);
            state.StrikePoint = _proceduralStrikePoint;
            state.ShotSequence = _shotSequence;
            DriveProceduralHits(ref state);
            DriveProceduralInteractions(ref state);
        }

        private bool DummyVisible => _showDummy && _program == ViewerProgram.Manual && _dummyProcedural != null;

        /// <summary>The selected zone's centre on a lane's dummy, world space.</summary>
        private Vector3 ZonePoint(Dictionary<BodyZone, Transform> zones)
        {
            return zones.TryGetValue(_dummyZone, out Transform zone) && zone != null ? zone.position : Vector3.zero;
        }

        /// <summary>The selected zone in lane space (the aim in Dummy aim mode).</summary>
        private bool TryGetDummyAim(out Vector3 lanePoint)
        {
            lanePoint = ZonePoint(_zonesProcedural) - LaneOffset(ProceduralLaneX);
            return DummyVisible;
        }

        private void UpdateDummies()
        {
            bool show = DummyVisible;
            if (_dummyProcedural != null)
            {
                _dummyProcedural.SetActive(show);
            }

            if (_dummyTwin != null)
            {
                _dummyTwin.SetActive(show && _showTwin);
            }

            foreach (Dictionary<BodyZone, Transform> zones in new[] { _zonesProcedural, _zonesTwin })
            {
                foreach (KeyValuePair<BodyZone, Transform> zone in zones)
                {
                    SetColor(zone.Value.GetComponent<Renderer>(), zone.Key == _dummyZone ? new Color(0.95f, 0.3f, 0.25f) : new Color(0.62f, 0.6f, 0.55f));
                }
            }
        }

        /// <summary>A target dummy in each lane, facing the bodies: one primitive per hit zone, no colliders.</summary>
        private void BuildDummies()
        {
            _dummyProcedural = BuildDummy("Target Dummy (procedural)", ProceduralLaneX, _zonesProcedural);
            _dummyTwin = BuildDummy("Target Dummy (twin)", TwinLaneX, _zonesTwin);
        }

        private GameObject BuildDummy(string dummyName, float laneX, Dictionary<BodyZone, Transform> zones)
        {
            GameObject dummy = new(dummyName);
            dummy.transform.SetParent(transform, false);
            dummy.transform.SetPositionAndRotation(LaneOffset(laneX) + new Vector3(0f, 0f, DummyZ), Quaternion.Euler(0f, 180f, 0f));
            // The dummy faces the bodies (-Z), so its left side is the world's +X.
            AddZone(dummy.transform, zones, BodyZone.Head, PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), new Vector3(0.22f, 0.24f, 0.22f));
            AddZone(dummy.transform, zones, BodyZone.Chest, PrimitiveType.Cube, new Vector3(0f, 1.27f, 0f), new Vector3(0.38f, 0.44f, 0.22f));
            AddZone(dummy.transform, zones, BodyZone.Groin, PrimitiveType.Cube, new Vector3(0f, 0.97f, 0f), new Vector3(0.34f, 0.16f, 0.2f));
            AddZone(dummy.transform, zones, BodyZone.LeftArm, PrimitiveType.Capsule, new Vector3(-0.27f, 1.2f, 0f), new Vector3(0.11f, 0.3f, 0.11f));
            AddZone(dummy.transform, zones, BodyZone.RightArm, PrimitiveType.Capsule, new Vector3(0.27f, 1.2f, 0f), new Vector3(0.11f, 0.3f, 0.11f));
            AddZone(dummy.transform, zones, BodyZone.LeftLeg, PrimitiveType.Capsule, new Vector3(-0.11f, 0.45f, 0f), new Vector3(0.15f, 0.43f, 0.15f));
            AddZone(dummy.transform, zones, BodyZone.RightLeg, PrimitiveType.Capsule, new Vector3(0.11f, 0.45f, 0f), new Vector3(0.15f, 0.43f, 0.15f));
            dummy.SetActive(false);
            return dummy;
        }

        private static void AddZone(Transform dummy, Dictionary<BodyZone, Transform> zones, BodyZone zone, PrimitiveType shape, Vector3 position, Vector3 scale)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = zone.ToString();
            DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(dummy, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            zones[zone] = part.transform;
        }

        private static void SetColor(Renderer target, Color color)
        {
            if (target == null)
            {
                return;
            }

            Material material = target.material;
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
        }

        /// <summary>
        /// A child at the item's far end from the hand: the end of its mesh bounds' longest axis that is further from the
        /// hand. A swing strikes with it.
        /// </summary>
        private static Transform CreateStrikePoint(Transform itemRoot, Transform hand)
        {
            if (itemRoot == null || hand == null)
            {
                return null;
            }

            bool any = false;
            Bounds bounds = default;
            foreach (MeshFilter filter in itemRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 local = new(
                        (corner & 1) == 0 ? mesh.min.x : mesh.max.x,
                        (corner & 2) == 0 ? mesh.min.y : mesh.max.y,
                        (corner & 4) == 0 ? mesh.min.z : mesh.max.z);
                    Vector3 point = itemRoot.InverseTransformPoint(filter.transform.TransformPoint(local));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            if (!any)
            {
                return null;
            }

            Vector3 size = bounds.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            Vector3 handInItem = itemRoot.InverseTransformPoint(hand.position);
            Vector3 tip = bounds.center;
            tip[axis] += (handInItem[axis] > bounds.center[axis] ? -0.5f : 0.5f) * size[axis];
            Transform strikePoint = new GameObject("Striking End").transform;
            strikePoint.SetParent(itemRoot, false);
            strikePoint.localPosition = tip;
            return strikePoint;
        }

        /// <summary>After the held items change: the melee weapon's striking end on both copies.</summary>
        private void UpdateStrikePoints()
        {
            _proceduralStrikePoint = null;
            _twinStrikePoint = null;
            if (Weapon == null || ViewerHeldItem.KindOf(Weapon) != ViewerItemKind.Melee || _proceduralAnimator.Rig == null)
            {
                return;
            }

            ProceduralRig rig = _proceduralAnimator.Rig;
            _proceduralStrikePoint = CreateStrikePoint(_heldItemRoot, _weaponInLeftHand ? rig.ArmLeft.End : rig.ArmRight.End);
            _twinStrikePoint = CreateStrikePoint(_twinItemRoot, FindDeep(_twin.transform, _weaponInLeftHand ? HumanoidBoneNames.HandLeft : HumanoidBoneNames.HandRight));
        }

        /// <summary>Starts capturing the three swings from the twin (a few seconds).</summary>
        public void CaptureSwingsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Swings);
        }

        /// <summary>Starts capturing both throws from the twin (a few seconds).</summary>
        public void CaptureThrowsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Throws);
        }

        /// <summary>Starts capturing the eight interaction one-shots and the two held loops from the twin (several seconds).</summary>
        public void CaptureInteractionsFromTwin()
        {
            CaptureFromTwin(ActionGroup.Interactions);
        }

        /// <summary>Starts capturing the rifle reload from the twin (a few seconds).</summary>
        public void CaptureReloadFromTwin()
        {
            CaptureFromTwin(ActionGroup.Reload);
        }

        private void CaptureFromTwin(ActionGroup group)
        {
            if (_actionCapture != null || _actionLibrary == null || _twin == null || _proceduralAnimator == null || _proceduralAnimator.Rig == null)
            {
                return;
            }

            _actionCapture = StartCoroutine(CaptureActions(group));
        }

        /// <summary>
        /// Settles the twin in the group's stance (Melee with the baton for the swings, Peaceful empty-handed for the throws
        /// and interactions), then samples each of the group's clips on the twin 60 times a second (the clip's layer set to
        /// each moment in turn: the Upper Body at full weight, so every sample is the clip itself, not a blend, or the Base
        /// Layer with the Upper Body at zero for a whole-body clip), picks the keys that keep both hands and the item's tip
        /// (and for a whole-body clip both feet and the head) within <see cref="ActionKeyTolerance"/> of the clip along the
        /// curve the body plays, and saves them. A reach with a return segment is captured through it, across the
        /// controller's crossfade into it; a loop is captured over one cycle and wraps.
        /// </summary>
        private IEnumerator CaptureActions(ActionGroup group)
        {
            ViewerProgram program = _program;
            ViewerStance stance = _stance;
            ViewerAimMode aim = _aimMode;
            GameObject weapon = _weapon;
            bool weaponInLeftHand = _weaponInLeftHand;
            bool emptyHanded = _emptyHanded;
            List<string> captured = new();
            try
            {
                DropUnreleasedThrow();
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                _weaponInLeftHand = false;
                _emptyHanded = false;
                if (group == ActionGroup.Swings)
                {
                    Stance = ViewerStance.Melee;
                    _weapon = PreferredMeleeItem();
                }
                else if (group == ActionGroup.Reload)
                {
                    Stance = ViewerStance.Rifle;
                    _weapon = PreferredRifle();
                }
                else
                {
                    Stance = ViewerStance.Peaceful;
                }

                _heldDirty = true;
                Restart();
                ResetTwin();
                _captureStatus = group switch
                {
                    ActionGroup.Swings => "The twin settles into the melee stance...",
                    ActionGroup.Reload => "The twin settles into the rifle stance...",
                    _ => "The twin settles into the standing idle...",
                };
                List<string> contacts = new();
                yield return new WaitForSeconds(StanceSettleSeconds);

                Transform hips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
                Transform hand = FindDeep(_twin.transform, HumanoidBoneNames.HandRight);
                if (hips == null || hand == null)
                {
                    _captureStatus = "The twin has no hips or right hand to capture with.";
                    yield break;
                }

                Func<ProceduralRig, Vector3> tip;
                if (group == ActionGroup.Reload)
                {
                    if (Weapon == null || _twinMuzzle == null)
                    {
                        _captureStatus = "No rifle on the viewer to capture the reload with.";
                        yield break;
                    }

                    // The rifle's muzzle; the left hand's middle finger is tracked too, since the magazine rides that hand.
                    Vector3 muzzleInHand = hand.InverseTransformPoint(_twinMuzzle.position);
                    tip = rig => rig.ArmRight.End.TransformPoint(muzzleInHand);
                }
                else if (group == ActionGroup.Swings)
                {
                    if (Weapon == null || _twinStrikePoint == null)
                    {
                        _captureStatus = "No melee weapon on the viewer to capture the swings with.";
                        yield break;
                    }

                    Vector3 tipInHand = hand.InverseTransformPoint(_twinStrikePoint.position);
                    tip = rig => rig.ArmRight.End.TransformPoint(tipInHand);
                }
                else
                {
                    // Empty-handed, the middle finger's last joint stands in for the item: it turns and curls with the hand.
                    tip = MiddleFingerEnd;
                }

                foreach (CaptureSpec spec in CaptureSpecs(group))
                {
                    _captureStatus = $"Capturing {spec.StateName}...";
                    HumanoidAction action = CaptureAction(spec, hips, tip, out int keys, out float worst, out Vector3 contactHand);
                    _actionLibrary.SetAction(action);
                    captured.Add($"{spec.StateName} {keys} keys (worst {worst * 100f:F1} cm)");
                    if (spec.MarkName == HumanoidAction.ContactMark)
                    {
                        contacts.Add($"{spec.StateName} ({contactHand.x:+0.00;-0.00}, {contactHand.y:F2}, {contactHand.z:+0.00;-0.00})");
                    }

                    yield return null;
                }

                if (contacts.Count > 0)
                {
                    UnityEngine.Debug.Log("[ProceduralAnimationViewer] Right hand at contact (x right, y up, z ahead of the feet): " + string.Join("; ", contacts), this);
                }

                ResetTwin();
                SaveActionLibrary();
                _proceduralAnimator.RefreshActions();
                _captureStatus = $"Captured and saved: {string.Join("; ", captured)}.";
            }
            finally
            {
                _program = program;
                _aimMode = aim;
                _weaponInLeftHand = weaponInLeftHand;
                _emptyHanded = emptyHanded;
                Stance = stance;
                _weapon = weapon;
                _heldDirty = true;
                _actionCapture = null;
            }
        }

        /// <summary>The group's clips with their timing mark and the controller's blend times.</summary>
        private static IEnumerable<CaptureSpec> CaptureSpecs(ActionGroup group)
        {
            if (group == ActionGroup.Swings)
            {
                foreach (MeleeSwingAnimation.Swing swing in MeleeSwingAnimation.Variants)
                {
                    yield return CaptureSpec.Plain(swing.StateName, swing.LengthSeconds, HumanoidAction.StrikeMark, swing.StrikeSeconds,
                        SwingBlendInSeconds, SwingExitTime, SwingBlendOutSeconds);
                }

                yield break;
            }

            if (group == ActionGroup.Reload)
            {
                ActionMark[] marks = new ActionMark[ReloadMarks.Length];
                for (int i = 0; i < marks.Length; i++)
                {
                    marks[i] = new ActionMark(ReloadMarks[i].Name, ReloadMarks[i].Seconds);
                }

                yield return CaptureSpec.Plain(ProceduralHumanoidAnimator.ReloadActionName, RifleReloadClipTiming.ClipSeconds, null, 0f,
                    ReloadBlendInSeconds, RifleReloadClipTiming.Normalized(RifleReloadClipTiming.ReadySeconds), ReloadBlendOutSeconds, marks);
                yield break;
            }

            if (group == ActionGroup.Throws)
            {
                for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
                {
                    // The arm comes back as the game hands a throw back in Peaceful: the Upper Body layer fades from PlaySeconds over the
                    // reach fade, ending as the arm reaches the side (develop's character controller port).
                    ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                    float handBack = Mathf.Min(ThrowAnimation.PlaySeconds(variant), clip.LengthSeconds);
                    yield return CaptureSpec.Plain(clip.StateName, clip.LengthSeconds, HumanoidAction.ReleaseMark, clip.ReleaseSeconds,
                        ThrowAnimation.EntrySeconds, handBack / clip.LengthSeconds, InteractionAnimation.LayerFadeOutSeconds);
                }

                yield break;
            }

            // The Upper Body reaches first, while the twin's Base Layer still stands in the idle; then the Base Layer's clips.
            foreach (ActionBodyPart part in new[] { ActionBodyPart.UpperBody, ActionBodyPart.WholeBody, ActionBodyPart.Loop })
            {
                foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
                {
                    CaptureSpec spec = CaptureSpec.Interaction(clip);
                    if (spec.Part == part)
                    {
                        yield return spec;
                    }
                }
            }
        }

        private HumanoidAction CaptureAction(CaptureSpec spec, Transform hips, Func<ProceduralRig, Vector3> tip, out int keyCount, out float worst,
            out Vector3 contactHand)
        {
            float length = spec.Length;
            float mark = spec.Mark;
            bool hasMark = spec.MarkName != null;
            // Every timing mark is a sample and a key: the main one, and any others (the reload's).
            List<float> markTimes = new();
            if (hasMark)
            {
                markTimes.Add(mark);
            }

            foreach (ActionMark extra in spec.ExtraMarks)
            {
                markTimes.Add(extra.Time);
            }

            List<float> times = new();
            for (int i = 0; i / ActionSampleRate < length; i++)
            {
                float t = i / ActionSampleRate;
                if (!markTimes.Exists(m => Mathf.Abs(t - m) <= 0.5f / ActionSampleRate))
                {
                    times.Add(t);
                }
            }

            times.AddRange(markTimes);
            times.Add(length);
            times.Sort();
            int markIndex = hasMark ? times.IndexOf(mark) : -1;
            int[] forced = markTimes.ConvertAll(m => times.IndexOf(m)).ToArray();

            // Each moment of the clip on the twin: an Upper Body clip at full weight (Peaceful keeps it at zero) over its
            // standing legs, a whole-body clip on the Base Layer with the Upper Body at zero.
            List<HumanoidKeyPose> samples = new();
            _twinAnimator.SetLayerWeight(UpperBodyLayer, spec.Part == ActionBodyPart.UpperBody ? 1f : 0f);
            foreach (float t in times)
            {
                samples.Add(SampleTwin(spec, t, hips));
            }

            // Where the samples put both hands and the item's tip (and the feet and head), posed on the procedural rig (the same skeleton).
            bool wholeBody = spec.Part != ActionBodyPart.UpperBody;
            bool leftFinger = spec.ExtraMarks.Length > 0;
            ProceduralRig rig = _proceduralAnimator.Rig;
            Vector3[][] reference = new Vector3[samples.Count][];
            contactHand = Vector3.zero;
            for (int i = 0; i < samples.Count; i++)
            {
                rig.ApplyPose(samples[i]);
                reference[i] = TrackedPoints(rig, tip, wholeBody, leftFinger);
                if (i == markIndex && rig.HoldRight != null)
                {
                    contactHand = rig.ToRootSpace(rig.HoldRight.position);
                }
            }

            int[] map = rig.BoneMap(samples[0].BoneNames);
            Quaternion[] scratch = new Quaternion[samples[0].BoneCount];
            bool cyclic = spec.Part == ActionBodyPart.Loop;
            List<int> keys = ActionKeyPicker.Pick(samples.Count, forced, ActionKeyTolerance, keyIndices =>
            {
                ActionCurve curve = new(Select(times, keyIndices), Select(samples, keyIndices), cyclic);
                float[] misses = new float[samples.Count];
                for (int i = 0; i < samples.Count; i++)
                {
                    curve.Evaluate(times[i], scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                    rig.ApplyRotations(map, scratch, hipsPosition, hipsRotation);
                    Vector3[] points = TrackedPoints(rig, tip, wholeBody, leftFinger);
                    for (int p = 0; p < points.Length; p++)
                    {
                        misses[i] = Mathf.Max(misses[i], Vector3.Distance(points[p], reference[i][p]));
                    }
                }

                return misses;
            }, out worst);

            keyCount = keys.Count;
            List<ActionMark> marks = new(spec.ExtraMarks);
            if (hasMark)
            {
                marks.Insert(0, new ActionMark(spec.MarkName, mark));
            }

            return HumanoidAction.FromPoses(spec.ActionName, length, spec.Part, spec.BlendIn, spec.BlendOutStart,
                spec.BlendOut, marks, Select(times, keys), Select(samples, keys));
        }

        /// <summary>
        /// The twin's pose at <paramref name="time"/> into the spec's action: its clip, then (for a reach with a return segment)
        /// the crossfade into the return and the return itself, as the controller chains them.
        /// </summary>
        private HumanoidKeyPose SampleTwin(CaptureSpec spec, float time, Transform hips)
        {
            int layer = spec.Layer >= 0 ? spec.Layer : spec.Part == ActionBodyPart.UpperBody ? UpperBodyLayer : 0;
            if (spec.ReturnStateName != null && time >= spec.ReturnStart)
            {
                HumanoidKeyPose back = PoseTwinAt(spec.ReturnStateName, layer, (time - spec.ReturnStart) / spec.ReturnLength, false, hips);
                float blend = (time - spec.ReturnStart) / Mathf.Max(0.001f, spec.ReturnBlend);
                if (blend >= 1f)
                {
                    return back;
                }

                HumanoidKeyPose clip = PoseTwinAt(spec.StateName, layer, time / spec.ClipLength, false, hips);
                return HumanoidKeyPose.Blend(spec.StateName, clip, back, blend);
            }

            return PoseTwinAt(spec.StateName, layer, time / spec.ClipLength, spec.Part == ActionBodyPart.Loop, hips);
        }

        /// <summary>The twin held at <paramref name="normalizedTime"/> of a state (wrapped for a loop), captured.</summary>
        private HumanoidKeyPose PoseTwinAt(string stateName, int layer, float normalizedTime, bool loop, Transform hips)
        {
            float time = loop ? Mathf.Repeat(normalizedTime, 1f) : Mathf.Clamp(normalizedTime, 0f, 0.9999f);
            _twinAnimator.Play(Animator.StringToHash(stateName), layer, time);
            _twinAnimator.Update(0f);
            return HumanoidKeyPose.Capture(stateName, _twin.transform, hips);
        }

        /// <summary>
        /// Both hands and the item's tip (in the right hand) in the rig's root space; for a whole-body clip both feet and the head
        /// too, and with <paramref name="leftFinger"/> the left middle finger's last joint (the left hand's turn, for the reload's magazine).
        /// </summary>
        private static Vector3[] TrackedPoints(ProceduralRig rig, Func<ProceduralRig, Vector3> tip, bool wholeBody = false, bool leftFinger = false)
        {
            if (leftFinger)
            {
                return new[]
                {
                    rig.ToRootSpace(rig.ArmLeft.End.position),
                    rig.ToRootSpace(rig.ArmRight.End.position),
                    rig.ToRootSpace(tip(rig)),
                    rig.ToRootSpace(MiddleFingerEnd(rig, true)),
                };
            }

            if (!wholeBody)
            {
                return new[]
                {
                    rig.ToRootSpace(rig.ArmLeft.End.position),
                    rig.ToRootSpace(rig.ArmRight.End.position),
                    rig.ToRootSpace(tip(rig)),
                };
            }

            return new[]
            {
                rig.ToRootSpace(rig.ArmLeft.End.position),
                rig.ToRootSpace(rig.ArmRight.End.position),
                rig.ToRootSpace(tip(rig)),
                rig.ToRootSpace(rig.LegLeft.End.position),
                rig.ToRootSpace(rig.LegRight.End.position),
                rig.ToRootSpace(rig.Head.position),
            };
        }

        /// <summary>The right middle finger's last joint (the hand itself when the rig has no fingers).</summary>
        private static Vector3 MiddleFingerEnd(ProceduralRig rig)
        {
            return MiddleFingerEnd(rig, false);
        }

        /// <summary>The right or left middle finger's last joint (the hand itself when the rig has no fingers).</summary>
        private static Vector3 MiddleFingerEnd(ProceduralRig rig, bool left)
        {
            IReadOnlyList<Transform[]> fingers = left ? rig.FingersLeft : rig.FingersRight;
            if (fingers.Count > 1 && fingers[1].Length > 0)
            {
                return fingers[1][fingers[1].Length - 1].position;
            }

            return (left ? rig.ArmLeft : rig.ArmRight).End.position;
        }

        private static List<T> Select<T>(IReadOnlyList<T> items, IReadOnlyList<int> indices)
        {
            List<T> selected = new(indices.Count);
            foreach (int index in indices)
            {
                selected.Add(items[index]);
            }

            return selected;
        }

        /// <summary>The stun baton when the viewer has it (the swings' reference weapon), else the first melee item.</summary>
        /// <summary>The first rifle with a magazine (the M4's reload is the one the clip was measured on).</summary>
        private GameObject PreferredRifle()
        {
            foreach (GameObject item in _heldItems)
            {
                if (item != null && ViewerHeldItem.KindOf(item) == ViewerItemKind.Rifle
                    && item.TryGetComponent(out RangedWeaponItemExtension gun) && gun.Magazine != null)
                {
                    return item;
                }
            }

            return FirstItem(ViewerItemKind.Rifle);
        }

        private GameObject PreferredMeleeItem()
        {
            foreach (GameObject item in _heldItems)
            {
                if (item != null && item.name == "StunBaton")
                {
                    return item;
                }
            }

            return FirstItem(ViewerItemKind.Melee);
        }

        private void SaveActionLibrary()
        {
#if UNITY_EDITOR
            if (_actionLibrary != null)
            {
                UnityEditor.EditorUtility.SetDirty(_actionLibrary);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(_actionLibrary);
            }
#endif
        }

        /// <summary>
        /// Starts the timing check: every swing at natural speed and at both ends of the windup's range, then both throws, then
        /// every interaction that waits for its contact, on both bodies.
        /// </summary>
        public void RunTimingCheck()
        {
            if (_timingCheck != null || _proceduralAnimator == null || _twinAnimator == null)
            {
                return;
            }

            _timingCheck = StartCoroutine(TimingCheck());
        }

        public IReadOnlyList<string> TimingResults => _timingResults;

        /// <summary>
        /// Swings each variant at natural speed, at the fastest windup (the clamp's top rate) and at the slowest the snapshot
        /// can carry, and compares when each body passes the strike frame with when the game's tempo puts it (the windup's
        /// rate within its clamp); then throws each throw and compares each release with the clip's release time; then plays
        /// each interaction with a contact standing in Peaceful and compares each contact with the table's. Passes when the
        /// procedural body lands within one frame; the twin's is shown beside it.
        /// </summary>
        private IEnumerator TimingCheck()
        {
            ViewerProgram program = _program;
            ViewerStance stance = _stance;
            ViewerAimMode aim = _aimMode;
            _timingResults.Clear();
            int failures = 0;
            try
            {
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                Stance = ViewerStance.Melee;
                Restart();
                _timingResults.Add("Settling...");
                yield return new WaitForSeconds(StanceSettleSeconds);
                _timingResults.Clear();

                (string Label, float Windup)[] windups =
                {
                    ("natural", 0f),
                    ("fastest", 0.1f),
                    ("slowest", MeleeSwingAnimation.WindupQuantizedMax * MeleeSwingAnimation.WindupQuantumSeconds),
                };
                for (int variant = 0; variant < MeleeSwingAnimation.Variants.Length; variant++)
                {
                    MeleeSwingAnimation.Swing swing = MeleeSwingAnimation.Variants[variant];
                    foreach ((string label, float windup) in windups)
                    {
                        _largestFrame = 0f;
                        float started = Time.time;
                        Swing(variant, windup);
                        float rate = MeleeSwingAnimation.ComputeWindupRate(variant, _actionWindup);
                        float expected = swing.StrikeSeconds / rate;
                        yield return WaitForMarks(started, expected);
                        failures += RecordTiming($"{swing.StateName}, {label} (x{rate:F2})", "strike", expected) ? 0 : 1;

                        // Let the follow-through finish, so the next swing starts from the stance.
                        yield return new WaitForSeconds((swing.LengthSeconds - swing.StrikeSeconds) + 0.3f);
                    }
                }

                for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
                {
                    ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                    _largestFrame = 0f;
                    float started = Time.time;
                    Throw(variant);
                    yield return WaitForMarks(started, clip.ReleaseSeconds);
                    failures += RecordTiming(clip.StateName, "release", clip.ReleaseSeconds) ? 0 : 1;
                    yield return new WaitForSeconds(ThrowAnimation.PlaySeconds(variant) - clip.ReleaseSeconds + 0.4f);
                }

                Stance = ViewerStance.Peaceful;
                yield return new WaitForSeconds(1f);
                for (int clip = 0; clip < InteractionAnimation.All.Length; clip++)
                {
                    InteractionAnimation.Clip entry = InteractionAnimation.All[clip];
                    if (!entry.WaitsForContact)
                    {
                        continue;
                    }

                    _largestFrame = 0f;
                    float started = Time.time;
                    if (Interact(clip) != clip)
                    {
                        _timingResults.Add($"FAIL {entry.StateName}: did not play");
                        failures++;
                        continue;
                    }

                    yield return WaitForMarks(started, entry.ContactSeconds);
                    failures += RecordTiming(entry.StateName, "contact", entry.ContactSeconds) ? 0 : 1;
                    yield return new WaitForSeconds(entry.PlaySeconds - entry.ContactSeconds + 0.5f);
                }

                Stance = ViewerStance.Rifle;
                _weapon = PreferredRifle();
                _heldDirty = true;
                yield return new WaitForSeconds(1.5f);
                _largestFrame = 0f;
                float reloadStarted = Time.time;
                Reload();
                yield return new WaitForSeconds(RifleReloadClipTiming.ReadySeconds + 0.3f);
                bool reloaded = _proceduralAnimator.ActionStartTime >= reloadStarted - 0.0001f;
                for (int i = 0; i < ReloadMarks.Length; i++)
                {
                    (string markName, float seconds) = ReloadMarks[i];
                    float procedural = reloaded && _proceduralAnimator.TryGetMarkTime(markName, out float passed)
                        ? passed - _proceduralAnimator.ActionStartTime - seconds
                        : float.PositiveInfinity;
                    float twin = TryGetTwinReloadMark(i, out float twinSince) ? twinSince - seconds : float.PositiveInfinity;
                    failures += RecordTiming(ProceduralHumanoidAnimator.ReloadActionName, markName, seconds, procedural, twin) ? 0 : 1;
                }

                _timingResults.Insert(0, failures == 0 ? "Every strike, release, contact and reload mark within one frame of the game's." : $"{failures} marks off by more than a frame.");
            }
            finally
            {
                _program = program;
                _aimMode = aim;
                Stance = stance;
                _timingCheck = null;
            }
        }

        /// <summary>Until both bodies have passed the action's mark (or a second past when it was due).</summary>
        private IEnumerator WaitForMarks(float started, float expected)
        {
            float deadline = Time.time + expected + 1f;
            while (Time.time < deadline && (float.IsNegativeInfinity(_twinMarkCrossed) || !ProceduralPassedMark(started)))
            {
                yield return null;
            }
        }

        /// <summary>The procedural body started an action at or after <paramref name="started"/> and has passed its mark.</summary>
        private bool ProceduralPassedMark(float started)
        {
            return _proceduralAnimator.ActionStartTime >= started - 0.0001f && _proceduralAnimator.ActionMarkTime >= _proceduralAnimator.ActionStartTime;
        }

        /// <summary>Adds one line to the timing results; true when the procedural body landed within a frame.</summary>
        private bool RecordTiming(string label, string mark, float expected)
        {
            float procedural = _proceduralAnimator.ActionMarkTime - _proceduralAnimator.ActionStartTime - expected;
            float twin = _twinMarkCrossed - _twinActionStart - expected;
            return RecordTiming(label, mark, expected, procedural, twin);
        }

        /// <summary>As above, with each body's lateness given (seconds after <paramref name="expected"/>; infinity when it never passed).</summary>
        private bool RecordTiming(string label, string mark, float expected, float procedural, float twin)
        {
            float frame = Mathf.Max(_largestFrame, 1f / 60f);
            // The twin is the reference, not the test: its Animator starts a triggered state a little late.
            bool pass = Mathf.Abs(procedural) <= frame + 0.001f;
            _timingResults.Add($"{(pass ? "ok  " : "FAIL")} {label}: {mark} at {expected * 1000f:F0} ms; "
                + $"procedural {Milliseconds(procedural)} (twin {Milliseconds(twin)}, frame {frame * 1000f:F0} ms)");
            return pass;
        }

        private static string Milliseconds(float seconds)
        {
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? "never" : $"{seconds * 1000f:+0;-0;0} ms";
        }

        private void DrawActions()
        {
            if (_actionLibrary == null)
            {
                GUILayout.Label("No action library on the viewer.", SmallLabel());
            }

            GUILayout.Label("Swings", SmallLabel());
            if (_stance != ViewerStance.Melee)
            {
                GUILayout.Label("Swings play in the Melee stance (with the weapon, or the fists when empty-handed).", SmallLabel());
            }

            GUI.enabled = CanSwing && !CheckingTiming;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Swing (Q)"))
            {
                Swing();
            }

            for (int variant = 0; variant < MeleeSwingAnimation.Variants.Length; variant++)
            {
                if (GUILayout.Button(SwingNames[variant]))
                {
                    Swing(variant);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Windup {CurrentWindup:F2} s", GUILayout.Width(90f));
            float windup = GUILayout.HorizontalSlider(CurrentWindup, 0.1f, MeleeSwingAnimation.WindupQuantizedMax * MeleeSwingAnimation.WindupQuantumSeconds);
            if (Mathf.Abs(windup - CurrentWindup) > 0.001f)
            {
                _windupOverride = windup;
            }

            if (GUILayout.Button("Weapon's", GUILayout.Width(70f)))
            {
                _windupOverride = -1f;
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;

            GUILayout.BeginHorizontal();
            _showDummy = GUILayout.Toggle(_showDummy, "Target dummy (Manual)");
            _strikePull = GUILayout.Toggle(_strikePull, "Strike pull");
            GUILayout.EndHorizontal();
            _dummyZone = (BodyZone)GUILayout.SelectionGrid((int)_dummyZone, ZoneNames, 4);

            GUILayout.Label("Throws", SmallLabel());
            DrawThrows();

            GUILayout.Label("Interactions", SmallLabel());
            DrawInteractions();

            GUILayout.Label("Guns", SmallLabel());
            DrawGuns();

            GUILayout.Label("Hits", SmallLabel());
            DrawHits();

            GUILayout.Label("Floor", SmallLabel());
            DrawFloor();

            string action = _proceduralAnimator.ActionName;
            if (action != null)
            {
                GUILayout.Label($"Playing {action}: {_proceduralAnimator.ActionTime:F2} s (windup x{_proceduralAnimator.ActionWindupRate:F2}), weight {_proceduralAnimator.ActionWeight:F2}", SmallLabel());
            }

            GUI.enabled = !CapturingActions && !CheckingTiming && _actionLibrary != null;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Capture the swings from the twin"))
            {
                CaptureSwingsFromTwin();
            }

            if (GUILayout.Button("Capture the throws from the twin"))
            {
                CaptureThrowsFromTwin();
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Capture the interactions from the twin"))
            {
                CaptureInteractionsFromTwin();
            }

            if (GUILayout.Button("Capture the reload from the twin"))
            {
                CaptureReloadFromTwin();
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button(CheckingTiming ? "Checking the timing..." : "Run the strike, release, contact and reload timing check (about 45 s)"))
            {
                RunTimingCheck();
            }

            GUI.enabled = true;
            string status = CapturingActions && string.IsNullOrEmpty(_captureStatus) ? "Capturing..." : _captureStatus;
            if (!string.IsNullOrEmpty(status))
            {
                GUILayout.Label(status, SmallLabel());
            }

            foreach (string line in _timingResults)
            {
                GUILayout.Label(line, SmallLabel());
            }
        }

        private static readonly string[] SwingNames = { "Horizontal", "Overhead", "Backhand" };

        /// <summary>The actions captured together, each with its own viewer button.</summary>
        private enum ActionGroup
        {
            Swings,
            Throws,
            Interactions,
            Reload,
        }

        /// <summary>One action to capture: its clip (and return segment), length, timing mark and the controller's blend times.</summary>
        private readonly struct CaptureSpec
        {
            public readonly string StateName;
            /// <summary>The captured action's name (the state's, unless one state gives several actions, as the Crawl tree does).</summary>
            public readonly string ActionName;
            /// <summary>The Animator layer the state plays on, or -1 for the part's usual one (Upper Body, or the Base Layer).</summary>
            public readonly int Layer;
            /// <summary>The action's length: the clip's, or the clip's into its return and the return's.</summary>
            public readonly float Length;
            /// <summary>The timing mark's name, or null for none.</summary>
            public readonly string MarkName;
            public readonly float Mark;
            public readonly float BlendIn;
            /// <summary>Action time at which the body starts blending back to its stance.</summary>
            public readonly float BlendOutStart;
            public readonly float BlendOut;
            public readonly ActionBodyPart Part;
            /// <summary>The clip state's own length, seconds.</summary>
            public readonly float ClipLength;
            /// <summary>The return segment's state (a reach that lowers the arm on its own take), or null.</summary>
            public readonly string ReturnStateName;
            public readonly float ReturnLength;
            /// <summary>Action time at which the controller starts its crossfade into the return.</summary>
            public readonly float ReturnStart;
            public readonly float ReturnBlend;
            /// <summary>Timing marks beside the main one (the reload's), each a key.</summary>
            public readonly ActionMark[] ExtraMarks;

            private CaptureSpec(string stateName, float length, string markName, float mark, float blendIn, float blendOutStart, float blendOut,
                ActionBodyPart part, float clipLength, string returnStateName, float returnLength, float returnStart, float returnBlend,
                ActionMark[] extraMarks = null, string actionName = null, int layer = -1)
            {
                ExtraMarks = extraMarks ?? Array.Empty<ActionMark>();
                StateName = stateName;
                ActionName = actionName ?? stateName;
                Layer = layer;
                Length = length;
                MarkName = markName;
                Mark = mark;
                BlendIn = blendIn;
                BlendOutStart = blendOutStart;
                BlendOut = blendOut;
                Part = part;
                ClipLength = clipLength;
                ReturnStateName = returnStateName;
                ReturnLength = returnLength;
                ReturnStart = returnStart;
                ReturnBlend = returnBlend;
            }

            /// <summary>An Upper Body clip on its own, leaving at <paramref name="exitTime"/> (normalized) over <paramref name="blendOut"/>.</summary>
            public static CaptureSpec Plain(string stateName, float length, string markName, float mark, float blendIn, float exitTime, float blendOut,
                ActionMark[] extraMarks = null)
            {
                return new CaptureSpec(stateName, length, markName, mark, blendIn, exitTime * length, blendOut, ActionBodyPart.UpperBody, length, null,
                    0f, 0f, 0f, extraMarks);
            }

            /// <summary>
            /// A Downed clip (a fall, a lying loop, a get-up) on <paramref name="layer"/>, captured as <paramref name="actionName"/> over the
            /// whole body, leaving at <paramref name="blendOutStart"/> seconds over <paramref name="blendOut"/>.
            /// </summary>
            public static CaptureSpec Floor(string actionName, string stateName, float length, ActionBodyPart part, int layer, float blendIn,
                float blendOutStart, float blendOut)
            {
                return new CaptureSpec(stateName, length, null, 0f, blendIn, blendOutStart, blendOut, part, length, null, 0f, 0f, 0f, null, actionName,
                    layer);
            }

            /// <summary>A Base Layer clip over the whole body, leaving at <paramref name="exitTime"/> (normalized) over <paramref name="blendOut"/>.</summary>
            public static CaptureSpec Whole(string stateName, float length, float blendIn, float exitTime, float blendOut)
            {
                return new CaptureSpec(stateName, length, null, 0f, blendIn, exitTime * length, blendOut, ActionBodyPart.WholeBody, length, null, 0f, 0f, 0f);
            }

            /// <summary>
            /// An interaction as the controller plays it. A reach: on the Upper Body, through its return segment if it has one,
            /// blending out as the orchestrator fades the layer in Peaceful (from its play time, over a third of a second). A
            /// floor bend: on the Base Layer, leaving at its exit time. A held loop: one cycle, in and out over the kneel blend.
            /// </summary>
            public static CaptureSpec Interaction(InteractionAnimation.Clip clip)
            {
                float length = clip.LengthSeconds;
                string mark = clip.WaitsForContact ? HumanoidAction.ContactMark : null;
                if (clip.Loop)
                {
                    return new CaptureSpec(clip.StateName, length, null, 0f, InteractionAnimation.KneelBlendSeconds, length,
                        InteractionAnimation.KneelBlendSeconds, ActionBodyPart.Loop, length, null, 0f, 0f, 0f);
                }

                if (clip.FullBody)
                {
                    return new CaptureSpec(clip.StateName, length, mark, clip.ContactSeconds, InteractionAnimation.EntrySeconds,
                        InteractionAnimation.ExitTime * length, InteractionAnimation.ExitSeconds, ActionBodyPart.WholeBody, length, null, 0f, 0f, 0f);
                }

                float returnStart = clip.HasReturn ? length - InteractionAnimation.ReturnBlendSeconds : length;
                float total = clip.HasReturn ? returnStart + clip.ReturnSeconds : length;
                return new CaptureSpec(clip.StateName, total, mark, clip.ContactSeconds, InteractionAnimation.EntrySeconds,
                    Mathf.Min(clip.PlaySeconds, total), InteractionAnimation.LayerFadeOutSeconds, ActionBodyPart.UpperBody, length,
                    clip.HasReturn ? clip.ReturnStateName : null, clip.ReturnSeconds, returnStart, InteractionAnimation.ReturnBlendSeconds);
            }
        }
        private static readonly string[] ZoneNames = { "Head", "Chest", "Left arm", "Right arm", "Left leg", "Right leg", "Groin" };
    }
}
