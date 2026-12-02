using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Hits part of the Actions section: flinches and staggers on both bodies, as the game sends them. A flinch
    /// (<c>HumanoidBodyStateMachine.ApplyFlinch</c>) carries its strength 0 to 3; a stagger (<c>ApplyStagger</c>) sets the
    /// Staggered state for the server's stagger time and sends a strength-3 flinch with it. The twin plays them as
    /// <c>AnimationOrchestrator</c> does: the Flinch trigger (the stance's whole-body hit clip on the Base Layer, and the gut
    /// clip on the Additive layer) with the Additive layer's weight lifted by the strength for a moment, and held while
    /// staggered (<see cref="AdditiveLayerWeight"/>). While staggered neither body runs or uses its hands. The report gives
    /// how far each body's chest and head moved and when.
    /// </summary>
    public sealed class ViewerHits
    {
        // AnimationOrchestrator: the Additive layer, its weight while staggered, and how fast that weight moves.
        internal const int AdditiveLayer = 2;
        private const float StaggerAdditiveWeight = 0.75f;
        private const float AdditiveWeightLerp = 8f;
        // How long the hit report watches the bodies after a hit.
        private const float HitReportSeconds = 1.2f;

        private static readonly string[] StrengthNames = { "Twitch", "Light", "Hard", "Heavy" };
        private static readonly string[] HitFromNames = { "Front", "Left", "Right", "Back" };

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerHits(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private int _flinchSequence;
        private int _flinchStrength = 2;
        private ViewerHitFrom _hitFrom = ViewerHitFrom.Front;
        private float _staggerSeconds = 0.7f;
        private float _staggerUntil = float.NegativeInfinity;
        private AdditiveLayerWeight _twinAdditive;
        private HitWatch _hitProcedural;
        private HitWatch _hitTwin;
        private string _hitReport;
        private byte _sentFlinchStrength;

        /// <summary>The body is staggered (the server's stagger time after a heavy hit): no running, no hands.</summary>
        public bool Staggered => Time.time < _staggerUntil;

        /// <summary>A hit can land: not while capturing.</summary>
        public bool CanHit => _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null && !_viewer.ActionCapture.IsCapturing;

        /// <summary>The next flinch's strength, 0 (a pistol round) to 3 (just short of a stagger).</summary>
        public int FlinchStrength
        {
            get => _flinchStrength;
            set => _flinchStrength = Mathf.Clamp(value, 0, 3);
        }

        public ViewerHitFrom HitFrom
        {
            get => _hitFrom;
            set => _hitFrom = value;
        }

        /// <summary>The server's stagger time for the next stagger, seconds (the game's 0.55 to 0.85, by the hit's damage).</summary>
        public float StaggerSeconds
        {
            get => _staggerSeconds;
            set => _staggerSeconds = Mathf.Clamp(value, 0.1f, 2f);
        }

        /// <summary>How far each body's chest and head moved after the last hit, and when, or null before one.</summary>
        public string HitReport => _hitReport;

        /// <summary>A flinch on both bodies at <paramref name="strength"/> (the chosen one when negative).</summary>
        public void Flinch(int strength = -1)
        {
            if (!CanHit)
            {
                return;
            }

            if (strength >= 0)
            {
                FlinchStrength = strength;
            }

            SendHit(_flinchStrength);
        }

        /// <summary>A stagger on both bodies for <see cref="StaggerSeconds"/>.</summary>
        public void Stagger()
        {
            if (!CanHit)
            {
                return;
            }

            _staggerUntil = Time.time + _staggerSeconds;
            _viewer.Throws.DropUnreleasedThrow();
            SendHit(3);
        }

        private void SendHit(int strength)
        {
            _flinchSequence++;
            _sentFlinchStrength = (byte)strength;
            _hitProcedural = HitWatch.Start(_viewer.Procedural != null ? _viewer.Procedural.transform : null, _viewer.ProceduralAnimator.Rig.Chest, _viewer.ProceduralAnimator.Rig.Head);
            _hitTwin = _viewer.Twin.Body != null && _viewer.Twin.Body.activeSelf
                ? HitWatch.Start(_viewer.Twin.Body.transform, ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Chest), ViewerScene.FindDeep(_viewer.Twin.Body.transform, HumanoidBoneNames.Head))
                : default;
            if (_viewer.Twin.Animator == null || !_viewer.Twin.Body.activeSelf)
            {
                return;
            }

            // As AnimationOrchestrator.ConsumeTrigger: the additive flinch, then the trigger.
            _twinAdditive.Flinch(strength, Time.time);
            _viewer.Twin.Animator.ResetTrigger(Animations.Humanoid.Flinch);
            _viewer.Twin.Animator.SetTrigger(Animations.Humanoid.Flinch);
        }

        /// <summary>Which way the viewer's hit pushes a body facing <paramref name="facing"/>.</summary>
        private Vector3 HitPush(Quaternion facing)
        {
            Vector3 push = _hitFrom switch
            {
                ViewerHitFrom.Left => Vector3.right,
                ViewerHitFrom.Right => Vector3.left,
                ViewerHitFrom.Back => Vector3.forward,
                _ => Vector3.back,
            };
            return facing * push;
        }

        internal void DriveProcedural(ref ProceduralCombatState state)
        {
            state.FlinchSequence = _flinchSequence;
            state.FlinchStrength = _sentFlinchStrength;
            state.Staggered = Staggered;
            state.HasHitDirection = true;
            state.HitDirection = HitPush(_viewer.Procedural != null ? _viewer.Procedural.transform.rotation : Quaternion.identity);
        }

        /// <summary>As <c>AnimationOrchestrator.TickAdditiveWeight</c> on the twin: the Additive layer's weight, held up while staggered.</summary>
        internal void DriveTwin(float dt)
        {
            if (_viewer.Twin.Animator.layerCount <= AdditiveLayer)
            {
                return;
            }

            _twinAdditive.Target = Staggered ? Mathf.Max(_viewer.Injuries.TwinAdditive, StaggerAdditiveWeight) : _viewer.Injuries.TwinAdditive;
            _viewer.Twin.Animator.SetLayerWeight(AdditiveLayer, _twinAdditive.Tick(dt, AdditiveWeightLerp, Time.time));
        }

        /// <summary>After both bodies are posed: watches the chests and heads for the hit report.</summary>
        internal void Track()
        {
            if (!_hitProcedural.Watching && !_hitTwin.Watching)
            {
                return;
            }

            _hitProcedural.Track();
            _hitTwin.Track();
            if (!_hitProcedural.Watching && !_hitTwin.Watching)
            {
                _hitReport = $"After the hit: procedural {_hitProcedural.Describe()}; twin {_hitTwin.Describe()}";
            }
        }

        internal void ResetTwin()
        {
            _twinAdditive = default;
            _staggerUntil = float.NegativeInfinity;
        }

        internal void DrawSection()
        {
            GUI.enabled = CanHit && !_viewer.TimingCheck.IsRunning;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Flinch (J)"))
            {
                Flinch();
            }

            if (GUILayout.Button(Staggered ? "Staggered..." : "Stagger (K)"))
            {
                Stagger();
            }

            GUILayout.EndHorizontal();
            GUI.enabled = true;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Strength", GUILayout.Width(60f));
            _flinchStrength = GUILayout.SelectionGrid(_flinchStrength, StrengthNames, 4);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("From", GUILayout.Width(60f));
            _hitFrom = (ViewerHitFrom)GUILayout.SelectionGrid((int)_hitFrom, HitFromNames, 4);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Stagger {_staggerSeconds:F2} s", GUILayout.Width(90f));
            _staggerSeconds = GUILayout.HorizontalSlider(_staggerSeconds, 0.55f, 0.85f);
            GUILayout.EndHorizontal();
            GUILayout.Label("The game sends no hit direction yet: its hits come from the front.", ViewerGui.SmallLabel());
            if (!string.IsNullOrEmpty(_hitReport))
            {
                GUILayout.Label(_hitReport, ViewerGui.SmallLabel());
            }
        }

        /// <summary>One body's chest and head after a hit: the furthest each moves from where it was (root space), and when.</summary>
        private struct HitWatch
        {
            private Transform _root;
            private Transform _chest;
            private Transform _head;
            private float _start;
            private Vector3 _chestFrom;
            private Vector3 _headFrom;
            private float _chestPeak;
            private float _chestPeakTime;
            private float _headPeak;
            private float _headPeakTime;
            private float _settled;

            public bool Watching { get; private set; }

            public static HitWatch Start(Transform root, Transform chest, Transform head)
            {
                if (root == null || chest == null || head == null)
                {
                    return default;
                }

                return new HitWatch
                {
                    Watching = true,
                    _root = root,
                    _chest = chest,
                    _head = head,
                    _start = Time.time,
                    _chestFrom = Local(root, chest.position),
                    _headFrom = Local(root, head.position),
                };
            }

            public void Track()
            {
                if (!Watching)
                {
                    return;
                }

                float t = Time.time - _start;
                if (_root == null || t > HitReportSeconds)
                {
                    Watching = false;
                    return;
                }

                float chest = Vector3.Distance(Local(_root, _chest.position), _chestFrom);
                float head = Vector3.Distance(Local(_root, _head.position), _headFrom);
                if (chest > _chestPeak)
                {
                    _chestPeak = chest;
                    _chestPeakTime = t;
                }

                if (head > _headPeak)
                {
                    _headPeak = head;
                    _headPeakTime = t;
                }

                if (chest > 0.02f)
                {
                    _settled = t;
                }
            }

            public string Describe()
            {
                return $"chest {_chestPeak * 100f:F1} cm at {_chestPeakTime * 1000f:F0} ms (back within 2 cm by {_settled * 1000f:F0} ms), "
                    + $"head {_headPeak * 100f:F1} cm at {_headPeakTime * 1000f:F0} ms";
            }

            private static Vector3 Local(Transform root, Vector3 point)
            {
                return Quaternion.Inverse(root.rotation) * (point - root.position);
            }
        }
    }

    /// <summary>Where the viewer's hit comes from, relative to the body (the game sends no direction yet: from the front).</summary>
    public enum ViewerHitFrom
    {
        Front,
        Left,
        Right,
        Back,
    }
}
