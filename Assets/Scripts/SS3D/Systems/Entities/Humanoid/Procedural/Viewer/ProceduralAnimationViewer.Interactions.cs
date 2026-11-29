using System.Collections.Generic;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Where the viewer's reach target sits, by the heights the game's interactions reach to.</summary>
    public enum ViewerReachTarget
    {
        Floor,
        Table,
        Wall,
        Overhead,
    }

    /// <summary>
    /// Interactions in the viewer (Phase 3): the eight one-shots and the two held loops played on both bodies the way the
    /// game plays them. As <c>InteractionController.BeginOwnerHandAction</c>, the body turns to the target when it stands
    /// or is in combat, and walking in Peaceful the torso twists instead; as <c>AnimationOrchestrator.PlayInteraction</c>, a
    /// floor bend becomes the standing reach while the body moves, and nothing plays over a swing, a throw, a held loop or
    /// an aimed rifle. A reach target stands in each lane at the chosen height, and the viewer reports how far each hand
    /// is from it at contact.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        /// <summary><c>AnimationOrchestrator.InteractionLayerFadeOutLerp</c>: the Upper Body layer's fade after a reach or a throw.</summary>
        private const float InteractionLayerFadeOutLerp = 1f / InteractionAnimation.LayerFadeOutSeconds;

        /// <summary><c>AnimationOrchestrator.OwnerLocomotionSmoothing</c>: the owner's blend eases at this rate (1/s) on top of the world ramp.</summary>
        private const float OwnerLocomotionSmoothing = 12f;

        private HumanoidReachIk _twinReach;
        private HumanoidTurnLean _twinTurnLean;
        private Vector2 _easedGait;
        private float _easedSpeed;

        private static readonly int[] TwistStateHashes = BuildTwistStateHashes();

        private ViewerReachTarget _reachTarget = ViewerReachTarget.Table;
        private Vector3 _reachTargetOffset;
        private bool _reachIk = true;
        private float _defaultMaxReach = -1f;
        private bool _kneeling;
        private bool _workingAtWall;
        private Vector3 _interactTargetLane;
        private float _interactTargetUntil = float.NegativeInfinity;
        private float _interactFullBodyUntil = float.NegativeInfinity;
        private int _interactSequence;
        private int _interactClip = InteractionAnimation.None;
        private float _twinInteractUpperUntil = float.NegativeInfinity;
        private float _twinInteractFullBodyUntil = float.NegativeInfinity;
        private Transform _reachMarkerProcedural;
        private Transform _reachMarkerTwin;

        private bool _proceduralContactPending;
        private bool _twinContactPending;
        private int _twinContactState;
        private int _twinContactLayer;
        private float _contactLength;
        private float _contactTime;
        private Vector3 _proceduralLastContactHand;
        private Vector3 _twinLastContactHand;
        private float _proceduralLastContactTime = float.NaN;
        private float _twinLastContactTime = float.NaN;
        private string _contactProcedural;
        private string _contactTwin;

        /// <summary>Interactions play unless the viewer is capturing.</summary>
        public bool CanInteract => _proceduralAnimator != null && _proceduralAnimator.Rig != null && !CapturingActions && !Staggered;

        /// <summary>A floor bend or a held loop holds the whole body: nothing else plays over it.</summary>
        public bool FullBodyInteractionPlaying => _kneeling || _workingAtWall || Time.time < _interactFullBodyUntil;

        /// <summary>The reach target's height.</summary>
        public ViewerReachTarget ReachTarget
        {
            get => _reachTarget;
            set => _reachTarget = value;
        }

        /// <summary>Moves the reach target from its preset: x to the body's right, y up, z ahead, metres.</summary>
        public Vector3 ReachTargetOffset
        {
            get => _reachTargetOffset;
            set => _reachTargetOffset = value;
        }

        /// <summary>The procedural hand is carried onto the target at contact (the game sends no target point yet, Phase 5).</summary>
        public bool ReachIk
        {
            get => _reachIk;
            set => _reachIk = value;
        }

        /// <summary>Down on one knee, working (as a construction floor step or a defuse holds it); moving ends it.</summary>
        public bool Kneeling
        {
            get => _kneeling;
            set
            {
                _kneeling = value && CanInteract;
                _workingAtWall &= !_kneeling;
            }
        }

        /// <summary>Both hands working at a wall (as a construction wall step holds it); moving ends it.</summary>
        public bool WorkingAtWall
        {
            get => _workingAtWall;
            set
            {
                _workingAtWall = value && CanInteract;
                _kneeling &= !_workingAtWall;
            }
        }

        /// <summary>The procedural hand's distance from the target at the last contact, metres (NaN before one).</summary>
        public float ContactMissProcedural { get; private set; } = float.NaN;

        /// <summary>The twin's hand's distance from the target at the last contact, metres (NaN before one).</summary>
        public float ContactMissTwin { get; private set; } = float.NaN;

        /// <summary>
        /// The clip the game picks for <paramref name="genericName"/> (an interaction's generic name, such as "Pickup" or
        /// "Drop") at the reach target's height, played on both bodies.
        /// </summary>
        public int InteractByName(string genericName)
        {
            Vector3 target = CurrentReachTargetLane();
            return Interact(InteractionAnimation.ChooseClip(genericName, target.y - _driver.Position.y));
        }

        /// <summary>
        /// Plays <paramref name="clip"/> on both bodies toward the reach target, as the game does. Returns the clip played
        /// (a floor bend becomes the standing reach while moving), or None when the body is busy.
        /// </summary>
        public int Interact(int clip)
        {
            if (!CanInteract || InteractionAnimation.IsHold(clip))
            {
                return InteractionAnimation.None;
            }

            // As AnimationOrchestrator.PlayInteraction: not over a held loop, an aimed rifle, a swing or a throw.
            bool swinging = _proceduralAnimator.ActionName != null && _proceduralAnimator.ActionKind == ProceduralAction.Swing;
            bool throwing = !float.IsNegativeInfinity(_throwRestoreAt);
            if (_kneeling || _workingAtWall || _stance == ViewerStance.Rifle || swinging || throwing)
            {
                return InteractionAnimation.None;
            }

            bool moving = _driver.TargetMovement.magnitude > InteractionAnimation.MoveExitSpeed;
            int played = InteractionAnimation.ResolvePlayback(clip, moving, true);
            if (!InteractionAnimation.TryGetClip(played, out InteractionAnimation.Clip entry)
                || (!entry.FullBody && Time.time < _interactFullBodyUntil))
            {
                // A reach cannot show over a floor bend; a new bend restarts the bend.
                return InteractionAnimation.None;
            }

            _interactTargetLane = CurrentReachTargetLane();
            _interactTargetUntil = Time.time + entry.PlaySeconds;
            Vector3 heading = _interactTargetLane - _driver.Position;
            heading.y = 0f;
            float yaw = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading).eulerAngles.y : _driver.Yaw;
            // As InteractionController.BeginOwnerHandAction: standing or in combat the body faces the target until just
            // after contact; walking in Peaceful the torso twists toward it.
            if (heading.sqrMagnitude > 0.0001f && (!_driver.HasMovementInput || ModeOf(_stance).IsCombat()))
            {
                _driver.HoldFacing(yaw, entry.ContactSeconds + InteractionAnimation.FacingHoldSeconds);
            }

            _twistYaw = yaw;
            _actionKind = ProceduralAction.Interact;
            _actionVariant = (byte)played;
            _actionWindup = 0f;
            _actionSequence++;
            _interactSequence = _actionSequence;
            _interactClip = played;
            if (entry.FullBody)
            {
                _interactFullBodyUntil = _interactTargetUntil;
            }

            BeginContactReport(entry);
            PlayTwinInteraction(played, entry);
            return played;
        }

        /// <summary>
        /// As <c>InteractionController.PlayInteractionLocally</c>: a pickup or put-down reaches with <see cref="HumanoidReachIk"/> for
        /// the target with the active hand; the rest go to <c>AnimationOrchestrator.PlayInteraction</c> past its checks: the clip,
        /// the trigger, the layer held up or down.
        /// </summary>
        private void PlayTwinInteraction(int clip, InteractionAnimation.Clip entry)
        {
            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            if (InteractionAnimation.UsesReachIk(clip))
            {
                if (_twinReach != null && _twinReach.ReachFor(clip, _interactTargetLane + LaneOffset(TwinLaneX), !_weaponInLeftHand))
                {
                    TimeTwinReach();
                }

                return;
            }

            SetTwinInt(Animations.Humanoid.InteractClip, clip);
            _twinAnimator.ResetTrigger(Animations.Humanoid.Interact);
            _twinAnimator.SetTrigger(Animations.Humanoid.Interact);
            float until = Time.time + entry.PlaySeconds;
            if (entry.FullBody)
            {
                _twinInteractFullBodyUntil = until;
            }
            else
            {
                _twinInteractUpperUntil = until;
            }

            if (entry.WaitsForContact)
            {
                TimeTwinAction(Animator.StringToHash(entry.StateName), entry.ContactSeconds / entry.LengthSeconds, entry.FullBody ? 0 : UpperBodyLayer);
            }
        }

        private bool TwinFullBodyInteraction => _kneeling || _workingAtWall || Time.time < _twinInteractFullBodyUntil;

        /// <summary>
        /// As <c>AnimationOrchestrator.TickUpperBodyWeight</c>: a throw or a reach holds the twin's Upper Body layer up
        /// (Peaceful keeps it at zero), a floor bend or a held loop holds it down, and after a one-shot it fades over the reach
        /// fade (a throw hands back as gently as a reach); otherwise it follows the stance.
        /// </summary>
        private float TwinUpperBodyWeight(bool combat, float dt)
        {
            float now = Time.time;
            bool fullBody = TwinFullBodyInteraction;
            bool oneshotUp = !fullBody && (now < _twinThrowLayerUntil || now < _twinInteractUpperUntil);
            float oneshotEnd = Mathf.Max(_twinThrowLayerUntil, Mathf.Max(_twinInteractUpperUntil, _twinInteractFullBodyUntil));
            const float fadeOut = InteractionLayerFadeOutLerp;
            bool fading = !oneshotUp && !fullBody && now < oneshotEnd + (1f / fadeOut);
            float rate = oneshotUp || fullBody ? ThrowLayerWeightLerp : fading ? fadeOut : UpperBodyWeightLerp;
            float target = fullBody ? 0f : oneshotUp || combat ? 1f : 0f;
            return Mathf.MoveTowards(_twinUpperWeight, target, dt * rate);
        }

        /// <summary>
        /// The game's body motion on the twin (develop's character controller port): <see cref="HumanoidReachIk"/> for pickups and
        /// put-downs, and <see cref="HumanoidTurnLean"/>. <c>OfflineHumanoid</c> turns every behaviour off; both are presentation
        /// only and run after the twin's Animator.
        /// </summary>
        private void SetUpTwinBodyMotion()
        {
            _twinReach = _twin.GetComponent<HumanoidReachIk>();
            if (_twinReach != null)
            {
                _twinReach.enabled = true;
            }

            _twinTurnLean = _twin.GetComponent<HumanoidTurnLean>();
        }

        /// <summary>
        /// The turn lean runs while the body stands, as the game's checks <c>Ragdoll.Presentation</c> (the twin has no
        /// <c>Ragdoll</c>). Turning it on resets its model, as the game's settles it.
        /// </summary>
        private void DriveTwinTurnLean()
        {
            bool standing = CurrentPresentation == ProceduralPresentation.Standing;
            if (_twinTurnLean != null && _twinTurnLean.enabled != standing)
            {
                _twinTurnLean.enabled = standing;
            }
        }

        /// <summary>As <c>AnimationOrchestrator.ApplyLocomotionVelocity</c> on the owner: the blend eases at 12/s on top of the world ramp.</summary>
        private void EaseTwinLocomotion(float dt)
        {
            float lerp = 1f - Mathf.Exp(-dt * OwnerLocomotionSmoothing);
            _easedGait = Vector2.Lerp(_easedGait, _driver.LocalGait, lerp);
            _easedSpeed = Mathf.Lerp(_easedSpeed, _driver.TargetMovement.magnitude, lerp);
        }

        /// <summary>The held loops on the twin, as <c>AnimationOrchestrator.ApplyUpperBody</c> sets them.</summary>
        private void DriveTwinInteractions()
        {
            SetTwinBool(Animations.Humanoid.InteractKneel, _kneeling);
            SetTwinBool(Animations.Humanoid.InteractWork, _workingAtWall);
        }

        /// <summary>The interaction's part of the procedural state: the target, the held loops, and the reach on or off.</summary>
        private void DriveProceduralInteractions(ref ProceduralCombatState state)
        {
            state.Kneeling = _kneeling;
            state.WorkingAtWall = _workingAtWall;
            ProceduralBodySettings body = _proceduralAnimator.BodySettings;
            if (_defaultMaxReach < 0f)
            {
                _defaultMaxReach = body.MaxReach;
            }

            body.MaxReach = _reachIk ? _defaultMaxReach : 0f;
            if (_actionKind == ProceduralAction.Interact)
            {
                // The target turns the torso even with the reach off, as the game's twist does.
                state.HasActionTarget = true;
                state.ActionTarget = _interactTargetLane + LaneOffset(ProceduralLaneX);
            }
        }

        /// <summary>Every frame: moving ends a held loop (the game's step stops when the body walks off).</summary>
        private void TickInteractions()
        {
            if (_driver.HasMovementInput)
            {
                _kneeling = false;
                _workingAtWall = false;
            }

            Vector3 target = CurrentReachTargetLane();
            bool show = _showReachTarget && (_program == ViewerProgram.Manual || Time.time < _interactTargetUntil);
            if (_reachMarkerProcedural != null)
            {
                _reachMarkerProcedural.gameObject.SetActive(show);
                _reachMarkerProcedural.position = target + LaneOffset(ProceduralLaneX);
            }

            if (_reachMarkerTwin != null)
            {
                _reachMarkerTwin.gameObject.SetActive(show && _showTwin);
                _reachMarkerTwin.position = target + LaneOffset(TwinLaneX);
            }
        }

        private bool _showReachTarget = true;

        /// <summary>
        /// The reach target in lane space: fixed where it was while an interaction plays, else the chosen height's spot
        /// ahead of the body (moved by the offset), turning with it.
        /// </summary>
        private Vector3 CurrentReachTargetLane()
        {
            if (Time.time < _interactTargetUntil)
            {
                return _interactTargetLane;
            }

            Vector3 spot = ReachTargetPreset(_reachTarget) + _reachTargetOffset;
            return _driver.Position + (Quaternion.Euler(0f, _driver.Yaw, 0f) * spot);
        }

        /// <summary>
        /// Each height's spot from the feet (x right, y up, z ahead): an item on the floor, on a table, a handle or switch on
        /// a wall, and a high shelf out of the reach's limit. Straight ahead, so the body need not turn (it faces the target).
        /// </summary>
        private static Vector3 ReachTargetPreset(ViewerReachTarget target) => target switch
        {
            ViewerReachTarget.Floor => new Vector3(0f, 0.05f, 0.35f),
            ViewerReachTarget.Wall => new Vector3(0f, 1.15f, 0.5f),
            ViewerReachTarget.Overhead => new Vector3(0f, 1.6f, 0.4f),
            _ => new Vector3(0f, 0.9f, 0.45f),
        };

        private void BuildReachMarkers()
        {
            _reachMarkerProcedural = BuildReachMarker("Reach Target (procedural)");
            _reachMarkerTwin = BuildReachMarker("Reach Target (twin)");
        }

        private Transform BuildReachMarker(string markerName)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = markerName;
            DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = Vector3.one * 0.06f;
            SetColor(marker.GetComponent<Renderer>(), new Color(0.25f, 0.8f, 0.4f));
            marker.SetActive(false);
            return marker.transform;
        }

        /// <summary>Starts watching for each body's contact, to note how far its hand is from the target then.</summary>
        private void BeginContactReport(InteractionAnimation.Clip entry)
        {
            _proceduralContactPending = entry.WaitsForContact;
            _twinContactPending = entry.WaitsForContact && _twin.activeSelf;
            _twinContactState = Animator.StringToHash(entry.StateName);
            _twinContactLayer = entry.FullBody ? 0 : UpperBodyLayer;
            _contactLength = entry.LengthSeconds;
            _contactTime = entry.ContactSeconds;
            _proceduralLastContactTime = float.NaN;
            _twinLastContactTime = float.NaN;
        }

        /// <summary>After both bodies are posed: each hand's distance from the target at its body's contact (between the frames around it).</summary>
        private void TrackContacts()
        {
            ProceduralRig rig = _proceduralAnimator.Rig;
            bool left = _weaponInLeftHand;
            if (_proceduralContactPending && _proceduralAnimator.ActionSequence == _interactSequence && _proceduralAnimator.ActionName != null)
            {
                Transform hold = left ? rig.HoldLeft : rig.HoldRight;
                Vector3 hand = hold != null ? hold.position : (left ? rig.ArmLeft.End : rig.ArmRight.End).position;
                float time = _proceduralAnimator.ActionTime;
                if (!float.IsNegativeInfinity(_proceduralAnimator.ActionMarkTime))
                {
                    _proceduralContactPending = false;
                    Vector3 atContact = AtMark(_proceduralLastContactHand, _proceduralLastContactTime, hand, time, _contactTime);
                    ContactMissProcedural = Vector3.Distance(atContact, _interactTargetLane + LaneOffset(ProceduralLaneX));
                    _contactProcedural = DescribeContact("Procedural", ContactMissProcedural);
                }
                else
                {
                    _proceduralLastContactHand = hand;
                    _proceduralLastContactTime = time;
                }
            }

            if (_twinContactPending && TryGetTwinStateTime(_twinContactLayer, _twinContactState, _contactLength, out float twinTime))
            {
                Transform hold = FindDeep(_twin.transform, left ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
                Vector3 hand = hold != null ? hold.position : _twin.transform.position;
                if (twinTime >= _contactTime)
                {
                    _twinContactPending = false;
                    Vector3 atContact = AtMark(_twinLastContactHand, _twinLastContactTime, hand, twinTime, _contactTime);
                    ContactMissTwin = Vector3.Distance(atContact, _interactTargetLane + LaneOffset(TwinLaneX));
                    _contactTwin = DescribeContact("Twin", ContactMissTwin);
                }
                else
                {
                    _twinLastContactHand = hand;
                    _twinLastContactTime = twinTime;
                }
            }
        }

        private string DescribeContact(string body, float miss)
        {
            string clip = InteractionAnimation.TryGetClip(_interactClip, out InteractionAnimation.Clip entry) ? entry.StateName : "?";
            return $"{body} hand at {clip}'s contact: {miss * 100f:F1} cm from the target";
        }

        /// <summary>A point between the frame before a mark and this one, at the mark's time.</summary>
        private static Vector3 AtMark(Vector3 lastPoint, float lastTime, Vector3 point, float time, float mark)
        {
            if (float.IsNaN(lastTime) || time <= lastTime)
            {
                return point;
            }

            return Vector3.Lerp(lastPoint, point, Mathf.Clamp01((mark - lastTime) / (time - lastTime)));
        }

        /// <summary>The twin's <paramref name="stateHash"/> state's time on <paramref name="layer"/>, seconds, while it plays (or is being entered).</summary>
        private bool TryGetTwinStateTime(int layer, int stateHash, float length, out float time)
        {
            time = 0f;
            if (_twinAnimator == null || !_twin.activeSelf || _twinAnimator.layerCount <= layer)
            {
                return false;
            }

            AnimatorStateInfo state = _twinAnimator.IsInTransition(layer)
                ? _twinAnimator.GetNextAnimatorStateInfo(layer)
                : _twinAnimator.GetCurrentAnimatorStateInfo(layer);
            if (state.shortNameHash != stateHash)
            {
                state = _twinAnimator.GetCurrentAnimatorStateInfo(layer);
            }

            if (state.shortNameHash != stateHash)
            {
                return false;
            }

            time = state.normalizedTime * length;
            return true;
        }

        /// <summary>The Upper Body states the game's throw twist turns the torso in: both throws, and the reaches with their returns.</summary>
        private static int[] BuildTwistStateHashes()
        {
            List<int> hashes = new();
            foreach (ThrowAnimation.Clip clip in ThrowAnimation.Variants)
            {
                hashes.Add(Animator.StringToHash(clip.StateName));
            }

            foreach (InteractionAnimation.Clip clip in InteractionAnimation.All)
            {
                if (!clip.FullBody)
                {
                    hashes.Add(Animator.StringToHash(clip.StateName));
                    if (clip.HasReturn)
                    {
                        hashes.Add(Animator.StringToHash(clip.ReturnStateName));
                    }
                }
            }

            return hashes.ToArray();
        }

        private void DrawInteractions()
        {
            GUI.enabled = CanInteract && !CheckingTiming;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pick up (E)"))
            {
                InteractByName("Pickup");
            }

            if (GUILayout.Button("Put down"))
            {
                InteractByName("Drop");
            }

            if (GUILayout.Button("Door"))
            {
                Interact(InteractionAnimation.DoorReach);
            }

            if (GUILayout.Button("Light switch"))
            {
                Interact(InteractionAnimation.LightSwitch);
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Locker open"))
            {
                Interact(InteractionAnimation.LockerOpen);
            }

            if (GUILayout.Button("Locker close"))
            {
                Interact(InteractionAnimation.LockerClose);
            }

            if (GUILayout.Button("Locker tap"))
            {
                Interact(InteractionAnimation.LockerTap);
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool kneel = GUILayout.Toggle(_kneeling, "Kneel");
            if (kneel != _kneeling)
            {
                Kneeling = kneel;
            }

            bool work = GUILayout.Toggle(_workingAtWall, "Wall work");
            if (work != _workingAtWall)
            {
                WorkingAtWall = work;
            }

            _reachIk = GUILayout.Toggle(_reachIk, "Reach IK");
            _showReachTarget = GUILayout.Toggle(_showReachTarget, "Target");
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            _reachTarget = (ViewerReachTarget)GUILayout.SelectionGrid((int)_reachTarget, ReachTargetNames, 4);
            _reachTargetOffset.x = OffsetSlider("Right", _reachTargetOffset.x);
            _reachTargetOffset.y = OffsetSlider("Up", _reachTargetOffset.y);
            _reachTargetOffset.z = OffsetSlider("Ahead", _reachTargetOffset.z);
            if (!string.IsNullOrEmpty(_contactProcedural))
            {
                GUILayout.Label(_contactProcedural, SmallLabel());
            }

            if (!string.IsNullOrEmpty(_contactTwin))
            {
                GUILayout.Label(_contactTwin, SmallLabel());
            }

            string loop = _proceduralAnimator.LoopName;
            if (loop != null)
            {
                GUILayout.Label($"Holding {loop}, weight {_proceduralAnimator.LoopWeight:F2}", SmallLabel());
            }
        }

        private static float OffsetSlider(string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label} {value * 100f:+0;-0;0} cm", GUILayout.Width(90f));
            value = GUILayout.HorizontalSlider(value, -0.4f, 0.4f);
            if (GUILayout.Button("0", GUILayout.Width(24f)))
            {
                value = 0f;
            }

            GUILayout.EndHorizontal();
            return value;
        }

        private static readonly string[] ReachTargetNames = { "Floor", "Table", "Wall", "Overhead" };
    }
}
