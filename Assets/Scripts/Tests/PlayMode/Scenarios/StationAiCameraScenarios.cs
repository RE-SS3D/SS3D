using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Furniture.Security;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a camera hung on a wall sees the player in front of it, by name, and sees nobody with its wire cut or its casing
    // smashed; a cut wire shows (Documents/architecture/2026-12_station-ai.md Phase 2b, SecurityCamera, StationAiEyes) · Not
    // cheaper because: needs a powered wall mount, a live body with an inventory, and the walls that block sight
    [Category(TestCategories.Scenarios)]
    public class StationAiCameraScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator ACameraSeesThePlayer_UntilItIsCutOrSmashed()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryHangByPlayer(out SecurityCamera camera), "a camera hangs on a wall near the player");
            yield return WaitFor(() => camera.IsWorking, "the camera has power", 10f);
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Meridian");
            StationAiCameras cameras = new(new StationAiEyes(survey), survey.Rooms);
            string room = cameras.Rooms.Single();
            string account = Body.GetComponent<SS3D.Systems.Entities.Entity>().Ckey;
            StringAssert.StartsWith("seen in " + room, cameras.Whereabouts(account, "nobody"));
            StringAssert.DoesNotContain(account, cameras.Look(room), "an account's name stays on the server");

            camera.ServerSetWireCut(true);
            Assert.IsFalse(camera.IsWorking);
            Assert.AreEqual("not seen by any camera", cameras.Whereabouts(account, "nobody"));
            Assert.AreEqual(1, camera.GetComponentsInChildren<MeshRenderer>().Count(part => part.name == "WireCut"), "the cut wire hangs loose");
            Assert.AreEqual(0, camera.GetComponentsInChildren<MeshRenderer>().Count(part => part.name == "Wire"));

            camera.ServerSetWireCut(false);
            StringAssert.StartsWith("seen in " + room, cameras.Whereabouts(account, "nobody"));
            camera.GetComponent<BreakableDevice>().ServerForceBreak();
            Assert.IsFalse(camera.IsWorking, "smashed");
        }

        /// <summary>On a wall within the camera's range that faces the player's floor, in the player's room.</summary>
        private bool TryHangByPlayer(out SecurityCamera camera)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            var tile = (TileObjectSo)tiles.GetAsset("SecurityCamera");
            Vector3 feet = Body.transform.position;
            foreach (Direction facing in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
            {
                Vector3 way = facing switch
                {
                    Direction.North => Vector3.back,
                    Direction.South => Vector3.forward,
                    Direction.East => Vector3.left,
                    _ => Vector3.right,
                };
                for (int i = 1; i < 7; i++)
                {
                    Vector3 spot = new(Mathf.Round(feet.x + (way.x * i)), 0f, Mathf.Round(feet.z + (way.z * i)));
                    PlaceResult placed = tiles.Construction.TryPlaceTile(tile, spot, facing, replaceExisting: false);
                    if (placed.Success) return placed.Instance.TryGetComponent(out camera);
                }
            }

            camera = null;
            return false;
        }
    }
}
