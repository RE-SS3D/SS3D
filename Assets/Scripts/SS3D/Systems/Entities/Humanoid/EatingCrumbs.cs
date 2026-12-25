using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Gravity;
using SS3D.Systems.Hunger;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Crumbs falling from the mouth of a body that eats, in the colours of its food (<see cref="CrumbColours"/>; hunger.md §3).
    /// They land on the floor, lie there a moment and fade.
    /// Starts with the eating gesture, which every peer plays, so everyone sees them; a body too full to eat drops none.
    /// </summary>
    /// <remarks>Added at runtime by <see cref="HumanoidLivingController"/>, so no prefab carries it.</remarks>
    public sealed class EatingCrumbs : MonoBehaviour
    {
        private const int CrumbsABurst = 6;
        private const int MostCrumbs = 96;

        // The mouth from the head bone, metres, where the drinking gesture brings the item (ViewerDrinkClip).
        private const float MouthUp = 0.05f;
        private const float MouthAhead = 0.13f;

        /// <summary>Seconds into the gesture of each burst, while the food is at the mouth. A held key starts it over after the third.</summary>
        private static readonly float[] Bursts = { 0.6f, 0.85f, 1.1f, 1.4f, 1.7f };

        // Seconds a crumb lies on the floor, and then takes to fade.
        private const float LieSeconds = 0.5f;
        private const float FadeSeconds = 0.3f;

        // About the fall from the mouth of a standing body, so that the fade, a share of a crumb's life, is near FadeSeconds.
        private const float UsualFallSeconds = 0.6f;

        // Metres across a crumb.
        private static readonly Vector2 Size = new(0.018f, 0.042f);

        // A look only: never draw on Unity's shared Random, which gameplay rolls use.
        private readonly Random _random = new();

        private InteractionController _interactions;
        private HungerController _hunger;
        private Hands _hands;
        private Transform _head;
        private ParticleSystem _emitter;
        private Material _material;
        private Color32[] _colours;
        private float _start;
        private int _next = Bursts.Length;

        /// <summary>Crumbs dropped so far (tests).</summary>
        public int Dropped { get; private set; }

        /// <summary>Gives <paramref name="body"/> its crumbs, once.</summary>
        public static void AddTo(GameObject body)
        {
            if (!body.TryGetComponent(out EatingCrumbs _))
            {
                body.AddComponent<EatingCrumbs>();
            }
        }

        private void Awake()
        {
            _hunger = GetComponent<HungerController>();
            _hands = GetComponent<Hands>();
            Animator animator = GetComponent<Animator>();
            _head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            _interactions = GetComponent<InteractionController>();
            if (_interactions != null)
            {
                _interactions.OnInteractionAnimationPlayed += HandleGesture;
            }
        }

        private void OnDestroy()
        {
            if (_interactions != null)
            {
                _interactions.OnInteractionAnimationPlayed -= HandleGesture;
            }

            if (_material != null)
            {
                Destroy(_material);
            }
        }

        // The colours are taken now: after its last bite the food is gone before the gesture is over.
        private void HandleGesture(int clip, Vector3 point)
        {
            _next = Bursts.Length;
            Hand hand = _hands != null ? _hands.SelectedHand : null;
            Item held = hand != null ? hand.ItemInHand : null;
            if (clip != InteractionAnimation.Drink || held == null || !held.TryGetComponent(out EdibleItemExtension food)
                || _hunger == null || _hunger.IsFull || _head == null || !EnsureEmitter())
            {
                return;
            }

            _colours = System.Array.ConvertAll(food.CrumbColours, CrumbColours.BeforeGrading);
            _start = Time.time;
            _next = 0;
        }

        private void LateUpdate()
        {
            for (; _next < Bursts.Length && Time.time - _start >= Bursts[_next]; _next++)
            {
                Burst();
            }
        }

        private void Burst()
        {
            Vector3 mouth = _head.position + (transform.up * MouthUp) + (transform.forward * MouthAhead);
            ParticleSystem.MainModule main = _emitter.main;
            main.gravityModifier = StationGravity.IsOn ? 1f : 0f;
            for (int i = 0; i < CrumbsABurst; i++)
            {
                Vector3 from = mouth + (Scatter() * 0.035f);
                Vector3 velocity = (transform.forward * 0.3f) + (Vector3.up * 0.25f) + (Scatter() * 0.4f);
                ParticleSystem.EmitParams crumb = new()
                {
                    position = from,
                    velocity = velocity,
                    startSize = Between(Size),
                    startLifetime = FallSeconds(from.y - transform.position.y, velocity.y) + LieSeconds + FadeSeconds,
                    startColor = _colours[_random.Next(_colours.Length)],
                    rotation = Between(new Vector2(0f, 360f)),
                };
                _emitter.Emit(crumb, 1);
            }

            Dropped += CrumbsABurst;
        }

        /// <summary>Seconds to the floor <paramref name="height"/> metres below, thrown up at <paramref name="up"/> metres a second.</summary>
        public static float FallSeconds(float height, float up)
        {
            float gravity = -Physics.gravity.y;
            return (up + Mathf.Sqrt((up * up) + (2f * gravity * Mathf.Max(0f, height)))) / gravity;
        }

        private float Between(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)_random.NextDouble());

        private Vector3 Scatter()
        {
            Vector2 each = new(-1f, 1f);
            return new Vector3(Between(each), Between(each), Between(each));
        }

        // Under the body, so what hides the body from view hides its crumbs, but left behind as it walks on.
        private bool EnsureEmitter()
        {
            if (_emitter != null)
            {
                return true;
            }

            // Untextured, the debris sprites' shader draws small square flakes in the particle's own colour.
            Shader shader = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ? null : Resources.Load<Shader>("StructuralDamage/DebrisSprite");
            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            _material = new Material(shader) { name = "Crumbs", hideFlags = HideFlags.HideAndDontSave };
            GameObject host = new("Crumbs");
            host.transform.SetParent(transform, false);
            _emitter = host.AddComponent<ParticleSystem>();
            _emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _emitter.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MostCrumbs;
            ParticleSystem.EmissionModule emission = _emitter.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = _emitter.shape;
            shape.enabled = false;

            // The floor under the body's feet, as this object sits there: the world's colliders would catch crumbs on the body.
            ParticleSystem.CollisionModule floor = _emitter.collision;
            floor.enabled = true;
            floor.type = ParticleSystemCollisionType.Planes;
            floor.AddPlane(host.transform);
            floor.bounce = 0f;
            floor.dampen = 1f;

            // Spin goes with speed, so a crumb lies still once it lands.
            ParticleSystem.RotationBySpeedModule spin = _emitter.rotationBySpeed;
            spin.enabled = true;
            spin.range = new Vector2(0.2f, 2f);
            spin.z = new ParticleSystem.MinMaxCurve(7f, AnimationCurve.Linear(0f, 0f, 1f, -1f), AnimationCurve.Linear(0f, 0f, 1f, 1f));

            ParticleSystem.ColorOverLifetimeModule fade = _emitter.colorOverLifetime;
            fade.enabled = true;
            float fades = 1f - (FadeSeconds / (UsualFallSeconds + LieSeconds + FadeSeconds));
            Gradient gradient = new();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fades), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ParticleSystemRenderer flakes = host.GetComponent<ParticleSystemRenderer>();
            flakes.renderMode = ParticleSystemRenderMode.Billboard;
            flakes.sharedMaterial = _material;
            flakes.shadowCastingMode = ShadowCastingMode.Off;
            flakes.receiveShadows = false;
            _emitter.Play();
            return true;
        }
    }
}
