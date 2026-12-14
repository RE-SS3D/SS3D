using System.Collections.Generic;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Light loose items float on deep floor liquid, on the server (owner, 2026-12-13: faked, not real physics). Every liquid
    /// step it finds the loose items over tiles standing at least <see cref="FloorLiquidCatalog.FloatFrom"/> deep; every
    /// physics step it lifts each by how far it sits under the surface, so it rests a share of its height in, bobs a little,
    /// drifts toward lower neighbours as a flood runs out, and is slowed by the liquid. Items heavier than
    /// <see cref="FloorLiquidCatalog.FloatsUnder"/>, or bigger than Normal, sink. When the liquid goes, gravity sets them down.
    /// The item's own network transform carries the motion to clients. The server's <see cref="FloorLiquidHazards"/> makes it
    /// on an object of its own and calls <see cref="Find"/> each liquid step; it pushes in its own physics step.
    /// </summary>
    public sealed class FloorLiquidFloating : MonoBehaviour
    {
        // How hard the liquid takes out a floating item's rise and fall, its sideways speed, and its spin, a second.
        private const float Settle = 4f;
        private const float Drag = 2.5f;
        private const float SpinDrag = 3f;
        // Share of its height a floating item sits under the surface, from the lightest to the heaviest that still floats.
        private const float LightestDraft = 0.25f;
        private const float HeaviestDraft = 0.7f;
        // Metres a second it drifts at the most, and seconds one bob takes.
        private const float MostDrift = 0.8f;
        private const float BobSeconds = 3f;
        // Metres over the surface the search reaches, for an item falling in.
        private const float SearchOver = 0.6f;
        // Metres round a floating item a wading body is looked for, and pushes it within; metres a second a body must move
        // to push; and how much of its speed it gives a floating item beside it, falling off to none at the edge.
        private const float BodySearch = 1.6f;
        private const float BodyReach = 1f;
        private const float BodyMoving = 0.2f;
        private const float BodyPush = 0.8f;

        // Read on first use: the subsystem makes this in a field initializer, where Unity forbids asking for layers.
        private static int LoadedItemMask = -1;

        private readonly Collider[] _found = new Collider[64];
        private readonly List<TileCoord> _coords = new();
        private readonly Dictionary<TileCoord, Surface> _deep = new();
        private readonly Dictionary<Rigidbody, Floater> _floaters = new();
        private readonly List<Rigidbody> _gone = new();
        private readonly HashSet<Rigidbody> _seen = new();
        private readonly Dictionary<Transform, Mover> _movers = new();
        private readonly HashSet<Transform> _near = new();
        private readonly List<Transform> _left = new();

        private struct Surface
        {
            public float FloorY;
            public float Y;
            public Vector2 Drift;
        }

        private struct Floater
        {
            public float SurfaceY;
            public Vector2 Drift;
            public float Height;
            public float BottomBelow;
            public float Draft;
            public float Phase;
        }

        // A body wading near what floats: where it was last looked at, and how fast it went since.
        private struct Mover
        {
            public Vector3 Last;
            public float SeenAt;
            public Vector2 Velocity;
        }

        /// <summary>Every liquid step: which loose items lie on deep liquid, and how it stands under each.</summary>
        internal void Find(FloorLiquidTiles tiles, FloorLiquidHazards hazards)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || tiles == null || !SubSystems.TryGet(out TileSubSystem tileSystem) || tileSystem.QueryService == null)
            {
                return;
            }

            ITileQueryService query = tileSystem.QueryService;
            _deep.Clear();
            _seen.Clear();
            tiles.CopyCoords(_coords);
            foreach (TileCoord coord in _coords)
            {
                if (TryGetSurface(tiles, coord, catalog, out float floorY, out float level) && level >= catalog.FloatFrom)
                {
                    Vector3 middle = query.TileToWorld(coord);
                    if (hazards == null || hazards.FrozenShareAt(middle) < 0.5f)
                    {
                        float surface = floorY + level;
                        _deep[coord] = new Surface { FloorY = floorY, Y = surface, Drift = DriftOf(tiles, coord, catalog, surface) };
                    }
                }
            }

            foreach (KeyValuePair<TileCoord, Surface> deep in _deep)
            {
                Vector3 middle = query.TileToWorld(deep.Key);
                float bottom = deep.Value.FloorY - 0.1f;
                float top = deep.Value.Y + SearchOver;
                Vector3 centre = new(middle.x, (bottom + top) * 0.5f, middle.z);
                int count = Physics.OverlapBoxNonAlloc(centre, new Vector3(0.5f, (top - bottom) * 0.5f, 0.5f), _found,
                    Quaternion.identity, ItemMask(), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Consider(_found[i], query, catalog);
                }
            }

            _gone.Clear();
            foreach (Rigidbody body in _floaters.Keys)
            {
                if (!_seen.Contains(body))
                {
                    _gone.Add(body);
                }
            }

            foreach (Rigidbody body in _gone)
            {
                _floaters.Remove(body);
            }

            FindMovers();
        }

        // Every physics step: lifts, slows and drifts what floats.
        private void FixedUpdate()
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (!InstanceFinder.IsServerStarted)
            {
                Clear();
            }
            else if (_floaters.Count > 0 && catalog != null)
            {
                Push(Time.fixedDeltaTime, catalog);
            }
        }

        private void Push(float seconds, FloorLiquidCatalog catalog)
        {
            float gravity = -Physics.gravity.y;
            foreach (KeyValuePair<Rigidbody, Floater> pair in _floaters)
            {
                Rigidbody body = pair.Key;
                Floater floater = pair.Value;
                if (body == null || body.isKinematic || !body.useGravity)
                {
                    continue;
                }

                float bob = Mathf.Sin((Time.time / BobSeconds + floater.Phase) * Mathf.PI * 2f);
                float surface = floater.SurfaceY + bob * catalog.FloatBob;
                float under = Mathf.Clamp01((surface - (body.position.y - floater.BottomBelow)) / floater.Height);
                if (under <= 0f)
                {
                    continue;
                }

                // Lift by how far under it sits: it rests where that is its draft. Wet, it falls and spins slower.
                Vector3 velocity = body.linearVelocity;
                Vector2 carried = floater.Drift + WakeAt(body.position);
                float lift = gravity * under / floater.Draft;
                Vector3 push = new(
                    (carried.x - velocity.x) * Drag * under,
                    lift - velocity.y * Settle * under,
                    (carried.y - velocity.z) * Drag * under);
                body.AddForce(push, ForceMode.Acceleration);
                body.angularVelocity *= Mathf.Exp(-SpinDrag * under * seconds);
            }
        }

        internal void Clear()
        {
            _floaters.Clear();
            _deep.Clear();
            _movers.Clear();
        }

        // The bodies near anything floating, and how fast each moved since the last look.
        private void FindMovers()
        {
            _near.Clear();
            foreach (Rigidbody body in _floaters.Keys)
            {
                if (body == null)
                {
                    continue;
                }

                int count = Physics.OverlapSphereNonAlloc(body.position, BodySearch, _found, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    if (_found[i] is CharacterController controller)
                    {
                        _near.Add(controller.transform);
                    }
                }
            }

            float now = Time.time;
            foreach (Transform near in _near)
            {
                Vector3 position = near.position;
                Vector2 velocity = Vector2.zero;
                if (_movers.TryGetValue(near, out Mover mover) && now > mover.SeenAt)
                {
                    Vector3 moved = (position - mover.Last) / (now - mover.SeenAt);
                    velocity = new Vector2(moved.x, moved.z);
                }

                _movers[near] = new Mover { Last = position, SeenAt = now, Velocity = velocity };
            }

            _left.Clear();
            foreach (Transform mover in _movers.Keys)
            {
                if (mover == null || !_near.Contains(mover))
                {
                    _left.Add(mover);
                }
            }

            foreach (Transform mover in _left)
            {
                _movers.Remove(mover);
            }
        }

        // Metres a second the bodies wading by push the liquid at <paramref name="point"/>: along their way and out from them.
        private Vector2 WakeAt(Vector3 point)
        {
            Vector2 wake = Vector2.zero;
            foreach (KeyValuePair<Transform, Mover> pair in _movers)
            {
                float speed = pair.Value.Velocity.magnitude;
                if (pair.Key == null || speed < BodyMoving)
                {
                    continue;
                }

                Vector3 body = pair.Key.position;
                Vector2 from = new(point.x - body.x, point.z - body.z);
                float distance = from.magnitude;
                if (distance >= BodyReach)
                {
                    continue;
                }

                Vector2 away = distance > 0.01f ? from / distance : pair.Value.Velocity / speed;
                wake += (pair.Value.Velocity + away * speed) * (BodyPush * 0.5f * (1f - distance / BodyReach));
            }

            return wake;
        }

        private static bool TryGetSurface(FloorLiquidTiles tiles, TileCoord coord, FloorLiquidCatalog catalog, out float floorY,
            out float level)
        {
            if (!tiles.TryGetPool(coord, out FloorLiquidPool pool))
            {
                floorY = 0f;
                level = 0f;
                return false;
            }

            floorY = pool.FloorY;
            // All it holds, as it's drawn: a stain drying (soda, blood) stands no lower for it.
            level = FloorLiquidMound.Level(catalog, pool.Litres, pool.Thickness);
            return true;
        }

        // Toward each open neighbour standing lower, by how much lower: a level flood holds still.
        private static Vector2 DriftOf(FloorLiquidTiles tiles, TileCoord coord, FloorLiquidCatalog catalog, float surface)
        {
            if (!tiles.TryGetPool(coord, out FloorLiquidPool pool))
            {
                return Vector2.zero;
            }

            Vector2 drift = Vector2.zero;
            for (int side = 0; side < 4; side++)
            {
                if ((pool.Open & (1 << side)) == 0)
                {
                    continue;
                }

                TileCoord beside = FloorLiquidTiles.Beside(coord, side);
                float there = TryGetSurface(tiles, beside, catalog, out float floorY, out float level) ? floorY + level : pool.FloorY;
                Vector2Int step = beside.Grid - coord.Grid;
                drift += new Vector2(step.x, step.y) * Mathf.Max(0f, surface - there);
            }

            return Vector2.ClampMagnitude(drift * catalog.FloatDrift, MostDrift);
        }

        private void Consider(Collider collider, ITileQueryService query, FloorLiquidCatalog catalog)
        {
            Rigidbody body = collider.attachedRigidbody;
            if (body == null || _seen.Contains(body) || body.isKinematic || !body.useGravity
                || !body.TryGetComponent(out Item item) || !Floats(item, catalog)
                || !_deep.TryGetValue(query.WorldToTile(body.position), out Surface surface))
            {
                return;
            }

            _seen.Add(body);
            Bounds bounds = new(body.position, Vector3.zero);
            bool any = false;
            foreach (Collider part in body.GetComponentsInChildren<Collider>())
            {
                if (part.enabled && !part.isTrigger)
                {
                    if (any)
                    {
                        bounds.Encapsulate(part.bounds);
                    }
                    else
                    {
                        bounds = part.bounds;
                        any = true;
                    }
                }
            }

            float weight = catalog.FloatsUnder > 0f ? Mathf.Clamp01(item.Weight / catalog.FloatsUnder) : 1f;
            _floaters[body] = new Floater
            {
                SurfaceY = surface.Y,
                Drift = surface.Drift,
                Height = Mathf.Max(bounds.size.y, 0.02f),
                BottomBelow = body.position.y - bounds.min.y,
                Draft = Mathf.Lerp(LightestDraft, HeaviestDraft, weight),
                Phase = (body.GetInstanceID() & 1023) / 1023f,
            };
        }

        private static int ItemMask()
        {
            if (LoadedItemMask == -1)
            {
                LoadedItemMask = LayerMask.GetMask("Items");
            }

            return LoadedItemMask;
        }

        private static bool Floats(Item item, FloorLiquidCatalog catalog) =>
            item.Container == null && !item.Dragged && !item.TooHeavyToLift && item.SizeClass <= SizeClass.Normal
            && item.Weight <= catalog.FloatsUnder;
    }
}
