using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// Client: the hose of a <see cref="FireExtinguisher"/>. With the safety off, the holder's other hand takes the horn
    /// off the bottle and points it ahead, or where a spray goes; a hurt or busy arm leaves it pointing ahead beside the bottle.
    /// With the safety on, or in a combat stance (a club), it hangs on the bottle. Sprays come out of it. Looks only, from
    /// what every peer already knows. Runs after the holds, the reach, the drag and the pointing.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class ExtinguisherHose : MonoBehaviour
    {
        /// <summary>The horn's mouth on the bottle.</summary>
        public static readonly Vector3 RestMouth = new(0.166f, -0.36f, 0.005f);

        private const float EaseSeconds = 0.25f;
        private const float AimSeconds = 0.06f;

        /// <summary>How far to either side of straight ahead the hand points it, degrees.</summary>
        private const float MaxAim = 75f;

        /// <summary>How long it keeps pointing where it sprayed (s).</summary>
        private const float SprayAimSeconds = 1.2f;

        /// <summary>The horn, with no hand on it: this far ahead of the bottle's neck, and this far up (m).</summary>
        private const float LooseAhead = 0.28f;
        private const float LooseUp = 0.06f;

        /// <summary>How far above the hand's hold point the horn's neck sits in the fist (m).</summary>
        private const float RaisedInFist = 0.035f;

        private const float FingerCurl = 48f;

        /// <summary>Where the hand holds it from the shoulder, in arm's lengths: ahead, down, in across the body.</summary>
        private static readonly Vector3 HandAt = new(0.6f, 0.42f, 0.22f);

        /// <summary>The model's hose, along its middle from the bottle's neck to the horn's, on the bottle.</summary>
        private static readonly Vector3[] RestLine =
        {
            new(0.085f, 0.249f, 0.005f), new(0.125f, 0.24f, 0.005f), new(0.144f, 0.228f, 0.005f), new(0.16f, 0.217f, 0.005f),
            new(0.178f, 0.184f, 0.005f), new(0.189f, 0.129f, 0.005f), new(0.179f, 0.037f, 0.005f), new(0.166f, -0.043f, 0.005f),
            new(0.162f, -0.123f, 0.005f), new(0.166f, -0.215f, 0.005f),
        };

        private static readonly Pose RestHorn = new(RestLine[^1], Quaternion.LookRotation(Vector3.down, Vector3.forward));

        private static readonly float HornLength = RestHorn.position.y - RestMouth.y;

        [SerializeField]
        private MeshFilter _mesh;

        [SerializeField]
        private Transform _nozzle;

        private FireExtinguisher _extinguisher;
        private Item _item;
        private Mesh _restMesh;
        private Mesh _bent;
        private Vector3[] _restVertices;
        private Vector3[] _restNormals;
        private Vector3[] _vertices;
        private Vector3[] _normals;

        /// <summary>For each corner of the hose, the point of <see cref="RestLine"/> it goes with; past the end for the horn.</summary>
        private int[] _ring;
        private float[] _along;
        private readonly Vector3[] _offsets = new Vector3[RestLine.Length];
        private readonly Quaternion[] _turns = new Quaternion[RestLine.Length];

        private Hands _holder;
        private Hand _otherHand;
        private Ragdoll _ragdoll;
        private HumanoidPointGesture _pointing;
        private HumanoidBodyStateMachine _state;
        private TwoBoneChain _arm;
        private ProceduralRig _rig;
        private BoneSet _bones;
        private Vector3 _ahead = Vector3.forward;
        private float _ready;
        private float _grip;
        private float _aim;
        private float _aimSpeed;
        private Vector3 _sprayDirection;
        private float _sprayedAt = float.NegativeInfinity;
        private GameObject _spray;

        /// <summary>The horn's mouth; its forward is where it points.</summary>
        public Transform Nozzle => _nozzle;

        /// <summary>How far the other hand has it, 0 to 1.</summary>
        public float Grip => _grip;

        /// <summary>One spray out of the horn.</summary>
        public void Spray(Vector3 direction)
        {
            _sprayDirection = direction;
            _sprayedAt = Time.time;
            _spray = ExtinguisherSprayVfx.Play(_nozzle.position, direction);
        }

        public void PlaceNozzleAtRest() =>
            _nozzle.SetLocalPositionAndRotation(RestMouth, RestHorn.rotation);

        private void Awake()
        {
            _extinguisher = GetComponent<FireExtinguisher>();
            _item = GetComponent<Item>();
            _restMesh = _mesh.sharedMesh;
            enabled = false;
        }

        private void OnDisable() => LetGo();

        private void OnDestroy()
        {
            if (_bent != null)
                Destroy(_bent);
        }

        private void LateUpdate()
        {
            if (!_extinguisher.IsClientInitialized)
                return;

            FindHolder();
            bool ready = _holder != null && _extinguisher.SafetyOff && (_state == null || !_state.CombatMode.IsCombat());
            if (!ready && _ready <= 0f)
            {
                HangUp();
                // Until the safety comes off again (FireExtinguisher).
                enabled = _extinguisher.SafetyOff;
                return;
            }

            float step = Time.deltaTime / EaseSeconds;
            _ready = Mathf.MoveTowards(_ready, ready ? 1f : 0f, step);
            _grip = _holder != null ? Mathf.MoveTowards(_grip, ready && HandIsFree() ? 1f : 0f, step) : 0f;
            Aim();

            Vector3 neck = transform.TransformPoint(RestLine[0]) + (_ahead * LooseAhead) + (Vector3.up * LooseUp);
            if (_grip > 0f)
                neck = Vector3.Lerp(neck, PoseArm(), Smooth(_grip));
            else
                LetGo();

            Pose rest = new(transform.TransformPoint(RestHorn.position), transform.rotation * RestHorn.rotation);
            float out01 = Smooth(_ready);
            Pose horn = new(Vector3.Lerp(rest.position, neck, out01),
                Quaternion.Slerp(rest.rotation, Quaternion.LookRotation(_ahead, Vector3.up), out01));
            _nozzle.SetPositionAndRotation(horn.position + (horn.rotation * Vector3.forward * HornLength), horn.rotation);
            Bend(horn);

            if (_spray != null)
                _spray.transform.position = _nozzle.position;
        }

        private static float Smooth(float t) => t * t * (3f - (2f * t));

        /// <summary>Whose hand it is in, and that body's other hand.</summary>
        private void FindHolder()
        {
            AttachedContainer container = _extinguisher.SafetyOff || _ready > 0f ? _item.Container : null;
            Hands hands = container != null ? container.GetComponentInParent<Hands>() : null;
            Hand holding = null;
            Hand other = null;
            if (hands != null)
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    if (hand == null)
                        continue;

                    if (hand.ItemInHand == _item)
                        holding = hand;
                    else
                        other = hand;
                }
            }

            if (holding == null)
                hands = null;

            if (hands == _holder && other == _otherHand)
                return;

            LetGo();
            _holder = hands;
            _otherHand = other;
            _rig = null;
            _arm = null;
            _bones = null;
            _grip = 0f;
            if (hands == null)
                return;

            _ragdoll = hands.GetComponent<Ragdoll>();
            _pointing = hands.GetComponent<HumanoidPointGesture>();
            _state = hands.GetComponent<HumanoidBodyStateMachine>();
        }

        private bool HandIsFree()
        {
            // What keeps a body from pointing keeps it off the horn: a reach, a throw, a swing.
            if (_otherHand == null || !_otherHand.IsEmpty() || !_otherHand.CanUseHand
                || (_ragdoll != null && _ragdoll.Presentation != BodyPresentationState.Locomotion)
                || (_pointing != null && _pointing.IsBlocked))
            {
                return false;
            }

            return TryFindArm();
        }

        private bool TryFindArm()
        {
            if (_bones != null)
                return _arm.End != null;

            // Added at run time, when the body turns procedural.
            if (!_holder.TryGetComponent(out ProceduralHumanoidAnimator animator) || animator.Rig == null)
                return false;

            _rig = animator.Rig;
            bool left = _otherHand.Side == HandSide.Left;
            _arm = left ? _rig.ArmLeft : _rig.ArmRight;
            List<Transform> bones = new() { _arm.Upper, _arm.Lower, _arm.End };
            foreach (Transform[] finger in left ? _rig.FingersLeft : _rig.FingersRight)
                bones.AddRange(finger);

            _bones = new BoneSet(bones);
            return true;
        }

        private void Aim()
        {
            if (_holder == null)
                return;

            Vector3 forward = _holder.transform.forward;
            // Aimed, the body faces the cursor, so ahead is where it points.
            float wanted = !_extinguisher.Aimed && Time.time - _sprayedAt < SprayAimSeconds
                ? Mathf.Clamp(Vector3.SignedAngle(forward, _sprayDirection, Vector3.up), -MaxAim, MaxAim)
                : 0f;
            _aim = Mathf.SmoothDamp(_aim, wanted, ref _aimSpeed, AimSeconds);
            _ahead = Quaternion.AngleAxis(_aim, Vector3.up) * forward;
        }

        /// <summary>Brings the other hand out in front, closed round the horn's neck. Returns where the horn's neck goes.</summary>
        private Vector3 PoseArm()
        {
            if (!TryFindArm())
                return transform.TransformPoint(RestLine[0]) + (_ahead * LooseAhead);

            bool left = _otherHand.Side == HandSide.Left;
            float side = left ? -1f : 1f;
            Transform body = _holder.transform;
            Vector3 inward = body.right * -side;
            HandAxes axes = left ? _rig.HandAxesLeft : _rig.HandAxesRight;
            Transform palm = left ? _rig.HoldLeft : _rig.HoldRight;
            Vector3 pole = (Vector3.down + (body.right * (side * 0.7f)) - (body.forward * 0.2f)).normalized;

            _bones.Begin();
            Vector3 grip = _arm.Upper.position
                + (((_ahead * HandAt.x) - (Vector3.up * HandAt.y) + (inward * HandAt.z)) * _arm.Length);
            for (int i = 0; i < 2; i++)
            {
                // The wrist goes where it puts the palm on the grip; turning the hand moves the palm, so twice.
                Vector3 toPalm = palm != null ? palm.position - _arm.End.position : Vector3.zero;
                _arm.Solve(grip - toPalm, pole);
                if (axes.IsValid)
                {
                    // From below, fingers across the body: the fist closes round a horn that points ahead.
                    Vector3 fingers = ((inward * 0.75f) + (_ahead * 0.65f)).normalized;
                    _arm.End.rotation = axes.TurnToward(_arm.End, fingers, Vector3.up + inward) * _arm.End.rotation;
                }
            }

            foreach (Transform[] joints in left ? _rig.FingersLeft : _rig.FingersRight)
                Curl(_arm.End, joints);

            _bones.Blend(Smooth(_grip));
            _bones.End();
            return (palm != null ? palm.position : _arm.End.position) + (Vector3.up * RaisedInFist);
        }

        /// <summary>Closes a finger further the way it already bends.</summary>
        private static void Curl(Transform hand, Transform[] joints)
        {
            Vector3 axis = Vector3.Cross(joints[0].position - hand.position, joints[^1].position - joints[0].position);
            if (axis.sqrMagnitude < 1e-8f)
                return;

            foreach (Transform joint in joints)
                joint.rotation = Quaternion.AngleAxis(FingerCurl, axis) * joint.rotation;
        }

        private void LetGo()
        {
            if (_bones != null && _arm.End != null)
                _bones.Release();
        }

        /// <summary>Back on the bottle.</summary>
        private void HangUp()
        {
            if (_bent == null || _mesh.sharedMesh != _bent)
                return;

            _mesh.sharedMesh = _restMesh;
            PlaceNozzleAtRest();
            LetGo();
            _aim = 0f;
            _aimSpeed = 0f;
        }

        /// <summary>Bends the hose from the bottle's neck to <paramref name="horn"/> (world).</summary>
        private void Bend(Pose horn)
        {
            EnsureBendable();
            Vector3 end = transform.InverseTransformPoint(horn.position);
            Quaternion endTurn = Quaternion.Inverse(transform.rotation) * horn.rotation;
            Vector3 start = RestLine[0];
            float pull = Mathf.Clamp(Vector3.Distance(start, end) * 0.45f, 0.08f, 0.3f);
            Vector3 a = start + (Vector3.right * pull);
            Vector3 b = end - (endTurn * Vector3.forward * pull);
            if (_holder != null)
            {
                // Round the outside of the hip and up to the hand from below, not through the body.
                float held = Smooth(_ready);
                Vector3 outward = _holder.transform.right * (_otherHand != null && _otherHand.Side == HandSide.Right ? -1f : 1f);
                Vector3 aWorld = (outward * 0.12f) + (_ahead * 0.22f);
                Vector3 bWorld = (outward * 0.12f) + (Vector3.down * 0.22f);
                a = Vector3.Lerp(a, start + (Vector3.right * 0.06f) + transform.InverseTransformDirection(aWorld), held);
                b = Vector3.Lerp(b, end + transform.InverseTransformDirection(bWorld), held);
            }

            Vector3 up = Vector3.forward;
            for (int i = 0; i < RestLine.Length; i++)
            {
                float t = _along[i];
                float u = 1f - t;
                _offsets[i] = (u * u * u * start) + (3f * u * u * t * a) + (3f * u * t * t * b) + (t * t * t * end);
                Vector3 tangent = (u * u * (a - start)) + (2f * u * t * (b - a)) + (t * t * (end - b));
                up = Vector3.ProjectOnPlane(up, tangent).normalized;
                _turns[i] = Quaternion.LookRotation(tangent, up);
            }

            for (int v = 0; v < _vertices.Length; v++)
            {
                int ring = _ring[v];
                bool isHorn = ring >= RestLine.Length;
                Vector3 at = isHorn ? end : _offsets[ring];
                Quaternion turn = isHorn ? endTurn : _turns[ring];
                _vertices[v] = at + (turn * _restVertices[v]);
                _normals[v] = turn * _restNormals[v];
            }

            _bent.SetVertices(_vertices);
            _bent.SetNormals(_normals);
            _bent.RecalculateBounds();
            _mesh.sharedMesh = _bent;
        }

        private void EnsureBendable()
        {
            if (_bent != null)
                return;

            _bent = Instantiate(_restMesh);
            _bent.MarkDynamic();
            _along = new float[RestLine.Length];
            for (int i = 1; i < RestLine.Length; i++)
                _along[i] = _along[i - 1] + Vector3.Distance(RestLine[i - 1], RestLine[i]);

            float length = _along[^1];
            for (int i = 0; i < _along.Length; i++)
                _along[i] /= length;

            _vertices = _restMesh.vertices;
            _normals = _restMesh.normals;
            _restVertices = new Vector3[_vertices.Length];
            _restNormals = new Vector3[_vertices.Length];
            _ring = new int[_vertices.Length];
            for (int v = 0; v < _vertices.Length; v++)
            {
                Vector3 at = _vertices[v];
                int ring = RestLine.Length;
                Pose rest = RestHorn;
                if (at.y > RestHorn.position.y + 0.01f)
                {
                    ring = Nearest(at);
                    Vector3 before = RestLine[Mathf.Max(0, ring - 1)];
                    Vector3 after = RestLine[Mathf.Min(RestLine.Length - 1, ring + 1)];
                    rest = new Pose(RestLine[ring], Quaternion.LookRotation(after - before, Vector3.forward));
                }

                _ring[v] = ring;
                _restVertices[v] = Quaternion.Inverse(rest.rotation) * (at - rest.position);
                _restNormals[v] = Quaternion.Inverse(rest.rotation) * _normals[v];
            }
        }

        private static int Nearest(Vector3 at)
        {
            int best = 0;
            for (int i = 1; i < RestLine.Length - 1; i++)
            {
                if ((RestLine[i] - at).sqrMagnitude < (RestLine[best] - at).sqrMagnitude)
                    best = i;
            }

            // The coupling, all of it.
            return at.x < RestLine[0].x + 0.01f && at.y > 0.2f ? 0 : best;
        }
    }
}
