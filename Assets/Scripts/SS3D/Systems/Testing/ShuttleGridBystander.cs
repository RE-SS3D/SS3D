using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// mppm:shuttle-grid, phase <c>bystand</c>: the client stands on a floor of the station's while the platform circles it, and
    /// writes where it drew the platform and which server tick that was; the host holds that against where it had it then.
    /// </summary>
    internal sealed class ShuttleGridBystander
    {
        /// <summary>Between ticks the client goes straight and the platform doesn't; the packets hold floats (metres, degrees).</summary>
        private const float MaxApart = 0.02f;
        private const float MaxTurnedApart = 0.1f;

        /// <summary>How far off the circle the platform gets while the client, without poses, takes it straight on (metres).</summary>
        private const float HitchSeconds = GridTrack.MaxAheadTicks / 30f;
        private const float HitchApart = ShuttleGridCircle.FullSpeed * ShuttleGridCircle.FullSpeed * HitchSeconds * HitchSeconds / (2f * ShuttleGridCircle.Radius);
        private const float MaxOwnDrift = 0.02f;

        private static readonly string[] FloorAssets = { "Plenum", "TileGrey" };

        private readonly ShuttleGrid _grid;
        private readonly Entity _own;
        private readonly GridRider _rider;
        private readonly string _label;
        private readonly Vector3 _ownAt;
        private readonly StringBuilder _lines = new();

        public ShuttleGridBystander(ShuttleGrid grid, Entity own, string label)
        {
            (_grid, _own, _label, _ownAt) = (grid, own, label, own.transform.position);
            _rider = GridRider.Of(own.gameObject);
        }

        private static string FileOf(string label) => ShuttleGridAutomation.PathOf($"bystand-{label}-seen");

        /// <summary>Client, at the end of a frame.</summary>
        public void Frame() => _lines.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:R} {1:R} {2:R} {3:R} {4:R} {5}", _grid.ShownTick,
            _grid.transform.position.x, _grid.transform.position.z, _grid.transform.eulerAngles.y,
            Vector3.Distance(_own.transform.position, _ownAt), _rider.GridId));

        public void Write() => ShuttleGridAutomation.Write(FileOf(_label), _lines.ToString());

        public static TileMap Station => SubSystems.Get<TileSubSystem>().TryGetMap(TileMapRegistry.StationId, out TileMap station) ? station : null;

        /// <summary>Server: three by three tiles of the station's, in the middle of the circle.</summary>
        public static void LayFloor(Vector3 centre) => Lay(Station, Tile(centre), 1);

        public static void LiftFloor(Vector3 centre) => Lift(Station, Tile(centre), 1);

        /// <summary>Server: plating and floor on every tile up to <paramref name="reach"/> from <paramref name="middle"/>, on that map.</summary>
        public static void Lay(TileMap map, Vector3 middle, int reach)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            foreach (string asset in FloorAssets)
            {
                foreach (Vector3 tile in Around(middle, reach))
                {
                    map.PlaceTileObject((TileObjectSo)tiles.GetAsset(asset), tile, Direction.North, true, false, false, out _);
                }
            }

            Physics.SyncTransforms();
        }

        public static void Lift(TileMap map, Vector3 middle, int reach)
        {
            foreach (Vector3 tile in Around(middle, reach))
            {
                map.ClearTileObject(tile, TileLayer.Turf, Direction.North);
                map.ClearTileObject(tile, TileLayer.Plenum, Direction.North);
            }
        }

        public static Vector3 Tile(Vector3 at) => new(Mathf.Round(at.x), 0f, Mathf.Round(at.z));

        /// <summary>Server: what the client drew against what was flown.</summary>
        public static void Judge(ShuttleGridCircle circle, string label, bool hitch, List<string> failed)
        {
            int compared = 0;
            float apart = 0f;
            float turned = 0f;
            float own = 0f;
            bool aboard = false;
            foreach (string line in File.ReadLines(FileOf(label)))
            {
                string[] seen = line.Split(' ');
                float Value(int index) => float.Parse(seen[index], CultureInfo.InvariantCulture);
                own = Mathf.Max(own, Value(4));
                aboard |= seen[5] != "0";
                if (!circle.TryGetFlown(double.Parse(seen[0], CultureInfo.InvariantCulture), out GridFrame flown))
                {
                    continue;
                }

                compared++;
                apart = Mathf.Max(apart, new Vector2(Value(1) - flown.Position.x, Value(2) - flown.Position.z).magnitude);
                turned = Mathf.Max(turned, Mathf.Abs(Mathf.DeltaAngle(Value(3), flown.Yaw)));
            }

            TestSignal.Emit(null, "ShuttleGridMeasured", string.Format(CultureInfo.InvariantCulture,
                "bystand {0}: frames={1} apart={2:F4} turnedApart={3:F3} ownDrift={4:F4} aboard={5}", label, compared, apart, turned, own, aboard));
            if (compared < 30 || apart > (hitch ? MaxApart + HitchApart : MaxApart) || turned > MaxTurnedApart)
            {
                failed.Add($"a bystander saw the platform {apart:F3} m and {turned:F2} degrees from where it was at that tick ({compared} frames)");
            }

            if (aboard || own > MaxOwnDrift)
            {
                failed.Add($"the bystander was taken along ({own:F3} m)");
            }
        }

        private static IEnumerable<Vector3> Around(Vector3 middle, int reach)
        {
            for (int x = -reach; x <= reach; x++)
            {
                for (int z = -reach; z <= reach; z++)
                {
                    yield return middle + new Vector3(x, 0f, z);
                }
            }
        }
    }
}
