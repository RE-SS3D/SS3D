#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Localization;
using SS3D.Systems.Construction.Posters;
using UnityEngine;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Names a rolled poster for the poster it unrolls into: "Rolled poster - Lusty Xenomorph" (construction.md §9c). Lives
    /// in Examine so the construction folder does not depend on examine (G4 folder-cycle ratchet); <c>PosterPrefabRecipe</c>
    /// adds it beside <see cref="RolledPoster"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RolledPoster))]
    public sealed class RolledPosterExamineName : MonoBehaviour, IExamineNameProvider
    {
        private static readonly Dictionary<string, string> KindTitles = new();

        private RolledPoster _poster;

        public string ExamineName(string name)
        {
            if (_poster == null)
            {
                _poster = GetComponent<RolledPoster>();
            }

            return _poster != null ? PosterHangRules.ItemTitle(name, TitleOf(_poster.Kind)) : name;
        }

        /// <summary>The poster kind's own examine name ("Lusty Xenomorph"), cached per kind.</summary>
        private static string TitleOf(string kind)
        {
            if (KindTitles.TryGetValue(kind, out string title))
            {
                return title;
            }

            GameObject prefab = RolledPoster.PrefabOfKind(kind);
            IExaminable examinable = prefab != null ? prefab.GetComponent<IExaminable>() : null;
            ExamineData data = examinable != null ? examinable.GetData() : null;
            title = data != null ? LocalizedTextService.GetString(data.NameKey) : string.Empty;
            if (!string.IsNullOrEmpty(title))
            {
                KindTitles[kind] = title;
            }

            return title;
        }
    }
}
