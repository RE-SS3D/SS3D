using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// How well this player's own ears work (audio.md §4): a bang deafens them and shock dulls them. Every sound of the world is
    /// heard through it, on top of the walls and the air between; the body's own sounds are not. <c>SensesView</c> sets it.
    /// </summary>
    public static class LocalHearing
    {
        /// <summary>Hearing left to the deaf: a dull thump of whatever is loud.</summary>
        public const float LeftWhenDeaf = 0.1f;

        /// <summary>Hearing goes this fast, so the bang that takes it is still heard.</summary>
        private const float FollowSeconds = 0.25f;

        /// <summary>1 with ears that work, down to <see cref="LeftWhenDeaf"/>: multiplies what the air lets through.</summary>
        [SessionScoped]
        public static float Factor { get; private set; } = 1f;

        /// <summary>What is left of the hearing at this <paramref name="loss"/>, 0 to 1.</summary>
        public static float FactorAt(float loss) => Mathf.Lerp(1f, LeftWhenDeaf, loss);

        /// <summary>Moves <see cref="Factor"/> toward what <paramref name="loss"/> leaves.</summary>
        public static void Follow(float loss, float seconds) =>
            Factor = Mathf.MoveTowards(Factor, FactorAt(loss), seconds / FollowSeconds);

        /// <summary>Another body, or none: its ears work.</summary>
        public static void Clear() => Factor = 1f;

        /// <summary>The body whose ears they were clears it when it goes (<c>SensesView.Stop</c>); a dulled one left is a leak.</summary>
        [SessionReset(StateScope.Session)]
        private static int ResetStatics()
        {
            int found = Factor < 1f ? 1 : 0;
            Clear();
            return found;
        }
    }
}
