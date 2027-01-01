using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Coimbra.Services;
using Coimbra.Services.Events;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Events;
using SS3D.Systems.Furniture;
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
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            StationAiEyes eyes = new(survey);
            StationAiCameras cameras = new(eyes, survey.Rooms);
            string room = cameras.Rooms.Single();
            string account = Body.GetComponent<SS3D.Systems.Entities.Entity>().Ckey;
            StringAssert.StartsWith("seen in " + room, cameras.Whereabouts(account, "nobody"));
            StringAssert.DoesNotContain(account, cameras.Look(room), "an account's name stays on the server");
            Assert.IsTrue(eyes.Seen.Single(person => person.Account == account).CanTalk, "someone it may start a conversation with");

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

        // Guards: a camera hears plain speech in its view and not a whisper, the AI's line out loud reaches a player in earshot
        // from the camera by them and nobody out of reach, and a cut wire makes it deaf and dumb (ai-cyborgs.md §10,
        // CommsSubSystem.SendDeviceSpeech, StationAiEyes.Mouths) · Not cheaper because: needs a hung camera, a live body and
        // the broadcast to its client
        [UnityTest]
        public IEnumerator ACameraHearsAndSpeaks_UntilItIsCut()
        {
            ChangesRoom = true;
            Assert.IsTrue(TryHangByPlayer(out SecurityCamera camera), "a camera hangs on a wall near the player");
            yield return WaitFor(() => camera.IsWorking, "the camera has power", 10f);
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            StationAiEyes eyes = new(survey);
            var body = Body.GetComponent<SS3D.Systems.Entities.Entity>();
            string room = survey.RoomOf(camera.Placed);

            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            List<LocalLineSent> said = new();
            List<DeviceSpeechMessage> heard = new();
            void Said(ref EventContext context, in LocalLineSent line) => said.Add(line);
            void Heard(DeviceSpeechMessage message) => heard.Add(message);
            EventHandle handle = LocalLineSent.AddListener(Said);
            comms.DeviceSpeechReceived += Heard;
            try
            {
                Body.GetComponent<LocalSpeechEmitter>().CmdSpeak("AI, hello", SpeechMode.Speak);
                yield return WaitFor(() => said.Count == 1, "the server tells what was said in the room");
                Assert.AreEqual(body, said[0].Speaker);
                Assert.AreEqual(room, eyes.RoomHearing(body, said[0].Mode));
                Assert.IsNull(eyes.RoomHearing(body, SpeechMode.Whisper), "a whisper is private");

                List<DeviceSpeechSource> mouths = eyes.Mouths(room, new[] { body.Ckey });
                comms.SendDeviceSpeech(mouths, "Vesper", "Hello.", false);
                yield return WaitFor(() => heard.Count == 1, "the player hears it");
                Assert.AreEqual("Hello.", heard[0].Text);
                comms.SendDeviceSpeech(new[] { new DeviceSpeechSource(mouths[0].Point + (Vector3.right * 100f)) }, "Vesper", "Far off.", false);
                yield return Hold(0.5f);
                Assert.AreEqual(1, heard.Count, "out of earshot");

                camera.ServerSetWireCut(true);
                Assert.IsNull(eyes.RoomHearing(body, SpeechMode.Speak), "deaf");
                Assert.IsEmpty(eyes.Mouths(room, new[] { body.Ckey }), "and dumb");
            }
            finally
            {
                comms.DeviceSpeechReceived -= Heard;
                ServiceLocator.GetChecked<IEventService>().RemoveListener(handle);
            }
        }

        // Guards: near a working holopad the AI speaks from it in place of the camera, its figure shows on the client while the
        // line lasts, turned to the player, and is off afterwards (ai-cyborgs.md §10, HoloPad, HologramFigure, DeviceSpeech) ·
        // Not cheaper because: needs a powered pad, a live body and the line's way to its client
        [UnityTest]
        public IEnumerator ByAHolopad_TheAiShowsItself_WhileItTalks()
        {
            ChangesRoom = true;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 feet = Body.transform.position;
            HoloPad pad = null;
            for (int i = 0; i < 9 && pad == null; i++)
            {
                Vector3 spot = new(Mathf.Round(feet.x) + (i % 3) - 1, 0f, Mathf.Round(feet.z) + (i / 3) - 1);
                PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Holopad"), spot, Direction.North, replaceExisting: false);
                if (placed.Success) pad = placed.Instance.GetComponent<HoloPad>();
            }

            Assert.IsNotNull(pad, "a pad lies by the player");
            yield return WaitFor(() => pad.IsWorking, "the pad has power", 10f);
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            StationAiEyes eyes = new(survey);
            var body = Body.GetComponent<SS3D.Systems.Entities.Entity>();
            List<DeviceSpeechSource> mouths = eyes.Mouths(survey.RoomOf(pad.Placed), new[] { body.Ckey });
            Assert.AreEqual(pad.Mouth, mouths.Single().Point);
            Assert.IsFalse(pad.Figure.IsShown);

            SubSystems.Get<CommsSubSystem>().SendDeviceSpeech(mouths, "Vesper", "Hello.", false);
            yield return WaitFor(() => pad.Figure.IsShown, "the figure shows with the line", 10f);
            yield return WaitFor(() => !pad.Figure.gameObject.activeSelf, "and goes with it", 20f);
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
