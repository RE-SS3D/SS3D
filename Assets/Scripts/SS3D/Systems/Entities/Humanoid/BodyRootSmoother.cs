using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Draws the owner's root eased between its last two movement steps, since the step runs once per tick (body network
    /// state Phase 4, P4.1). Each tick it first puts the root back where the last step left it, so the step and its
    /// <see cref="CharacterController"/> start from the stepped pose, never the drawn one. The draw lags the step by up to one
    /// tick.
    /// <para>
    /// Another mover (a drag, wind, the Downed fall, a get-up, a teleport) writes the root between ticks. A position this
    /// smoother didn't draw stops the easing until the next step, which starts from wherever the other mover left the root;
    /// a facing written alone (a held facing, a drag's turn) is taken as the step's and the position eases on.
    /// </para>
    /// </summary>
    public sealed class BodyRootSmoother
    {
        private Vector3 _fromPosition;
        private Quaternion _fromRotation = Quaternion.identity;
        private Vector3 _toPosition;
        private Quaternion _toRotation = Quaternion.identity;
        private Vector3 _drawnPosition;
        private Quaternion _drawnRotation = Quaternion.identity;

        /// <summary>A shorter jump isn't one (metres): the fade under way goes on.</summary>
        private const float AbsorbMetres = 0.001f;

        /// <summary>How long a jump taken over (<see cref="Absorb"/>) takes to fade (seconds).</summary>
        private const float AbsorbSeconds = 0.5f;

        /// <summary>What there was to fade of the jumps taken over, how fast that was changing (metres a second), and since when.</summary>
        private Vector3 _absorbed;
        private Vector3 _absorbedSpeed;
        private float _absorbedFor;
        private bool _restarted;

        /// <summary>The last tick stepped, so frames draw between its start and end.</summary>
        private bool _easing;

        /// <summary>The root shows a drawn pose rather than the step's.</summary>
        private bool _drew;

        /// <summary>Whether frames draw the root eased; false until a step ends, and after another mover moved it.</summary>
        public bool IsEasing => _easing;

        /// <summary>Before the step: the root goes back to the stepped pose, keeping what another mover wrote since.</summary>
        public void BeginStep(Transform root)
        {
            Vector3 position = root.position;
            Quaternion rotation = root.rotation;
            if (_drew)
            {
                if (position == _drawnPosition)
                {
                    position = _toPosition;
                }

                if (rotation == _drawnRotation)
                {
                    rotation = _toRotation;
                }

                root.SetPositionAndRotation(position, rotation);
                // With auto sync off a CharacterController moves from where it last saw the root, which the physics step
                // may have synced to a drawn pose (2026-12-04 probe): it must see the stepped one.
                Physics.SyncTransforms();
                _drew = false;
            }

            _fromPosition = position;
            _fromRotation = rotation;
        }

        /// <summary>
        /// Before the step: a reconcile moved the root for no fault of the owner's (it changed grids, which peers show at
        /// different ticks). The step runs from where the server says, and the draw gets there over half a second.
        /// A jump during a fade goes on at the speed the fade had: stopping it there would brake the body in one frame.
        /// </summary>
        public void Absorb(Transform root)
        {
            if (!_restarted && _easing && (root.position - _fromPosition).sqrMagnitude > AbsorbMetres * AbsorbMetres)
            {
                Vector3 speed = OffsetSpeed;
                _absorbed = Offset + _fromPosition - root.position;
                _absorbedSpeed = speed;
                _absorbedFor = 0f;
                _fromPosition = root.position;
            }
        }

        private float Faded => Mathf.Clamp01(_absorbedFor / AbsorbSeconds);

        /// <summary>A cubic from the offset and speed the fade began with to none of either (a smooth step when it began at rest).</summary>
        private Vector3 Offset
        {
            get
            {
                float t = Faded;
                float left = 1f - t;
                return (_absorbed * ((1f + (2f * t)) * left * left)) + (_absorbedSpeed * (AbsorbSeconds * t * left * left));
            }
        }

        private Vector3 OffsetSpeed
        {
            get
            {
                float t = Faded;
                float left = 1f - t;
                return (_absorbed * (-6f * t * left / AbsorbSeconds)) + (_absorbedSpeed * (left * (1f - (3f * t))));
            }
        }

        /// <summary>After the step: frames draw from the pose it started at to where it left the root.</summary>
        public void EndStep(Transform root)
        {
            _toPosition = root.position;
            _toRotation = root.rotation;
            _easing = true;
            _restarted = false;
        }

        /// <summary>No step this tick (the body can't move, or isn't this peer's): the root is left alone.</summary>
        public void Stop(Transform root)
        {
            if (_drew && _easing && root.position == _drawnPosition && root.rotation == _drawnRotation)
            {
                // Don't leave the root a tick behind where the last step put it.
                root.SetPositionAndRotation(_toPosition, _toRotation);
                Physics.SyncTransforms();
            }

            _easing = false;
            _drew = false;
            _absorbed = Vector3.zero;
            _absorbedSpeed = Vector3.zero;
        }

        /// <summary>
        /// The root jumped (the server placed the body, P4.6): frames don't ease from where it was. Before this tick's step,
        /// the step eases from here; after it, the jump stops the easing until the next step, as another mover's would.
        /// </summary>
        public void Restart(Transform root)
        {
            _fromPosition = root.position;
            _fromRotation = root.rotation;
            _drew = false;
            _restarted = true;
            _absorbed = Vector3.zero;
            _absorbedSpeed = Vector3.zero;
        }

        /// <summary>The grid the body is on moved the root: the step's poses move with it, so the easing goes on aboard.</summary>
        public void Carry(in GridShift shift)
        {
            _fromPosition = shift.Point(_fromPosition);
            _fromRotation = shift.Rotation(_fromRotation);
            _toPosition = shift.Point(_toPosition);
            _toRotation = shift.Rotation(_toRotation);
            _drawnPosition = shift.Point(_drawnPosition);
            _drawnRotation = shift.Rotation(_drawnRotation);
            _absorbed = shift.Direction(_absorbed);
            _absorbedSpeed = shift.Direction(_absorbedSpeed);
        }

        /// <summary>Each frame: draws the root <paramref name="share"/> (0–1) of the way through the last step.</summary>
        public void Draw(Transform root, float share, float seconds = 0f)
        {
            if (!_easing)
            {
                return;
            }

            Vector3 expectedPosition = _drew ? _drawnPosition : _toPosition;
            Quaternion expectedRotation = _drew ? _drawnRotation : _toRotation;
            if (root.position != expectedPosition)
            {
                // Another mover has the root until the next step.
                _easing = false;
                _drew = false;
                return;
            }

            if (root.rotation != expectedRotation)
            {
                _fromRotation = root.rotation;
                _toRotation = root.rotation;
            }

            share = Mathf.Clamp01(share);
            _absorbedFor += seconds;
            Show(root, Offset + Vector3.Lerp(_fromPosition, _toPosition, share), Quaternion.Slerp(_fromRotation, _toRotation, share));
        }

        /// <summary>
        /// Each frame on the server, for a body an owner steps: draws the root at <paramref name="position"/> (the body's
        /// timeline at its render tick), over the stepped pose the next step starts from, unless another mover has it.
        /// </summary>
        public void DrawAt(Transform root, Vector3 position, Quaternion rotation)
        {
            if (!_easing)
            {
                return;
            }

            if (root.position != (_drew ? _drawnPosition : _toPosition))
            {
                _easing = false;
                _drew = false;
                return;
            }

            Show(root, position, rotation);
        }

        private void Show(Transform root, Vector3 position, Quaternion rotation)
        {
            _drawnPosition = position;
            _drawnRotation = rotation;
            root.SetPositionAndRotation(position, rotation);
            _drew = true;
        }
    }
}
