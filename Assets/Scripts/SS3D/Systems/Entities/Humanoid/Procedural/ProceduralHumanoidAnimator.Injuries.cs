using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Injured movement (Phase 4, decisions 26, 27, 34–36). While the body limps (<see cref="ProceduralBodyState.LimpSide"/>)
    /// the Injured stance captured from the twin replaces the base stance: its idle by severity (the stumble idle as
    /// <see cref="ProceduralBodyState.InjuredLeg"/> passes 0.55–0.7) and its walking and running poses. In a combat stance
    /// the combat stance keeps the spine, chest, shoulders and arms, as the game's Upper Body layer does over its Injured
    /// Locomotion. The twin's injured clips limp on the right leg; a left limp takes them mirrored. On top, the gait limps
    /// on the hurt leg, by the twin's measured limp at a full one: the bad foot drags low and lands short, it bears weight on
    /// its toes, the hips see-saw up over it and down over the good leg, and the chest leans over it. The hurting overlay
    /// (the game's Additive layer) lays the hurting idle's offsets over the upper body by the worse arm, and an injured wave
    /// plays as a whole-body one-shot.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>The injured wave's Animator state: the action captured from it.</summary>
        public const string WaveActionName = "Injured Wave";

        /// <summary>The hurting overlay's name in the action library (captured from the Additive layer's "Empty Additive" state).</summary>
        public const string HurtingOverlayName = "Injured Hurting Overlay";

        // The game's injured idle 1D tree: the injured idle up to 0.55 of InjuredLeg, the stumble idle from 0.7.
        private const float StumbleFrom = 0.55f;
        private const float StumbleFull = 0.7f;

        private ProceduralBodyState _bodyState;
        private float _injuredBlend;
        private float _limp;
        private Quaternion[] _upperBodyKeep;
        private int _waveSequence;
        private bool _waveSequenceSeen;
        private ActionCurve _overlayCurve;
        private Transform[] _overlayBones;
        private Quaternion[] _overlayScratch;
        private HumanoidAction _overlaySource;
        private float _overlayTime;
        private float _overlayWeight;
        private float _injuredHipsShift;

        /// <summary>The limp, the injuries and the wave. Set it every frame (the viewer) or whenever the game's snapshot changes.</summary>
        public ProceduralBodyState BodyState
        {
            get => _bodyState;
            set => _bodyState = value;
        }

        /// <summary>How much the body limps now, 0 to 1 (eased toward <see cref="LimpAmount"/>).</summary>
        public float Limp => _limp;

        /// <summary>How far the Injured stance holds the base now, 0 to 1.</summary>
        public float InjuredBlend => _injuredBlend;

        /// <summary>The hurting overlay's weight now.</summary>
        public float HurtingOverlayWeight => _overlayWeight;

        /// <summary>How much a body limps, 0 to 1: none at the game's limp line, a full limp at a disabled leg (decision 35).</summary>
        public static float LimpAmount(LimpSide side, float injuredLeg, ProceduralBodySettings body)
        {
            return side == LimpSide.None ? 0f : Mathf.InverseLerp(body.LimpFrom, body.LimpFull, injuredLeg);
        }

        /// <summary>
        /// The hurting overlay's target weight, as <c>AnimationOrchestrator.ApplyInjuries</c> weights its Additive layer: a quarter
        /// of the worse arm's injury when a leg is past 0.65 and worse, else 0.15 to 0.55 by the worse arm, else none.
        /// </summary>
        public static float HurtingOverlayTarget(float injuredLeg, float injuredArm)
        {
            if (injuredLeg >= 0.65f && injuredLeg >= injuredArm)
            {
                return injuredArm * 0.25f;
            }

            return injuredArm > 0.01f ? Mathf.Lerp(0.15f, 0.55f, injuredArm) : 0f;
        }

        private bool Standing => _bodyState.Presentation == ProceduralPresentation.Standing;

        /// <summary>-1 for a left limp, +1 for a right one, 0 without one.</summary>
        private float LimpSign => _bodyState.LimpSide == LimpSide.Left ? -1f : _bodyState.LimpSide == LimpSide.Right ? 1f : 0f;

        /// <summary>After the stance: eases the Injured stance and the limp in or out, and moves the stance's measure toward the Injured stance's.</summary>
        private void UpdateInjuries(float dt)
        {
            bool limping = _bodyState.LimpSide != LimpSide.None && Standing;
            HumanoidKeyPose injured = limping ? InjuredPose(_body.InjuredPose) : null;
            _injuredBlend = Mathf.MoveTowards(_injuredBlend, injured != null ? 1f : 0f, dt / Mathf.Max(0.01f, _body.InjuredBlendSeconds));
            _limp = Mathf.MoveTowards(_limp, limping ? LimpAmount(_bodyState.LimpSide, _bodyState.InjuredLeg, _body) : 0f, dt * _body.LimpBlendRate);
            if (_injuredBlend <= 0.001f || injured == null)
            {
                return;
            }

            StanceMeasure injuredMeasure = MeasurePose(injured);
            HumanoidKeyPose stumble = InjuredPose(_body.InjuredStumblePose);
            float stumbleShare = Mathf.InverseLerp(StumbleFrom, StumbleFull, _bodyState.InjuredLeg);
            if (stumble != null && stumbleShare > 0f)
            {
                injuredMeasure = StanceMeasure.Lerp(injuredMeasure, MeasurePose(stumble), stumbleShare);
            }

            // In a combat stance the arms and shoulders stay the combat stance's; the legs, hips and head go injured. The feet
            // stand where the Injured stance puts them, but keep the base stance's shape: the averaged injured idles hold the
            // feet off the floor at times (on the toes), which would hold every planted ankle up.
            StanceMeasure blended = StanceMeasure.Lerp(_measure, injuredMeasure, _injuredBlend);
            blended.Left = PlacedLike(_measure.Left, blended.Left);
            blended.Right = PlacedLike(_measure.Right, blended.Right);
            float keepUpper = _combatBlend;
            blended.ShoulderYaw = Mathf.LerpAngle(blended.ShoulderYaw, _measure.ShoulderYaw, keepUpper);
            blended.ArmHangLeft = Mathf.LerpAngle(blended.ArmHangLeft, _measure.ArmHangLeft, keepUpper);
            blended.ArmHangRight = Mathf.LerpAngle(blended.ArmHangRight, _measure.ArmHangRight, keepUpper);
            _measure = blended;
            _gaitGenerator.SetIdleStance(_measure.Left.AnkleRoot, _measure.Right.AnkleRoot);
        }

        /// <summary>A foot of <paramref name="shape"/>'s shape standing where <paramref name="placed"/> stands.</summary>
        private static FootGeometry PlacedLike(FootGeometry shape, FootGeometry placed)
        {
            shape.AnkleRoot = new Vector3(placed.AnkleRoot.x, shape.AnkleRoot.y, placed.AnkleRoot.z);
            return shape;
        }

        /// <summary>An Injured stance pose, mirrored for a left limp (the twin's clips limp on the right leg); null when not captured.</summary>
        private HumanoidKeyPose InjuredPose(string poseName)
        {
            if (string.IsNullOrEmpty(poseName) || _poseLibrary == null || !_poseLibrary.TryGet(poseName, out HumanoidKeyPose pose))
            {
                return null;
            }

            return _bodyState.LimpSide == LimpSide.Left ? MirroredPose(pose) : pose;
        }

        /// <summary>
        /// Within the stance pose: carries the mix toward the Injured stance (its idle by severity, its walking and running
        /// poses by direction), then gives a combat stance back its upper body.
        /// </summary>
        private void MixInjuredStance()
        {
            HumanoidKeyPose injured = _injuredBlend > 0.001f ? InjuredPose(_body.InjuredPose) : null;
            if (injured == null)
            {
                _injuredHipsShift = 0f;
                return;
            }

            float keepUpper = _combatBlend;
            if (keepUpper > 0.001f)
            {
                EnsureBones();
                if (_upperBodyKeep == null || _upperBodyKeep.Length != _upperBodyBones.Length)
                {
                    _upperBodyKeep = new Quaternion[_upperBodyBones.Length];
                }

                for (int b = 0; b < _upperBodyBones.Length; b++)
                {
                    _upperBodyKeep[b] = _upperBodyBones[b].localRotation;
                }
            }

            for (int i = 0; i < _mixWeights.Count; i++)
            {
                _mixWeights[i] *= 1f - _injuredBlend;
            }

            int first = _mixPoses.Count;
            AddStanceToMix(injured, _injuredBlend);
            int afterWalking = _mixPoses.Count;

            // The twin's injured walking clips carry their feet about 10 cm behind the root, where the gait centres its steps on
            // it: the hips come forward by that much, so they keep the clip's place over the feet (otherwise the leading foot is
            // out of reach and the hips sink to reach it).
            _injuredHipsShift = 0f;
            for (int i = first + 1; i < afterWalking; i++)
            {
                StanceMeasure walking = MeasurePose(_mixPoses[i]);
                _injuredHipsShift -= _mixWeights[i] * (walking.Left.AnkleRoot.z + walking.Right.AnkleRoot.z) * 0.5f;
            }

            HumanoidKeyPose stumble = InjuredPose(_body.InjuredStumblePose);
            float stumbleShare = Mathf.InverseLerp(StumbleFrom, StumbleFull, _bodyState.InjuredLeg);
            if (stumble != null && stumbleShare > 0f && afterWalking > first && _mixPoses[first] == injured)
            {
                // The standing share goes to the stumble idle by severity; the walking poses stay the Injured stance's.
                float standing = _mixWeights[first];
                _mixWeights[first] = standing * (1f - stumbleShare);
                _mixPoses.Add(stumble);
                _mixWeights.Add(standing * stumbleShare);
            }

            _rig.ApplyPoseMix(_mixPoses, _mixWeights, out _poseHipsPosition, out _poseHipsRotation);
            if (keepUpper > 0.001f)
            {
                for (int b = 0; b < _upperBodyBones.Length; b++)
                {
                    _upperBodyBones[b].localRotation = Quaternion.Slerp(_upperBodyBones[b].localRotation, _upperBodyKeep[b], keepUpper);
                }
            }
        }

        /// <summary>The bad foot tips onto its toes while the body walks: its planted pitch, degrees (negative lifts the heel).</summary>
        private float LimpFootPitch(FootState foot)
        {
            return IsLimpingFoot(foot) && !foot.IsSwinging ? -_limp * _moveBlend * _body.LimpHeelLift : 0f;
        }

        /// <summary>
        /// The bad leg bears no weight while the body passes over it, as the twin's injured walk holds it: the planted foot stays
        /// where it is but rises off the floor on a smooth bump over its stance (the good leg carries the body; the bad one is
        /// then dragged forward low). Metres.
        /// </summary>
        private float LimpHover(FootState foot)
        {
            if (!IsLimpingFoot(foot) || foot.IsSwinging)
            {
                return 0f;
            }

            float stance = _gaitGenerator.DutyFactor / Mathf.Max(0.05f, _gaitGenerator.StrideFrequency);
            float t = Mathf.Clamp01(foot.PlantedTime / Mathf.Max(0.05f, stance));
            return _limp * _moveBlend * _body.LimpHover * Mathf.Sin(t * Mathf.PI);
        }

        /// <summary>The hips' see-saw: up while the good foot swings (the body on its bad leg's toes), down while the bad one does.</summary>
        private float LimpHipsLift()
        {
            if (_limp <= 0f)
            {
                return 0f;
            }

            FootState bad = LimpSign < 0f ? _gaitGenerator.Left : _gaitGenerator.Right;
            FootState good = LimpSign < 0f ? _gaitGenerator.Right : _gaitGenerator.Left;
            return _limp * _moveBlend * _body.LimpHipsSeeSaw * (SwingArc(good) - SwingArc(bad));
        }

        /// <summary>
        /// The chest rocks over whichever leg bears the body, as the twin's does (about 1 cm each way about its lean over the bad
        /// side, which the captured stance holds): degrees about the body's forward, positive toward the bad leg.
        /// </summary>
        private float LimpLean()
        {
            if (_limp <= 0f)
            {
                return 0f;
            }

            FootState bad = LimpSign < 0f ? _gaitGenerator.Left : _gaitGenerator.Right;
            FootState good = LimpSign < 0f ? _gaitGenerator.Right : _gaitGenerator.Left;
            return -LimpSign * _limp * _moveBlend * _body.LimpLean * (SwingArc(good) - SwingArc(bad));
        }

        private bool IsLimpingFoot(FootState foot) => _limp > 0f && LimpSign != 0f && Mathf.Sign(LimpSign) == foot.Side;

        /// <summary>Starts the injured wave when the state asks for it (a new sequence) and the body limps on its feet.</summary>
        private void UpdateWave()
        {
            if (!_waveSequenceSeen)
            {
                _waveSequence = _bodyState.WaveSequence;
                _waveSequenceSeen = true;
                return;
            }

            if (_bodyState.WaveSequence == _waveSequence)
            {
                return;
            }

            _waveSequence = _bodyState.WaveSequence;
            // The controller's wave needs a limp; a staggered or downed body does not wave.
            if (_bodyState.LimpSide == LimpSide.None || !Standing || _combat.Staggered || _actionLibrary == null
                || !_actionLibrary.TryGet(WaveActionName, out HumanoidAction wave))
            {
                return;
            }

            BeginAction(wave, _bodyState.LimpSide == LimpSide.Left, ProceduralAction.Wave);
        }

        /// <summary>After the action: lays the hurting idle's offsets over the upper body, by the game's weight.</summary>
        private void ApplyHurtingOverlay(float dt)
        {
            float target = Standing ? HurtingOverlayTarget(_bodyState.InjuredLeg, _bodyState.InjuredArm) : 0f;
            _overlayWeight = Mathf.MoveTowards(_overlayWeight, target, dt * _body.HurtingOverlayRate);
            if (_overlayWeight <= 0.001f || !EnsureOverlay())
            {
                return;
            }

            _overlayTime = Mathf.Repeat(_overlayTime + dt, Mathf.Max(0.001f, _overlaySource.Length));
            _overlayCurve.Evaluate(_overlayTime, _overlayScratch, out _, out _);
            for (int c = 0; c < _overlayBones.Length; c++)
            {
                Transform bone = _overlayBones[c];
                if (bone != null)
                {
                    bone.localRotation *= Quaternion.Slerp(Quaternion.identity, _overlayScratch[c], _overlayWeight);
                }
            }
        }

        /// <summary>The hurting overlay's curve and bones, made once from the action library (false when it has none).</summary>
        private bool EnsureOverlay()
        {
            if (_actionLibrary == null || !_actionLibrary.TryGet(HurtingOverlayName, out HumanoidAction overlay) || overlay.Keys.Count < 2)
            {
                _overlaySource = null;
                return false;
            }

            if (overlay == _overlaySource)
            {
                return true;
            }

            _overlaySource = overlay;
            _overlayCurve = new ActionCurve(overlay.KeyTimes(), overlay.KeyPoses, true);
            _overlayScratch = new Quaternion[_overlayCurve.BoneCount];
            _overlayBones = new Transform[_overlayCurve.BoneCount];
            for (int c = 0; c < _overlayBones.Length; c++)
            {
                _overlayBones[c] = _rig.FindBone(_overlayCurve.BoneNames[c]);
            }

            return true;
        }
    }
}
