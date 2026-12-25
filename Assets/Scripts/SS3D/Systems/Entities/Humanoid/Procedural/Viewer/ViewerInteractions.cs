using SS3D.Interactions;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Interactions in the viewer (Phase 3): the eight one-shots and the two held loops played on both bodies the way the
    /// game plays them. As <c>InteractionController.BeginOwnerHandAction</c>, the body turns to the target when it stands
    /// or is in combat, and walking in Peaceful the torso twists instead; as <c>AnimationOrchestrator.PlayInteraction</c>, a
    /// floor bend becomes the standing reach while the body moves, and nothing plays over a swing, a throw, a held loop or
    /// an aimed rifle. A reach target stands in each lane at the chosen height, and the viewer reports how far each hand
    /// is from it at contact.
    /// </summary>
    public sealed class ViewerInteractions
    {
        private static readonly string[] ReachTargetNames = { "Floor", "Table", "Wall", "Overhead" };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerInteractions(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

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

        private bool _showReachTarget = true;

        /// <summary>Until when a reach holds the twin's Upper Body layer up.</summary>
        internal float TwinUpperUntil => _twinInteractUpperUntil;

        /// <summary>Until when a floor bend holds the twin's whole body.</summary>
        internal float TwinFullBodyUntil => _twinInteractFullBodyUntil;

        /// <summary>Forgets the interaction under way, so the next one takes its own target (the Actions mode starting a play).</summary>
        internal void Forget()
        {
            _interactTargetUntil = float.NegativeInfinity;
            _interactFullBodyUntil = float.NegativeInfinity;
        }

        internal void ResetTwin()
        {
            _twinInteractUpperUntil = float.NegativeInfinity;
            _twinInteractFullBodyUntil = float.NegativeInfinity;
        }

        /// <summary>Interactions play unless the viewer is capturing.</summary>
        public bool CanInteract => _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null && !_viewer.ActionCapture.IsCapturing && !_viewer.Hits.Staggered;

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

        /// <summary>The Actions mode's reach target, lane space (what a shove pushes), or null for the height presets.</summary>
        internal Vector3? TargetOverride { get; set; }

        /// <summary>
        /// The clip the game picks for <paramref name="gesture"/> (an interaction's declared gesture, such as
        /// <see cref="InteractionClip.PickUp"/>) at the reach target's height, played on both bodies.
        /// </summary>
        public int InteractAs(InteractionClip gesture)
        {
            Vector3 target = CurrentReachTargetLane();
            return Interact(InteractionAnimation.ChooseClip(gesture, target.y - _viewer.Driver.Position.y));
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
            bool swinging = _viewer.ProceduralAnimator.ActionName != null && _viewer.ProceduralAnimator.ActionKind == ProceduralAction.Swing;
            bool throwing = _viewer.Throws.InProgress;
            if (_kneeling || _workingAtWall || _viewer.Stance == ViewerStance.Rifle || swinging || throwing)
            {
                return InteractionAnimation.None;
            }

            bool moving = _viewer.Driver.TargetMovement.magnitude > InteractionAnimation.MoveExitSpeed;
            int played = InteractionAnimation.ResolvePlayback(clip, moving, true);
            if (!InteractionAnimation.TryGetClip(played, out InteractionAnimation.Clip entry)
                || (!entry.FullBody && Time.time < _interactFullBodyUntil))
            {
                // A reach cannot show over a floor bend; a new bend restarts the bend.
                return InteractionAnimation.None;
            }

            _interactTargetLane = CurrentReachTargetLane();
            _interactTargetUntil = Time.time + entry.PlaySeconds;
            Vector3 heading = _interactTargetLane - _viewer.Driver.Position;
            heading.y = 0f;
            float yaw = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading).eulerAngles.y : _viewer.Driver.Yaw;
            // As InteractionController.BeginOwnerHandAction: standing or in combat the body faces the target until just
            // after contact; walking in Peaceful the torso twists toward it.
            if (heading.sqrMagnitude > 0.0001f && (!_viewer.Driver.HasMovementInput || ViewerScene.ModeOf(_viewer.Stance).IsCombat()))
            {
                _viewer.Driver.HoldFacing(yaw, entry.ContactSeconds + InteractionAnimation.FacingHoldSeconds);
            }

            _viewer.TwinTwist.Yaw = yaw;
            _interactSequence = _viewer.Actions.Begin(ProceduralAction.Interact, (byte)played, 0f);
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
            // The Animator has no state for the drink or the can opening.
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf
                || clip is InteractionAnimation.Drink or InteractionAnimation.OpenCan)
            {
                return;
            }

            if (InteractionAnimation.UsesReachIk(clip))
            {
                if (_viewer.Twin.Reach != null && _viewer.Twin.Reach.ReachFor(clip, _interactTargetLane + ViewerScene.LaneOffset(ViewerScene.TwinLaneX), !_viewer.Loadout.WeaponInLeftHand))
                {
                    _viewer.TwinMarks.TimeReach();
                }

                return;
            }

            _viewer.Twin.SetInt(Animations.Humanoid.InteractClip, clip);
            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.Interact);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.Interact);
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
                _viewer.TwinMarks.TimeAction(Animator.StringToHash(entry.StateName), entry.ContactSeconds / entry.LengthSeconds, entry.FullBody ? 0 : ViewerTwin.UpperBodyLayer);
            }
        }

        internal bool TwinFullBodyInteraction => _kneeling || _workingAtWall || Time.time < _twinInteractFullBodyUntil;

        /// <summary>The held loops on the twin, as <c>AnimationOrchestrator.ApplyUpperBody</c> sets them.</summary>
        internal void DriveTwin()
        {
            _viewer.Twin.SetBool(Animations.Humanoid.InteractKneel, _kneeling);
            _viewer.Twin.SetBool(Animations.Humanoid.InteractWork, _workingAtWall);
        }

        /// <summary>The interaction's part of the procedural state: the target, the held loops, and the reach on or off.</summary>
        internal void DriveProcedural(ref ProceduralCombatState state)
        {
            state.Kneeling = _kneeling;
            state.WorkingAtWall = _workingAtWall;
            ProceduralBodySettings body = _viewer.ProceduralAnimator.BodySettings;
            if (_defaultMaxReach < 0f)
            {
                _defaultMaxReach = body.MaxReach;
            }

            body.MaxReach = _reachIk ? _defaultMaxReach : 0f;
            if (_viewer.Actions.Kind == ProceduralAction.Interact)
            {
                // The target turns the torso even with the reach off, as the game's twist does.
                state.HasActionTarget = true;
                state.ActionTarget = _interactTargetLane + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            }
        }

        /// <summary>Every frame: moving ends a held loop (the game's step stops when the body walks off).</summary>
        internal void Tick()
        {
            if (_viewer.Driver.HasMovementInput)
            {
                _kneeling = false;
                _workingAtWall = false;
            }

            Vector3 target = CurrentReachTargetLane();
            bool show = _showReachTarget && !_viewer.Workbench.Active && (_viewer.Program == ViewerProgram.Manual || Time.time < _interactTargetUntil);
            if (_reachMarkerProcedural != null)
            {
                _reachMarkerProcedural.gameObject.SetActive(show);
                _reachMarkerProcedural.position = target + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            }

            if (_reachMarkerTwin != null)
            {
                _reachMarkerTwin.gameObject.SetActive(show && _viewer.ShowTwin);
                _reachMarkerTwin.position = target + ViewerScene.LaneOffset(ViewerScene.TwinLaneX);
            }
        }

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

            if (TargetOverride.HasValue)
            {
                return TargetOverride.Value;
            }

            Vector3 spot = ReachTargetPreset(_reachTarget) + _reachTargetOffset;
            return _viewer.Driver.Position + (Quaternion.Euler(0f, _viewer.Driver.Yaw, 0f) * spot);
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

        internal void BuildReachMarkers()
        {
            _reachMarkerProcedural = BuildReachMarker("Reach Target (procedural)");
            _reachMarkerTwin = BuildReachMarker("Reach Target (twin)");
        }

        private Transform BuildReachMarker(string markerName)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = markerName;
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(_viewer.transform, false);
            marker.transform.localScale = Vector3.one * 0.06f;
            ViewerScene.SetColor(marker.GetComponent<Renderer>(), new Color(0.25f, 0.8f, 0.4f));
            marker.SetActive(false);
            return marker.transform;
        }

        /// <summary>Starts watching for each body's contact, to note how far its hand is from the target then.</summary>
        private void BeginContactReport(InteractionAnimation.Clip entry)
        {
            _proceduralContactPending = entry.WaitsForContact;
            _twinContactPending = entry.WaitsForContact && _viewer.Twin.Body.activeSelf;
            _twinContactState = Animator.StringToHash(entry.StateName);
            _twinContactLayer = entry.FullBody ? 0 : ViewerTwin.UpperBodyLayer;
            _contactLength = entry.LengthSeconds;
            _contactTime = entry.ContactSeconds;
            _proceduralLastContactTime = float.NaN;
            _twinLastContactTime = float.NaN;
        }

        /// <summary>After both bodies are posed: each hand's distance from the target at its body's contact (between the frames around it).</summary>
        internal void TrackContacts()
        {
            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            bool left = _viewer.Loadout.WeaponInLeftHand;
            if (_proceduralContactPending && _viewer.ProceduralAnimator.ActionSequence == _interactSequence && _viewer.ProceduralAnimator.ActionName != null)
            {
                Transform hold = left ? rig.HoldLeft : rig.HoldRight;
                Vector3 hand = hold != null ? hold.position : (left ? rig.ArmLeft.End : rig.ArmRight.End).position;
                float time = _viewer.ProceduralAnimator.ActionTime;
                if (!float.IsNegativeInfinity(_viewer.ProceduralAnimator.ActionMarkTime))
                {
                    _proceduralContactPending = false;
                    Vector3 atContact = ViewerScene.AtMark(_proceduralLastContactHand, _proceduralLastContactTime, hand, time, _contactTime);
                    ContactMissProcedural = Vector3.Distance(atContact, _interactTargetLane + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX));
                    _contactProcedural = DescribeContact("Procedural", ContactMissProcedural);
                }
                else
                {
                    _proceduralLastContactHand = hand;
                    _proceduralLastContactTime = time;
                }
            }

            if (_twinContactPending && _viewer.Twin.TryGetStateTime(_twinContactLayer, _twinContactState, _contactLength, out float twinTime))
            {
                Transform hold = ViewerScene.FindDeep(_viewer.Twin.Body.transform, left ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
                Vector3 hand = hold != null ? hold.position : _viewer.Twin.Body.transform.position;
                if (twinTime >= _contactTime)
                {
                    _twinContactPending = false;
                    Vector3 atContact = ViewerScene.AtMark(_twinLastContactHand, _twinLastContactTime, hand, twinTime, _contactTime);
                    ContactMissTwin = Vector3.Distance(atContact, _interactTargetLane + ViewerScene.LaneOffset(ViewerScene.TwinLaneX));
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

        internal void DrawSection()
        {
            GUI.enabled = CanInteract && !_viewer.TimingCheck.IsRunning;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pick up (E)"))
            {
                InteractAs(InteractionClip.PickUp);
            }

            if (GUILayout.Button("Put down"))
            {
                InteractAs(InteractionClip.PutDown);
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
                GUILayout.Label(_contactProcedural, ViewerGui.SmallLabel());
            }

            if (!string.IsNullOrEmpty(_contactTwin))
            {
                GUILayout.Label(_contactTwin, ViewerGui.SmallLabel());
            }

            string loop = _viewer.ProceduralAnimator.LoopName;
            if (loop != null)
            {
                GUILayout.Label($"Holding {loop}, weight {_viewer.ProceduralAnimator.LoopWeight:F2}", ViewerGui.SmallLabel());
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
    }

    /// <summary>Where the viewer's reach target sits, by the heights the game's interactions reach to.</summary>
    public enum ViewerReachTarget
    {
        Floor,
        Table,
        Wall,
        Overhead,
    }
}
