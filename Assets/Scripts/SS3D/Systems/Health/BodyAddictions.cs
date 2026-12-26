using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: what one body is hooked on and how badly it goes without (<see cref="Addiction"/>), stepped by
    /// <see cref="BodyReagents"/> with what the blood is about to use up. A new body starts clean.
    /// </summary>
    public sealed class BodyAddictions
    {
        private const int Kinds = (int)AddictionKind.Opioid;

        private readonly AddictionState[] _states = new AddictionState[Kinds];
        private readonly float[] _gained = new float[Kinds];

        /// <summary>The worst withdrawal of them all.</summary>
        public int Stage { get; private set; }

        /// <summary>0–1: how hard it shakes the body.</summary>
        public float Shake { get; private set; }

        /// <summary>Seconds between coughs on average, or infinity.</summary>
        public float CoughEverySeconds { get; private set; } = float.PositiveInfinity;

        /// <summary>Seconds between vomits on average, or infinity.</summary>
        public float VomitEverySeconds { get; private set; } = float.PositiveInfinity;

        public AddictionState this[AddictionKind kind] => kind == AddictionKind.None ? default : _states[(int)kind - 1];

        /// <summary>
        /// Steps every kind by what the liver clears of <paramref name="blood"/> in <paramref name="seconds"/>, before it does.
        /// Returns the line for the body to read when a craving set in, got worse or is over, else null.
        /// </summary>
        public string Tick(IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry, float liverFunction01, float seconds)
        {
            Array.Clear(_gained, 0, Kinds);
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                ReagentDefinition reagent = registry.Get(blood[i].Reagent);
                if (reagent != null && reagent.Addiction != AddictionKind.None)
                {
                    _gained[(int)reagent.Addiction - 1] +=
                        Addiction.PointsFor(BodyChemistry.Cleared(blood[i].VolumeMl, reagent, liverFunction01, seconds), reagent.HooksAfterMl);
                }
            }

            string line = null;
            Clear(keepStates: true);
            for (int i = 0; i < Kinds; i++)
            {
                var kind = (AddictionKind)(i + 1);
                AddictionState before = _states[i];
                _states[i] = Addiction.Step(before, _gained[i], seconds);
                int stage = Addiction.StageOf(_states[i]);
                bool isOver = before.IsHooked && !_states[i].IsHooked;
                if (isOver || stage > Addiction.StageOf(before))
                {
                    line = Addiction.LineFor(kind, stage);
                }

                Stage = Math.Max(Stage, stage);
                Shake = Math.Max(Shake, Addiction.Shake(kind, stage));
                CoughEverySeconds = Math.Min(CoughEverySeconds, Addiction.CoughEverySeconds(kind, stage));
                VomitEverySeconds = Math.Min(VomitEverySeconds, Addiction.VomitEverySeconds(kind, stage));
            }

            return line;
        }

        /// <summary>
        /// Hooks the body as badly as can be, so that the next tick brings it to <paramref name="stage"/> of withdrawal and says
        /// so; 0 gets it over it (the console).
        /// </summary>
        public void Set(AddictionKind kind, int stage) => _states[(int)kind - 1] = stage <= 0
            ? default
            : new AddictionState { Points = Addiction.Most, SecondsWithout = (stage * Addiction.StageSeconds) - 0.5f, IsHooked = true };

        /// <summary>Gets the body over all of it at once (an admin's full heal).</summary>
        public void Clear() => Clear(keepStates: false);

        /// <summary>What it is hooked on, for the scanner: "nicotine, alcohol", or empty.</summary>
        public string Names()
        {
            string names = string.Empty;
            for (int i = 0; i < Kinds; i++)
            {
                if (_states[i].IsHooked)
                {
                    names += (names.Length > 0 ? ", " : string.Empty) + Addiction.NameOf((AddictionKind)(i + 1));
                }
            }

            return names;
        }

        private void Clear(bool keepStates)
        {
            if (!keepStates)
            {
                Array.Clear(_states, 0, Kinds);
            }

            Stage = 0;
            Shake = 0f;
            CoughEverySeconds = float.PositiveInfinity;
            VomitEverySeconds = float.PositiveInfinity;
        }
    }
}
