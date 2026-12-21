#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Puts gib debris to sleep once it has stopped: gut ropes' links, body parts' bones, and on the server everything else
    /// a gib throws (<see cref="AddLoose"/>). A heap of them can jitter in place for good. PhysX puts touching bodies to
    /// sleep only all together, and one link the solver keeps nudging keeps the whole heap awake, its ropes redrawn every
    /// frame and hundreds of bodies simulated (16 gibs in a heap: 350 bodies still awake a minute on, about 2 in 5 times).
    /// Slept all at once, such a heap stays asleep; slept all but an organ or a jumpsuit lying in it, that one wakes the
    /// rest again. So do someone standing against it and a knife that lay there already, until <see cref="GibNeighbours"/>
    /// deals with them.
    /// Each machine checks its own pieces, four times a second, from <see cref="GibRunner"/>'s FixedUpdate. A piece counts as still
    /// while its bodies and root stay within <see cref="StillMetres"/> and <see cref="StillDegrees"/> of where they were
    /// when it last moved, so jitter in place doesn't count as moving. A gut rope counts only where its links are, not how
    /// they're turned: a short link turning in its socket barely shows, and one wedged in a heap can rock for good. After
    /// <see cref="StillChecks"/> still checks a piece is ready, and every check sleeps all the ready pieces together.
    /// A rope in a heap can twitch by centimetres for good, and holds the whole heap awake, so what counts as still widens
    /// the longer a piece lying loose stays awake, up to <see cref="MostStillMetres"/>: whatever really falls, slides or is
    /// carried moves more than that. A held piece, or one afloat in space, keeps the narrow limit. A
    /// slept piece a neighbour wakes stays ready, so it goes back to sleep with that neighbour once the neighbour stops
    /// too. A piece's links are woken when its root moves: picked up, kicked, or moved by the server on a client, where the
    /// root is kinematic and doesn't wake its links itself.
    /// Every physics step it also has the pieces fall the way their root does: out in space a gut or a forearm floats as
    /// its item does, rather than hanging "down". Done here, once for all, as a FixedUpdate on each of them cost more than
    /// the work in it.
    /// </summary>
    internal static class GibSettle
    {
        private const float CheckSeconds = 0.25f;
        private const int StillChecks = 4;
        private const float StillMetres = 0.01f;
        private const float StillDegrees = 10f;

        // What counts as still widens to these between the two ages (seconds awake).
        private const float MostStillMetres = 0.08f;
        private const float MostStillDegrees = 45f;
        private const float WidenFrom = 3f;
        private const float WidenTo = 7f;

        // Put to sleep this many times where it lies, a piece looks at what it touches for what keeps waking it.
        private const int SleepsBeforeNeighbours = 2;

        private static readonly List<Piece> Pieces = new();
        private static readonly List<Piece> Ready = new();
        private static readonly HashSet<Rigidbody> Watched = new();
        private static double NextCheck;

        private sealed class Piece
        {
            public Object Owner;
            public Transform Root;
            public Rigidbody RootBody;
            public Rigidbody[] Bodies;
            public Vector3[] Positions;
            public Quaternion[] Rotations;
            public Vector3 RootPosition;
            public Quaternion RootRotation;
            public bool PositionsOnly;
            public bool Gravity;
            public int Still;
            public float AwakeSeconds;
            public int Sleeps;
            public GibNeighbours Neighbours;
        }

        /// <summary>
        /// Watches <paramref name="bodies"/>, hung off <paramref name="rootBody"/>, until <see cref="Remove"/> with the same
        /// <paramref name="owner"/>. With <paramref name="positionsOnly"/>, the bodies and root turning in place still
        /// count as still.
        /// </summary>
        public static void Add(Object owner, Rigidbody rootBody, Rigidbody[] bodies, bool positionsOnly = false)
        {
            if (rootBody == null || bodies == null)
            {
                return;
            }

            Remove(owner);
            var piece = new Piece
            {
                Owner = owner,
                Root = rootBody.transform,
                RootBody = rootBody,
                Bodies = bodies,
                Positions = new Vector3[bodies.Length],
                Rotations = new Quaternion[bodies.Length],
                PositionsOnly = positionsOnly,
            };
            Remember(piece);
            SetGravity(piece, rootBody.useGravity);
            Pieces.Add(piece);
            Watched.Add(rootBody);
            foreach (Rigidbody body in bodies)
            {
                Watched.Add(body);
            }
        }

        /// <summary>
        /// Watches a loose thing that is one rigidbody (an organ, a garment, a knife in the heap) for as long as it exists.
        /// One watched already, or a link or bone of one, is left as it is.
        /// </summary>
        public static void AddLoose(Rigidbody body)
        {
            if (!Watched.Contains(body))
            {
                Add(body, body, System.Array.Empty<Rigidbody>());
            }
        }

        public static void Remove(Object owner)
        {
            for (int i = Pieces.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(Pieces[i].Owner, owner))
                {
                    Pieces[i].Neighbours?.ReleaseAll();
                    RemovePiece(i);
                }
            }
        }

        private static void RemovePiece(int index)
        {
            Piece piece = Pieces[index];
            Pieces.RemoveAt(index);
            Watched.Remove(piece.RootBody);
            foreach (Rigidbody body in piece.Bodies)
            {
                Watched.Remove(body);
            }
        }

        /// <summary>One physics step: gravity for every piece that needs it, and, when one is due, the check for stillness.</summary>
        internal static void Tick()
        {
            double now = Time.fixedTimeAsDouble;
            bool due = now >= NextCheck;
            if (due)
            {
                NextCheck = now + CheckSeconds;
            }

            Ready.Clear();
            for (int i = Pieces.Count - 1; i >= 0; i--)
            {
                Piece piece = Pieces[i];
                if (piece.RootBody == null)
                {
                    RemovePiece(i);
                    continue;
                }

                if (piece.Bodies.Length > 0 && piece.RootBody.useGravity != piece.Gravity)
                {
                    SetGravity(piece, !piece.Gravity);
                }

                if (due)
                {
                    Check(piece);
                }
            }

            foreach (Piece piece in Ready)
            {
                Sleep(piece);
            }

            Ready.Clear();
        }

        private static void SetGravity(Piece piece, bool gravity)
        {
            piece.Gravity = gravity;
            foreach (Rigidbody body in piece.Bodies)
            {
                if (body != null)
                {
                    body.useGravity = gravity;
                }
            }
        }

        private static void Check(Piece piece)
        {
            piece.Neighbours?.ReleaseParted();
            if (!AnyAwake(piece))
            {
                piece.AwakeSeconds = 0f;
                if (Moved(piece.Root, piece.RootPosition, piece.RootRotation, StillMetres, StillDegrees, piece.PositionsOnly))
                {
                    Wake(piece);
                    Restart(piece);
                }

                return;
            }

            piece.AwakeSeconds += CheckSeconds;
            bool lying = piece.Root.parent == null && piece.RootBody.useGravity;
            float widened = lying ? Mathf.InverseLerp(WidenFrom, WidenTo, piece.AwakeSeconds) : 0f;
            float metres = Mathf.Lerp(StillMetres, MostStillMetres, widened);
            float degrees = Mathf.Lerp(StillDegrees, MostStillDegrees, widened);
            bool still = !Moved(piece.Root, piece.RootPosition, piece.RootRotation, metres, degrees, piece.PositionsOnly);
            for (int i = 0; still && i < piece.Bodies.Length; i++)
            {
                Rigidbody body = piece.Bodies[i];
                still = body == null || !Moved(body.transform, piece.Positions[i], piece.Rotations[i], metres, degrees, piece.PositionsOnly);
            }

            if (!still)
            {
                // Really on the move (kicked, dragged, falling): it gets the narrow limit again where it lands.
                if ((piece.Root.position - piece.RootPosition).sqrMagnitude > MostStillMetres * MostStillMetres)
                {
                    piece.AwakeSeconds = 0f;
                    piece.Sleeps = 0;
                }

                Restart(piece);
                return;
            }

            piece.Still++;
            if (piece.Still >= StillChecks)
            {
                piece.Sleeps++;
                if (lying && piece.Sleeps % SleepsBeforeNeighbours == 0)
                {
                    piece.Neighbours ??= new GibNeighbours();
                    piece.Neighbours.LetLie(piece.RootBody);
                }

                Ready.Add(piece);
            }
        }

        private static void Restart(Piece piece)
        {
            piece.Still = 0;
            Remember(piece);
        }

        private static bool AnyAwake(Piece piece)
        {
            foreach (Rigidbody body in piece.Bodies)
            {
                if (IsAwake(body))
                {
                    return true;
                }
            }

            return IsAwake(piece.RootBody);
        }

        private static bool IsAwake(Rigidbody body) => body != null && !body.isKinematic && !body.IsSleeping();

        private static bool Moved(Transform transform, Vector3 position, Quaternion rotation, float metres, float degrees, bool positionsOnly)
        {
            transform.GetPositionAndRotation(out Vector3 now, out Quaternion turned);
            if ((now - position).sqrMagnitude > metres * metres)
            {
                return true;
            }

            return !positionsOnly && Quaternion.Angle(turned, rotation) > degrees;
        }

        private static void Remember(Piece piece)
        {
            piece.Root.GetPositionAndRotation(out piece.RootPosition, out piece.RootRotation);
            for (int i = 0; i < piece.Bodies.Length; i++)
            {
                if (piece.Bodies[i] != null)
                {
                    piece.Bodies[i].transform.GetPositionAndRotation(out piece.Positions[i], out piece.Rotations[i]);
                }
            }
        }

        private static void Sleep(Piece piece)
        {
            foreach (Rigidbody body in piece.Bodies)
            {
                Stop(body);
            }

            Stop(piece.RootBody);
        }

        private static void Stop(Rigidbody body)
        {
            if (body == null || body.isKinematic)
            {
                return;
            }

            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.Sleep();
        }

        private static void Wake(Piece piece)
        {
            foreach (Rigidbody body in piece.Bodies)
            {
                if (body != null && !body.isKinematic)
                {
                    body.WakeUp();
                }
            }
        }

        // Domain reload is off in the editor: a new Play session starts fixed time at zero again.
        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Pieces.Count + Ready.Count + Watched.Count;
            Pieces.Clear();
            Ready.Clear();
            Watched.Clear();
            NextCheck = 0;
            return found;
        }
    }
}
