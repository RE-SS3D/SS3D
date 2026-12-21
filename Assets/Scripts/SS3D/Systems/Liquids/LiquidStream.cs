#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: a stream of liquid drawn as one unbroken arc in its colour, from where it leaves to where it lands: a pee
    /// (cleaning.md §2). Its front runs out along the arc as it starts and its tail falls away after it as it stops, so it is
    /// seen to leave and land. The pressure wavers, so ripples run down it. Its line hangs under the body that makes it, and
    /// goes with it; under that NetworkObject it hides through <see cref="RendererHiding"/>, never
    /// <see cref="Renderer.enabled"/>, which FishNet owns on a host.
    /// </summary>
    public sealed class LiquidStream
    {
        // Points along the arc, and metres across it where it leaves and where it lands.
        private const int Points = 16;
        private const float WidthLeaving = 0.026f;
        private const float WidthLanding = 0.02f;

        // How much its speed wavers, and how fast: what leaves at one moment lands a little shorter or longer than the next.
        private const float Waver = 0.035f;
        private const float WaverRate = 11f;

        private static Material StreamMaterial;

        private readonly Transform _parent;
        private readonly Vector3[] _points = new Vector3[Points];
        private LineRenderer _line;
        private Vector3 _velocity;
        private float _flight;
        private float _started;
        private float _stopped = float.NegativeInfinity;

        public LiquidStream(Transform parent)
        {
            _parent = parent;
        }

        /// <summary>
        /// Starts it: liquid leaving at <paramref name="velocity"/> lands after <paramref name="flight"/> seconds; it stops
        /// on its own after <paramref name="seconds"/>, or at <see cref="End"/>.
        /// </summary>
        public void Begin(Vector3 velocity, float flight, Color colour, float seconds)
        {
            if (!EnsureLine())
            {
                return;
            }

            _velocity = velocity;
            _flight = Mathf.Max(flight, 0.05f);
            _started = Time.time;
            _stopped = _started + seconds;
            _line.startColor = colour;
            _line.endColor = colour;
        }

        /// <summary>
        /// Starts or updates a continuous stream (such as a punctured tank or open tap) whose direction or colour
        /// may change as the vessel moves or empties. Runs until <see cref="End"/> is called.
        /// </summary>
        public void SetFlow(Vector3 velocity, float flight, Color colour)
        {
            if (!EnsureLine())
            {
                return;
            }

            float now = Time.time;
            if (!_line.enabled && _stopped <= now)
            {
                _started = now;
            }

            _velocity = velocity;
            _flight = Mathf.Max(flight, 0.05f);
            _stopped = float.PositiveInfinity;
            _line.startColor = colour;
            _line.endColor = colour;
        }

        /// <summary>True while the line renderer is currently visible.</summary>
        public bool IsVisible => _line != null && _line.enabled;

        /// <summary>Stops it: nothing more leaves, and what is in the air still lands.</summary>
        public void End() => _stopped = Mathf.Min(_stopped, Time.time);

        /// <summary>Each frame: draws the arc from <paramref name="from"/>, where it leaves now.</summary>
        public void Tick(Vector3 from)
        {
            if (_line == null)
            {
                return;
            }

            float now = Time.time;
            float head = Mathf.Min(now - _started, _flight);
            float tail = Mathf.Max(now - _stopped, 0f);
            bool flowing = head > tail;
            RendererHiding.Set(_line, RendererHiding.Reason.EffectIdle, !flowing);
            if (!flowing)
            {
                return;
            }

            Vector3 gravity = Physics.gravity;
            for (int i = 0; i < Points; i++)
            {
                // The liquid t seconds into its flight left t seconds ago, at the speed it had then.
                float t = Mathf.Lerp(tail, head, i / (float)(Points - 1));
                Vector3 velocity = _velocity * (1f + Waver * Mathf.Sin((now - t - _started) * WaverRate));
                _points[i] = from + velocity * t + gravity * (0.5f * t * t);
            }

            _line.SetPositions(_points);
        }

        private bool EnsureLine()
        {
            if (_line != null)
            {
                return true;
            }

            Material material = EnsureMaterial();
            if (material == null || _parent == null)
            {
                return false;
            }

            GameObject holder = new("Liquid Stream");
            holder.transform.SetParent(_parent, false);
            _line = holder.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = Points;
            _line.widthCurve = AnimationCurve.Linear(0f, WidthLeaving, 1f, WidthLanding);
            _line.numCapVertices = 2;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.sharedMaterial = material;
            RendererHiding.Set(_line, RendererHiding.Reason.EffectIdle, true);
            return true;
        }

        // The drops' material, untextured: a stream is one colour across, as a drop is.
        private static Material EnsureMaterial()
        {
            if (StreamMaterial != null)
            {
                return StreamMaterial;
            }

            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || catalog == null || catalog.DropMaterial == null)
            {
                return null;
            }

            StreamMaterial = new Material(catalog.DropMaterial)
            {
                name = "Liquid Stream",
                hideFlags = HideFlags.HideAndDontSave,
                mainTexture = Texture2D.whiteTexture,
            };
            return StreamMaterial;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            StreamMaterial = null;
            return 0;
        }
    }
}
