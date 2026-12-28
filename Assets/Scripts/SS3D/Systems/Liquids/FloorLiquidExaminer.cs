using System.Collections.Generic;
using SS3D.Systems.Examine;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Adds what lies on a floor tile to its examine text: how much, and the liquid there is most of, by name if anyone
    /// would know it by sight and by its colour if not (cleaning.md §2). Where nothing has pooled, the footprints or drips, and the film a mop left.
    /// </summary>
    internal sealed class FloorLiquidExaminer : IExamineContentProvider
    {
        // Litres on a tile from which a splash is a puddle, and a puddle a pool.
        private const float PuddleLitres = 0.1f;
        private const float PoolLitres = 0.6f;

        // Dried this far, it reads as dried.
        private const float Dry = 0.9f;

        // Darker than this, a liquid's colour can't be read on the panel; an orange darker than the second is brown.
        private const float DarkBrightness = 0.15f;
        private const float BrownBrightness = 0.5f;

        private static readonly FloorLiquidExaminer Instance = new();

        public static void Register() => ExamineContentResolver.AddEverywhere(Instance);

        public static void Unregister() => ExamineContentResolver.RemoveEverywhere(Instance);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (examinable is not Component component || !component.TryGetComponent(out PlacedTileObject placed)
                || !FloorLiquidGround.IsFloor(placed))
            {
                return;
            }

            Vector3 at = component.transform.position;
            if (FloorLiquidView.TryGetAt(at, out FloorLiquidMix mix, out float dryness))
            {
                Append(sections, mix, dryness >= Dry ? (ExamineLiquidKeys.Dried, ExamineLiquidKeys.DriedFallback) : Amount(mix.Total));
                return;
            }

            FloorMarkView.GetAt(at, out FloorMark mark, out FloorMark film);
            if (mark.Strength > 0)
            {
                Append(sections, FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f), mark.IsPrint
                    ? (ExamineLiquidKeys.Prints, ExamineLiquidKeys.PrintsFallback)
                    : (ExamineLiquidKeys.Drips, ExamineLiquidKeys.DripsFallback));
            }

            if (film.Strength > 0)
            {
                AppendFilm(sections, FloorLiquidMix.Unpack(film.Kinds, film.Shares, 1f));
            }
        }

        private static void AppendFilm(List<ExamineSection> sections, in FloorLiquidMix mix)
        {
            if (FloorLiquidKinds.Current?.Reagent(mix.Main)?.Id == ReagentIds.Water)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineLiquidKeys.Wet, ExamineLiquidKeys.WetFallback)));
            }
            else
            {
                Append(sections, mix, (ExamineLiquidKeys.Smeared, ExamineLiquidKeys.SmearedFallback));
            }
        }

        private static void Append(List<ExamineSection> sections, in FloorLiquidMix mix, (string Key, string Fallback) line)
        {
            ReagentDefinition reagent = FloorLiquidKinds.Current?.Reagent(mix.Main);
            if (reagent != null)
            {
                sections.Add(new ExamineSection(ExamineText.Get(line.Key, line.Fallback, Name(reagent))));
            }
        }

        private static (string Key, string Fallback) Amount(float litres)
        {
            if (litres < PuddleLitres)
            {
                return (ExamineLiquidKeys.Splash, ExamineLiquidKeys.SplashFallback);
            }

            return litres < PoolLitres
                ? (ExamineLiquidKeys.Puddle, ExamineLiquidKeys.PuddleFallback)
                : (ExamineLiquidKeys.Pool, ExamineLiquidKeys.PoolFallback);
        }

        /// <summary>The tag for the colour a liquid lies on the floor in, or null for one as dark as the panel, whose name stays plain.</summary>
        internal static string ColourTag(Color lying)
        {
            Color.RGBToHSV(lying, out _, out _, out float brightness);
            if (brightness < DarkBrightness)
            {
                return null;
            }

            (string key, _) = SubstanceContainerExaminable.DescribeColor(lying);
            bool isBrown = key == ExamineSubstanceKeys.ColorOrange && brightness < BrownBrightness;
            return ExamineKeywordFormatter.ColourPrefix + (isBrown ? "brown" : key.Substring(key.LastIndexOf('.') + 1));
        }

        private static string Name(ReagentDefinition reagent)
        {
            if (reagent.Floor.IsKnownBySight)
            {
                string name = reagent.DisplayName.ToLowerInvariant();
                string tag = ColourTag(reagent.Floor.Deep(reagent.Color));
                return tag == null ? name : $"<k={tag}>{name}</k>";
            }

            (string key, string fallback) = SubstanceContainerExaminable.DescribeColor(reagent.Color);
            return ExamineText.Get(ExamineLiquidKeys.Unknown, ExamineLiquidKeys.UnknownFallback, ExamineText.Get(key, fallback));
        }
    }
}
