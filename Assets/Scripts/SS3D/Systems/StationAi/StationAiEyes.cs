using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Security;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: what the station's cameras see, read from the game as asked. A camera sees a body within
    /// <see cref="SecurityCamera.ViewRange"/> with nothing that blocks sight between. Who that is comes from
    /// <see cref="PresentedIdentity"/> and <see cref="CharacterExamineDetail"/>, so the AI sees what a player's examine shows.
    /// Nothing in or of a hidden room gets out (<see cref="StationAiSurvey"/>).
    /// </summary>
    public sealed class StationAiEyes : IStationAiEyes
    {
        /// <summary>The brief explains what it means for the AI.</summary>
        internal const string NearHoloPad = "near a holopad";

        private readonly StationAiSurvey _survey;
        private readonly AiCore _core;
        private readonly Func<string, bool> _isHeard;

        /// <param name="core">The AI's core, which hears and speaks in its room; null for none.</param>
        /// <param name="isHeard">Whether an account's words may reach the AI; null for everyone's.</param>
        public StationAiEyes(StationAiSurvey survey, AiCore core = null, Func<string, bool> isHeard = null)
        {
            _isHeard = isHeard;
            _survey = survey;
            _core = core;
        }

        public IEnumerable<StationAiCameraReading> Cameras
        {
            get
            {
                foreach ((SecurityCamera camera, string room) in KnownCameras())
                    yield return new StationAiCameraReading(room, camera.IsIntact, camera.IsWorking);
            }
        }

        public IEnumerable<StationAiSighting> Seen
        {
            get
            {
                List<SecurityCamera> working = KnownCameras().Where(known => known.Camera.IsWorking).Select(known => known.Camera).ToList();
                if (working.Count == 0) yield break;
                foreach (HumanHealthController health in SceneRegistry<HumanHealthController>.All)
                {
                    if (!health.TryGetComponent(out Entity body) || body.IsGhost || IsOutOfSight(body.gameObject)) continue;
                    Vector3 feet = body.FeetPosition;
                    if (_survey.RoomAt(body.transform) is not { } room || !working.Any(camera => CanSee(camera, feet))) continue;
                    if (!body.TryGetComponent(out HumanInventory inventory)) continue;
                    yield return new StationAiSighting(body.Ckey, NameOf(inventory, body.Ckey), room, _survey.DoorBy(feet, room),
                        HoloPadBy(feet, room) == null ? LooksOf(inventory) : string.Join(", ", new[] { NearHoloPad, LooksOf(inventory) }.Where(look => look.Length > 0)),
                        health.Snapshot.IsConscious && health.Snapshot.State != HealthState.Dead && body.Owner.IsActive
                            && (_isHeard == null || _isHeard(body.Ckey)));
                }
            }
        }

        /// <summary>
        /// The room someone speaks in, when a working camera has them in view to hear them; null when none has. A whisper is
        /// too soft for one, and a gesture makes no sound.
        /// </summary>
        public string RoomHearing(Entity body, SpeechMode mode)
        {
            if (mode is not (SpeechMode.Speak or SpeechMode.Shout) || body == null || IsOutOfSight(body.gameObject)) return null;
            return IsByCore(body) || WorkingCamera(body) != null ? _survey.RoomAt(body.transform) : null;
        }

        /// <summary>
        /// Where it speaks from: its core in the core's room, else the holopad by each of <paramref name="accounts"/> or else
        /// the camera nearest them, or for a warning, with none, every working camera in <paramref name="room"/>. Someone no
        /// camera has in view any more is answered in the room.
        /// </summary>
        public List<DeviceSpeechSource> Mouths(string room, IReadOnlyList<string> accounts)
        {
            List<DeviceSpeechSource> mouths = new();
            foreach (HumanHealthController health in SceneRegistry<HumanHealthController>.All)
            {
                if (!health.TryGetComponent(out Entity body) || body.IsGhost || body.Ckey == null || !accounts.Contains(body.Ckey)) continue;
                Vector3 feet = body.FeetPosition;
                Vector3? point = IsByCore(body) ? _core.Mouth : HoloPadBy(feet, _survey.RoomAt(body.transform)) is { } pad ? pad.Mouth : WorkingCamera(body) is { } near ? near.Mouth : null;
                if (point is { } mouth && !mouths.Exists(known => known.Point == mouth)) mouths.Add(new DeviceSpeechSource(mouth, feet));
            }

            if (mouths.Count == 0 && IsCoreRoom(room)) mouths.Add(new DeviceSpeechSource(_core.Mouth));
            else if (mouths.Count == 0)
                mouths.AddRange(KnownCameras().Where(known => known.Room == room && known.Camera.IsWorking).Select(known => new DeviceSpeechSource(known.Camera.Mouth)));
            return mouths;
        }

        /// <summary>In the room of its core, where it needs no camera to hear and be heard.</summary>
        private bool IsByCore(Entity body) => _core != null && IsCoreRoom(_survey.RoomAt(body.transform));

        private bool IsCoreRoom(string room) => room != null && _core != null && _core.IsRunning && room == _survey.RoomOf(_core.Placed);

        /// <summary>The nearest working holopad in the room of someone at <paramref name="feet"/>; null for none near enough.</summary>
        private HoloPad HoloPadBy(Vector3 feet, string room)
        {
            HoloPad nearest = null;
            float best = HoloPad.Reach * HoloPad.Reach;
            if (room == null) return null;
            foreach (HoloPad pad in SceneRegistry<HoloPad>.All)
            {
                float distance = (pad.transform.position - feet).sqrMagnitude;
                if (distance > best || !pad.IsWorking || _survey.RoomOf(pad.Placed) != room) continue;
                best = distance;
                nearest = pad;
            }

            return nearest;
        }

        private SecurityCamera WorkingCamera(Entity body)
        {
            Vector3 feet = body.FeetPosition;
            return KnownCameras().Select(known => known.Camera).Where(camera => camera.IsWorking && CanSee(camera, feet))
                .OrderBy(camera => (camera.Lens - feet).sqrMagnitude).FirstOrDefault();
        }

        private IEnumerable<(SecurityCamera Camera, string Room)> KnownCameras()
        {
            foreach (SecurityCamera camera in SceneRegistry<SecurityCamera>.All)
                if (_survey.RoomOf(camera.Placed) is { } room) yield return (camera, room);
        }

        /// <summary>Shut in a locker or down a pipe.</summary>
        private static bool IsOutOfSight(GameObject body) => StowRegistry.TryGet(body, out IBodyStow stow) && !stow.InTheOpen;

        /// <summary>Lines of sight run level at eye height, where walls and windows are measured.</summary>
        private static bool CanSee(SecurityCamera camera, Vector3 feet)
        {
            Vector3 way = feet - camera.transform.position;
            if (Mathf.Abs(way.x) > SecurityCamera.ViewRange || Mathf.Abs(way.z) > SecurityCamera.ViewRange) return false;
            float height = camera.transform.position.y + VisionOccluder.EyeHeight;
            Vector3 lens = camera.Lens;
            return VisionLineOfSight.HasSight(new Vector3(lens.x, height, lens.z), new Vector3(feet.x, height, feet.z));
        }

        /// <summary>Who someone goes by, as the cameras show them: never the name a disguise hides.</summary>
        public static string NameOf(Entity body) =>
            body.TryGetComponent(out HumanInventory inventory) ? NameOf(inventory, body.Ckey) : body.Mind.DisplayName;

        private static string NameOf(HumanInventory inventory, string account)
        {
            string face = PresentedIdentity.FaceName(inventory);
            string card = PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity) ? identity.Name : null;
            // Either may be an account's name, for a character without one.
            string name = PresentedIdentity.NameFor(PublicName(face, account), PublicName(card, account));
            return name ?? StationAiText.OneLine(PresentedIdentity.DisplayName(inventory), 120);
        }

        private static string PublicName(string name, string account) =>
            string.IsNullOrWhiteSpace(name) ? null : StationAiText.PublicName(name, account);

        /// <summary>What examine says of them, and what is in their hands.</summary>
        private static string LooksOf(HumanInventory inventory)
        {
            List<string> looks = CharacterExamineDetail.Lines(inventory, false)
                .Select(line => StationAiText.OneLine(ExamineKeywordFormatter.StripTags(line.Text), 160).TrimEnd('.', '!')).ToList();
            // Not the name with a hand label: a player wrote that, and may not want it sent.
            string held = string.Join(" and ", inventory.Hands.PlayerHands.Where(hand => hand != null && !hand.IsEmpty() && hand.ItemInHand != null)
                .Select(hand => StationAiText.OneLine(hand.ItemInHand.PlainName, 40)));
            if (held.Length > 0) looks.Add("holding " + held);
            return string.Join(", ", looks);
        }
    }
}
