using System;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// All that sets one kind of drug apart once a body needs it (chemistry.md §8c): what it is called, what the body reads, and
    /// what each stage of going without does. They are listed in <see cref="Addiction.Profiles"/>; a new kind is one more there.
    /// </summary>
    public sealed class AddictionProfile
    {
        // By stage, 0 being none of it.
        private readonly string[] _lines;
        private readonly float[] _shake;
        private readonly float[] _coughs;
        private readonly float[] _vomits;

        /// <param name="lines">What the body reads once it is over it, then as each stage sets in.</param>
        /// <param name="shake">0–1 at each stage from the first: how hard the body shakes.</param>
        /// <param name="coughs">Seconds between coughs on average at each stage from the first, 0 for none; null for never.</param>
        /// <param name="vomits">The same for vomiting.</param>
        public AddictionProfile(AddictionKind kind, string name, string[] lines, float[] shake, float[] coughs = null, float[] vomits = null)
        {
            Kind = kind;
            Name = name;
            _lines = lines;
            _shake = shake;
            _coughs = coughs;
            _vomits = vomits;
        }

        public AddictionKind Kind { get; }

        /// <summary>What the scanner calls it.</summary>
        public string Name { get; }

        /// <summary>What the body reads as its withdrawal reaches <paramref name="stage"/>, 0 being over it.</summary>
        public string LineAt(int stage) => _lines[Math.Clamp(stage, 0, Addiction.WorstStage)];

        /// <summary>0–1: how hard the body shakes.</summary>
        public float ShakeAt(int stage) => At(_shake, stage);

        /// <summary>Seconds between coughs on average, or infinity.</summary>
        public float CoughEverySeconds(int stage) => Every(_coughs, stage);

        /// <summary>Seconds between vomits on average, or infinity.</summary>
        public float VomitEverySeconds(int stage) => Every(_vomits, stage);

        private static float Every(float[] seconds, int stage) => At(seconds, stage) is > 0f and var every ? every : float.PositiveInfinity;

        private static float At(float[] byStage, int stage) => byStage == null || stage <= 0 ? 0f : byStage[Math.Min(stage, Addiction.WorstStage) - 1];
    }
}
