using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Coimbra.Services;
using Coimbra.Services.Events;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Area;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Events;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Security;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using SS3D.Systems.StationAi;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a camera hung on a wall sees the player in front of it, by name, and reports what they hold without its hand label,
    // and sees nobody with its wire cut or its casing smashed; a cut wire shows (Documents/architecture/2026-12_station-ai.md Phase 2b, SecurityCamera, StationAiEyes) · Not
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

            Item held = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(held), "the wrench fits in the hand");
            SubSystems.Get<NameLabelSubSystem>().ServerSet(held.NetworkObject, "medlar");
            StringAssert.Contains("medlar", held.Name);
            StringAssert.Contains("holding " + held.PlainName, cameras.Look(room));
            StringAssert.DoesNotContain("medlar", cameras.Look(room), "what a player wrote on a label stays on the server");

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
        // DeviceSpeechChannel, StationAiEyes.Mouths) · Not cheaper because: needs a hung camera, a live body and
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
            void Heard(DeviceSpeechMessage message, FishNet.Transporting.Channel channel) => heard.Add(message);
            EventHandle handle = LocalLineSent.AddListener(Said);
            DeviceSpeechChannel.Listen(Heard);
            try
            {
                Body.GetComponent<LocalSpeechEmitter>().CmdSpeak("AI, hello", SpeechMode.Speak);
                yield return WaitFor(() => said.Count == 1, "the server tells what was said in the room");
                Assert.AreEqual(body, said[0].Speaker);
                Assert.AreEqual(room, eyes.RoomHearing(body, said[0].Mode));
                Assert.IsNull(eyes.RoomHearing(body, SpeechMode.Whisper), "a whisper is private");

                List<DeviceSpeechSource> mouths = eyes.Mouths(room, new[] { body.Ckey });
                DeviceSpeechChannel.Send(comms, mouths, "Vesper", "Hello.", false);
                yield return WaitFor(() => heard.Count == 1, "the player hears it");
                Assert.AreEqual("Hello.", heard[0].Text);
                DeviceSpeechChannel.Send(comms, new[] { new DeviceSpeechSource(mouths[0].Point + (Vector3.right * 100f)) }, "Vesper", "Far off.", false);
                yield return Hold(0.5f);
                Assert.AreEqual(1, heard.Count, "out of earshot");

                camera.ServerSetWireCut(true);
                Assert.IsNull(eyes.RoomHearing(body, SpeechMode.Speak), "deaf");
                Assert.IsEmpty(eyes.Mouths(room, new[] { body.Ckey }), "and dumb");
            }
            finally
            {
                DeviceSpeechChannel.StopListening(Heard);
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

            DeviceSpeechChannel.Send(SubSystems.Get<CommsSubSystem>(), mouths, "Vesper", "Hello.", false);
            yield return WaitFor(() => pad.Figure.IsShown, "the figure shows with the line", 10f);
            yield return WaitFor(() => !pad.Figure.gameObject.activeSelf, "and goes with it", 20f);
        }

        // Guards: in its core's room the AI hears and answers without a camera; it can't work that room's doors or air; with the
        // room's power cut the core runs on its battery, drags its voice and goes dark at empty, and comes back with the power;
        // smashed it stays dark (ai-cyborgs.md §2, AiCore, StationAiSurvey, StationAiEyes) · Not cheaper because: needs a
        // powered machine in a real room, a live body and the broadcast to its client
        [UnityTest]
        public IEnumerator TheCore_HearsAndSpeaks_UntilItsPowerIsGone()
        {
            ChangesRoom = true;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 feet = Body.transform.position;
            AiCore core = null;
            for (int i = 0; i < 25 && core == null; i++)
            {
                Vector3 spot = new(Mathf.Round(feet.x) + (i % 5) - 2, 0f, Mathf.Round(feet.z) + (i / 5) - 2);
                if (Mathf.Abs(spot.x - feet.x) < 1f && Mathf.Abs(spot.z - feet.z) < 1f) continue;
                PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("AiCore"), spot, Direction.North, replaceExisting: false);
                if (placed.Success) core = placed.Instance.GetComponent<AiCore>();
            }

            Assert.IsNotNull(core, "a core stands by the player");
            yield return WaitFor(() => core.HasPower, "the core has power", 10f);
            StationAiSurvey survey = new(SubSystems.Get<AreaSubSystem>(), SubSystems.Get<RoleSubSystem>(), "Vesper");
            Assert.AreEqual(core, survey.Core);
            string room = survey.RoomOf(core.Placed);
            Assert.IsTrue(survey.Doors.Where(door => door.Room == room || door.Other == room).All(door => door.IsOffLimits), "its own room's doors");
            Assert.IsTrue(survey.Air.Where(air => air.Room == room).All(air => air.IsOffLimits), "and air");
            StationAiEyes eyes = new(survey, core);
            var body = Body.GetComponent<SS3D.Systems.Entities.Entity>();
            Assert.AreEqual(room, eyes.RoomHearing(body, SpeechMode.Speak));
            Assert.AreEqual(core.Mouth, eyes.Mouths(room, new[] { body.Ckey }).Single().Point);
            Assert.AreEqual(1f, core.VoiceTempo);

            BasicPowerConsumer power = core.GetComponent<BasicPowerConsumer>();
            Assert.IsTrue(SubSystems.Get<AreaSubSystem>().TryGetEffectiveApcForDevice(power, out IApcChannelSource source));
            var apc = (ApcController)source;
            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Off);
            yield return WaitFor(() => !core.HasPower, "the breaker cuts it off", 10f);
            Assert.IsTrue(core.IsRunning, "it runs on its battery");
            Assert.AreEqual(core.Mouth, eyes.Mouths(room, System.Array.Empty<string>()).Single().Point, "a warning unasked comes from it too");
            core.ServerSetCharge(0.5f);
            Assert.That(core.VoiceTempo, Is.EqualTo(0.8f).Within(0.02f), "and drags its voice");
            core.ServerSetCharge(0.005f);
            yield return WaitFor(() => !core.IsRunning, "its battery runs out", 5f);
            Assert.IsNull(eyes.RoomHearing(body, SpeechMode.Speak));

            apc.ServerSetChannel(ApcControlFlags.Equipment, ApcChannelSetting.Auto);
            yield return WaitFor(() => core.IsRunning, "it comes back with the power", 10f);
            core.GetComponent<BreakableDevice>().ServerForceBreak();
            Assert.IsFalse(core.IsRunning, "smashed");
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
