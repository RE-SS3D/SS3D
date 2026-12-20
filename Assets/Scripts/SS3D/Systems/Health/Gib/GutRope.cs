#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// An intestine item as a rope of gut: the item's own body is the middle link, and a chain of capsule links hangs off
    /// each end of it, each a rigidbody jointed to the one before. So it coils as it flies, drapes over what it lands on,
    /// and held by its middle dangles both halves. Drawn as one round tube through the links (<see cref="GibTube"/>),
    /// pinched into sausages. Each machine builds and swings the links itself; only the item is networked, as with a body
    /// part's bones. A gibbed body throws both intestines (<see cref="GibOrgans"/>).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class GutRope : MonoBehaviour
    {
        // Every this many links one smears blood where it slaps down (GibLink): a gut leaves a few smears, not a trail.
        private const int SmearingLinkEvery = 4;

        // Points drawn between two links' middles, so the tube runs round smoothly.
        private const int Subdivisions = 3;

        // Links to a sausage.
        private const float LinksPerSausage = 2f;

        // Degrees a link can bend away from the one before it, and twist about it.
        private const float BendLimit = 38f;
        private const float TwistLimit = 15f;

        // Degrees each link turns from the one before as built, so a new gut lies coiled rather than straight.
        private const float Curl = 24f;

        private static PhysicsMaterial Slick;

        // Each kind of gut's links, switched off, to copy: adding and setting up their components one by one for every gut
        // took several times as long.
        private static readonly Dictionary<(int Links, Vector2 Link, float Mass, int Layer), GameObject> Templates = new();

        [Tooltip("Links in the gut, the item's own body the middle one: odd, the same on each side.")]
        [SerializeField, Range(3, 49)] private int _links = 23;

        [Tooltip("Metres long one link is, and how thick the gut is across.")]
        [SerializeField] private Vector2 _link = new(0.075f, 0.032f);

        [Tooltip("Kilograms one link weighs. The item's own body, the middle link, weighs what its rigidbody says.")]
        [SerializeField] private float _linkMass = 0.06f;

        [Tooltip("What the gut is drawn in: the organs' palette.")]
        [SerializeField] private Material _material;

        [Tooltip("Where on the palette the gut's colour is (its UV).")]
        [SerializeField] private Vector2 _swatch;

        private Rigidbody _root;
        private Rigidbody[] _chain;
        private GibTube _tube;
        private Vector3[] _spine;
        private Vector3[] _points;
        private bool _isDrawnAsleep;

        /// <summary>The links besides the item's own body, from one free end to the other with the middle left out.</summary>
        public int LinkCount => _chain != null ? _chain.Length : 0;

        // Before the item's Start, which gathers its colliders to switch off in a hand: the links' are among them.
        private void Awake()
        {
            _root = GetComponent<Rigidbody>();
            if (_root == null)
            {
                return;
            }

            Build();
        }

        private void Build()
        {
            if (TryGetComponent(out CapsuleCollider middle))
            {
                middle.sharedMaterial = EnsureSlick();
            }

            // The links in order, from one free end to the other. The two beside the middle link hang on it.
            GameObject chain = Instantiate(EnsureTemplate(), transform, false);
            chain.name = "Gut Links";
            _chain = chain.GetComponentsInChildren<Rigidbody>(true);
            int half = _chain.Length / 2;
            _chain[half - 1].GetComponent<Joint>().connectedBody = _root;
            _chain[half].GetComponent<Joint>().connectedBody = _root;
            chain.SetActive(true);
            foreach (Rigidbody body in _chain)
            {
                // Unity doesn't save these two, and drops them on a body that is switched off: set on each gut, once on.
                body.solverIterations = 12;
                body.maxDepenetrationVelocity = 2f;
            }

            int links = _chain.Length + 1;
            int points = (links + 1) * Subdivisions + 1;
            _spine = new Vector3[links + 2];
            _points = new Vector3[points];
            _tube = new GibTube(transform, points, _link.y * 0.5f, links / LinksPerSausage, _material, _swatch, gameObject.layer);
            Draw();
        }

        private GameObject EnsureTemplate()
        {
            (int, Vector2, float, int) kind = (_links, _link, _linkMass, gameObject.layer);
            if (!Templates.TryGetValue(kind, out GameObject template) || template == null)
            {
                template = MakeTemplate();
                Templates[kind] = template;
            }

            return template;
        }

        private GameObject MakeTemplate()
        {
            float length = _link.x;
            float radius = _link.y * 0.5f;
            int perSide = Mathf.Max(1, (_links - 1) / 2);
            int layer = gameObject.layer;

            GameObject template = new("Gut Links Template") { layer = layer };
            template.SetActive(false);
            SessionScope.KeepAcrossScenes(template, typeof(GutRope));

            // Each side runs out of one end of the middle link, curling the other way to the other side: an S.
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? -1f : 1f;
                Vector3 direction = Vector3.forward * sign;
                Vector3 at = direction * (length * 0.5f);
                Rigidbody previous = null;
                Vector3 previousEnd = at;
                for (int i = 0; i < perSide; i++)
                {
                    direction = Quaternion.AngleAxis(Curl * sign, Vector3.up) * direction;
                    Vector3 centre = at + direction * (length * 0.5f);
                    at += direction * length;

                    GameObject piece = new($"Gut Link {(side == 0 ? -(i + 1) : i + 1)}") { layer = layer };
                    piece.transform.SetParent(template.transform, false);
                    piece.transform.SetLocalPositionAndRotation(centre, Quaternion.LookRotation(direction, Vector3.up));

                    CapsuleCollider capsule = piece.AddComponent<CapsuleCollider>();
                    capsule.direction = 2;
                    capsule.radius = radius;
                    capsule.height = length + radius;
                    capsule.sharedMaterial = EnsureSlick();

                    Rigidbody body = piece.AddComponent<Rigidbody>();
                    body.mass = _linkMass;
                    body.linearDamping = 0.15f;
                    body.angularDamping = 0.8f;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                    // The first link hangs on the middle link's end; each after it on the one before's far end.
                    Vector3 onPrevious = previous == null ? previousEnd : new Vector3(0f, 0f, length * 0.5f);
                    Join(piece, previous, onPrevious, length);

                    GibLink gibLink = piece.AddComponent<GibLink>();
                    gibLink.Thickness = radius * 2f;
                    gibLink.Smears = i % SmearingLinkEvery == SmearingLinkEvery - 1;

                    // In order from one free end to the other: the first side runs back to front.
                    if (side == 0)
                    {
                        piece.transform.SetAsFirstSibling();
                    }

                    previous = body;
                }
            }

            return template;
        }

        // A heap of guts can jitter for good: GibSettle sleeps the links once they have stopped. It also has them float in
        // space as the item does.
        private void OnEnable()
        {
            if (_chain != null)
            {
                GibSettle.Add(this, _root, _chain, positionsOnly: true);
            }
        }

        private void OnDisable()
        {
            GibSettle.Remove(this);
        }

        private void LateUpdate()
        {
            if (_tube != null)
            {
                using (GibProfiling.Ropes.Auto())
                {
                    Draw();
                }
            }
        }

        private void OnDestroy()
        {
            _tube?.Destroy();
        }

        // PhysX sleeps jointed bodies together, so one link a side tells: the two sides are apart only while the item's own
        // body between them is kinematic (in a hand, or on a client).
        private bool IsMoving => !_chain[0].IsSleeping() || !_chain[^1].IsSleeping();

        /// <summary>Lays the tube through the links where physics left them; once they all sleep, only once more.</summary>
        private void Draw()
        {
            if (!IsMoving)
            {
                if (_isDrawnAsleep)
                {
                    return;
                }

                _isDrawnAsleep = true;
            }
            else
            {
                _isDrawnAsleep = false;
            }

            // The spine, in the item's space (the tube hangs on it): one free end, the links, the other free end.
            int half = _chain.Length / 2;
            for (int i = 0; i < _chain.Length + 1; i++)
            {
                Transform link = i == half ? transform : _chain[i < half ? i : i - 1].transform;
                _spine[i + 1] = transform.InverseTransformPoint(link.position);
            }

            // The free ends, half a link past the outermost links' middles; every side link faces away from the middle.
            float halfLength = _link.x * 0.5f;
            Transform first = _chain[0].transform;
            Transform last = _chain[^1].transform;
            _spine[0] = transform.InverseTransformPoint(first.position + first.forward * halfLength);
            _spine[^1] = transform.InverseTransformPoint(last.position + last.forward * halfLength);

            int point = 0;
            for (int i = 0; i < _spine.Length - 1; i++)
            {
                Vector3 before = _spine[Mathf.Max(i - 1, 0)];
                Vector3 from = _spine[i];
                Vector3 to = _spine[i + 1];
                Vector3 after = _spine[Mathf.Min(i + 2, _spine.Length - 1)];
                for (int s = 0; s < Subdivisions; s++)
                {
                    _points[point++] = CatmullRom(before, from, to, after, (float)s / Subdivisions);
                }
            }

            _points[point] = _spine[^1];
            _tube.Build(_points);
        }

        // A link hung off the one before by its back end, at `onPrevious` in that one's space: no stretch, a little bend
        // and twist.
        private static void Join(GameObject link, Rigidbody previous, Vector3 onPrevious, float length)
        {
            ConfigurableJoint joint = link.AddComponent<ConfigurableJoint>();
            joint.connectedBody = previous;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = new Vector3(0f, 0f, -length * 0.5f);
            joint.connectedAnchor = onPrevious;

            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;

            // The twist runs along the gut, its z.
            joint.axis = Vector3.forward;
            joint.secondaryAxis = Vector3.up;
            joint.lowAngularXLimit = new SoftJointLimit { limit = -TwistLimit };
            joint.highAngularXLimit = new SoftJointLimit { limit = TwistLimit };
            joint.angularYLimit = new SoftJointLimit { limit = BendLimit };
            joint.angularZLimit = new SoftJointLimit { limit = BendLimit };

            joint.enableCollision = false;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.02f;
            joint.projectionAngle = 20f;
        }

        // Guts are wet: they slide a little rather than roll, and don't bounce.
        private static PhysicsMaterial EnsureSlick()
        {
            if (Slick == null)
            {
                Slick = new PhysicsMaterial("Gut")
                {
                    dynamicFriction = 0.6f,
                    staticFriction = 0.8f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }

            return Slick;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Templates.Clear();
            return 0;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                           + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }
}
