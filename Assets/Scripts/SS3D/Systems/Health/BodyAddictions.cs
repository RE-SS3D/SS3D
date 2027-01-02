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
        // By place in Addiction.Profiles.
        private readonly AddictionState[] _states = new AddictionState[Addiction.Profiles.Count];
        private readonly float[] _gained = new float[Addiction.Profiles.Count];
        private readonly bool[] _isInBlood = new bool[Addiction.Profiles.Count];
        private readonly List<string> _lines = new();

        /// <summary>The worst withdrawal of them all.</summary>
        public int Stage { get; private set; }

        /// <summary>0–1: how hard they shake the body, all of them together.</summary>
        public float Shake { get; private set; }

        /// <summary>Seconds between coughs on average, or infinity.</summary>
        public float CoughEverySeconds { get; private set; } = float.PositiveInfinity;

        /// <summary>Seconds between vomits on average, or infinity.</summary>
        public float VomitEverySeconds { get; private set; } = float.PositiveInfinity;

        /// <summary>What the last tick gives the body to read: one line for each drug whose craving set in, got worse or is over.</summary>
        public IReadOnlyList<string> Lines => _lines;

        public AddictionState this[AddictionKind kind] => Addiction.IndexOf(kind) is >= 0 and var index ? _states[index] : default;

        /// <summary>
        /// Steps every kind by what the liver clears of <paramref name="blood"/> in <paramref name="seconds"/>, before it does.
        /// Fills <see cref="Lines"/>.
        /// </summary>
        public void Tick(IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry, float liverFunction01, float seconds)
        {
            Array.Clear(_gained, 0, _gained.Length);
            Array.Clear(_isInBlood, 0, _isInBlood.Length);
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                ReagentDefinition reagent = registry.Get(blood[i].Reagent);
                int index = reagent != null && blood[i].VolumeMl > 0f ? Addiction.IndexOf(reagent.Addiction) : -1;
                if (index >= 0)
                {
                    _isInBlood[index] = true;
                    _gained[index] +=
                        Addiction.PointsFor(BodyChemistry.Cleared(blood[i].VolumeMl, reagent, liverFunction01, seconds), reagent.HooksAfterMl);
                }
            }

            Clear(keepStates: true);
            for (int i = 0; i < _states.Length; i++)
            {
                AddictionProfile profile = Addiction.Profiles[i];
                AddictionState before = _states[i];
                _states[i] = Addiction.Step(before, _isInBlood[i], _gained[i], seconds);
                int stage = Addiction.StageOf(_states[i]);
                bool isOver = before.IsHooked && !_states[i].IsHooked;
                if (isOver || stage > Addiction.StageOf(before))
                {
                    _lines.Add(profile.LineAt(stage));
                }

                Stage = Math.Max(Stage, stage);
                Shake = Math.Min(1f, Shake + profile.ShakeAt(stage));
                CoughEverySeconds = Math.Min(CoughEverySeconds, profile.CoughEverySeconds(stage));
                VomitEverySeconds = Math.Min(VomitEverySeconds, profile.VomitEverySeconds(stage));
            }
        }

        /// <summary>
        /// Hooks the body as badly as can be, so that the next tick brings it to <paramref name="stage"/> of withdrawal and says
        /// so; 0 gets it over it (the console).
        /// </summary>
        public void Set(AddictionKind kind, int stage) => _states[Addiction.IndexOf(kind)] = stage <= 0
            ? default
            : new AddictionState { Points = Addiction.Most, SecondsWithout = (stage * Addiction.StageSeconds) - 0.5f, IsHooked = true };

        /// <summary>Gets the body over all of it at once (an admin's full heal).</summary>
        public void Clear() => Clear(keepStates: false);

        /// <summary>What it is hooked on, for the scanner: "nicotine, alcohol", or empty.</summary>
        public string Names()
        {
            string names = string.Empty;
            for (int i = 0; i < _states.Length; i++)
            {
                if (_states[i].IsHooked)
                {
                    names += (names.Length > 0 ? ", " : string.Empty) + Addiction.Profiles[i].Name;
                }
            }

            return names;
        }

        private void Clear(bool keepStates)
        {
            if (!keepStates)
            {
                Array.Clear(_states, 0, _states.Length);
            }

            _lines.Clear();
            Stage = 0;
            Shake = 0f;
            CoughEverySeconds = float.PositiveInfinity;
            VomitEverySeconds = float.PositiveInfinity;
        }
    }
}
