using System.Collections;
using Coimbra;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>plasma-ignition.plan.md: a spark on the running server sets a plasma-filled tile alight.</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class AtmosIgnitionScenarios : ScenarioFixture
    {
        private static AtmosSubSystem Atmos => SubSystems.Get<AtmosSubSystem>();

        // Guards: Sparks.ServerEmit reaches atmos through the ServerSparked event and the subsystem's listener, and the burn starts on the live simulation (Sparks, AtmosSubSystem.Ignition, AtmosIgnition) · Not cheaper because: the Coimbra event service and AtmosSubSystem's server start only exist in a running round
        [UnityTest]
        public IEnumerator Spark_InPlasma_StartsAFire()
        {
            ChangesRoom = true;
            TileCoord coord = AiredCellNearBody();
            var tile = new Vector3(coord.Grid.x, 0f, coord.Grid.y);
            Atmos.DebugAddGas(coord, AtmosConstants.Plasma, 5f);

            Sparks.ServerEmit(tile + Vector3.up, null);

            Assert.IsTrue(Atmos.Simulation.TryGetCellTemperature(coord, out float temperature));
            Assert.Greater(temperature, AtmosIgnition.IgnitionTemperature, "the spark set the plasma alight");
            yield return WaitFor(
                () => Atmos.Simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info) && info.BurnIntensity > 0f,
                "the live simulation burns the cell",
                5f);
        }

        // Guards: burning gas grows flames over it from the client's fire atlas, and hiding the gas visuals (map editor) puts them out (AtmosFlameView) · Not cheaper because: needs the burn, the host atlas and the render context running together
        [UnityTest]
        public IEnumerator BurningPlasma_ShowsFlames_UntilGasVisualsAreHidden()
        {
            ChangesRoom = true;
            AtmosFlameView view = Atmos.GetComponent<AtmosFlameView>();
            Assert.IsNotNull(view, "Clients get a flame view");
            Assert.That(view.ShowsFlames, Is.False, "No fire, no flames");

            TileCoord coord = AiredCellNearBody();
            // The harness renders no player camera, so nothing makes the request AtmosCamera makes in play.
            GameObject cameraHost = new("Flame test camera");
            cameraHost.transform.SetPositionAndRotation(new Vector3(coord.Grid.x, 5f, coord.Grid.y), Quaternion.Euler(90f, 0f, 0f));
            AtmosRenderContext.SetRequest(new AtmosRenderContext.Request { SourceCamera = cameraHost.AddComponent<Camera>() });
            try
            {
                Atmos.DebugAddGas(coord, AtmosConstants.Plasma, 20f);
                Atmos.ServerExposeHeat(coord, 1500f);
                yield return WaitFor(() => view.ShowsFlames, "flames stand over the burning gas", 5f);

                AtmosRenderContext.SetRenderingSuppressed(true);
                yield return null;
                yield return null;
                Assert.That(view.ShowsFlames, Is.False, "Hidden gas visuals hide the flames too");
            }
            finally
            {
                AtmosRenderContext.SetRenderingSuppressed(false);
                AtmosRenderContext.ClearRequest();
                cameraHost.Dispose(true);
            }
        }

        /// <summary>A cell of room air one or two tiles from the body, not under it.</summary>
        private TileCoord AiredCellNearBody()
        {
            Vector3 body = Body.transform.position;
            var under = new Vector2Int(Mathf.RoundToInt(body.x), Mathf.RoundToInt(body.z));
            for (int radius = 1; radius <= 2; radius++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    for (int z = -radius; z <= radius; z++)
                    {
                        if (x == 0 && z == 0)
                            continue;

                        var coord = new TileCoord(Atmos.Simulation.MapId, under.x + x, under.y + z);
                        if (Atmos.Simulation.GetMoles(coord, AtmosConstants.Oxygen) > 5f)
                            return coord;
                    }
                }
            }

            Assert.Fail("no room air beside the body");
            return default;
        }
    }
}
