#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Server: a container was poured into by hand. Substances can't reach audio, so the pour verbs raise this and
    /// <c>PourSlosh</c>, in liquids, plays the slosh there.
    /// </summary>
    public static class HandPours
    {
        public static event Action<SubstanceContainer> Poured;

        /// <summary>Server: raises <see cref="Poured"/> for a hand pour into <paramref name="into"/>.</summary>
        public static void Raise(SubstanceContainer into)
        {
            if (into != null)
            {
                Poured?.Invoke(into);
            }
        }
    }
}
