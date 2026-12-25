using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using SS3D.Systems.Screens;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    /// <summary>
    /// Pictures of one shuttle, square with the world, turned, and in flight: walls, windows, sight, a pool, a spill of blood,
    /// plasma and a person aboard. The camera turns with the hull, so a picture of the turned shuttle should match the square
    /// one. Writes to <c>artifacts/ui/shuttle-shots-&lt;UTC&gt;/</c>. Explicit: run with <c>validate.sh --steps scenarios:ShuttleShots</c>.
    /// </summary>
    [Explicit("Captures pictures for review; asserts nothing about them")]
    [Category("ShuttleShots")]
    public class ShuttleShots : ShuttleFixture
    {
        private static readonly float[] Tilts = { 35f, 65f };

        private string _output;
        private CameraFollow _follow;

        // Guards: nothing; it records pictures to look at · Not cheaper because: the pictures are the product
        [UnityTest]
        public IEnumerator Capture()
        {
            if (UnityEngine.Application.isBatchMode)
            {
                Assert.Ignore("Batchmode never reaches the end of a frame, so there is no picture to take");
            }

            ChangesRoom = true;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            _follow = Object.FindFirstObjectByType<CameraFollow>();
            Assert.IsNotNull(_follow, "The game camera follows the body");
            _output = Path.GetFullPath("artifacts/ui/shuttle-shots-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(_output);
            float height = Body.transform.position.y;

            BuildShuttle(new Vector3(14f, 0f, 0f), 0f);
            Hull.ClearTileObject(new Vector3(0f, 0f, Wall), TileLayer.Turf, Direction.North);
            Place("SteelWindow", 0, Wall);
            HangLamp();
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(0f, height, -1f)));
            SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Grid.Shown.PointToWorld(new Vector3(-1f, height, 1f)), Quaternion.identity);
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            liquids.Moves.Pour(Grid.Shown.PointToWorld(new Vector3(1f, 0.05f, 0f)), MatterSite.External(MatterAccount.Admin), SubstancesSubSystem.IndexOf("water"), 3f);
            liquids.Moves.Pour(Grid.Shown.PointToWorld(new Vector3(-1f, 0.05f, -1f)), MatterSite.External(MatterAccount.Admin), SubstancesSubSystem.IndexOf("blood"), 0.5f);

            // Let the round-start announcement clear the top of the screen.
            yield return Hold(12f);
            SubSystems.Get<AtmosSubSystem>().DebugAddGas(Aboard(1, 1), AtmosConstants.Plasma, 40f);
            yield return Hold(1f);
            yield return Shoot("square");
            yield return Fly(new Vector3(2f, 0f, 3f), 35f, 3f);
            yield return Shoot("turned");

            Coroutine flight = StartFlight();
            yield return Hold(1.5f);
            yield return Picture("flying", Tilts[0]);
            yield return flight;

            // From space, in through the window.
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(0f, height, Wall + 2f)));
            yield return Shoot("from-outside");
            Debug.Log($"[ShuttleShots] wrote {_output}");
        }

        private void HangLamp()
        {
            Light lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(Grid.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            lamp.type = LightType.Point;
            lamp.range = 8f;
            lamp.intensity = 6f;
        }

        private Coroutine StartFlight() => _follow.StartCoroutine(Fly(new Vector3(-6f, 0f, -3f), 40f, 5f));

        private IEnumerator Shoot(string label)
        {
            foreach (float tilt in Tilts)
            {
                yield return Picture(label, tilt);
            }
        }

        private IEnumerator Picture(string label, float tilt)
        {
            SetField("_horizontalAngle", 90f + Grid.Shown.Yaw);
            SetField("_verticalAngle", tilt);
            yield return Hold(1.2f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, $"{label}-{tilt:0}.png"));
            yield return null;
            yield return null;
        }

        private void SetField(string name, float value)
        {
            FieldInfo field = typeof(CameraFollow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"CameraFollow.{name} exists");
            field.SetValue(_follow, value);
        }
    }
}
