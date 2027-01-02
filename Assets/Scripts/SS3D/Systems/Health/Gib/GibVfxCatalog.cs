#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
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

        [Tooltip("The blood that stands in the body's shape and falls: a SS3D/Station Blood Fall material.")]
        [SerializeField] private Material _bloodFall;

        [Tooltip("The chunks' material, with GPU instancing on.")]
        [SerializeField] private Material _chunkMaterial;

        [Header("Blood")]
        [Tooltip("Litres in the three pools of blood a burst body leaves on the floor (server): the biggest where it stood, "
                 + "the others thrown out from it. Where a pool spreads to is the floor liquid's (FloorLiquidCatalog).")]
        public Vector3 PoolLitres = new(3.4f, 1.6f, 0.8f);

        [Tooltip("Metres from where the body stood the two smaller pools land, the nearest and the farthest: under about "
                 + "1.3 they run into the biggest at once.")]
        public Vector2 PoolReach = new(1.4f, 2.1f);

        [Tooltip("Seconds after the burst the pools are poured, as the falling blood comes down: the biggest, then the two "
                 + "smaller ones.")]
        public Vector2 PoolDelay = new(0.25f, 0.45f);

        [Tooltip("Seconds until the last of the falling blood lets go of the body's shape. It all hangs for the first quarter of "
                 + "this, then comes away a strand at a time.")]
        public float FallHold = 0.32f;

        [Tooltip("Seconds the fallen blood takes to spread and thin away once it is on the floor, as the pools take over.")]
        public float FallRunOut = 0.35f;

        [Tooltip("Drops of blood the burst throws.")]
        public int BurstDrops = 12;

        [Tooltip("Metres a second the drops are thrown at, the slowest and the fastest.")]
        public Vector2 DropSpeed = new(1.5f, 7f);

        [Tooltip("Metres across a drop is, the smallest and the largest.")]
        public Vector2 DropSize = new(0.02f, 0.05f);

        [Tooltip("Metres a second up added to every drop, so the burst goes up and rains down.")]
        public float Lift = 2.5f;

        [Header("Chunks")]
        [Tooltip("Shapes of the chunks of meat, any size: each is scaled to Chunk Size.")]
        [SerializeField] private Mesh[] _meatChunks = System.Array.Empty<Mesh>();

        [Tooltip("Shapes of the paler, pinker chunks, like brain matter.")]
        [SerializeField] private Mesh[] _brainChunks = System.Array.Empty<Mesh>();

        [Tooltip("Chunks one burst throws. The latest 352 are kept, so more here keeps fewer bodies' chunks lying.")]
        public int Chunks = 44;

        [Tooltip("The share of them that are brain, 0..1.")]
        [Range(0f, 1f)] public float BrainShare = 0.22f;

        [Tooltip("Metres across a chunk is, the smallest and the largest; most are small.")]
        public Vector2 ChunkSize = new(0.06f, 0.2f);

        [Tooltip("Metres a second the chunks are thrown at, the slowest and the fastest.")]
        public Vector2 ChunkSpeed = new(2.5f, 9f);

        [Tooltip("Turns a second a chunk tumbles at, at most.")]
        public float ChunkSpin = 3f;

        [Tooltip("How thick a chunk is left once it has hit something, as a share of what it was.")]
        [Range(0.1f, 1f)] public float ChunkFlat = 0.55f;

        [Tooltip("How bloody the chunks are, 0..1: how much of each the blotches cover.")]
        [Range(0f, 1f)] public float ChunkBlood = 0.45f;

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

        [Header("Dusted")]
        [Tooltip("How a dusted person turns to ash, and the skeleton they leave.")]
        [SerializeField] private DustCatalog _dust;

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

        public Material BloodFall => _bloodFall;

        public DustCatalog Dust => _dust;

        public Material ChunkMaterial => _chunkMaterial;

        public IReadOnlyList<Mesh> MeatChunks => _meatChunks;

        public IReadOnlyList<Mesh> BrainChunks => _brainChunks;
    }
}
