using System.Collections.Generic;
using SS3D.Systems.Examine;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Adds what lies on a floor tile to its examine text: how much, and the liquid there is most of, by name if anyone
    /// would know it by sight and by its colour if not (cleaning.md §2).
    /// </summary>
    internal sealed class FloorLiquidExaminer : IExamineContentProvider
    {
        // Litres on a tile from which a splash is a puddle, and a puddle a pool.
        private const float PuddleLitres = 0.1f;
        private const float PoolLitres = 0.6f;

        // Dried this far, it reads as dried.
        private const float Dry = 0.9f;

        private static readonly FloorLiquidExaminer Instance = new();

        public static void Register() => ExamineContentResolver.AddEverywhere(Instance);

        public static void Unregister() => ExamineContentResolver.RemoveEverywhere(Instance);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (examinable is not Component component || !component.TryGetComponent(out PlacedTileObject placed)
                || !FloorLiquidGround.IsFloor(placed)
                || !FloorLiquidView.TryGetAt(component.transform.position, out FloorLiquidMix mix, out float dryness))
            {
                return;
            }

            ReagentDefinition reagent = FloorLiquidKinds.Current?.Reagent(mix.Main);
            if (reagent == null)
            {
                return;
            }

            (string key, string fallback) = dryness >= Dry
                ? (ExamineLiquidKeys.Dried, ExamineLiquidKeys.DriedFallback)
                : Amount(mix.Total);
            sections.Add(new ExamineSection(ExamineText.Get(key, fallback, Name(reagent))));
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

        private static string Name(ReagentDefinition reagent)
        {
            if (reagent.Floor.IsKnownBySight)
            {
                return reagent.DisplayName.ToLowerInvariant();
            }

            (string key, string fallback) = SubstanceContainerExaminable.DescribeColor(reagent.Color);
            return ExamineText.Get(ExamineLiquidKeys.Unknown, ExamineLiquidKeys.UnknownFallback, ExamineText.Get(key, fallback));
        }
    }
}
