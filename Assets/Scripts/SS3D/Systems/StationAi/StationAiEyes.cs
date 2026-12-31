using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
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
        private readonly StationAiSurvey _survey;

        public StationAiEyes(StationAiSurvey survey)
        {
            _survey = survey;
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
                    yield return new StationAiSighting(body.Ckey, NameOf(inventory, body.Ckey), room, _survey.DoorBy(feet, room), LooksOf(inventory));
                }
            }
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
            string held = string.Join(" and ", inventory.Hands.PlayerHands.Where(hand => hand != null && !hand.IsEmpty() && hand.ItemInHand != null)
                .Select(hand => StationAiText.OneLine(hand.ItemInHand.Name, 40)));
            if (held.Length > 0) looks.Add("holding " + held);
            return string.Join(", ", looks);
        }
    }
}
