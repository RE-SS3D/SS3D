using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// The fullscreen atmos passes march every pixel, so each runs only when something it draws is in view. The numbers
    /// are the renderer's: gas shows from 0.15 of an atmosphere, fog is full at 0.79 atmospheres over.
    /// </summary>
    public class AtmosVisualActivityTests
    {
        private const float AmountStart = 0.15f;
        private const float ReferencePressure = 101.325f;
        private const float FogScale = 80f / ReferencePressure;
        private const float Room = 293.15f;
        private const float Ignition = 373.15f;

        private static readonly Color32 Air = new(53, 202, 0, 0);
        private static readonly Color32 Smoke = new(20, 100, 135, 0);
        private static readonly Color32 Plasma = new(50, 200, 0, 5);

        // One row of cells, each room air until a test changes it.
        private static AtmosAtlasCells Cells(int width = 1)
        {
            GasVisualProfileBuilder.GpuSet profiles = Profiles();
            AtmosAtlasCells cells = new()
            {
                Width = width,
                Height = 1,
                Pressure = new float[width],
                Temperature = new float[width],
                Composition = new Color32[width],
                Fire = new float[width],
                Haze = new ushort[width],
                Scatter = profiles.Scatter,
                Emission = profiles.Emission,
                Misc = profiles.Misc,
                IgnitionTemperature = Ignition,
            };
            System.Array.Fill(cells.Pressure, ReferencePressure);
            System.Array.Fill(cells.Temperature, Room);
            System.Array.Fill(cells.Composition, Air);
            return cells;
        }

        // As the reagent assets have them: only CO2 and plasma show.
        private static GasVisualProfileBuilder.GpuSet Profiles() => new()
        {
            Scatter = new[] { Vector4.zero, Vector4.zero, new Vector4(0, 0, 0, 4), new Vector4(0, 0, 0, 1.2f) },
            Emission = new[] { Vector4.zero, Vector4.zero, Vector4.zero, new Vector4(0, 0, 0, 1) },
            Misc = new[] { Vector4.zero, Vector4.zero, Vector4.zero, new Vector4(1, 1, 1, 0) },
        };

        private static AtmosVisualPeaks Peaks(AtmosAtlasCells cells)
        {
            AtmosVisualActivity activity = new(AtmosCellVisualEncoding.VapourHazeByte, AtmosCellVisualEncoding.SmokeHazeByte);
            activity.Changed(cells);
            return activity.Everywhere(ReferencePressure);
        }

        private static void AssertDraws(AtmosAtlasCells cells, bool scatter, bool distortion, bool glow, string why)
        {
            AtmosVisualPeaks peaks = Peaks(cells);
            Assert.That(peaks.Scatters(AmountStart, FogScale), Is.EqualTo(scatter), "scatter: " + why);
            Assert.That(peaks.Distorts(FogScale), Is.EqualTo(distortion), "distortion: " + why);
            Assert.That(peaks.Glows, Is.EqualTo(glow), "glow: " + why);
        }

        [Test]
        public void RoomAir_DrawsNothing()
        {
            AssertDraws(Cells(), false, false, false, "plain air");
        }

        [Test]
        public void EmptyTile_DrawsNothing()
        {
            AtmosAtlasCells cells = Cells();
            cells.Pressure[0] = 0f;
            cells.Temperature[0] = 0f;
            cells.Composition[0] = default;
            AssertDraws(cells, false, false, false, "vacuum");
        }

        [Test]
        public void BreathInACrowdedRoom_DrawsNothing()
        {
            AtmosAtlasCells cells = Cells();
            cells.Composition[0] = new Color32(52, 201, 2, 0);
            cells.Pressure[0] = 101.9f;
            cells.Temperature[0] = 295f;
            AssertDraws(cells, false, false, false, "a trace of CO2 and two degrees change no pixel");
        }

        [Test]
        public void Smoke_OnlyScatters()
        {
            AtmosAtlasCells cells = Cells();
            cells.Composition[0] = Smoke;
            AssertDraws(cells, true, false, false, "cold smoke");
        }

        [Test]
        public void FaintSmokeUnderPressure_ShowsAsFog()
        {
            AtmosAtlasCells cells = Cells();
            cells.Composition[0] = new Color32(50, 195, 10, 0);
            AssertDraws(cells, false, false, false, "too thin at one atmosphere");
            cells.Pressure[0] = 2f * ReferencePressure;
            AssertDraws(cells, true, false, false, "fog in an overfull room");
        }

        [Test]
        public void SmokeBesideAPressurisedCell_CountsTheBlendBetweenThem()
        {
            AtmosAtlasCells cells = Cells(2);
            cells.Composition[0] = new Color32(50, 195, 10, 0);
            cells.Pressure[1] = 2f * ReferencePressure;
            AssertDraws(cells, true, false, false, "between the cells there is both");
        }

        [Test]
        public void ColdPlasma_OnlyScatters()
        {
            AtmosAtlasCells cells = Cells();
            cells.Composition[0] = Plasma;
            AssertDraws(cells, true, false, false, "a violet haze on the floor");
        }

        [Test]
        public void HotCleanAir_OnlyShimmers()
        {
            AtmosAtlasCells cells = Cells();
            cells.Temperature[0] = 350f;
            AssertDraws(cells, false, true, false, "hot");
            cells.Temperature[0] = 900f;
            cells.Pressure[0] = 3f * ReferencePressure;
            AssertDraws(cells, false, true, false, "very hot, with nothing in it that glows");
        }

        [Test]
        public void HotPlasma_Glows()
        {
            AtmosAtlasCells cells = Cells(2);
            cells.Temperature[0] = 900f;
            cells.Composition[1] = Plasma;
            AssertDraws(cells, true, true, true, "plasma beside a hot cell, where the shader blends them");
        }

        [Test]
        public void Fire_ShimmersAndGlows()
        {
            AtmosAtlasCells cells = Cells();
            cells.Fire[0] = 0.5f;
            cells.Temperature[0] = 1200f;
            AssertDraws(cells, false, true, true, "burning");
        }

        [Test]
        public void SteamFromAQuarterMole_Scatters()
        {
            AtmosAtlasCells cells = Cells();
            cells.Haze[0] = 1;
            AssertDraws(cells, false, false, false, "a trace");
            cells.Haze[0] = AtmosCellVisualEncoding.EncodeVapour(0.25f);
            AssertDraws(cells, true, false, false, "steam shows from 0.25 mol (Decision 74)");
        }

        [Test]
        public void TobaccoSmokeFromATwentiethOfAMole_Scatters()
        {
            AtmosAtlasCells cells = Cells();
            cells.Haze[0] = (ushort)(AtmosCellVisualEncoding.EncodeSmoke(0.03f) << 8);
            AssertDraws(cells, false, false, false, "one cigarette in a hall");
            cells.Haze[0] = (ushort)(AtmosCellVisualEncoding.EncodeSmoke(0.05f) << 8);
            AssertDraws(cells, true, false, false, "a room people smoke in (smoking.md §6a)");
        }

        [Test]
        public void UnknownProfiles_KeepEveryPassRunning()
        {
            AtmosAtlasCells cells = Cells();
            cells.Scatter = null;
            AssertDraws(cells, true, true, true, "nothing is known");
        }

        [Test]
        public void SmokeOutOfView_DrawsNothing_AndIsReadAgainWhenItChanges()
        {
            GameObject go = new("Atmos view test");
            try
            {
                Camera camera = go.AddComponent<Camera>();
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 50f;
                camera.fieldOfView = 40f;
                camera.aspect = 1f;

                AtmosAtlasCells cells = Cells(128);
                cells.Composition[100] = Smoke;
                AtmosVisualActivity activity = new(AtmosCellVisualEncoding.VapourHazeByte, AtmosCellVisualEncoding.SmokeHazeByte);
                activity.Changed(cells);

                bool ScattersAt(float x)
                {
                    go.transform.SetPositionAndRotation(new Vector3(x, 10f, 0f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
                    return activity.InView(camera, 2.5f, 0.3f, ReferencePressure).Scatters(AmountStart, FogScale);
                }

                Assert.That(ScattersAt(20f), Is.False, "the smoke is 80 m off");
                Assert.That(ScattersAt(100f), Is.True, "looking at it");

                cells.Composition[100] = Air;
                cells.Composition[20] = Smoke;
                activity.Changed(cells);
                Assert.That(ScattersAt(100f), Is.False, "gone");
                Assert.That(ScattersAt(20f), Is.True, "and here now");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
