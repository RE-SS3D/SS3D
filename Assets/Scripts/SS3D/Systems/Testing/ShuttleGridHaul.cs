using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SS3D.Core;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// mppm:shuttle-grid, phase <c>haul</c>: a locker built on a floor of the station's beside the platform at rest slides over
    /// tiles of the shuttle's. The client must see it slide without a jump or a turn as it comes to hang under the grid, and
    /// end up where the server has it. The later phases then fly it. The second one goes aboard while the platform lies turned.
    /// </summary>
    internal static class ShuttleGridHaul
    {
        private const float Seconds = 7f;

        /// <summary>Slides some 7 m.</summary>
        private const float PushSpeed = 7f;
        private const float PushDecay = 1f;

        /// <summary>Two packets may be shown in one frame: on along the way it may run this far ahead.</summary>
        private const float CatchUp = 0.4f;
        private const float MaxJump = 0.1f;
        private const float MaxTurn = 2f;
        private const float MaxApart = 0.02f;

        /// <summary>From the shuttle's tiles to the station's floor beside them.</summary>
        private static readonly Vector3 Beside = new(4f, 0f, 0f);

        /// <summary>The shuttle's tiles, half of them past the edge of its deck, on its own map.</summary>
        private static Vector3 TilesAboard(string label) => new(7f, 0f, label == "near" ? 5f : -5f);

        public static IEnumerator Run(ShuttleGrid grid, string label, float timeoutSeconds)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!tiles.TryGetMap(grid.Id, out TileMap hull))
            {
                throw new InvalidOperationException("shuttle-grid: the platform has no tile map");
            }

            ShuttleGridBystander.Lay(hull, TilesAboard(label), 1);
            Vector3 floor = ShuttleGridBystander.Tile(grid.Shown.PointToWorld(TilesAboard(label) + Beside));
            ShuttleGridBystander.Lay(ShuttleGridBystander.Station, floor, 1);
            if (!ShuttleGridBystander.Station.PlaceTileObject((TileObjectSo)tiles.GetAsset("Locker"), floor, Direction.North, true, false, false, out GameObject locker))
            {
                throw new InvalidOperationException("shuttle-grid: no locker beside the platform");
            }

            yield return new WaitForSeconds(4f);
            Draggable draggable = locker.GetComponent<Draggable>();
            ShuttleGridAutomation.Write(ShuttleGridAutomation.GoFile("haul", label), "0");
            yield return new WaitForSeconds(1f);
            draggable.ServerPushSlide(grid.Shown.Rotation * Vector3.left * PushSpeed, PushDecay, PushSpeed);
            string file = ShuttleGridAutomation.RideFile("haul", label);
            yield return ShuttleGridAutomation.Wait(() => File.Exists(file), timeoutSeconds, "the client to see the locker aboard");

            Dictionary<string, float> seen = ShuttleGridAutomation.Values(file);
            Vector3 at = grid.Shown.PointToLocal(locker.transform.position);
            float apart = new Vector2(seen["x"] - at.x, seen["z"] - at.z).magnitude;
            TestSignal.Emit(null, "ShuttleGridMeasured", FormattableString.Invariant(
                $"haul {label}: client {File.ReadLines(file).First()} | server at {at:F3} hangs under {locker.transform.parent?.name} apart={apart:F4}"));
            List<string> failed = new();
            if (!locker.transform.IsChildOf(grid.transform) || seen["aboard"] < 1f)
            {
                failed.Add("the locker is not aboard on both sides");
            }

            if (seen["jump"] > MaxJump)
            {
                failed.Add($"the client saw the locker jump {seen["jump"]:F2} m");
            }

            if (apart > MaxApart)
            {
                failed.Add($"the client has the locker {apart:F2} m from where it is");
            }

            if (seen["turned"] > MaxTurn)
            {
                failed.Add($"the client saw the locker turn {seen["turned"]:F1} degrees");
            }

            // The floor stays: loose furniture goes with the tile it was built on.
            ShuttleGridAutomation.Miss("haul", label, failed);
        }

        /// <summary>Client: follows the locker nearest the platform, frame by frame.</summary>
        public static IEnumerator Watch(ShuttleGrid grid, string label)
        {
            Vector3 beside = grid.Shown.PointToWorld(TilesAboard(label) + Beside);
            Transform locker = SceneRegistry<Draggable>.All
                .OrderBy(furniture => Vector3.Distance(furniture.transform.position, beside)).First().transform;
            Quaternion facing = locker.rotation;
            float turned = 0f;
            StringBuilder trace = new();
            Vector3 last = locker.position;
            float jump = 0f;
            float until = Time.time + Seconds;
            while (Time.time < until)
            {
                yield return new WaitForEndOfFrame();
                Vector3 now = locker.position;
                Vector3 step = now - last;

                // It only ever slides toward the platform's -X, and from the frame it comes aboard no faster than it was pushed.
                // Before that it is a station piece like any other, whose packets may bunch up.
                float along = Vector3.Dot(step, grid.Shown.Rotation * Vector3.left);
                float ahead = locker.IsChildOf(grid.transform) ? along - (PushSpeed * Time.deltaTime) - CatchUp : 0f;
                float off = Mathf.Max(-along, ahead, (step - (grid.Shown.Rotation * Vector3.left * along)).magnitude);
                jump = Mathf.Max(jump, off);
                last = now;
                turned = Mathf.Max(turned, Quaternion.Angle(facing, locker.rotation));
                trace.AppendLine(FormattableString.Invariant($"{Time.time:F3} world={now:F3} deck={grid.Shown.PointToLocal(now):F3} aboard={locker.IsChildOf(grid.transform)} off={off:F3} turned={Quaternion.Angle(facing, locker.rotation):F2}"));
            }

            Vector3 at = grid.Shown.PointToLocal(locker.position);
            ShuttleGridAutomation.Write(ShuttleGridAutomation.PathOf($"haul-{label}-trace-client"), trace.ToString());
            ShuttleGridAutomation.Write(ShuttleGridAutomation.RideFile("haul", label), string.Format(CultureInfo.InvariantCulture,
                "jump={0:F4} aboard={1} x={2:F4} z={3:F4} turned={4:F3}", jump, locker.IsChildOf(grid.transform) ? 1 : 0, at.x, at.z, turned));
        }
    }
}
