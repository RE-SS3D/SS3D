using System;
using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    internal enum EntropyFactorKind
    {
        Size,
        Cognitive,
        Cyclomatic,
        Responsibilities,
        Nesting,
        MethodLength,
        Parameters,
        Coupling,
        State,
    }

    internal sealed class EntropyFactor
    {
        public EntropyFactorKind Kind;
        public string Label;
        public int Value;
        public float Fine;
        public float Bad;
        public float Weight;

        /// <summary>0 at or under <see cref="Fine"/>, 1 at or over <see cref="Bad"/>.</summary>
        public float Level;

        public string Finding;
    }

    internal sealed class EntropyResult
    {
        /// <summary>0 to 100: how much of the class works against whoever reads it next.</summary>
        public float Score;

        public readonly List<EntropyFactor> Factors = new();

        public EntropyFactor Get(EntropyFactorKind kind)
        {
            return Factors[(int)kind];
        }
    }

    /// <summary>
    /// Turns a class's metrics into one entropy score. Each factor rises from 0 at its "fine" value to 1 at its "bad"
    /// one; the score blends their weighted mean with the worst of them, so one dreadful method still shows.
    /// Thresholds and weights are here to tune.
    /// </summary>
    internal static class EntropyScore
    {
        private const float MeanShare = 0.6f;
        private const float WorstShare = 1f - MeanShare;

        // A factor at this level or above earns a line in the findings.
        public const float FindingLevel = 0.01f;

        private readonly struct Spec
        {
            public readonly string Label;
            public readonly float Fine;
            public readonly float Bad;
            public readonly float Weight;

            public Spec(string label, float fine, float bad, float weight)
            {
                Label = label;
                Fine = fine;
                Bad = bad;
                Weight = weight;
            }
        }

        // In EntropyFactorKind order.
        private static readonly Spec[] Specs =
        {
            new("Size", 300f, 1500f, 1f),
            new("Cognitive complexity", 15f, 50f, 1.5f),
            new("Cyclomatic complexity", 10f, 35f, 0.5f),
            new("Responsibilities", 1f, 4f, 1.5f),
            new("Nesting", 3f, 6f, 0.75f),
            new("Longest method", 40f, 150f, 0.75f),
            new("Parameters", 4f, 8f, 0.5f),
            new("Coupling", 10f, 40f, 1f),
            new("Fields", 12f, 40f, 0.5f),
        };

        public static string LabelOf(EntropyFactorKind kind)
        {
            return Specs[(int)kind].Label;
        }

        public static EntropyResult Score(ClassMetrics metrics)
        {
            EntropyResult result = new();
            float weighted = 0f;
            float weights = 0f;
            float worst = 0f;

            foreach (EntropyFactorKind kind in (EntropyFactorKind[])Enum.GetValues(typeof(EntropyFactorKind)))
            {
                Spec spec = Specs[(int)kind];
                int value = ValueOf(metrics, kind);
                float level = Math.Clamp((value - spec.Fine) / (spec.Bad - spec.Fine), 0f, 1f);

                EntropyFactor factor = new()
                {
                    Kind = kind,
                    Label = spec.Label,
                    Value = value,
                    Fine = spec.Fine,
                    Bad = spec.Bad,
                    Weight = spec.Weight,
                    Level = level,
                };

                factor.Finding = level >= FindingLevel ? Describe(metrics, factor) : null;
                result.Factors.Add(factor);
                weighted += level * spec.Weight;
                weights += spec.Weight;
                worst = Math.Max(worst, level);
            }

            result.Score = 100f * (MeanShare * weighted / weights + WorstShare * worst);

            return result;
        }

        private static int ValueOf(ClassMetrics metrics, EntropyFactorKind kind)
        {
            switch (kind)
            {
                case EntropyFactorKind.Size:
                    return metrics.CodeLines;
                case EntropyFactorKind.Cognitive:
                    return metrics.CognitiveMax;
                case EntropyFactorKind.Cyclomatic:
                    return metrics.CyclomaticMax;
                case EntropyFactorKind.Responsibilities:
                    return metrics.Responsibilities;
                case EntropyFactorKind.Nesting:
                    return metrics.MaxNesting;
                case EntropyFactorKind.MethodLength:
                    return metrics.LongestMethod;
                case EntropyFactorKind.Parameters:
                    return metrics.MaxParameters;
                case EntropyFactorKind.Coupling:
                    return metrics.Efferent;
                case EntropyFactorKind.State:
                    return metrics.FieldCount;
                default:
                    return 0;
            }
        }

        private static string Describe(ClassMetrics metrics, EntropyFactor factor)
        {
            int fine = (int)factor.Fine;

            switch (factor.Kind)
            {
                case EntropyFactorKind.Size:
                    return $"{factor.Value} lines of code, over {fine}: split it before it outgrows one head.";
                case EntropyFactorKind.Cognitive:
                    return $"{metrics.MostCognitive.Name} has cognitive complexity {factor.Value} (aim under {fine}).";
                case EntropyFactorKind.Cyclomatic:
                    return $"{metrics.MostCyclomatic.Name} has {factor.Value} paths through it.";
                case EntropyFactorKind.Responsibilities:
                    return $"{factor.Value} groups of members share no state or calls: each could be its own class.";
                case EntropyFactorKind.Nesting:
                    return $"{metrics.DeepestNesting.Name} nests {factor.Value} levels deep.";
                case EntropyFactorKind.MethodLength:
                    return $"{metrics.Longest.Name} runs {factor.Value} lines.";
                case EntropyFactorKind.Parameters:
                    return $"{metrics.MostParameters.Name} takes {factor.Value} parameters.";
                case EntropyFactorKind.Coupling:
                    return $"Names {factor.Value} other project types (over {fine}).";
                case EntropyFactorKind.State:
                    return $"Keeps {factor.Value} fields of state.";
                default:
                    return null;
            }
        }
    }
}
