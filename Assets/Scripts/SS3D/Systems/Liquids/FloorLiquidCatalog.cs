#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// How liquid on the floor tiles moves (the server's <see cref="FloorLiquidTiles"/>) and how it is drawn (every
    /// client's <see cref="FloorLiquidView"/>), for every kind alike: its numbers are blood's, and each kind's traits
    /// (<see cref="SS3D.Systems.Substances.FloorLiquidTraits"/>) are in times them. Loaded from
    /// <c>Resources/FloorLiquidCatalog</c>.
    /// </summary>
    public sealed class FloorLiquidCatalog : ScriptableObject
    {
        [Tooltip("SS3D/Station Liquid material every liquid is drawn with; what differs between them comes with the mesh.")]
        [FormerlySerializedAs("_blood")] [SerializeField] private Material _material;

        [Tooltip("SS3D/Station Liquid Ball material of the balls the map editor floats over the floor.")]
        [SerializeField] private Material _ballMaterial;

        [Tooltip("SS3D/Station Floor Mark material of every footprint and drip.")]
        [SerializeField] private Material _markMaterial;

        [Tooltip("Particle material of the drops a spill throws (LiquidDrops): tinted by each drop's colour.")]
        [SerializeField] private Material _dropMaterial;

        [Tooltip("SS3D/Station Foam material of the cleaner grenade's heaps of foam (CleanerFoamHeaps).")]
        [SerializeField] private Material _foamMaterial;

        [Tooltip("SS3D/Station Liquid Droplets material of the drops and specks round a hovering pool (FloorLiquidDroplets).")]
        [SerializeField] private Material _dropletMaterial;

        [Header("Flow (server)")]
        [Tooltip("Litres a tile keeps as a film, of a liquid one thick: what it holds over this runs on to the tiles beside it.")]
        public float FilmLitres = 1.2f;

        [Tooltip("Share of the difference between two tiles that runs through their edge in a step (0.2 s), before the "
                 + "edge's own pace (0.5 to 1.5). Over 0.16 a tile can give away more than it holds.")]
        [Range(0.01f, 0.16f)] public float Flow = 0.12f;

        [Header("Wind (server)")]
        [Tooltip("Wind slower than this, in metres per second, leaves liquid where it lies.")]
        public float WindFrom = 0.4f;

        [Tooltip("How fast wind drives liquid over the floor, its film too: metres per second in wind 1 m/s over that, "
                 + "twice as fast in wind 4 m/s over it.")]
        public float WindPull = 0.5f;

        [Header("Look (clients)")]
        [Tooltip("Metres thick the liquid lies: how much floor a litre covers.")]
        public float Thickness = 0.001f;

        [Tooltip("Metres deep the middle of a tile's liquid is drawn; its edge is cut at the material's edge depth.")]
        public float PeakDepth = 0.0025f;

        [Tooltip("Metres across the liquid on one tile can lie at the most, however much it holds.")]
        public float MostReach = 0.9f;

        [Tooltip("Metres a tile's liquid stands higher for each litre it holds over its film (Film Litres): a spill stands "
                 + "tall until it runs out, and a closed room fills up.")]
        public float LevelPerLitre = 0.04f;

        [Tooltip("Metres high the liquid on one tile can stand at the most, however much it holds: 1.89 is a little over a "
                 + "standing body's head (1.8 m), so a flooded room can close over someone.")]
        public float MostLevel = 1.89f;

        [Tooltip("Litres over its film the deepest tile must hold for all moving liquid to spread again in the same step; "
                 + "twice this, a third time, and so on. A lot of liquid runs out fast, as a wave. 0 turns it off.")]
        public float FastSpreadLitres = 3f;

        [Tooltip("Times a step liquid spreads at the most while a lot of it runs (1: no faster than a puddle).")]
        [Range(1, 12)] public int MostSpreads = 8;

        [Tooltip("Metres a second liquid is drawn running toward an open neighbour for each litre over its film it holds more "
                 + "than that neighbour: the wind's bands ride along it and its mound draws out down it, so liquid running out "
                 + "is seen going. A level pool holds still. 0 turns it off.")]
        public float FlowRunPerLitre = 0.3f;

        [Tooltip("Litres more than a neighbour a tile must hold over its film (and 5% of what it holds besides), while it is still changing, before it is "
                 + "drawn running toward it: smaller differences in a settled pool hold still.")]
        public float FlowFromLitres = 0.4f;

        [Tooltip("Seconds the drawn liquid takes to catch up with the server's: how fast a pool spreads on screen.")]
        public float Ease = 0.35f;

        [Tooltip("How much longer a tile's liquid is drawn along a strong wind (0: as round as in still air).")]
        public float WindStretch = 0.7f;

        [Header("Wading (clients)")]
        [Tooltip("Share of its speed a body keeps wading through liquid as deep as Deepest Wade Level or deeper; shallower "
                 + "slows it less, and a film not at all.")]
        [Range(0.05f, 1f)] public float DeepestWadeSpeed = 0.4f;

        [Tooltip("Metres of liquid a body wades slowest through: 0.9 is belly deep. Deeper slows it no more.")]
        public float DeepestWadeLevel = 0.9f;

        [Header("Floating items (server)")]
        [Tooltip("Kilograms a loose item may weigh at most and still float on deep liquid; heavier ones sink and stay on the "
                 + "floor. Only items no bigger than Normal float.")]
        public float FloatsUnder = 1f;

        [Tooltip("Metres the liquid must stand over its film before items float on it. Shallower than an item sits, it rests "
                 + "on the floor anyway.")]
        public float FloatFrom = 0.02f;

        [Tooltip("Metres a second a floating item drifts for each metre its tile's liquid stands over a neighbour's: it rides "
                 + "a flood out as it runs, and lies still on a level one.")]
        public float FloatDrift = 4f;

        [Tooltip("Metres a floating item bobs up and down on the surface.")]
        public float FloatBob = 0.012f;

        [Header("Drips")]
        [Tooltip("How wide a drip is drawn, in times the width its litres cover: the drops flung past its rim are in it.")]
        public float DripSpread = 1.9f;

        private static FloorLiquidCatalog _instance;

        public Material Material => _material;

        public Material BallMaterial => _ballMaterial;

        public Material MarkMaterial => _markMaterial;

        public Material DropMaterial => _dropMaterial;

        public Material FoamMaterial => _foamMaterial;

        public Material DropletMaterial => _dropletMaterial;

        public static FloorLiquidCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
                }

                return _instance;
            }
        }
    }
}
