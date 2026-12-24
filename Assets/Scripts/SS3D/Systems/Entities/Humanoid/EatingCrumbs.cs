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
    /// Starts with the eating gesture, which every peer plays, so everyone sees them; a body too full to eat drops none.
    /// </summary>
    /// <remarks>Added at runtime by <see cref="HumanoidLivingController"/>, so no prefab carries it.</remarks>
    public sealed class EatingCrumbs : MonoBehaviour
    {
        private const int CrumbsABurst = 6;
        private const int MostCrumbs = 64;

        // The mouth from the head bone, metres, where the drinking gesture brings the item (ViewerDrinkClip).
        private const float MouthUp = 0.05f;
        private const float MouthAhead = 0.13f;

        /// <summary>Seconds into the gesture of each burst, while the food is at the mouth. A held key starts it over after the third.</summary>
        private static readonly float[] Bursts = { 0.6f, 0.85f, 1.1f, 1.4f, 1.7f };

        // Metres across a crumb, and seconds it falls: about the time to the floor.
        private static readonly Vector2 Size = new(0.018f, 0.042f);
        private static readonly Vector2 Life = new(0.45f, 0.7f);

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
                ParticleSystem.EmitParams crumb = new()
                {
                    position = mouth + (Scatter() * 0.035f),
                    velocity = (transform.forward * 0.3f) + (Vector3.up * 0.25f) + (Scatter() * 0.4f),
                    startSize = Between(Size),
                    startLifetime = Between(Life),
                    startColor = _colours[_random.Next(_colours.Length)],
                    rotation = Between(new Vector2(0f, 360f)),
                    angularVelocity = Between(new Vector2(-400f, 400f)),
                };
                _emitter.Emit(crumb, 1);
            }

            Dropped += CrumbsABurst;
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
            ParticleSystem.SizeOverLifetimeModule size = _emitter.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));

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
