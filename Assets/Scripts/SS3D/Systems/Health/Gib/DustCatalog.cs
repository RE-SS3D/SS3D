using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How a dusted person turns to ash (<see cref="DustAway"/>) and what is left of them (<see cref="HumanSkeleton"/>),
    /// tunable in the inspector. <see cref="GibVfxCatalog.Dust"/> is the one in use.
    /// </summary>
    public sealed class DustCatalog : ScriptableObject
    {
        [Tooltip("The body a dusted person leaves.")]
        [SerializeField] private HumanSkeleton _skeleton;

        [Tooltip("The person as they crumble, and the flakes they come off in: a SS3D/Station Dust Away material.")]
        [SerializeField] private Material _dust;

        [Tooltip("Seconds the skeleton keeps its person's pose before it drops (server).")]
        public float StandSeconds = 1.15f;

        [Tooltip("Seconds from the first flake coming off the head to the last off the feet.")]
        public float CrumbleSeconds = 1.1f;

        [Tooltip("Seconds a flake drifts before it has worn away, at most.")]
        public float FlakeSeconds = 1.6f;

        [Tooltip("Flakes for each square metre of skin and cloth: a clothed person is about three.")]
        public float FlakesPerMetre = 750f;

        [Tooltip("The most flakes of one person.")]
        public int MostFlakes = 3000;

        [Tooltip("Metres across a flake is, the smallest and the largest; most are small.")]
        public Vector2 FlakeSize = new(0.014f, 0.042f);

        [Tooltip("Metres a second the flakes are carried off to one side, and up.")]
        public Vector2 Drift = new(1.15f, 0.5f);

        public HumanSkeleton Skeleton => _skeleton;

        public Material Dust => _dust;
    }
}
