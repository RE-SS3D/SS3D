#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Coimbra;
using SS3D.Attributes;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The heap of things in a locker, worked out by real physics in a world of its own (<see cref="LockerPileSpace"/>): each
    /// item has a solid stand-in (<see cref="LockerPileShape"/>) dropped in from the top of a sealed box the size of the
    /// locker's inside. So nothing can leave the box, share a place or hang in the air, and the station's physics never
    /// meets any of it. It only runs while something moves; <see cref="LockerContents"/> shows the result.
    /// <para>
    /// Items bigger than the locker are shrunk to fit, and a locker packed past what it can hold shrinks everything in it.
    /// </para>
    /// </summary>
    public sealed class LockerPile : IDisposable
    {
        private const float Step = 1f / 90f;
        private const int MaxStepsPerFrame = 8;

        /// <summary>The box leans back a little, so things lean on the back of the locker and not on thin air at its open front.</summary>
        private const float LeanBack = 10f;

        private const float WallThickness = 1f;
        private const float Tight = 0.98f;
        private const float CalmSpeed = 0.02f;
        private const float CalmSpin = 0.12f;
        private const float CalmSeconds = 0.35f;
        private const float LongestSeconds = 6f;
        private const float CrowdShrink = 0.93f;
        private const int MaxShrinks = 40;
        private const int ShrinkSteps = 30;

        /// <summary>With the top taken by things still falling, it waits this many rounds of steps before it shrinks anything.</summary>
        private const int FallRounds = 5;
        private const int FallSteps = 18;

        /// <summary>Until this many shrinks, an item is only laid in a way that keeps it at least this near its best size.</summary>
        private const int PickyShrinks = 6;
        private const float PickyFit = 0.75f;

        private static readonly Quaternion[] Turns =
        {
            Quaternion.identity, Quaternion.Euler(0f, 180f, 0f), Quaternion.Euler(0f, 90f, 0f), Quaternion.Euler(0f, 270f, 0f),
            Quaternion.Euler(90f, 0f, 0f), Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 90f, 0f),
            Quaternion.Euler(0f, 0f, 90f), Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 90f),
            Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(90f, 0f, 0f),
            Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 90f, 0f),
        };

        [RoundScoped]
        private static readonly Collider[] Overlaps = new Collider[4];

        private static PhysicsMaterial Solid;
        private static PhysicsMaterial Floor;
        private static PhysicsMaterial Slick;

        private sealed class Body
        {
            public Item Item;
            public Rigidbody Rigid;

            /// <summary>In the item's axes, at its own size.</summary>
            public Bounds Size;

            public float Fit;
            public Pose Before;
            public Pose Now;
            public bool Dropping;
            public float Fall;
        }

        private readonly Bounds _inside;
        private readonly Random _random;
        private readonly Transform _root;
        private readonly List<Body> _bodies = new();

        private Scene _space;
        private float _owed;
        private float _calmFor;
        private float _awakeFor;

        /// <param name="inside">The room the pile has, in the locker's axes.</param>
        /// <param name="seed">The same seed and items in the same order build the same pile in a new space, but not in one used before.</param>
        public LockerPile(Bounds inside, int seed)
        {
            _inside = inside;
            _random = new Random(seed);
            _root = new GameObject("LockerPile").transform;
            _root.rotation = Quaternion.Euler(-LeanBack, 0f, 0f);
            CreateMaterials();

            Vector3 size = inside.size + (Vector3.one * (WallThickness * 2f));
            for (int axis = 0; axis < 3; axis++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    BoxCollider wall = _root.gameObject.AddComponent<BoxCollider>();
                    Vector3 centre = inside.center;
                    centre[axis] += side * ((inside.size[axis] + WallThickness) * 0.5f);
                    Vector3 slab = size;
                    slab[axis] = WallThickness;
                    wall.center = centre;
                    wall.size = slab;
                    wall.sharedMaterial = axis == 1 ? Floor : Slick;
                }
            }

            _root.gameObject.SetActive(false);
        }

        /// <summary>A dropped item came down on the pile, this fast.</summary>
        public event Action<float> Landed;

        /// <summary>Something is still moving.</summary>
        public bool IsAwake { get; private set; }

        /// <summary>False once the scene holding the stand-ins is gone (the session ended).</summary>
        public bool IsAlive => _root != null;

        public int Count => _bodies.Count;

        /// <summary>How much everything is shrunk because the locker is packed past what it holds, 1 when it isn't.</summary>
        public float Crowding { get; private set; } = 1f;

        /// <summary>Drops the item in from the top. Call <see cref="Settle"/> after it to have it lie there already.</summary>
        public void Add(Item item)
        {
            Wake();
            GameObject stand = new(item.name) { layer = _root.gameObject.layer };
            stand.transform.SetParent(_root, false);
            Body body = new() { Item = item, Size = LockerPileShape.Build(item, stand.transform, Solid) };
            PutAtTheTop(body, stand.transform);

            body.Rigid = stand.AddComponent<Rigidbody>();
            body.Rigid.mass = Mathf.Clamp(item.Weight, 0.5f, 3f);
            body.Rigid.linearDamping = 0.1f;
            body.Rigid.angularDamping = 0.8f;
            body.Rigid.solverIterations = 16;
            body.Rigid.solverVelocityIterations = 4;
            body.Rigid.maxDepenetrationVelocity = 2f;
            body.Rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.Rigid.linearVelocity = -_root.up;
            body.Rigid.angularVelocity = new Vector3(Between(-1.5f, 1.5f), Between(-1.5f, 1.5f), Between(-1.5f, 1.5f));
            body.Now = new Pose(stand.transform.localPosition, stand.transform.localRotation);
            body.Before = body.Now;
            body.Dropping = true;
            _bodies.Add(body);
        }

        /// <summary>Takes the item out; whatever lay on it comes down.</summary>
        public void Remove(Item item)
        {
            RemoveWhere(stored => ReferenceEquals(stored, item));
        }

        /// <summary>Takes out the items <paramref name="gone"/> picks, destroyed ones included.</summary>
        public void RemoveWhere(Predicate<Item> gone)
        {
            bool any = false;
            for (int i = _bodies.Count - 1; i >= 0; i--)
            {
                if (gone(_bodies[i].Item))
                {
                    RemoveAt(i);
                    any = true;
                }
            }

            if (!any)
            {
                return;
            }

            if (_bodies.Count > 0)
            {
                Wake();
                return;
            }

            Crowding = 1f;
            Sleep();
        }

        /// <summary>Jolts everything: each item hops at up to <paramref name="speed"/> metres per second.</summary>
        public void Jolt(float speed)
        {
            if (_bodies.Count == 0)
            {
                return;
            }

            Wake();
            JoltAllBut(null, speed);
        }

        /// <summary>Runs the pile for a frame. True while it moves.</summary>
        public bool Advance(float seconds)
        {
            if (!IsAwake)
            {
                return false;
            }

            _owed = Mathf.Min(_owed + seconds, Step * MaxStepsPerFrame);
            while (_owed >= Step && IsAwake)
            {
                _owed -= Step;
                StepOnce();
            }

            return IsAwake;
        }

        /// <summary>Runs the pile until it lies still, at once.</summary>
        public void Settle()
        {
            while (IsAwake)
            {
                StepOnce();
            }
        }

        /// <summary>As <see cref="Settle()"/>, but stops once <paramref name="clock"/> passes <paramref name="milliseconds"/>. True when it lies still.</summary>
        public bool Settle(Stopwatch clock, double milliseconds)
        {
            while (IsAwake && clock.Elapsed.TotalMilliseconds < milliseconds)
            {
                StepOnce();
            }

            return !IsAwake;
        }

        /// <summary>Where the item lies now, in the locker's axes, and how much it is shrunk.</summary>
        public bool TryGetPlace(Item item, out Pose place, out float scale)
        {
            foreach (Body body in _bodies)
            {
                if (!ReferenceEquals(body.Item, item))
                {
                    continue;
                }

                float between = IsAwake ? _owed / Step : 1f;
                place = new Pose(Vector3.Lerp(body.Before.position, body.Now.position, between),
                    Quaternion.Slerp(body.Before.rotation, body.Now.rotation, between));
                scale = body.Fit * Crowding;
                return true;
            }

            place = Pose.identity;
            scale = 1f;
            return false;
        }

        public void Dispose()
        {
            Sleep();
            if (_root != null)
            {
                Destroy(_root.gameObject);
            }
        }

        private static void Destroy(GameObject gone)
        {
            if (UnityEngine.Application.isPlaying)
            {
                gone.Dispose(true);
            }
            else
            {
                Object.DestroyImmediate(gone);
            }
        }

        private void RemoveAt(int index)
        {
            Body body = _bodies[index];
            _bodies.RemoveAt(index);
            if (body.Rigid == null)
            {
                return;
            }

            // Destroy waits for the end of the frame; its solids must be gone for the next step.
            body.Rigid.gameObject.SetActive(false);
            Destroy(body.Rigid.gameObject);
        }

        private void Wake()
        {
            _calmFor = 0f;
            _awakeFor = 0f;
            if (!IsAwake)
            {
                IsAwake = true;
                _owed = 0f;
                _space = LockerPileSpace.Rent();
                SceneManager.MoveGameObjectToScene(_root.gameObject, _space);
                _root.gameObject.SetActive(true);
            }

            foreach (Body body in _bodies)
            {
                body.Rigid.WakeUp();
            }
        }

        private void Sleep()
        {
            if (!IsAwake)
            {
                return;
            }

            IsAwake = false;
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
            }

            LockerPileSpace.Return(_space);
        }

        private void StepOnce()
        {
            _space.GetPhysicsScene().Simulate(Step);
            _awakeFor += Step;
            bool calm = true;
            foreach (Body body in _bodies)
            {
                calm &= body.Rigid.linearVelocity.sqrMagnitude < CalmSpeed * CalmSpeed
                    && body.Rigid.angularVelocity.sqrMagnitude < CalmSpin * CalmSpin;
                body.Before = body.Now;
                body.Now = PlaceOf(body);
                KeepInside(body);
            }

            WatchLandings();
            _calmFor = calm ? _calmFor + Step : 0f;
            if (_calmFor < CalmSeconds && _awakeFor < LongestSeconds)
            {
                return;
            }

            foreach (Body body in _bodies)
            {
                body.Before = body.Now;
            }

            Sleep();
        }

        private static Pose PlaceOf(Body body) => new(body.Rigid.transform.localPosition, body.Rigid.transform.localRotation);

        /// <summary>The walls are a metre thick, so this should never act; if it does, the item is dropped in again.</summary>
        private void KeepInside(Body body)
        {
            if (_inside.Contains(body.Rigid.transform.localPosition
                + (body.Rigid.transform.localRotation * (body.Size.center * (body.Fit * Crowding)))))
            {
                return;
            }

            PutAtTheTop(body, body.Rigid.transform);
            body.Rigid.linearVelocity = Vector3.zero;
            body.Rigid.angularVelocity = Vector3.zero;
            body.Now = PlaceOf(body);
            body.Before = body.Now;
        }

        private void WatchLandings()
        {
            foreach (Body body in _bodies)
            {
                if (!body.Dropping)
                {
                    continue;
                }

                float before = body.Fall;
                body.Fall = -Vector3.Dot(body.Rigid.linearVelocity, _root.up);
                if (before <= 0.8f || body.Fall >= before * 0.6f)
                {
                    continue;
                }

                body.Dropping = false;
                JoltAllBut(body, Mathf.Clamp(before * 0.14f, 0.2f, 0.5f));
                Landed?.Invoke(before);
            }
        }

        private void JoltAllBut(Body spared, float speed)
        {
            foreach (Body body in _bodies)
            {
                if (body == spared)
                {
                    continue;
                }

                Vector3 hop = (_root.up * Between(speed * 0.5f, speed))
                    + (_root.right * (Between(-speed, speed) * 0.25f)) + (_root.forward * (Between(-speed, speed) * 0.25f));
                body.Rigid.AddForce(hop, ForceMode.VelocityChange);
                body.Rigid.AddTorque(new Vector3(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f)) * (speed * 5f),
                    ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// Finds the item a way to lie that fits and the spot under the top where it falls furthest, so a pile spreads before
        /// it grows. With no room left up there everything is shrunk, sinks, and it looks again.
        /// </summary>
        private void PutAtTheTop(Body body, Transform stand)
        {
            stand.gameObject.SetActive(false);
            Span<int> order = stackalloc int[Turns.Length];
            Span<float> fits = stackalloc float[Turns.Length];
            RankTurns(body, order, fits);

            Quaternion turn = Quaternion.identity;
            Vector3 middle = _inside.center;
            int rounds = 0;
            int shrinks = 0;
            while (!TryFindRoom(body, order, fits, shrinks < PickyShrinks, out turn, out middle) && shrinks < MaxShrinks)
            {
                if (rounds < FallRounds && IsFalling())
                {
                    rounds++;
                    Run(FallSteps);
                    continue;
                }

                shrinks++;
                ShrinkAll();
            }

            float scale = body.Fit * Crowding;
            stand.localScale = Vector3.one * scale;
            stand.SetLocalPositionAndRotation(middle - (turn * (body.Size.center * scale)), turn);
            stand.gameObject.SetActive(true);
        }

        /// <summary>Best size first; among equals, lying flat before standing up, then at random.</summary>
        private void RankTurns(Body body, Span<int> order, Span<float> fits)
        {
            Span<float> ranks = stackalloc float[Turns.Length];
            Quaternion rest = body.Item.WorldRestRotation;
            for (int i = 0; i < Turns.Length; i++)
            {
                Vector3 size = Turned(body.Size.size, Turns[i] * rest);
                float fit = Mathf.Min(_inside.size.x / size.x, _inside.size.z / size.z);
                fits[i] = Mathf.Min(1f, Mathf.Min(fit, _inside.size.y * 0.9f / size.y) * Tight);
                ranks[i] = (fits[i] * 10f) - size.y + Between(0f, 0.01f);
                int at = i;
                while (at > 0 && ranks[order[at - 1]] < ranks[i])
                {
                    order[at] = order[at - 1];
                    at--;
                }

                order[at] = i;
            }
        }

        private bool TryFindRoom(Body body, Span<int> order, Span<float> fits, bool picky, out Quaternion turn, out Vector3 middle)
        {
            // Queries read the physics world, which a moved or resized transform only reaches on a sync.
            Physics.SyncTransforms();
            Quaternion rest = body.Item.WorldRestRotation;
            float best = fits[order[0]];
            foreach (int index in order)
            {
                if (picky && fits[index] < best * PickyFit)
                {
                    continue;
                }

                for (int tries = 0; tries < 3; tries++)
                {
                    // A little askew looks dropped, not shelved; square on when there is no room for that.
                    Quaternion askew = tries == 2 ? Quaternion.identity : Quaternion.Euler(0f, Between(-18f, 18f), 0f);
                    turn = askew * Turns[index] * rest;
                    Vector3 size = Turned(body.Size.size, turn) * (fits[index] * Crowding);
                    if (size.x <= _inside.size.x && size.z <= _inside.size.z && TryFindSpot(size, out middle))
                    {
                        body.Fit = fits[index];
                        return true;
                    }
                }
            }

            body.Fit = best;
            turn = Turns[order[0]] * rest;
            middle = _inside.center;
            return false;
        }

        private bool TryFindSpot(Vector3 size, out Vector3 spot)
        {
            spot = default;
            PhysicsScene space = _space.GetPhysicsScene();
            Vector3 room = Vector3.Max(Vector3.zero, _inside.size - size) * 0.5f;
            Vector3 half = Vector3.Max((size * 0.5f) - (Vector3.one * 0.004f), Vector3.one * 0.002f);
            float height = _inside.max.y - (size.y * 0.5f) - 0.002f;
            float furthest = float.NegativeInfinity;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    Vector3 at = new(_inside.center.x + (x * room.x * Between(0.5f, 0.95f)), height,
                        _inside.center.z + (z * room.z * Between(0.5f, 0.95f)));
                    Vector3 world = _root.TransformPoint(at);
                    if (space.OverlapBox(world, half, Overlaps, _root.rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore) > 0)
                    {
                        continue;
                    }

                    bool lands = space.BoxCast(world, half, -_root.up, out RaycastHit hit, _root.rotation, _inside.size.y,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    float fall = (lands ? hit.distance : _inside.size.y) + Between(0f, 0.04f);
                    if (fall > furthest)
                    {
                        furthest = fall;
                        spot = at;
                    }
                }
            }

            return furthest > float.NegativeInfinity;
        }

        private void ShrinkAll()
        {
            Crowding *= CrowdShrink;
            foreach (Body body in _bodies)
            {
                body.Rigid.transform.localScale = Vector3.one * (body.Fit * Crowding);
                body.Rigid.WakeUp();
            }

            Run(ShrinkSteps);
        }

        private bool IsFalling()
        {
            foreach (Body body in _bodies)
            {
                if (body.Rigid.linearVelocity.sqrMagnitude > 0.25f)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Runs the world ahead at once.</summary>
        private void Run(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                _space.GetPhysicsScene().Simulate(Step);
            }

            foreach (Body body in _bodies)
            {
                body.Now = PlaceOf(body);
                body.Before = body.Now;
            }
        }

        private float Between(float low, float high) => low + ((float)_random.NextDouble() * (high - low));

        /// <summary>The upright box around a box of <paramref name="size"/> turned by <paramref name="turn"/>.</summary>
        private static Vector3 Turned(Vector3 size, Quaternion turn)
        {
            Vector3 x = turn * new Vector3(size.x, 0f, 0f);
            Vector3 y = turn * new Vector3(0f, size.y, 0f);
            Vector3 z = turn * new Vector3(0f, 0f, size.z);
            return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        }

        private static void CreateMaterials()
        {
            if (Solid != null)
            {
                return;
            }

            Solid = Create("LockerPileItem", 0.5f, 0.18f, PhysicsMaterialCombine.Average);
            Floor = Create("LockerPileFloor", 0.5f, 0.1f, PhysicsMaterialCombine.Average);
            // Upright walls without friction carry no weight, so a wide item can't wedge between them and hang in the air:
            // whatever rests is held up by the floor, or by things that are.
            Slick = Create("LockerPileWall", 0f, 0f, PhysicsMaterialCombine.Minimum);
        }

        private static PhysicsMaterial Create(string name, float friction, float bounce, PhysicsMaterialCombine combine) => new(name)
        {
            dynamicFriction = friction,
            staticFriction = friction * 1.2f,
            bounciness = bounce,
            frictionCombine = combine,
            hideFlags = HideFlags.HideAndDontSave,
        };

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Overlaps, 0, Overlaps.Length);
            return 0;
        }
    }
}
