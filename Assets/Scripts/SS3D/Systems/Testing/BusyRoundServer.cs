using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The server's part of the busy round: does what a client can't do by itself, on request (<see cref="BusyRoundMail"/>),
    /// until the watched client has finished. Places it answers with are "x,z" each.
    /// </summary>
    public sealed class BusyRoundServer
    {
        private const float LockerMetres = 12f;
        /// <summary>How far off the nearest wall or machine may be.</summary>
        private const float SearchMetres = 25f;
        private const float AwayMetres = 25f;
        private const int FightTiles = 60;
        private const float BuildMetres = 8f;
        private const float StandSeconds = 20f;
        private const int Walls = 8;
        private const float WallSeconds = 0.4f;

        /// <summary>How much of the station a crowd's walk may cover: the nearest this many tiles.</summary>
        private const int WanderFrom = 150;
        private const int WanderTo = 900;

        private readonly BusyRoundMail _mail;
        private readonly Random _random = new(1);
        private readonly List<Vector2Int> _lastRoute = new();
        private readonly List<(Vector3 Spot, TileObjectSo Floor, Direction Direction)> _built = new();
        private Vector3 _fight;

        public BusyRoundServer(BusyRoundMail mail) => _mail = mail;

        public IEnumerator Serve()
        {
            while (!_mail.Finished)
            {
                foreach ((string stem, string name, string request) in _mail.Waiting())
                {
                    string reply = string.Empty;
                    yield return Do(name, request.Split(' '), answer => reply = answer);
                    _mail.Answer(stem, reply);
                }

                yield return null;
            }
        }

        private static string At(float x, float z) => FormattableString.Invariant($"{x},{z}");

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static Entity BodyOf(string ckey) =>
            SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(body => body != null && body.Owner.IsValid && body.Ckey == ckey);

        private IEnumerator Do(string name, string[] request, Action<string> answer)
        {
            // Asked as the round ended: an empty answer, and the asker sees it has no body either.
            Entity body = BodyOf(name);
            if (body == null)
                yield break;

            Vector3 here = body.transform.position;
            switch (request[0])
            {
                case "route":
                    yield return BusyRoundRoute.FindFarthest(here, _lastRoute);
                    answer(Join(_lastRoute));
                    break;
                case "wander":
                    List<Vector2Int> way = new();
                    yield return BusyRoundRoute.FindFarthest(here, way, _random.Next(WanderFrom, WanderTo));
                    answer(Join(way));
                    break;
                case "place":
                    Teleport(body, Number(request[1]), here.y, Number(request[2]));
                    break;
                case "away":
                    Vector2Int away = _lastRoute.First(cell => new Vector2(cell.x - here.x, cell.y - here.z).magnitude > AwayMetres);
                    // One a blast knocked down can't be put elsewhere until it stands.
                    float giveUp = Time.realtimeSinceStartup + StandSeconds;
                    while ((body.transform.position - here).magnitude < AwayMetres * 0.5f && Time.realtimeSinceStartup < giveUp)
                    {
                        Teleport(body, away.x, 0f, away.y);
                        yield return new WaitForSecondsRealtime(0.5f);
                    }

                    answer("now at " + At(body.transform.position.x, body.transform.position.z));
                    break;
                case "lockers":
                    answer(SetLockers(here, request[1] == "open").ToString(CultureInfo.InvariantCulture));
                    break;
                case "unhurt":
                    EntityInvincibility.SetServer(body.Owner.ClientId, true);
                    break;
                case "arm":
                    Arm(body);
                    break;
                case "fight-here":
                    _fight = here;
                    break;
                case "fight":
                    // Round the watched player, where they could walk to, and every one shoots at the middle.
                    List<Vector2Int> near = new();
                    yield return BusyRoundRoute.Reach(_fight, near, FightTiles);
                    Vector2Int spot = near[_random.Next(near.Count)];
                    Teleport(body, spot.x, _fight.y, spot.y);
                    answer(At(_fight.x, _fight.z));
                    break;
                case "disarm":
                    Hands(body).PlayerHands.ToList().ForEach(hand => hand.Container.Purge());
                    break;
                case "build":
                    yield return Build(here);
                    answer(_built.Count.ToString(CultureInfo.InvariantCulture));
                    break;
                case "unbuild":
                    yield return Unbuild();
                    break;
                case "panel":
                    answer(OpenNearestPanel(body));
                    break;
                default:
                    throw new InvalidOperationException($"busy_serve: unknown request {request[0]}");
            }
        }

        private static string Join(IEnumerable<Vector2Int> cells) => string.Join(" ", cells.Select(cell => At(cell.x, cell.y)));

        private static void Teleport(Entity body, float x, float y, float z) =>
            BodyMover.ServerTeleport(body.gameObject, new Vector3(x, y, z), body.transform.rotation);

        private static Hands Hands(Entity body) => body.GetComponent<Hands>();

        private static void Arm(Entity body)
        {
            Hands hands = Hands(body);
            foreach (Hand hand in hands.PlayerHands)
                hand.Container.Purge();

            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(right);
            Item rifle = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.M4, right.Container);
            rifle.GetComponent<RangedWeaponItemExtension>().ServerSetAutomatic(true);
        }

        private static List<T> Near<T>(Vector3 around, float metres)
            where T : class =>
            Physics.OverlapSphere(around, metres).Select(part => part.GetComponentInParent<T>()).Where(found => found != null).Distinct().ToList();

        private static int SetLockers(Vector3 around, bool open)
        {
            int changed = 0;
            foreach (NetworkedOpenable locker in Near<NetworkedOpenable>(around, LockerMetres))
            {
                if (locker.IsOpen() == open)
                    continue;
                locker.SetOpenState(open);
                changed++;
            }

            return changed;
        }

        /// <summary>Tiles with a floor and nothing standing on them, nearest first.</summary>
        private static List<Vector2Int> FloorsNear(Vector3 around, float metres)
        {
            TileMap map = SubSystems.Get<TileSubSystem>().CurrentMap;
            Vector2Int middle = TileCoord.At(around, TileMapRegistry.StationId).Grid;
            int reach = Mathf.CeilToInt(metres);
            List<Vector2Int> found = new();
            for (int x = -reach; x <= reach; x++)
            {
                for (int z = -reach; z <= reach; z++)
                {
                    Vector2Int cell = middle + new Vector2Int(x, z);
                    Vector3 world = new(cell.x, 0f, cell.y);
                    if ((x != 0 || z != 0) && new Vector2(x, z).magnitude <= metres
                        && TryGetTurf(map, world, TileObjectGenericType.Floor, out _)
                        && map.TryGetTileLocation(TileLayer.FurnitureBase, world, out ITileLocation furniture) && furniture.IsFullyEmpty())
                        found.Add(cell);
                }
            }

            if (found.Count == 0)
                throw new InvalidOperationException($"busy_serve: no free floor near {around}");
            return found.OrderBy(cell => (cell - middle).sqrMagnitude).ToList();
        }

        private static bool TryGetTurf(TileMap map, Vector3 world, TileObjectGenericType kind, out PlacedTileObject turf)
        {
            turf = null;
            return map.TryGetTileLocation(TileLayer.Turf, world, out ITileLocation location)
                && location.TryGetPlacedObject(out turf) && turf.GenericType == kind;
        }

        /// <summary>Walls on the floors round <paramref name="around"/>, one after another, of the kind the nearest wall is.</summary>
        private IEnumerator Build(Vector3 around)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileObjectSo wall = Near<PlacedTileObject>(around, SearchMetres)
                .Where(placed => placed.Layer == TileLayer.Turf && placed.GenericType == TileObjectGenericType.Wall)
                .OrderBy(placed => (placed.transform.position - around).sqrMagnitude).First().tileObjectSO;
            yield return null;
            _built.Clear();
            foreach (Vector2Int cell in FloorsNear(around, BuildMetres).Where(cell => (cell - TileCoord.At(around, TileMapRegistry.StationId).Grid).sqrMagnitude > 4).Take(Walls))
            {
                Vector3 world = new(cell.x, 0f, cell.y);
                TryGetTurf(tiles.CurrentMap, world, TileObjectGenericType.Floor, out PlacedTileObject floor);
                (Vector3, TileObjectSo, Direction) before = (world, floor.tileObjectSO, floor.Direction);
                if (tiles.Construction.TryPlaceTile(wall, world, Direction.North, replaceExisting: true).Success)
                    _built.Add(before);
                yield return new WaitForSecondsRealtime(WallSeconds);
            }
        }

        private IEnumerator Unbuild()
        {
            IConstructionService construction = SubSystems.Get<TileSubSystem>().Construction;
            foreach ((Vector3 spot, TileObjectSo floor, Direction direction) in _built)
            {
                construction.TryPlaceTile(floor, spot, direction, replaceExisting: true);
                yield return new WaitForSecondsRealtime(WallSeconds);
            }
        }

        private static string OpenNearestPanel(Entity body)
        {
            Vector3 here = body.transform.position;
            IGhostViewable panel = Near<IGhostViewable>(here, SearchMetres)
                .Where(part => part.GhostsMayView)
                .OrderBy(part => (((MonoBehaviour)part).transform.position - here).sqrMagnitude).First();
            panel.ServerOpenForGhost(body.Owner, interactive: false);
            return ((MonoBehaviour)panel).name;
        }
    }
}
