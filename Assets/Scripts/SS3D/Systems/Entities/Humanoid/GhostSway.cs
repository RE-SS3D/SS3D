using System.Collections.Generic;
using SS3D.Logging;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Makes a ghost drift: its arms, sleeves and tail trail behind its movement and turns, swing past when it stops,
    /// and sway on their own while it hangs still. The trail comes from <see cref="GhostInertiaModel"/>. It is applied
    /// after animation as bends on top of the Animator's pose, and is handed to the <c>SS3D/Ghost</c> shader
    /// (<c>_GhostLag</c>, <c>_GhostOrigin</c>), which wobbles the vertices by it. Presentation only: each peer
    /// measures the ghost's own movement, so ghosts seen by other ghosts sway too.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class GhostSway : MonoBehaviour
    {
        private static readonly int GhostLagId = Shader.PropertyToID("_GhostLag");
        private static readonly int GhostOriginId = Shader.PropertyToID("_GhostOrigin");

        [Header("Trail")]
        [SerializeField]
        [Tooltip("The trail's spring in Hz; lower drifts more.")]
        private float _frequency = 1.6f;

        [SerializeField]
        [Range(0.05f, 1.5f)]
        [Tooltip("Below 1 the trail swings past when the ghost stops.")]
        private float _damping = 0.3f;

        [SerializeField]
        [Tooltip("The farthest the trail hangs behind the ghost, in metres.")]
        private float _maxLag = 0.6f;

        [SerializeField]
        private float _yawFrequency = 1.8f;

        [SerializeField]
        [Range(0.05f, 1.5f)]
        private float _yawDamping = 0.35f;

        [Header("Arms")]
        [SerializeField]
        [Tooltip("Metres the hand end of the upper arm moves per metre of trail.")]
        private float _armDrag = 0.45f;

        [SerializeField]
        [Tooltip("Metres the forearm's end moves per metre of trail.")]
        private float _forearmDrag = 0.3f;

        [SerializeField]
        [Tooltip("Metres the forearm's end moves per m/s the trail swings: the whip on a start or stop.")]
        private float _forearmWhip = 0.05f;

        [SerializeField]
        [Tooltip("Metres the arms drift on their own.")]
        private float _armIdleSway = 0.045f;

        [SerializeField]
        [Tooltip("Cycles per second of the arms' own drift.")]
        private float _armIdleRate = 0.3f;

        [SerializeField]
        private float _maxArmBend = 55f;

        [Header("Sleeves")]
        [SerializeField]
        private float _sleeveDrag = 0.35f;

        [SerializeField]
        [Tooltip("Metres the sleeve ends flutter, at rest; moving adds up to as much again.")]
        private float _sleeveFlutter = 0.025f;

        [SerializeField]
        private float _sleeveFlutterRate = 0.9f;

        [SerializeField]
        private float _maxSleeveBend = 50f;

        [Header("Tail")]
        [SerializeField]
        [Tooltip("Metres each tail segment's end moves per metre of trail. The segments add up down the tail.")]
        private float _tailDrag = 0.3f;

        [SerializeField]
        [Tooltip("Metres the tail's slow side-to-side wave moves each segment's end, at rest; moving adds up to as much again.")]
        private float _tailWave = 0.035f;

        [SerializeField]
        [Tooltip("Cycles per second of the wave that runs down the tail.")]
        private float _tailWaveRate = 0.45f;

        [SerializeField]
        private float _maxTailBend = 35f;

        [Header("Shader")]
        [SerializeField]
        [Tooltip("How much of the trail the SS3D/Ghost shader's vertex wobble gets.")]
        private float _shaderLagScale = 1f;

        private readonly GhostInertiaModel _model = new();
        private readonly List<Material> _materials = new();
        private readonly List<Renderer> _renderers = new();

        private DrivenBone[] _tail;
        private DrivenBone[] _leftArm;
        private DrivenBone[] _rightArm;
        private float _phase;
        private float _seed;
        private bool _headless;

        private void Awake()
        {
            _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            _seed = Mathf.Repeat(GetInstanceID() * 0.6180339f, 1f);
            _phase = _seed * 100f;

            _tail = Bones("tail.1", "tail.2", "tail.3", "tail.4");
            _leftArm = Bones("upper_arm_l", "forearm_l", "sleeve.1_l", "sleeve.2_l");
            _rightArm = Bones("upper_arm_r", "forearm_r", "sleeve.1_r", "sleeve.2_r");

            if (!_headless)
            {
                InstanceGhostMaterials();
            }
        }

        private void OnEnable() => _model.Reset(transform.position, transform.eulerAngles.y);

        private void OnDestroy()
        {
            foreach (Material material in _materials)
            {
                Destroy(material);
            }

            _materials.Clear();
        }

        private void LateUpdate()
        {
            if (_headless)
            {
                return;
            }

            Configure();
            _model.Step(transform.position, transform.eulerAngles.y, Time.deltaTime);

            float time = Time.time + _phase;
            float liveliness = 1f + _model.Energy;

            for (int i = 0; i < _tail.Length; i++)
            {
                Vector3 wave = transform.right * (Mathf.Sin((2f * Mathf.PI * _tailWaveRate * time) - (i * 0.9f)) * _tailWave * liveliness);
                Bend(_tail[i], _tailDrag, wave, _maxTailBend);
            }

            SwayArm(_leftArm, time, 0f);
            SwayArm(_rightArm, time, 2.1f);

            PublishToShader();
        }

        /// <summary>Upper arm, forearm, then the two sleeve segments that hang off the wrist.</summary>
        private void SwayArm(DrivenBone[] arm, float time, float side)
        {
            float w = 2f * Mathf.PI * _armIdleRate;
            Vector3 drift = transform.TransformDirection(new Vector3(
                Mathf.Sin((w * time) + side) * 0.6f,
                Mathf.Sin((w * 1.3f * time) + (side * 2f)),
                Mathf.Cos((w * 0.8f * time) + side) * 0.8f)) * _armIdleSway;

            Bend(arm[0], _armDrag, drift, _maxArmBend);

            Vector3 whip = Vector3.ClampMagnitude(_model.LagVelocity * _forearmWhip, 0.15f);
            Bend(arm[1], _forearmDrag, whip + (drift * 0.5f), _maxArmBend);

            float flutterW = 2f * Mathf.PI * _sleeveFlutterRate;
            float liveliness = 1f + _model.Energy;
            for (int i = 2; i < arm.Length; i++)
            {
                float phase = (flutterW * time) - ((i - 2) * 1.2f) + side;
                Vector3 flutter = ((transform.right * Mathf.Sin(phase)) + (transform.up * (Mathf.Cos(phase * 1.37f) * 0.6f)))
                    * (_sleeveFlutter * liveliness);
                Bend(arm[i], _sleeveDrag, flutter, _maxSleeveBend);
            }
        }

        /// <summary>
        /// Turns <paramref name="bone"/> so its end moves by the trail there (times <paramref name="drag"/>) plus
        /// <paramref name="extra"/>, no farther than <paramref name="maxDegrees"/>. Starts from the Animator's pose
        /// this frame, or the pose before this bend when the Animator leaves the bone alone, so bends never pile up.
        /// </summary>
        private void Bend(DrivenBone bone, float drag, Vector3 extra, float maxDegrees)
        {
            if (bone == null)
            {
                return;
            }

            Transform t = bone.Transform;
            if (t.localRotation != bone.Written)
            {
                bone.Base = t.localRotation;
            }

            t.localRotation = bone.Base;

            Vector3 axis = t.rotation * (Vector3.up * bone.Length);
            Vector3 tip = t.position + axis;
            Vector3 bent = axis + (TrailAt(tip) * drag) + extra;
            Quaternion turn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(axis, bent), maxDegrees);

            t.rotation = turn * t.rotation;
            bone.Written = t.localRotation;
        }

        /// <summary>Where the trail puts <paramref name="point"/>, relative to where it is: the lag plus the heading's lag swung about the ghost.</summary>
        private Vector3 TrailAt(Vector3 point)
        {
            Vector3 fromCentre = point - transform.position;
            fromCentre.y = 0f;
            Vector3 swung = Quaternion.AngleAxis(_model.YawLag, Vector3.up) * fromCentre;
            return _model.Lag + (swung - fromCentre);
        }

        private void PublishToShader()
        {
            if (_materials.Count == 0)
            {
                return;
            }

            Vector4 lag = _model.Lag * _shaderLagScale;
            lag.w = _model.Energy;
            Vector3 origin = transform.position;
            Vector4 originAndSeed = new(origin.x, origin.y, origin.z, _seed);
            foreach (Material material in _materials)
            {
                material.SetVector(GhostLagId, lag);
                material.SetVector(GhostOriginId, originAndSeed);
            }
        }

        /// <summary>
        /// Gives this ghost its own copy of each material that reads the trail, so ghosts wobble apart. Materials,
        /// not property blocks, keep the renderers on the SRP batcher.
        /// </summary>
        private void InstanceGhostMaterials()
        {
            GetComponentsInChildren(true, _renderers);
            Dictionary<Material, Material> copies = new();
            foreach (Renderer target in _renderers)
            {
                Material[] shared = target.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material source = shared[i];
                    if (source == null || !source.HasProperty(GhostLagId))
                    {
                        continue;
                    }

                    if (!copies.TryGetValue(source, out Material copy))
                    {
                        copy = new Material(source) { name = $"{source.name} ({name})" };
                        copies.Add(source, copy);
                        _materials.Add(copy);
                    }

                    shared[i] = copy;
                    changed = true;
                }

                if (changed)
                {
                    target.sharedMaterials = shared;
                }
            }

            _renderers.Clear();
        }

        private void Configure()
        {
            _model.Frequency = _frequency;
            _model.Damping = _damping;
            _model.MaxLag = _maxLag;
            _model.YawFrequency = _yawFrequency;
            _model.YawDamping = _yawDamping;
        }

        private DrivenBone[] Bones(params string[] names)
        {
            DrivenBone[] bones = new DrivenBone[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Transform found = FindDeep(transform, names[i]);
                if (found == null)
                {
                    Log.Warning(this, "{ghost} has no bone {bone}; it will not sway", Logs.ClientOnly, name, names[i]);
                    continue;
                }

                bones[i] = new DrivenBone(found);
            }

            return bones;
        }

        private static Transform FindDeep(Transform parent, string boneName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == boneName)
                {
                    return child;
                }

                Transform found = FindDeep(child, boneName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>A bone this bends, its length (to its first child) and the rotations that keep bends from piling up.</summary>
        private sealed class DrivenBone
        {
            public readonly Transform Transform;
            public readonly float Length;
            public Quaternion Base;
            public Quaternion Written;

            public DrivenBone(Transform transform)
            {
                Transform = transform;
                Length = transform.childCount > 0 ? Mathf.Max(0.05f, (transform.GetChild(0).position - transform.position).magnitude) : 0.1f;
                Base = transform.localRotation;
                Written = transform.localRotation;
            }
        }
    }
}
