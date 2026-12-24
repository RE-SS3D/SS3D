using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>How a tracer's line bends away from the shot's straight path.</summary>
    public enum TracerShape
    {
        Straight = 0,
        /// <summary>Side to side.</summary>
        Wave = 1,
        /// <summary>A corkscrew round the path.</summary>
        Spiral = 2,
        /// <summary>A jagged, restless line.</summary>
        Crackle = 3,
    }

    /// <summary>
    /// A gun's tracer, or the light replacer's beam, and how it looks: each ballistic shot draws a line (<see cref="BulletTracerVfx"/>) that runs from the muzzle
    /// to where the round went, bent by its <see cref="Shape"/>, with an optional shell of disturbed air round it and a wake left
    /// behind. Presentation only: the shot is a hitscan and has already landed, along the straight path. The inspector previews it
    /// in the Scene view while the gun's prefab is open.
    /// </summary>
    [RequireComponent(typeof(RangedItemExtension))]
    public sealed class ShotTracer : MonoBehaviour
    {
        [Header("Line")]
        [Tooltip("Colour along the line, tail on the left and head on the right.")]
        [SerializeField] private Gradient _lineColor = DefaultColor();
        [Tooltip("Width of the line, in metres.")]
        [SerializeField] private float _width = 0.03f;
        [Tooltip("Share of the width along the line, tail on the left and head on the right: flat is an even line.")]
        [SerializeField] private AnimationCurve _widthProfile = AnimationCurve.Constant(0f, 1f, 1f);
        [Tooltip("How soft the edges are: 0 is a hard line, 1 fades all the way from the middle.")]
        [Range(0f, 1f)] [SerializeField] private float _softness = 0.3f;
        [Tooltip("Above 1 the line is brighter than white, which glows where bloom is on.")]
        [Range(1f, 8f)] [SerializeField] private float _brightness = 1f;

        [Header("Flight")]
        [Tooltip("Length of the line, in metres.")]
        [SerializeField] private float _length = 2.8f;
        [Tooltip("How fast the line travels, in metres per second.")]
        [SerializeField] private float _speed = 90f;
        [Tooltip("How much length, speed and bend differ from one shot to the next, as a share of them.")]
        [Range(0f, 0.5f)] [SerializeField] private float _variation;

        [Header("Shape")]
        [SerializeField] private TracerShape _shape = TracerShape.Straight;
        [Tooltip("How far the line strays from the path, in metres.")]
        [SerializeField] private float _amplitude = 0.07f;
        [Tooltip("Metres from one bend to the next.")]
        [SerializeField] private float _wavelength = 0.5f;
        [Tooltip("How fast the pattern turns or jumps, in times per second. 0 hangs it still in the air.")]
        [SerializeField] private float _spin = 4f;
        [Tooltip("0 keeps the head on the true path and bends only what trails it; 1 bends the whole line alike.")]
        [Range(0f, 1f)] [SerializeField] private float _headWobble;

        [Header("Air shell")]
        [Tooltip("A sleeve of disturbed air round the line.")]
        [SerializeField] private bool _airShell;
        [Tooltip("Width of the shell, in metres.")]
        [SerializeField] private float _shellWidth = 0.22f;
        [Tooltip("The shell's outline along the line, tail on the left and head on the right.")]
        [SerializeField] private AnimationCurve _shellProfile = DefaultShellProfile();
        [Tooltip("Tint of the shell; its alpha is how much of it shows. Alpha 0 leaves only the bending of what is behind.")]
        [SerializeField] private Color _shellColor = new(0.8f, 0.88f, 1f, 0.18f);
        [Tooltip("0 tints the whole shell, 1 only its rim.")]
        [Range(0f, 1f)] [SerializeField] private float _shellRim = 0.85f;
        [Tooltip("How much the shell bends what is behind it, like heat haze.")]
        [Range(0f, 1f)] [SerializeField] private float _shellDistortion = 0.5f;

        [Header("Wake")]
        [Tooltip("How long the path stays behind the shot as it fades, in seconds. 0 leaves none.")]
        [Range(0f, 1.5f)] [SerializeField] private float _wakeSeconds;
        [Tooltip("Width of the wake where it is fresh, in metres.")]
        [SerializeField] private float _wakeWidth = 0.03f;
        [Tooltip("How many times wider the wake has grown by the time it is gone.")]
        [SerializeField] private float _wakeSpread = 2.5f;
        [SerializeField] private Color _wakeColor = new(0.85f, 0.85f, 0.85f, 0.35f);

        public Gradient LineColor => _lineColor;

        public float Width => _width;

        public AnimationCurve WidthProfile => _widthProfile;

        public float Softness => _softness;

        public float Brightness => _brightness;

        public float Length => _length;

        public float Speed => _speed;

        public float Variation => _variation;

        public TracerShape Shape => _shape;

        public float Amplitude => _amplitude;

        public float Wavelength => _wavelength;

        public float Spin => _spin;

        public float HeadWobble => _headWobble;

        public bool AirShell => _airShell;

        public float ShellWidth => _shellWidth;

        public AnimationCurve ShellProfile => _shellProfile;

        public Color ShellColor => _shellColor;

        public float ShellRim => _shellRim;

        public float ShellDistortion => _shellDistortion;

        public float WakeSeconds => _wakeSeconds;

        public float WakeWidth => _wakeWidth;

        public float WakeSpread => _wakeSpread;

        public Color WakeColor => _wakeColor;

        public void Show(Vector3 from, Vector3 to) => BulletTracerVfx.Play(this, from, to);

        private static Gradient DefaultColor()
        {
            Gradient gradient = new();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.65f, 0.2f), 0f), new GradientColorKey(new Color(1f, 0.9f, 0.55f), 1f) },
                new[] { new GradientAlphaKey(0.5f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        // A bullet's outline: narrow behind, widest just back from the nose.
        private static AnimationCurve DefaultShellProfile() =>
            new(new Keyframe(0f, 0.15f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0.5f));
    }
}
