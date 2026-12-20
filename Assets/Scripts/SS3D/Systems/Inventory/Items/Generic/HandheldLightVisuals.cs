using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// How a <see cref="HandheldLight"/> looks and sounds on this client. A switch clicks, presses the model once and
    /// brings the light and lens glow up or down in a few hundredths of a second. A light stored out of sight, or held
    /// by a body stowed in a locker or a pipe, shines nothing and stays switched on.
    /// </summary>
    /// <remarks>
    /// Runs late so a held light aims from where the body's animation put the item this frame. It watches the synced
    /// state rather than a change callback: the first state seen (a late joiner, a light coming into range) shows at
    /// once, with no click.
    /// </remarks>
    [DefaultExecutionOrder(1000)]
    [RequireComponent(typeof(HandheldLight))]
    public sealed class HandheldLightVisuals : MonoBehaviour
    {
        private const float SettledTime = 100f;
        private const float PressTime = 0.1f;
        private const float ClickMinRange = 1f;
        private const float ClickMaxRange = 8f;

        /// <summary>The Default layer: walls, doors and furniture.</summary>
        private const int SolidMask = 1 << 0;

        /// <summary>How far short of a wall the held light stays.</summary>
        private const float WallGap = 0.06f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        [Header("Parts")]
        [SerializeField] private Light _light;
        [Tooltip("The visible model, with the lens and the light under it: the switch presses it.")]
        [SerializeField] private Transform _model;
        [Tooltip("The point in the item's space the press pivots on: where the hand holds it.")]
        [SerializeField] private Transform _grip;
        [Tooltip("The body mesh; while a container hides it, the light shines nothing.")]
        [SerializeField] private Renderer _body;

        [Header("Lens")]
        [SerializeField] private Renderer _lens;
        [SerializeField] private Material _lensOff;
        [SerializeField] private Material _lensOn;
        [SerializeField, ColorUsage(false, true)] private Color _lensGlow = new(1.6f, 1.42f, 1f);

        [Header("Light level over the seconds since a switch")]
        [SerializeField] private AnimationCurve _switchOn = new(new Keyframe(0f, 0f), new Keyframe(0.05f, 1f));
        [SerializeField] private AnimationCurve _switchOff = new(new Keyframe(0f, 1f), new Keyframe(0.04f, 0f));

        [Header("Click")]
        [SerializeField, Range(0f, 1f)] private float _onVolume = 0.4f;
        [SerializeField, Range(0f, 1f)] private float _offVolume = 0.35f;

        [Header("Press on a switch")]
        [SerializeField] private float _onSqueeze = 0.04f;
        [SerializeField] private float _offSqueeze = 0.025f;
        [SerializeField] private float _nodDegrees = 1.5f;

        [Header("Aim while a body holds it")]
        [Tooltip("Degrees below level the light aims, ahead of the body, so it lands on the floor in front.")]
        [SerializeField] private float _aimPitch = 14f;
        [Tooltip("How much the light follows the hand holding it (0: only where the body faces).")]
        [SerializeField, Range(0f, 1f)] private float _handSway = 0.2f;
        [Tooltip("How fast the light catches up with a turn; higher is stiffer.")]
        [SerializeField] private float _aimStiffness = 14f;
        [Tooltip("Metres ahead of the body's middle the light never falls behind, however far the arm swings back.")]
        [SerializeField] private float _minimumReachAhead = 0.32f;

        [Header("Aim while its holder looks at the cursor")]
        [Tooltip("Furthest the light turns either side of where the body faces, degrees: the arm does not reach back round the body.")]
        [SerializeField] private float _lookMaxYaw = 100f;
        [Tooltip("Furthest the light tips down toward the cursor, degrees.")]
        [SerializeField] private float _lookMaxDown = 80f;
        [Tooltip("Furthest the light tips up toward the cursor, degrees.")]
        [SerializeField] private float _lookMaxUp = 60f;
        [Tooltip("How fast the light follows the hand while the arm aims it (it is the barrel's own line then); higher is stiffer.")]
        [SerializeField] private float _armedStiffness = 60f;

        private HandheldLight _state;
        private Item _item;
        private MaterialPropertyBlock _lensBlock;
        private Vector3 _modelPosition;
        private Quaternion _modelRotation;
        private Vector3 _modelScale;
        private float _intensity;
        private bool _stateSeen;
        private bool _shownOn;
        private float _switchedAt;
        private bool _shownDark;
        private bool _pressing;
        private Vector3 _lightPosition;
        private Quaternion _lightRotation;
        private Hands _holder;
        private Ragdoll _holderRagdoll;
        private HumanoidLightAim _holderAimer;
        private Quaternion _aim;
        private bool _aiming;
        private readonly LightAimFollower _lookFollower = new();

        /// <summary>The light is switched on (the arm aims a lit one).</summary>
        public bool IsLit => _state != null && _state.IsOn;

        /// <summary>
        /// Where the light sits and which way the item's barrel points as the hand holds it now, world space (the barrel's line
        /// follows the hand, not the light the holder's look has turned): what the aiming arm turns the hand to the spot by.
        /// </summary>
        public void GetBarrel(out Vector3 origin, out Vector3 direction)
        {
            Transform parent = _light.transform.parent;
            origin = parent.TransformPoint(_lightPosition);
            direction = (parent.rotation * _lightRotation) * Vector3.forward;
        }

        /// <summary>
        /// The way the light points from <paramref name="origin"/> to a spot the holder looks at, within the arm's reach round
        /// the body, followed as angles in <paramref name="follower"/> at <see cref="HumanoidLightAim.AimFollowRate"/> and no
        /// faster than <see cref="HumanoidLightAim.AimTurnRate"/> (a spot going round behind the body is one capped turn, not a snap).
        /// </summary>
        public Vector3 FollowToward(LightAimFollower follower, Vector3 origin, Vector3 spot, Vector3 bodyForward, float dt) =>
            follower.Follow(origin, spot, bodyForward, _lookMaxYaw, _lookMaxDown, _lookMaxUp,
                HumanoidLightAim.AimFollowRate, HumanoidLightAim.AimTurnRate, dt);

        private void Awake()
        {
            _state = GetComponent<HandheldLight>();
            _item = GetComponentInParent<Item>();
            _modelPosition = _model.localPosition;
            _modelRotation = _model.localRotation;
            _modelScale = _model.localScale;
            _intensity = _light.intensity;
            _lightPosition = _light.transform.localPosition;
            _lightRotation = _light.transform.localRotation;

            // A copy that never spawns (the inventory icon's preview clone) must not shine.
            _light.enabled = false;
        }

        private void LateUpdate()
        {
            if (!_state.IsSpawned || !_state.IsClientInitialized)
            {
                return;
            }

            bool on = _state.IsOn;
            if (!_stateSeen)
            {
                _stateSeen = true;
                _shownOn = on;
                _switchedAt = Time.time - SettledTime;
            }
            else if (on != _shownOn)
            {
                _shownOn = on;
                _switchedAt = Time.time;
                PlayClick(on);
            }

            float age = Time.time - _switchedAt;
            UpdatePress(age, on);

            float level = Level(age, on);
            if (level > 0f && IsOutOfView(_item, _body))
            {
                level = 0f;
            }

            ShowLevel(level);
        }

        /// <summary>
        /// Whether a light shines nothing: its item is stored out of sight, or its body mesh is hidden with the stowed body
        /// that holds it (a held item is not under the body, so the stow's own switch-off misses its light).
        /// </summary>
        internal static bool IsOutOfView(Item item, Renderer body) =>
            (item != null && !item.IsShown) || RendererHiding.IsHidden(body, RendererHiding.Reason.Stowed);

        private void OnDisable()
        {
            _stateSeen = false;
            _shownDark = false;
            _pressing = false;
            if (_model != null)
            {
                _model.SetLocalPositionAndRotation(_modelPosition, _modelRotation);
                _model.localScale = _modelScale;
            }

            if (_light != null)
            {
                _light.enabled = false;
            }
        }

        private float Level(float age, bool on)
        {
            AnimationCurve curve = on ? _switchOn : _switchOff;
            float end = curve.length > 0 ? curve[curve.length - 1].time : 0f;
            if (age < end)
            {
                return Mathf.Max(0f, curve.Evaluate(age));
            }

            return on ? 1f : 0f;
        }

        private void ShowLevel(float level)
        {
            bool lit = level > 0.001f;
            if (!lit && _shownDark)
            {
                return;
            }

            _shownDark = !lit;
            _light.enabled = lit;
            _light.intensity = _intensity * level;
            ShowLens(level, lit);

            if (lit)
            {
                Aim();
            }
            else
            {
                _aiming = false;
            }
        }

        /// <summary>
        /// In a body's grip the light aims ahead of the body and a little down, swaying with the hand and easing into
        /// turns; the grip alone points it up and across the body. It also stays ahead of the body while the arm
        /// swings, and on this side of a wall the hand reaches into. Lying about, or on a body that is down, it shines
        /// from the lens, where the item points.
        /// </summary>
        private void Aim()
        {
            // Asked every frame, not cached by parent: letting go destroys the grip pivot, and Unity compares a
            // destroyed parent equal to none, so a cache would keep a dropped light following the hand.
            Transform parent = transform.parent;
            Hands holder = parent != null ? parent.GetComponentInParent<Hands>() : null;
            if (holder != _holder)
            {
                _holder = holder;
                _holderRagdoll = holder != null ? holder.GetComponent<Ragdoll>() : null;
                _holderAimer = holder != null ? holder.GetComponent<HumanoidLightAim>() : null;
                _aiming = false;
            }

            Transform lamp = _light.transform;
            if (holder == null || (_holderRagdoll != null && (_holderRagdoll.IsKnockedDown || _holderRagdoll.IsDowned)))
            {
                _aiming = false;
                _lookFollower.Reset();
                lamp.SetLocalPositionAndRotation(_lightPosition, _lightRotation);
                return;
            }

            Transform body = holder.transform;
            Vector3 held = body.InverseTransformPoint(lamp.parent.TransformPoint(_lightPosition));
            Vector3 middle = body.TransformPoint(new Vector3(0f, held.y, 0f));
            held.z = Mathf.Max(held.z, _minimumReachAhead);
            Vector3 position = ShortOfSolid(middle, body.TransformPoint(held), body);

            Quaternion hand = lamp.parent.rotation * _lightRotation;
            Quaternion target;
            if (holder.TryGetLookPoint(out Vector3 look))
            {
                // The holder looks at the cursor (right button held, Help intent): the light shines at the same spot.
                target = Quaternion.LookRotation(FollowToward(_lookFollower, position, look, body.forward, Time.deltaTime), Vector3.up);
            }
            else
            {
                _lookFollower.Reset();
                Quaternion ahead = body.rotation * Quaternion.Euler(_aimPitch, 0f, 0f);
                target = Quaternion.Slerp(ahead, hand, _handSway);
            }

            // The arm aiming it (HumanoidLightAim) turns the hand to the spot: the light is the barrel's own line then, so it
            // goes where the hand goes, in and out of the aim, instead of ahead of it.
            float armed = _holderAimer != null && _holderAimer.Target == this ? _holderAimer.Weight : 0f;
            if (armed > 0.001f)
            {
                target = Quaternion.Slerp(target, hand, armed);
            }

            float stiffness = Mathf.Lerp(_aimStiffness, _armedStiffness, armed);
            _aim = _aiming ? Quaternion.Slerp(_aim, target, 1f - Mathf.Exp(-stiffness * Time.deltaTime)) : target;
            _aiming = true;
            lamp.SetPositionAndRotation(position, _aim);
        }

        /// <summary><paramref name="to"/>, or just short of the first solid thing (not the body) on the way there.</summary>
        private static Vector3 ShortOfSolid(Vector3 from, Vector3 to, Transform body)
        {
            Vector3 way = to - from;
            float distance = way.magnitude;
            if (distance < 0.001f)
            {
                return to;
            }

            Vector3 direction = way / distance;
            int count = Physics.RaycastNonAlloc(from, direction, Hits, distance + WallGap, SolidMask,
                QueryTriggerInteraction.Ignore);
            float nearest = distance + WallGap;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance < nearest && !Hits[i].transform.IsChildOf(body))
                {
                    nearest = Hits[i].distance;
                }
            }

            return from + (direction * Mathf.Min(distance, Mathf.Max(0f, nearest - WallGap)));
        }

        /// <summary>
        /// The lens swaps materials, so a light switched off keeps no property block (which would break SRP batching).
        /// </summary>
        private void ShowLens(float level, bool lit)
        {
            if (!lit)
            {
                _lens.SetPropertyBlock(null);
                _lens.sharedMaterial = _lensOff;
                return;
            }

            _lensBlock ??= new MaterialPropertyBlock();
            _lens.sharedMaterial = _lensOn;
            _lens.GetPropertyBlock(_lensBlock);
            _lensBlock.SetColor(EmissionColorId, _lensGlow * level);
            _lens.SetPropertyBlock(_lensBlock);
        }

        /// <summary>One short press and release: the barrel shortens a little and nods about the grip, with no rebound.</summary>
        private void UpdatePress(float age, bool on)
        {
            if (age >= PressTime)
            {
                if (_pressing)
                {
                    _pressing = false;
                    _model.SetLocalPositionAndRotation(_modelPosition, _modelRotation);
                    _model.localScale = _modelScale;
                }

                return;
            }

            _pressing = true;
            float press = Mathf.Sin(Mathf.PI * age / PressTime);
            float squeeze = (on ? _onSqueeze : _offSqueeze) * press;
            Vector3 stretch = new(1f + squeeze, 1f + squeeze, 1f - squeeze);
            Quaternion rotation = _modelRotation * Quaternion.Euler(_nodDegrees * press, 0f, 0f);
            Vector3 scale = Vector3.Scale(_modelScale, stretch);

            // Keep the grip where it is, so the hand never slides along the item.
            Vector3 pivot = _grip != null ? _grip.localPosition : _modelPosition;
            Vector3 pivotInModel = Quaternion.Inverse(_modelRotation) * (pivot - _modelPosition);
            Vector3 position = pivot - (rotation * Vector3.Scale(pivotInModel, stretch));
            _model.SetLocalPositionAndRotation(position, rotation);
            _model.localScale = scale;
        }

        private void PlayClick(bool on)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audioSubSystem))
            {
                return;
            }

            audioSubSystem.PlayAudioSourceLocal(AudioType.Sfx,
                on ? HandheldLightAudioTrackIds.On : HandheldLightAudioTrackIds.Off, transform.position, null, false,
                on ? _onVolume : _offVolume, Random.Range(0.98f, 1.02f), ClickMinRange, ClickMaxRange);
        }
    }
}
