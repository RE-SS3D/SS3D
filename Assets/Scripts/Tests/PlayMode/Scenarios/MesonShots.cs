using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Rendering.URP;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Screens;
using SS3D.Systems.Vision;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    /// <summary>
    /// Pictures and cost of meson goggles and the T-ray scanner (<c>fov.md</c> §6a, §6b) on Classic MiniStation: beside
    /// an airlock at 45° and 80°, without mesons, with them while the door is shut, and while it is held open (the two
    /// must look the same outside sight), then with a T-ray scanner on; plus <c>Vision.Meson</c> and <c>Vision.TRay</c>
    /// timings on a tile step every frame. Writes to <c>artifacts/ui/meson-shots-&lt;UTC&gt;/</c>. Explicit, windowed
    /// Editor only: <c>validate.sh --steps scenarios:MesonShots</c>.
    /// </summary>
    [Explicit("Captures pictures for review; asserts nothing about them")]
    [Category("MesonShots")]
    public class MesonShots : ScenarioFixture
    {
        private const string TRayScanner = "0c0ad4d6c46f53b4ca6672595da64fa5";
        private static readonly float[] Tilts = { 45f, 80f };

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/classic-ministation.json";

        protected override bool ChecksRoomAir => false;

        // Guards: nothing; it records pictures and timings for the owner to compare · Not cheaper because: the pictures are the product
        [UnityTest]
        public IEnumerator Capture()
        {
            // A batchmode editor never reaches the end of a frame, so the first capture would wait out the job. CI's
            // planner picks a fixture a PR adds by name, and a name filter runs [Explicit] tests.
            if (UnityEngine.Application.isBatchMode)
                Assert.Ignore("Pictures need a windowed Editor");

            VisionSubSystem vision = SubSystems.Get<VisionSubSystem>();
            Assume.That(vision != null && vision.ViewPoints.IsCreated, "FOV needs a graphics device");
            CameraFollow follow = Object.FindFirstObjectByType<CameraFollow>();
            Assert.IsNotNull(follow, "The game camera follows the body");

            string output = Path.GetFullPath("artifacts/ui/meson-shots-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);

            Vector3 start = Body.transform.position;
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None)
                .OrderBy(candidate => (candidate.transform.position - start).sqrMagnitude)
                .First();
            Vector3 through = Flat(door.transform.forward);
            Vector3 along = Flat(door.transform.right);
            float height = start.y;
            // Beside the doorway, inside: the door's far side and the room behind it are out of sight.
            Vector3 stand = door.transform.position + (through * 2.5f) + (along * 1.5f);
            Teleport(Body, new Vector3(stand.x, height, stand.z));
            StringBuilder report = new();
            report.AppendLine($"door {door.name} at {door.transform.position}; standing at {stand}");

            Clear(ContainerType.Glasses);
            yield return Hold(6f);
            yield return Shoot(follow, through + (along * 0.5f), "plain", output);

            Wear(Items.GogglesMeson, ContainerType.Glasses);
            yield return WaitFor(() => VisionAidsRenderContext.MesonActive, "mesons on");
            report.AppendLine($"meson instances {VisionAidsRenderContext.Meson.InstanceCount} in {VisionAidsRenderContext.Meson.Batches.Count} draws");
            yield return Shoot(follow, through + (along * 0.5f), "meson-door-shut", output);

            if (door.ServerDebugHoldOpen())
            {
                yield return WaitFor(() => door.IsOpen && !door.PanelsInMotion, "the door finishes opening", 5f);
                yield return Shoot(follow, through + (along * 0.5f), "meson-door-open", output, () => door.ServerDebugHoldOpen());
                door.ServerCloseFromInteraction();
                yield return WaitFor(() => !door.IsOpen && !door.PanelsInMotion, "the door shuts again", 5f);
            }

            Item scanner = Wear(TRayScanner, ContainerType.Pocket);
            scanner.GetComponent<TRayScanner>().Toggle();
            yield return WaitFor(() => VisionAidsRenderContext.TRayActive, "T-ray on");
            report.AppendLine($"t-ray instances {VisionAidsRenderContext.TRay.InstanceCount} in {VisionAidsRenderContext.TRay.Batches.Count} draws");
            yield return Shoot(follow, through + (along * 0.5f), "meson-tray", output);

            Vector3 here = Body.transform.position;
            int step = 0;
            SS3D.Systems.Tile.TileMap map = SubSystems.Get<SS3D.Systems.Tile.TileSubSystem>().CurrentMap;
            int version = map.StructureVersion;
            yield return Profile(120, report, "a tile step every frame", () => Teleport(Body, here + (through * (++step % 2))));
            yield return Profile(120, report, "standing still", null);
            report.AppendLine($"map structure version moved {map.StructureVersion - version} times while profiling");

            File.WriteAllText(Path.Combine(output, "report.md"), report.ToString());
            Debug.Log($"[MesonShots] wrote {output}");
        }

        private IEnumerator Shoot(CameraFollow follow, Vector3 towardCamera, string label, string output, Action beforeEach = null)
        {
            towardCamera = Flat(towardCamera);
            float horizontal = Mathf.Atan2(-towardCamera.z, towardCamera.x) * Mathf.Rad2Deg;
            foreach (float tilt in Tilts)
            {
                beforeEach?.Invoke();
                SetField(follow, "_horizontalAngle", horizontal);
                SetField(follow, "_verticalAngle", tilt);
                yield return Hold(1.2f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, $"{label}-{tilt:0}.png"));
                yield return null;
                yield return null;
            }
        }

        private static IEnumerator Profile(int frames, StringBuilder report, string label, Action beforeEach)
        {
            using ProfilerRecorder meson = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Vision.Meson", frames);
            using ProfilerRecorder tRay = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Vision.TRay", frames);
            for (int i = 0; i < frames; i++)
            {
                beforeEach?.Invoke();
                yield return null;
            }

            report.AppendLine($"{label}: Vision.Meson {Average(meson):F3} ms, Vision.TRay {Average(tRay):F3} ms (CPU, per frame over {frames})");
        }

        private static double Average(ProfilerRecorder recorder)
        {
            if (recorder.Count == 0)
                return 0;

            double total = 0;
            for (int i = 0; i < recorder.Count; i++)
                total += recorder.GetSample(i).Value;
            return total / recorder.Count / 1e6;
        }

        private AttachedContainer Worn(ContainerType slot) =>
            Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot);

        private void Clear(ContainerType slot)
        {
            foreach (Item worn in Worn(slot).Items.ToList())
                worn.Delete();
        }

        private Item Wear(string item, ContainerType slot)
        {
            Clear(slot);
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, Worn(slot));
        }

        private static Vector3 Flat(Vector3 vector)
        {
            vector.y = 0f;
            return vector.normalized;
        }

        private static void SetField(object target, string name, float value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
}
