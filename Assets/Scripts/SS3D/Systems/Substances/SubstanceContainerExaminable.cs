using System.Collections.Generic;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Free diegetic properties only (chemistry §7, §11): how full it is as a share of what it holds, how much it pours at a
    /// time, qualitative temperature, and visible color. Chemical identity is observer knowledge (chemistry gameplay) — not
    /// shown here. All lines are fine print (examine.md §2).
    /// </summary>
    public sealed class SubstanceContainerExaminable : SimpleExaminable, IExamineContentProvider
    {
        [SerializeField]
        private SubstanceContainer _container;

        private void Awake()
        {
            if (_container == null)
            {
                _container = GetComponent<SubstanceContainer>();
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // Locked, it is no vessel any more (a broken bottle): there is nothing to say of what it holds.
            if (_container == null || _container.Locked)
            {
                return;
            }

            if (_container.IsEmpty)
            {
                sections.Add(Line(ExamineSubstanceKeys.Empty, ExamineSubstanceKeys.EmptyFallback, null));
            }
            else
            {
                (string key, string fallback) = FillLine(Band(_container.CurrentVolumeMl, _container.CapacityMl));
                sections.Add(Line(key, fallback, null));
            }

            if (_container.PoursByHand)
            {
                sections.Add(Line(ExamineSubstanceKeys.PoursAtATime, ExamineSubstanceKeys.PoursAtATimeFallback,
                    PourSteps.Label(_container.TransferAmountMl)));
            }

            (string tempKey, string tempFallback) = TemperatureBand(_container.TemperatureKelvin);
            sections.Add(Line(ExamineSubstanceKeys.Feels, ExamineSubstanceKeys.FeelsFallback, Word(tempKey, tempFallback)));

            if (!_container.IsEmpty)
            {
                (string colorKey, string colorFallback) = DescribeColor(_container.GetBlendColor());
                sections.Add(Line(ExamineSubstanceKeys.Looks, ExamineSubstanceKeys.LooksFallback, Word(colorKey, colorFallback)));
            }
        }

        private static string Word(string key, string fallback) => ExamineText.Get(key, fallback);

        private static ExamineSection Line(string key, string fallback, string argument) =>
            new(argument == null ? ExamineText.Get(key, fallback) : ExamineText.Get(key, fallback, argument), ExamineBand.Close);

        /// <summary>How full a vessel is, by the share of its capacity it holds.</summary>
        internal enum FillBand
        {
            Empty,
            Splash,
            Quarter,
            Half,
            ThreeQuarters,
            NearlyFull,
            Full,
        }

        /// <summary>The band <paramref name="volumeMl"/> of <paramref name="capacityMl"/> reads as: the nearest quarter, a splash under a tenth, full from 98 %.</summary>
        internal static FillBand Band(float volumeMl, float capacityMl)
        {
            if (volumeMl <= SubstanceConstants.VolumeEpsilonMl || capacityMl <= 0f)
            {
                return FillBand.Empty;
            }

            float share = volumeMl / capacityMl;
            if (share >= 0.98f)
            {
                return FillBand.Full;
            }

            if (share >= 0.875f)
            {
                return FillBand.NearlyFull;
            }

            if (share >= 0.625f)
            {
                return FillBand.ThreeQuarters;
            }

            if (share >= 0.375f)
            {
                return FillBand.Half;
            }

            return share >= 0.1f ? FillBand.Quarter : FillBand.Splash;
        }

        internal static (string, string) FillLine(FillBand band) => band switch
        {
            FillBand.Empty => (ExamineSubstanceKeys.Empty, ExamineSubstanceKeys.EmptyFallback),
            FillBand.Splash => (ExamineSubstanceKeys.FillSplash, ExamineSubstanceKeys.FillSplashFallback),
            FillBand.Quarter => (ExamineSubstanceKeys.FillQuarter, ExamineSubstanceKeys.FillQuarterFallback),
            FillBand.Half => (ExamineSubstanceKeys.FillHalf, ExamineSubstanceKeys.FillHalfFallback),
            FillBand.ThreeQuarters => (ExamineSubstanceKeys.FillThreeQuarters, ExamineSubstanceKeys.FillThreeQuartersFallback),
            FillBand.NearlyFull => (ExamineSubstanceKeys.FillNearlyFull, ExamineSubstanceKeys.FillNearlyFullFallback),
            _ => (ExamineSubstanceKeys.FillFull, ExamineSubstanceKeys.FillFullFallback),
        };

        private static (string, string) TemperatureBand(float kelvin)
        {
            if (kelvin < 260f)
            {
                return (ExamineSubstanceKeys.TempFrozen, ExamineSubstanceKeys.TempFrozenFallback);
            }

            if (kelvin < 280f)
            {
                return (ExamineSubstanceKeys.TempCold, ExamineSubstanceKeys.TempColdFallback);
            }

            if (kelvin < 310f)
            {
                return (ExamineSubstanceKeys.TempCool, ExamineSubstanceKeys.TempCoolFallback);
            }

            if (kelvin < 340f)
            {
                return (ExamineSubstanceKeys.TempWarm, ExamineSubstanceKeys.TempWarmFallback);
            }

            if (kelvin < 370f)
            {
                return (ExamineSubstanceKeys.TempHot, ExamineSubstanceKeys.TempHotFallback);
            }

            return (ExamineSubstanceKeys.TempScalding, ExamineSubstanceKeys.TempScaldingFallback);
        }

        /// <summary>The word for a liquid's colour: its string-table key and its English.</summary>
        internal static (string, string) DescribeColor(Color color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            if (s < 0.15f)
            {
                return v > 0.7f
                    ? (ExamineSubstanceKeys.ColorClear, ExamineSubstanceKeys.ColorClearFallback)
                    : (ExamineSubstanceKeys.ColorMurky, ExamineSubstanceKeys.ColorMurkyFallback);
            }

            if (h < 0.05f || h > 0.95f)
            {
                return (ExamineSubstanceKeys.ColorRed, ExamineSubstanceKeys.ColorRedFallback);
            }

            if (h < 0.15f)
            {
                return (ExamineSubstanceKeys.ColorOrange, ExamineSubstanceKeys.ColorOrangeFallback);
            }

            if (h < 0.2f)
            {
                return (ExamineSubstanceKeys.ColorYellow, ExamineSubstanceKeys.ColorYellowFallback);
            }

            if (h < 0.45f)
            {
                return (ExamineSubstanceKeys.ColorGreen, ExamineSubstanceKeys.ColorGreenFallback);
            }

            if (h < 0.7f)
            {
                return (ExamineSubstanceKeys.ColorBlue, ExamineSubstanceKeys.ColorBlueFallback);
            }

            return (ExamineSubstanceKeys.ColorPurple, ExamineSubstanceKeys.ColorPurpleFallback);
        }
    }
}
