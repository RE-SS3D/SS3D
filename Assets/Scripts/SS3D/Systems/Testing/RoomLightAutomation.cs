using FishNet;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Commands;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:room-light (plan room-light-profiles, todo <c>mp-smoke</c>): the host changes a room's
    /// Lighting through the room form's own undo command and undoes it; a remote client checks the synced profile and
    /// that every fixture of the room shines in its colour, live and again after it reconnects.
    /// </summary>
    public static class RoomLightAutomation
    {
        // Host: the room edits applied so far, so undo_room_light reverts the latest, as the editor's undo would.
        private static readonly Stack<EditAreaPropertiesCommand> Applied = new();

        public static bool Handles(string opcode) => opcode is "room_light" or "undo_room_light" or "wait_remote_clients"
            or "assert_room_light";

        /// <summary>
        /// Host: <c>room_light &lt;areaId&gt; &lt;profile&gt;</c> sets the room's Lighting override, <c>undo_room_light</c>
        /// reverts the latest, <c>wait_remote_clients &lt;n&gt;</c> waits for exactly n remote connections. Client:
        /// <c>assert_room_light &lt;areaId&gt; &lt;profile&gt;</c>.
        /// </summary>
        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "room_light":
                    TestSignal.Emit(nameof(RoomLightAutomation), "RoomLightSet", SetRoomLight(ParseArea(args[0]), args[1]));
                    break;
                case "undo_room_light":
                    TestSignal.Emit(nameof(RoomLightAutomation), "RoomLightUndone", UndoRoomLight());
                    break;
                case "wait_remote_clients":
                    int count = int.Parse(args[0], CultureInfo.InvariantCulture);
                    yield return Wait(() => RemoteClientCount() == count, timeoutSeconds, () => $"wait_remote_clients {count}");
                    break;
                case "assert_room_light":
                    string seen = null;
                    AreaId areaId = ParseArea(args[0]);
                    yield return Wait(() => RoomShows(areaId, args[1], out seen), timeoutSeconds,
                        () => $"assert_room_light {args[0]} {args[1]} (last seen: {seen})");
                    TestSignal.Emit(nameof(RoomLightAutomation), "RoomLightSeen", seen);
                    break;
                default:
                    throw new InvalidOperationException($"RoomLightAutomation has no step {opcode}");
            }
        }

        /// <summary>Host: applies the room form's edit with only the Lighting changed.</summary>
        public static string SetRoomLight(AreaId areaId, string profileId)
        {
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            if (!areas.TryGetArea(areaId, out AreaRecord room))
                throw new InvalidOperationException($"room_light: no room {areaId.Value}");

            var command = new EditAreaPropertiesCommand(areas, room, room.DisplayName, room.ParentTag, room.AmbienceProfileId,
                LightProfiles.Normalize(profileId), room.DefaultRequiredAccess.Value);
            command.Apply(null);
            Applied.Push(command);
            return $"{room.DisplayName}: {room.EffectiveLightProfileId}";
        }

        /// <summary>Host: reverts the latest <see cref="SetRoomLight"/>.</summary>
        public static string UndoRoomLight()
        {
            if (Applied.Count == 0)
                throw new InvalidOperationException("undo_room_light: nothing to undo");

            Applied.Pop().Revert(null);
            return "reverted";
        }

        private static int RemoteClientCount() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

        /// <summary>
        /// The room's synced profile is <paramref name="profileId"/>, it has at least one fixture, and every lit light of
        /// its fixtures shines in that profile's colour. Fixtures are wall mounts, which every client registers.
        /// </summary>
        private static bool RoomShows(AreaId areaId, string profileId, out string seen)
        {
            seen = "no area subsystem";
            if (!SubSystems.TryGet(out AreaSubSystem areas))
                return false;

            areas.TryGetLightProfileId(areaId, out string synced);
            Color expected = LightProfiles.Resolve(profileId).LightColor;
            int fixtures = 0;
            int wrong = 0;
            string wrongColour = "";
            foreach (PlacedTileObject tileObject in ClientWallMounts.All)
            {
                LightPower fixture = tileObject != null ? tileObject.GetComponentInChildren<LightPower>() : null;
                if (fixture == null || !areas.TryResolveAreaIdForDevice(tileObject, out AreaId fixtureArea) || fixtureArea != areaId)
                    continue;

                fixtures++;
                foreach (Light light in fixture.GetComponentsInChildren<Light>())
                {
                    if (!light.enabled || ColoursMatch(light.color, expected))
                        continue;
                    wrong++;
                    wrongColour = ColorUtility.ToHtmlStringRGB(light.color);
                }
            }

            seen = $"synced '{synced}', {fixtures} fixture(s), {wrong} light(s) off-colour {wrongColour}".TrimEnd();
            return string.Equals(synced, profileId, StringComparison.OrdinalIgnoreCase) && fixtures > 0 && wrong == 0;
        }

        private static bool ColoursMatch(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        private static AreaId ParseArea(string arg) => new(ushort.Parse(arg, CultureInfo.InvariantCulture));

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, Func<string> label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label()}");
                yield return null;
            }
        }
    }
}
