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
    /// dummy with the seven hit zones in each lane, the swings' capture from the twin and a timing check of every strike.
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

        [Tooltip("Actions the procedural body plays (the swings), captured from the twin in the Actions section.")]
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
        private int _twinTimedSwing;
        private float _twinTimedStrike;
        private float _twinSwingStart = float.NegativeInfinity;
        private float _twinSwingStrikeCrossed = float.NegativeInfinity;
        private float _largestFrame;

        private Coroutine _swingCapture;
        private string _swingCaptureStatus;
        private Coroutine _timingCheck;
        private readonly List<string> _timingResults = new();

        public HumanoidActionLibrary ActionLibrary => _actionLibrary;

        /// <summary>Swings play in the Melee stance, with the held weapon or the fists.</summary>
        public bool CanSwing => _stance == ViewerStance.Melee && _proceduralAnimator != null && !CapturingSwings;

        public bool CapturingSwings => _swingCapture != null;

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

            _twinTimedSwing = Animator.StringToHash(swing.StateName);
            _twinTimedStrike = swing.StrikeSeconds / swing.LengthSeconds;
            _twinSwingStart = Time.time - Time.deltaTime;
            _twinSwingStrikeCrossed = float.NegativeInfinity;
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

        /// <summary>After the Animator has run: notes when the twin's swing passes its strike frame.</summary>
        private void TrackTwinSwing()
        {
            _largestFrame = Mathf.Max(_largestFrame, Time.deltaTime);
            if (_twinTimedSwing == 0 || _twinAnimator == null || _twinAnimator.layerCount <= UpperBodyLayer)
            {
                return;
            }

            AnimatorStateInfo state = _twinAnimator.IsInTransition(UpperBodyLayer)
                ? _twinAnimator.GetNextAnimatorStateInfo(UpperBodyLayer)
                : _twinAnimator.GetCurrentAnimatorStateInfo(UpperBodyLayer);
            if (state.shortNameHash != _twinTimedSwing)
            {
                state = _twinAnimator.GetCurrentAnimatorStateInfo(UpperBodyLayer);
            }

            if (state.shortNameHash == _twinTimedSwing && state.normalizedTime >= _twinTimedStrike)
            {
                _twinSwingStrikeCrossed = Time.time;
                _twinTimedSwing = 0;
            }
        }

        private void DriveProceduralAction(ref ProceduralCombatState state)
        {
            state.Action = _actionKind;
            state.ActionVariant = _actionVariant;
            state.ActionSequence = _actionSequence;
            state.ActionWindup = _actionWindup;
            state.HasActionTarget = _strikePull && DummyVisible;
            state.ActionTarget = ZonePoint(_zonesProcedural);
            state.StrikePoint = _proceduralStrikePoint;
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
            if (_swingCapture != null || _actionLibrary == null || _twin == null || _proceduralAnimator == null || _proceduralAnimator.Rig == null)
            {
                return;
            }

            _swingCapture = StartCoroutine(CaptureSwings());
        }

        /// <summary>
        /// Holds the baton in Melee, then samples each swing clip on the twin 60 times a second (its Upper Body layer set
        /// to each moment in turn, so every sample is the clip itself, not a blend), picks the keys that keep both hands and
        /// the baton's far end within <see cref="ActionKeyTolerance"/> of the clip along the curve the body plays, and saves them.
        /// </summary>
        private IEnumerator CaptureSwings()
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
                _program = ViewerProgram.Manual;
                _aimMode = ViewerAimMode.Off;
                _weaponInLeftHand = false;
                _emptyHanded = false;
                Stance = ViewerStance.Melee;
                _weapon = PreferredMeleeItem();
                _heldDirty = true;
                Restart();
                ResetTwin();
                _swingCaptureStatus = "The twin settles into the melee stance...";
                yield return new WaitForSeconds(StanceSettleSeconds);

                Transform hips = FindDeep(_twin.transform, HumanoidBoneNames.Hips);
                Transform hand = FindDeep(_twin.transform, HumanoidBoneNames.HandRight);
                if (Weapon == null || hips == null || hand == null || _twinStrikePoint == null)
                {
                    _swingCaptureStatus = "No melee weapon on the viewer to capture the swings with.";
                    yield break;
                }

                Vector3 tipInHand = hand.InverseTransformPoint(_twinStrikePoint.position);
                for (int variant = 0; variant < MeleeSwingAnimation.Variants.Length; variant++)
                {
                    MeleeSwingAnimation.Swing swing = MeleeSwingAnimation.Variants[variant];
                    _swingCaptureStatus = $"Capturing {swing.StateName}...";
                    HumanoidAction action = CaptureSwing(swing, hips, tipInHand, out int keys, out float worst);
                    _actionLibrary.SetAction(action);
                    captured.Add($"{swing.StateName} {keys} keys (worst {worst * 100f:F1} cm)");
                    yield return null;
                }

                ResetTwin();
                SaveActionLibrary();
                _proceduralAnimator.RefreshActions();
                _swingCaptureStatus = $"Captured and saved: {string.Join("; ", captured)}.";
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
                _swingCapture = null;
            }
        }

        private HumanoidAction CaptureSwing(MeleeSwingAnimation.Swing swing, Transform hips, Vector3 tipInHand, out int keyCount, out float worst)
        {
            float length = swing.LengthSeconds;
            float strike = swing.StrikeSeconds;
            List<float> times = new();
            for (int i = 0; i / ActionSampleRate < length; i++)
            {
                float t = i / ActionSampleRate;
                if (Mathf.Abs(t - strike) > 0.5f / ActionSampleRate)
                {
                    times.Add(t);
                }
            }

            times.Add(strike);
            times.Add(length);
            times.Sort();
            int strikeIndex = times.IndexOf(strike);

            // Each moment of the clip on the twin's Upper Body layer, over its standing legs.
            int state = Animator.StringToHash(swing.StateName);
            List<HumanoidKeyPose> samples = new();
            foreach (float t in times)
            {
                _twinAnimator.Play(state, UpperBodyLayer, Mathf.Min(t / length, 0.9999f));
                _twinAnimator.Update(0f);
                samples.Add(HumanoidKeyPose.Capture(swing.StateName, _twin.transform, hips));
            }

            // Where the samples put both hands and the weapon's far end, posed on the procedural rig (the same skeleton).
            ProceduralRig rig = _proceduralAnimator.Rig;
            Vector3[][] reference = new Vector3[samples.Count][];
            for (int i = 0; i < samples.Count; i++)
            {
                rig.ApplyPose(samples[i]);
                reference[i] = TrackedPoints(rig, tipInHand);
            }

            int[] map = rig.BoneMap(samples[0].BoneNames);
            Quaternion[] scratch = new Quaternion[samples[0].BoneCount];
            List<int> keys = ActionKeyPicker.Pick(samples.Count, new[] { strikeIndex }, ActionKeyTolerance, keyIndices =>
            {
                ActionCurve curve = new(Select(times, keyIndices), Select(samples, keyIndices));
                float[] misses = new float[samples.Count];
                for (int i = 0; i < samples.Count; i++)
                {
                    curve.Evaluate(times[i], scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                    rig.ApplyRotations(map, scratch, hipsPosition, hipsRotation);
                    Vector3[] points = TrackedPoints(rig, tipInHand);
                    for (int p = 0; p < points.Length; p++)
                    {
                        misses[i] = Mathf.Max(misses[i], Vector3.Distance(points[p], reference[i][p]));
                    }
                }

                return misses;
            }, out worst);

            keyCount = keys.Count;
            return HumanoidAction.FromPoses(swing.StateName, length, ActionBodyPart.UpperBody, SwingBlendInSeconds, SwingExitTime * length,
                SwingBlendOutSeconds, new[] { new ActionMark(HumanoidAction.StrikeMark, strike) }, Select(times, keys), Select(samples, keys));
        }

        /// <summary>Both hands and the weapon's far end (held in the right hand) in the rig's root space.</summary>
        private static Vector3[] TrackedPoints(ProceduralRig rig, Vector3 tipInHand)
        {
            return new[]
            {
                rig.ToRootSpace(rig.ArmLeft.End.position),
                rig.ToRootSpace(rig.ArmRight.End.position),
                rig.ToRootSpace(rig.ArmRight.End.TransformPoint(tipInHand)),
            };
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

        /// <summary>Starts the timing check: every swing at natural speed and at both ends of the windup's range, on both bodies.</summary>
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
        /// rate within its clamp). Passes when the procedural body lands within one frame; the twin's is shown beside it.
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
                        Swing(variant, windup);
                        float rate = MeleeSwingAnimation.ComputeWindupRate(variant, _actionWindup);
                        float expected = swing.StrikeSeconds / rate;
                        float deadline = Time.time + expected + 1f;
                        while (Time.time < deadline && (float.IsNegativeInfinity(_twinSwingStrikeCrossed) || float.IsNegativeInfinity(_proceduralAnimator.ActionStrikeTime)))
                        {
                            yield return null;
                        }

                        float procedural = _proceduralAnimator.ActionStrikeTime - _proceduralAnimator.ActionStartTime - expected;
                        float twin = _twinSwingStrikeCrossed - _twinSwingStart - expected;
                        float frame = Mathf.Max(_largestFrame, 1f / 60f);
                        // The twin is the reference, not the test: its Animator starts a triggered state a little late.
                        bool pass = Mathf.Abs(procedural) <= frame + 0.001f;
                        failures += pass ? 0 : 1;
                        _timingResults.Add($"{(pass ? "ok  " : "FAIL")} {swing.StateName}, {label} (x{rate:F2}): strike at {expected * 1000f:F0} ms; "
                            + $"procedural {Milliseconds(procedural)} (twin {Milliseconds(twin)}, frame {frame * 1000f:F0} ms)");

                        // Let the follow-through finish, so the next swing starts from the stance.
                        yield return new WaitForSeconds((swing.LengthSeconds - swing.StrikeSeconds) + 0.3f);
                    }
                }

                _timingResults.Insert(0, failures == 0 ? "Every strike within one frame of the hit." : $"{failures} strikes off by more than a frame.");
            }
            finally
            {
                _program = program;
                _aimMode = aim;
                Stance = stance;
                _timingCheck = null;
            }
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

            string action = _proceduralAnimator.ActionName;
            if (action != null)
            {
                GUILayout.Label($"Playing {action}: {_proceduralAnimator.ActionTime:F2} s (windup x{_proceduralAnimator.ActionWindupRate:F2}), weight {_proceduralAnimator.ActionWeight:F2}", SmallLabel());
            }

            GUI.enabled = !CapturingSwings && !CheckingTiming && _actionLibrary != null;
            if (GUILayout.Button(CapturingSwings ? "Capturing the swings..." : "Capture the swings from the twin"))
            {
                CaptureSwingsFromTwin();
            }

            if (GUILayout.Button(CheckingTiming ? "Checking the strike timing..." : "Run the strike timing check (about 15 s)"))
            {
                RunTimingCheck();
            }

            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_swingCaptureStatus))
            {
                GUILayout.Label(_swingCaptureStatus, SmallLabel());
            }

            foreach (string line in _timingResults)
            {
                GUILayout.Label(line, SmallLabel());
            }
        }

        private static readonly string[] SwingNames = { "Horizontal", "Overhead", "Backhand" };
        private static readonly string[] ZoneNames = { "Head", "Chest", "Left arm", "Right arm", "Left leg", "Right leg", "Groin" };
    }
}
