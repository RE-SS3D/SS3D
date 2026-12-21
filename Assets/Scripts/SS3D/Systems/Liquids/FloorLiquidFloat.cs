using System;
using SS3D.Systems.Gravity;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: without gravity the floor liquid lifts off and hovers over where it lies (Documents/design/gravity.md §2). It is
    /// only a look. The liquid stays on its tile, and <c>StationLiquid.shader</c> deforms the pools' own meshes by one number,
    /// how far they have lifted (<c>_LiquidFloat</c>): it swells each into a lens that bobs and wobbles in place. This eases
    /// that number as gravity goes and comes back, and draws the pools' shadows and undersides before their tops, and the drops
    /// and specks round them (<see cref="FloorLiquidDroplets"/>). A spill's drops in the air fall or hang with it
    /// (<see cref="LiquidDrops.Weigh"/>).
    /// </summary>
    internal sealed class FloorLiquidFloat : IDisposable
    {
        /// <summary>How far (m) over its floor a hovering pool can be drawn: its bounds reach that much higher.</summary>
        internal const float Headroom = 1.2f;

        // It springs up past its height once and settles; coming back, it drops. Per second squared, in lifts.
        private const float LiftSpring = 7f;
        private const float LiftDamping = 3f;
        private const float DropPull = 16f;
        private const float LongestStep = 0.05f;

        private static readonly int FloatId = Shader.PropertyToID("_LiquidFloat");
        private static readonly int LayerId = Shader.PropertyToID("_FloatLayer");
        private static readonly int HeightId = Shader.PropertyToID("_FloatHeight");

        private readonly FloorLiquidDroplets _droplets = new();
        private Material _shadow;
        private Material _underside;
        private float _lift;
        private float _speed;

        /// <summary>How high (m) over its floor a pool hovers once it has lifted, on average.</summary>
        internal static float Height
        {
            get
            {
                FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
                return catalog != null && catalog.Material != null ? catalog.Material.GetFloat(HeightId) : 0f;
            }
        }

        /// <summary>How high (m) over its floor the liquid hovers now, on average: what is drawn on it stands that much higher.</summary>
        internal static float Hover
        {
            get
            {
                float lift = Shader.GetGlobalVector(FloatId).x;
                return lift > 0f ? lift * Height : 0f;
            }
        }

        /// <summary>How far the liquid has lifted: 0 lying, 1 hovering, a little over as it springs up.</summary>
        public float Lift => _lift;

        public void Tick(float seconds)
        {
            float step = Mathf.Min(seconds, LongestStep);
            bool weightless = !StationGravity.IsOn;
            LiquidDrops.Weigh(weightless);
            if (weightless)
            {
                _speed += (((1f - _lift) * LiftSpring) - (_speed * LiftDamping)) * step;
                _lift = Mathf.Max(0f, _lift + (_speed * step));
            }
            else if (_lift > 0f)
            {
                _speed -= DropPull * step;
                _lift = Mathf.Max(0f, _lift + (_speed * step));
                _speed = _lift > 0f ? _speed : 0f;
            }

            Shader.SetGlobalVector(FloatId, new Vector4(_lift, 0f, 0f, 0f));
        }

        /// <summary>
        /// Draws what a hovering pool has besides its top, which is the liquid's usual draw: its shadow and underside, under the
        /// top in the queue, and its drops, over it.
        /// </summary>
        public void Draw()
        {
            Material top = FloorLiquidCatalog.Instance != null ? FloorLiquidCatalog.Instance.Material : null;
            if (_lift <= 0f || top == null)
            {
                return;
            }

            FloorLiquidMeshes.Draw(LayerOf(ref _shadow, top, 2), Headroom);
            FloorLiquidMeshes.Draw(LayerOf(ref _underside, top, 1), Headroom);
            _droplets.Draw(FloorLiquidCatalog.Instance);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(FloatId, Vector4.zero);
            _droplets.Dispose();
            UnityEngine.Object.Destroy(_shadow);
            UnityEngine.Object.Destroy(_underside);
        }

        /// <summary>A material as another layer of itself, drawn before it. Copied each frame, so tuning the material tunes it too.</summary>
        internal static Material LayerOf(ref Material layer, Material top, int number)
        {
            if (layer == null)
            {
                layer = new Material(top) { name = $"{top.name} float layer {number}", hideFlags = HideFlags.DontSave };
            }
            else
            {
                layer.CopyPropertiesFromMaterial(top);
            }

            layer.SetFloat(LayerId, number);
            layer.renderQueue = top.renderQueue - number;
            return layer;
        }
    }
}
