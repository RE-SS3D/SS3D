using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How a gibbed body looks as it bursts (<see cref="GibRemains"/>) and how bloody its parts are: its materials and
    /// every size, count and speed, tunable in the inspector. Loaded from Resources by name. The intestines' ropes are
    /// tuned on their item prefabs (<see cref="GutRope"/>).
    /// </summary>
    public sealed class GibVfxCatalog : ScriptableObject
    {
        [Header("Materials")]
        [Tooltip("The splats blood drops leave: a SS3D/Station Splat material.")]
        [SerializeField] private Material _bloodSplat;

        [Header("Blood")]
        [Tooltip("Litres in the three pools of blood a burst body leaves on the floor (server): the biggest where it stood, "
                 + "the others thrown out from it. Where a pool spreads to is the floor liquid's (FloorLiquidCatalog).")]
        public Vector3 PoolLitres = new(3.4f, 1.6f, 0.8f);

        [Tooltip("Metres from where the body stood the two smaller pools land, the nearest and the farthest: under about "
                 + "1.3 they run into the biggest at once.")]
        public Vector2 PoolReach = new(1.4f, 2.1f);

        [Tooltip("Drops of blood the burst throws.")]
        public int BurstDrops = 12;

        [Tooltip("Metres a second the drops are thrown at, the slowest and the fastest.")]
        public Vector2 DropSpeed = new(1.5f, 7f);

        [Tooltip("Metres across a drop is, the smallest and the largest.")]
        public Vector2 DropSize = new(0.02f, 0.05f);

        [Tooltip("Metres a second up added to every drop, so the burst goes up and rains down.")]
        public float Lift = 2.5f;

        [Header("Bloodied parts")]
        [Tooltip("How bloody a gibbed body's parts are, 0..1, the least and the most: how much of each part the blotches "
                 + "cover, besides where it was cut off.")]
        public Vector2 GibbedBlood = new(0.3f, 0.55f);

        [Tooltip("How bloody a part cut off a living body is, 0..1.")]
        [Range(0f, 1f)] public float SeveredBlood = 0.12f;

        [Tooltip("Metres from where a part was cut off that its blood soaks solid, fading out to there.")]
        public float CutBloodReach = 0.16f;

        [Header("Spatter")]
        [Tooltip("Metres from a burst body that its blood sprays onto the walls, floor, furniture and items round it: "
                 + "thick close by, thinning out to there, on the side that faced it.")]
        public float SpatterReach = 3f;

        [Tooltip("The most renderers one burst sprays, the nearest first.")]
        public int SpatterMost = 64;

        [Header("Organs and limbs (server)")]
        [Tooltip("Metres a second the organs and limbs are thrown out at, the slowest and the fastest.")]
        public Vector2 PieceSpeed = new(2f, 4.5f);

        [Tooltip("Turns a second the organs and limbs spin at, at most.")]
        public float PieceSpin = 2f;

        [Tooltip("The chance an arm comes off with its hand still on, or a leg with its foot; otherwise they come apart.")]
        [Range(0f, 1f)] public float WholeLimbChance = 0.5f;

        private static GibVfxCatalog _instance;

        public static GibVfxCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<GibVfxCatalog>(nameof(GibVfxCatalog));
                }

                return _instance;
            }
        }


        public Material BloodSplat => _bloodSplat;
    }
}
