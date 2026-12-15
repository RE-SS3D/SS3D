using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:drag-furniture (Documents/architecture/systems/dragging.md): a server-side dummy pulls furniture a few
    /// metres and a remote client checks that its own copy moves along and stops where the server's did. The server leaves
    /// its positions in the temp folder (<see cref="MarkPath"/>), since both peers run on one machine. mppm:bolt-furniture
    /// has the server unbolt a machine, drag it and bolt it down on another tile (<see cref="FloorBolts"/>): the client's map,
    /// live and after rejoining, must hold it on that tile and no longer on the old one.
    /// </summary>
    public sealed class FurnitureDragAutomation : IRemoteProofSteps
    {
        /// <summary>How far the dummy walks (metres).</summary>
        private const float WalkMetres = 3f;

        /// <summary>Open floor the pull needs: one tile of rope, then the walk and the dummy's own room (metres).</summary>
        private const float ClearMetres = WalkMetres + 1.5f;

        private const float WalkSpeed = 1.2f;

        /// <summary>How far from the line other things must keep: half a wide machine (metres).</summary>
        private const float HalfWidth = 0.5f;

        /// <summary>How long the host waits after a client first observes the furniture, so it sees it standing still first.</summary>
        private const float ObserveSeconds = 3f;

        /// <summary>The client's copy must come to rest this close to the server's (metres).</summary>
        private const float RestTolerance = 0.1f;

        /// <summary>The furniture the last <c>drag_furniture</c> pulled.</summary>
        internal static PlacedTileObject Dragged;

        public bool Handles(string opcode) => opcode is "drag_furniture" or "assert_furniture_dragged"
            or "move_bolted_furniture" or "assert_furniture_bolted";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            string asset = args.Length == 1 ? args[0] : throw new InvalidOperationException($"{opcode} takes one tile object name");
            return opcode switch
            {
                "drag_furniture" => Drag(asset, timeoutSeconds),
                "move_bolted_furniture" => MoveBolted(asset, timeoutSeconds),
                "assert_furniture_bolted" => AssertBolted(asset, timeoutSeconds),
                "assert_furniture_dragged" => AssertDragged(asset, timeoutSeconds),
                _ => throw new InvalidOperationException($"FurnitureDragAutomation has no step {opcode}"),
            };
        }

        /// <summary>Server: places <paramref name="asset"/> on open floor near the host, lets a client find it, and drags it <see cref="WalkMetres"/>.</summary>
        private static IEnumerator Drag(string asset, float timeoutSeconds)
        {
            yield return Place(asset);
            PlacedTileObject placed = Dragged;
            Vector3 along = PullDirection;
            yield return Wait(() => placed.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                $"drag_furniture {asset}: a remote client to observe it");
            Mark(asset, "placed", placed);
            yield return new WaitForSeconds(ObserveSeconds);
            yield return Pull(placed, along);
            yield return new WaitForSeconds(1f);
            Mark(asset, "dragged", placed);
            TestSignal.Emit(placed, "FurnitureDragged", $"{asset} {placed.transform.position}");
        }

        /// <summary>Server: places <paramref name="asset"/> bolted, unbolts it, drags it and bolts it down, then waits for the client to leave and rejoin.</summary>
        private static IEnumerator MoveBolted(string asset, float timeoutSeconds)
        {
            TileMap map = SubSystems.Get<TileSubSystem>().CurrentMap;
            yield return Place(asset);
            PlacedTileObject placed = Dragged;
            FloorBolts bolts = placed.GetComponent<FloorBolts>();
            yield return Wait(() => placed.NetworkObject.Observers.Any(c => !c.IsLocalClient), timeoutSeconds,
                $"move_bolted_furniture {asset}: a remote client to observe it");
            Mark(asset, "placed", placed);
            yield return new WaitForSeconds(ObserveSeconds);
            Require(bolts.Anchored && bolts.ServerSetBolted(map, false), $"move_bolted_furniture: {asset} doesn't unbolt");
            yield return Pull(placed, PullDirection);
            yield return new WaitForSeconds(1f);
            Require(bolts.ServerSetBolted(map, true), $"move_bolted_furniture: {asset} doesn't bolt down at {placed.transform.position}");
            Mark(asset, "bolted", placed);
            TestSignal.Emit(placed, "FurnitureBolted", $"{asset} {placed.WorldOrigin}");

            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, $"move_bolted_furniture {asset}: the client to leave");
            yield return Wait(() => RemoteClients() > 0, timeoutSeconds, $"move_bolted_furniture {asset}: the client to rejoin");
        }

        /// <summary>
        /// Client: the host's <paramref name="asset"/> stands bolted on its new tile in this client's own map, so nothing builds
        /// there, and its old tile is free to build on.
        /// </summary>
        private static IEnumerator AssertBolted(string asset, float timeoutSeconds)
        {
            PlacedRecord start = default;
            PlacedRecord end = default;
            yield return Wait(() => TryReadMark(asset, "placed", out start) && TryReadMark(asset, "bolted", out end), timeoutSeconds,
                $"assert_furniture_bolted {asset}: the host to bolt it down");
            NetworkObject copy = null;
            yield return Wait(() => InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(end.ObjectId, out copy) && copy != null,
                timeoutSeconds, $"assert_furniture_bolted {asset}: the host's {asset}");
            yield return new WaitForSeconds(2f);

            PlacedTileObject placed = copy.GetComponent<PlacedTileObject>();
            Vector2Int from = TileRelocation.CellAt(start.Position);
            Vector2Int to = TileRelocation.CellAt(end.Position);
            TileMap map = SubSystems.Get<TileSubSystem>().CurrentMap;
            float gap = Planar(copy.transform.position - end.Position);
            string seen = $"{asset}: from {from} to {to}, here registered on {placed.WorldOrigin} and {gap:F3} m off";
            Require(from != to, $"assert_furniture_bolted: the host didn't move it; {seen}");
            Require(placed.WorldOrigin == to && gap <= RestTolerance, $"assert_furniture_bolted: wrong tile; {seen}");
            Require(copy.GetComponent<FloorBolts>().Anchored, $"assert_furniture_bolted: still loose; {seen}");
            Require(Holds(map, to, placed) && !CanBuild(map, placed, to), $"assert_furniture_bolted: the new tile isn't taken; {seen}");
            Require(!Holds(map, from, placed) && CanBuild(map, placed, from), $"assert_furniture_bolted: the old tile isn't free; {seen}");
            Debug.Log($"[FurnitureDragAutomation] {seen}");
            TestSignal.Emit(copy, "FurnitureBoltSeen", seen);
        }

        private static bool Holds(TileMap map, Vector2Int cell, PlacedTileObject placed) =>
            map.TryGetTileLocation(placed.Layer, new Vector3(cell.x, 0f, cell.y), out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject there) && there == placed;

        private static bool CanBuild(TileMap map, PlacedTileObject placed, Vector2Int cell) =>
            map.EvaluateBuild(placed.tileObjectSO, new Vector3(cell.x, 0f, cell.y), placed.Direction, replaceExisting: false).Length == 0;

        private static int RemoteClients() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

        private static void Require(bool condition, string otherwise)
        {
            if (!condition)
                throw new InvalidOperationException(otherwise);
        }

        /// <summary>
        /// Client: its copy of the host's <paramref name="asset"/> travels with the pull in more than one step, and rests
        /// within <see cref="RestTolerance"/> of where the server's copy did.
        /// </summary>
        private static IEnumerator AssertDragged(string asset, float timeoutSeconds)
        {
            PlacedRecord mark = default;
            NetworkObject copy = null;
            yield return Wait(() => TryReadMark(asset, "placed", out mark)
                && InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(mark.ObjectId, out copy) && copy != null, timeoutSeconds,
                $"assert_furniture_dragged {asset}: the host's {asset}");

            Vector3 last = copy.transform.position;
            float off = Planar(last - mark.Position);
            if (off > RestTolerance)
                throw new InvalidOperationException($"assert_furniture_dragged {asset}: placed {off:F2} m from the server's copy");

            int moves = 0;
            PlacedRecord end = default;
            yield return Wait(() =>
            {
                Vector3 now = copy.transform.position;
                moves += Planar(now - last) > 0.005f ? 1 : 0;
                last = now;
                return TryReadMark(asset, "dragged", out end);
            }, timeoutSeconds, $"assert_furniture_dragged {asset}: the host to finish dragging it");

            yield return new WaitForSeconds(1f);
            float pulled = Planar(end.Position - mark.Position);
            float gap = Planar(copy.transform.position - end.Position);
            string seen = $"{asset}: the server pulled it {pulled:F2} m; this client saw it move over {moves} frames and rest {gap:F3} m away";
            if (moves < 10 || gap > RestTolerance)
                throw new InvalidOperationException($"assert_furniture_dragged {seen}");

            Debug.Log($"[FurnitureDragAutomation] {seen}");
            TestSignal.Emit(copy, "FurnitureDragSeen", seen);
        }

        /// <summary>Which way the last <see cref="Place"/> found open floor.</summary>
        internal static Vector3 PullDirection;

        /// <summary>Server: places <paramref name="asset"/> at the start of a straight run of free floor near the host's body.</summary>
        internal static IEnumerator Place(string asset)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (tiles.GetAsset(asset) is not TileObjectSo so)
                throw new InvalidOperationException($"drag_furniture: no tile object {asset}");

            Entity host = HostBody();
            Vector3 origin = host.transform.position;
            IEnumerable<Vector2Int> cells = Enumerable.Range(-12, 25).SelectMany(x => Enumerable.Range(-12, 25).Select(z => new Vector2Int(x, z)))
                .OrderBy(cell => cell.sqrMagnitude);
            Dragged = null;
            foreach (Vector2Int cell in cells)
            {
                Vector3 at = new(Mathf.Round(origin.x) + cell.x, origin.y, Mathf.Round(origin.z) + cell.y);
                foreach (Vector3 direction in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
                {
                    if (!IsClear(tiles.CurrentMap, so, host, at, direction))
                        continue;

                    PlaceResult result = tiles.Construction.TryPlaceTile(so, new Vector3(at.x, 0f, at.z), Direction.North,
                        replaceExisting: false, skipBuildCheck: false);
                    if (!result.Success || result.Instance == null)
                        continue;

                    Dragged = result.Instance.GetComponent<PlacedTileObject>();
                    PullDirection = direction;
                    yield return null;
                    yield break;
                }
            }

            throw new InvalidOperationException($"drag_furniture {asset}: no open floor {ClearMetres} m long near the host's body");
        }

        private static bool IsClear(TileMap map, TileObjectSo so, Entity host, Vector3 at, Vector3 direction)
        {
            for (int step = 0; step <= Mathf.CeilToInt(WalkMetres); step++)
            {
                Vector3 cell = at + (direction * step);
                Vector3 world = new(cell.x, 0f, cell.z);
                if (!map.TryGetTileLocations(world, out _) || map.EvaluateBuild(so, world, Direction.North, replaceExisting: false).Length > 0)
                    return false;
            }

            Vector3 side = Vector3.Cross(Vector3.up, direction) * HalfWidth;
            return WalkLineFinder.LineOpen(host, at, direction, ClearMetres)
                && WalkLineFinder.LineOpen(host, at + side, direction, ClearMetres)
                && WalkLineFinder.LineOpen(host, at - side, direction, ClearMetres);
        }

        /// <summary>Server: a dummy takes <paramref name="placed"/> on the rope, walks <see cref="WalkMetres"/> along <paramref name="along"/>, and lets go.</summary>
        private static IEnumerator Pull(PlacedTileObject placed, Vector3 along)
        {
            Draggable draggable = placed.GetComponent<Draggable>();
            Vector3 from = placed.transform.position + (along * 1.2f);
            from.y = HostBody().transform.position.y;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(from, Quaternion.LookRotation(-along));
            try
            {
                yield return new WaitForSeconds(1f);
                from = dummy.transform.position;
                draggable.ServerSetDrag(true, dummy.transform);
                if (!draggable.Dragged)
                    throw new InvalidOperationException($"the dummy can't drag {placed.name}");

                for (float walked = 0f; walked < WalkMetres; walked += WalkSpeed * Time.deltaTime)
                {
                    if (!draggable.Dragged)
                        throw new InvalidOperationException($"the drag of {placed.name} ended {walked:F1} m into the walk");

                    dummy.transform.position = from + (along * walked);
                    yield return null;
                }

                draggable.ServerSetDrag(false, dummy.transform);
            }
            finally
            {
                if (draggable != null && draggable.Dragged)
                    draggable.ServerSetDrag(false, dummy.transform);

                if (dummy != null && dummy.IsSpawned)
                    InstanceFinder.ServerManager.Despawn(dummy.gameObject);
            }
        }

        /// <summary>What the server wrote down about its copy at one point of the scenario.</summary>
        internal struct PlacedRecord
        {
            public int ObjectId;
            public Vector3 Position;
        }

        private static string MarkPath(string asset, string moment) => Path.Combine(Path.GetTempPath(), $"ss3d-mppm-{asset}-{moment}.txt");

        internal static void Mark(string asset, string moment, PlacedTileObject placed)
        {
            Vector3 at = placed.transform.position;
            string path = MarkPath(asset, moment);
            string line = string.Format(CultureInfo.InvariantCulture, "{0} {1:R} {2:R} {3:R}", placed.ObjectId, at.x, at.y, at.z);

            // Written aside and moved, so the client never reads half a line.
            File.WriteAllText(path + ".new", line);
            File.Delete(path);
            File.Move(path + ".new", path);
        }

        /// <summary>The server's record, once this run has written it: one older than this peer's play session is another run's.</summary>
        internal static bool TryReadMark(string asset, string moment, out PlacedRecord record)
        {
            record = default;
            string path = MarkPath(asset, moment);
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddSeconds(-Time.unscaledTimeAsDouble))
                return false;

            string[] parts = File.ReadAllText(path).Split(' ');
            float[] at = parts.Skip(1).Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            record = new PlacedRecord { ObjectId = int.Parse(parts[0], CultureInfo.InvariantCulture), Position = new Vector3(at[0], at[1], at[2]) };
            return true;
        }

        internal static Entity HostBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("drag_furniture: the host has no body");
            return entity;
        }

        internal static float Planar(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
