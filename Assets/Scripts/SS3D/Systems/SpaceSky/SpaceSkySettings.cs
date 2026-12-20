#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using Coimbra;
using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// The space sky's tunables: which bodies a round can roll and how often, their sizes and palettes, and how strongly
    /// space lights the station (rendering-lighting.md §9). Edit them in Project Settings › SS3D › Rendering › Space Sky;
    /// in Play the sky and its light redraw at once. Without the asset (a test, a stripped build) the
    /// <see cref="SpaceSkyTuning"/> defaults apply.
    /// </summary>
    [ProjectSettings("SS3D/Rendering", "Space Sky")]
    public sealed class SpaceSkySettings : ScriptableSettings
    {
        [SerializeField]
        private SpaceSkyTuning _tuning = new();

        /// <summary>Raised in the Editor after a value is edited, so the sky can redraw.</summary>
        public static event Action Changed;

        public SpaceSkyTuning Tuning => _tuning ??= new SpaceSkyTuning();

        /// <summary>The tuning from the settings asset, or the defaults until it is loaded.</summary>
        public static SpaceSkyTuning Current
        {
            get
            {
                SpaceSkySettings settings = GetOrFind<SpaceSkySettings>();
                return settings != null ? settings.Tuning : Defaults;
            }
        }

        private static readonly SpaceSkyTuning Defaults = new();

        protected override void OnValidate()
        {
            base.OnValidate();
            Changed?.Invoke();
        }
    }
}
