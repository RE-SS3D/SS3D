#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What a gun leaves on the floor, a spent casing or magazine: it falls, bounces off floors and walls, lies on its flattest
    /// side where it stops, falls again if what it lies on goes (a table broken from under it) and shrinks away at the end of its
    /// life. Aboard a shuttle it hangs under the shuttle's root, so it flies, falls and lies there with the deck. Presentation only, one on each client. It has no collider or
    /// rigidbody on purpose: shots, the cursor aim and the stand-up checks raycast against every layer, so a solid piece would stop
    /// them. It sweeps its own path against the station (the Default layer, without the bodies on it) instead.
    /// </summary>
    public sealed class GunLitter : MonoBehaviour
    {
        /// <summary>The oldest piece goes when one more would pass this many.</summary>
        private const int MaxPieces = 200;

        /// <summary>A bounce off a floor slower than this leaves the piece there.</summary>
        private const float RestSpeed = 0.35f;

        /// <summary>The longest step of the fall: a hitch must not throw the piece across the room.</summary>
        private const float MaxStepSeconds = 1f / 30f;

        /// <summary>Still moving after this (wedged in a corner), it stops where it is.</summary>
        private const float MaxFlightSeconds = 5f;

        /// <summary>This far under where it left the gun there is no floor to land on (space, a hole).</summary>
        private const float LostMetres = 10f;

        /// <summary>How long a piece takes to roll from its last tumble to lying flat.</summary>
        private const float SettleSeconds = 0.08f;

        /// <summary>How often a piece at rest looks for what holds it.</summary>
        private const float SupportCheckSeconds = 0.2f;

        /// <summary>A surface this far under the piece's underside still holds it (a slope, a rounding).</summary>
        private const float SupportSlack = 0.03f;

        /// <summary>The push sideways, at most, as a piece drops from what went: they do not all fall straight.</summary>
        private const float DropScatterSpeed = 0.2f;

        private static readonly Queue<GunLitter> Pieces = new();
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        [SerializeField] private float _lifetimeSeconds = 120f;
        [Tooltip("The last part of the lifetime, over which the piece shrinks away.")]
        [SerializeField] private float _shrinkSeconds = 3f;
        [Tooltip("Share of the speed into a surface the piece keeps as it bounces off.")]
        [Range(0f, 1f)] [SerializeField] private float _bounce = 0.4f;
        [Tooltip("Share of the speed along a surface each bounce takes away.")]
        [Range(0f, 1f)] [SerializeField] private float _friction = 0.35f;
        [Tooltip("How fast it tumbles as it leaves the gun, degrees per second, from and to.")]
        [SerializeField] private Vector2 _spin = new(500f, 1400f);

        // Measured from the meshes, in this object's own space: its middle, its thinnest axis and half its size along that.
        private Vector3 _middle;
        private Vector3 _flatAxis;
        private float _halfThickness;

        /// <summary>Sends a new piece on its way; <paramref name="velocity"/> is in world metres per second.</summary>
        public static void Launch(GunLitter piece, Vector3 velocity)
        {
            while (Pieces.Count > 0 && (Pieces.Peek() == null || Pieces.Count >= MaxPieces))
            {
                Remove(Pieces.Dequeue());
            }

            Pieces.Enqueue(piece);
            piece.Measure();
            piece.StartCoroutine(piece.FlyAndLie(velocity));
        }

        /// <summary>Takes everything off the floor (round end).</summary>
        /// <summary>Removes every piece and returns how many there were.</summary>
        public static int Clear()
        {
            int count = Pieces.Count;
            while (Pieces.Count > 0)
            {
                Remove(Pieces.Dequeue());
            }

            return count;
        }

        /// <summary>How a piece made at runtime, with no prefab to say so, bounces, slides and tumbles.</summary>
        public void Weigh(float bounce, float friction, Vector2 spin)
        {
            _bounce = bounce;
            _friction = friction;
            _spin = spin;
        }

        private static void Remove(GunLitter piece)
        {
            if (piece != null)
            {
                piece.gameObject.Dispose(true);
            }
        }

        /// <summary>
        /// The nearest surface on the way that is not part of a body: body meshes share the floors' layer, and a piece that came to
        /// rest on a shoulder would hang in the air once its owner walked off.
        /// </summary>
        private static bool TryHitStation(Vector3 origin, Vector3 direction, float distance, int mask, out RaycastHit nearest)
        {
            nearest = default;
            float best = float.MaxValue;
            int count = Physics.RaycastNonAlloc(origin, direction, Hits, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance < best && Hits[i].collider.GetComponentInParent<Entity>() == null)
                {
                    best = Hits[i].distance;
                    nearest = Hits[i];
                }
            }

            return best < float.MaxValue;
        }

        private void Measure()
        {
            Bounds bounds = default;
            bool started = false;
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds mesh = filter.sharedMesh.bounds;
                Matrix4x4 toOwn = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 side = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = toOwn.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, side));
                    if (!started)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        started = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            Vector3 size = bounds.size;
            int thinnest = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            _middle = bounds.center;
            _flatAxis = Vector3.zero;
            _flatAxis[thinnest] = 1f;
            _halfThickness = bounds.extents[thinnest] * transform.lossyScale[thinnest];
        }

        /// <summary>Where the piece's middle is in the world now, carried along by a shuttle it is on.</summary>
        private Vector3 Middle => transform.TransformPoint(_middle);

        /// <summary>Puts the piece's middle at <paramref name="middle"/>, wherever its pivot is.</summary>
        private void Place(Vector3 middle, Quaternion rotation)
        {
            transform.SetPositionAndRotation(middle - (rotation * Vector3.Scale(_middle, transform.localScale)), rotation);
        }

        private IEnumerator FlyAndLie(Vector3 velocity)
        {
            float shrinkAt = Time.time + _lifetimeSeconds - _shrinkSeconds;
            transform.SetParent(MapPoint.Near(Middle).Root);
            Vector3 position = Middle;
            float lowest = position.y - LostMetres;
            int surfaces = LayerMask.GetMask("Default");
            // The axis it tumbles about, times degrees per second.
            Vector3 spin = Random.onUnitSphere * Random.Range(_spin.x, _spin.y);
            // Uneven, so pieces that landed together do not all look on the same frame.
            WaitForSeconds nextLook = new(SupportCheckSeconds * Random.Range(0.8f, 1.2f));
            do
            {
                float dropped = Time.time;
                Vector3 floorNormal = Vector3.up;
                while (Time.time - dropped < MaxFlightSeconds)
                {
                    yield return null;
                    float seconds = Mathf.Min(Time.deltaTime, MaxStepSeconds);
                    velocity += Physics.gravity * seconds;
                    position = Middle;
                    Vector3 step = velocity * seconds;
                    float length = step.magnitude;
                    if (length > 0f && TryHitStation(position, step / length, length + _halfThickness, surfaces, out RaycastHit hit))
                    {
                        position = hit.point + (hit.normal * _halfThickness);
                        Vector3 into = Vector3.Project(velocity, hit.normal);
                        velocity = ((velocity - into) * (1f - _friction)) - (into * _bounce);
                        spin = Random.onUnitSphere * (spin.magnitude * 0.6f);
                        if (hit.normal.y > 0.7f && velocity.magnitude < RestSpeed)
                        {
                            floorNormal = hit.normal;
                            Place(position, transform.rotation);
                            transform.SetParent(TileMaps.FrameHolding(hit.transform).Root);
                            break;
                        }
                    }
                    else
                    {
                        position += step;
                    }

                    Place(position, Quaternion.AngleAxis(spin.magnitude * seconds, spin.normalized) * transform.rotation);
                    if (position.y < lowest)
                    {
                        gameObject.Dispose(true);
                        yield break;
                    }
                }

                Vector3 flatSide = transform.TransformDirection(_flatAxis);
                if (Vector3.Dot(flatSide, floorNormal) < 0f)
                {
                    flatSide = -flatSide;
                }

                Quaternion tumbled = transform.rotation;
                Quaternion flat = Quaternion.FromToRotation(flatSide, floorNormal) * tumbled;
                for (float t = 0f; t < SettleSeconds; t += Time.deltaTime)
                {
                    Place(Middle, Quaternion.Slerp(tumbled, flat, t / SettleSeconds));
                    yield return null;
                }

                Place(Middle, flat);

                // At rest it costs its draw and a ray now and then, until it goes or what holds it does.
                while (Time.time < shrinkAt && TryHitStation(Middle, Vector3.down, _halfThickness + SupportSlack, surfaces, out _))
                {
                    yield return nextLook;
                }

                velocity = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * DropScatterSpeed;
                spin = Random.onUnitSphere * (_spin.x * 0.5f);
            }
            while (Time.time < shrinkAt);

            Vector3 size = transform.localScale;
            for (float t = 0f; t < _shrinkSeconds; t += Time.deltaTime)
            {
                Vector3 middle = Middle;
                transform.localScale = size * (1f - (t / _shrinkSeconds));
                Place(middle, transform.rotation);
                yield return null;
            }

            gameObject.Dispose(true);
        }
    }
}
