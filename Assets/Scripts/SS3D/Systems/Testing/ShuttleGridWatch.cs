using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// What one peer sees of the platform and what is aboard, once a frame as drawn (mppm:shuttle-grid): how far things stray
    /// from where they first were on the deck, how evenly the platform moves, and how far a body jumps.
    /// </summary>
    internal sealed class ShuttleGridWatch
    {
        /// <summary>The platform's step in a frame at 60 a second and full speed (metres).</summary>
        private const float UsualStep = ShuttleGridCircle.FullSpeed / 60f;

        private readonly ShuttleGrid _grid;
        private readonly Entity _rider;
        private readonly Entity _host;
        private readonly GridRider _riderGrid;
        private readonly Transform _hostHips;
        private readonly Dictionary<Transform, Vector3> _cargo = new();
        private readonly List<float> _gridErrors = new();
        private float _gridErrorWorst;
        private float _gridErrorAt;
        private float _hostDriftAt;
        private readonly List<float> _gridShares = new();
        private Vector3? _riderAt;
        private Vector3 _hostAt;
        private Vector3 _lastGrid;
        private Vector3 _lastRider;
        private Vector3 _lastVelocity;
        private Vector3 _lastOnDeck;
        private Vector3 _lastOnDeckVelocity;
        private ushort _lastId;
        private float _lastOff;
        private int _frames;
        private float _seconds;
        private float _longest;
        private string _strayed = "none";
        private readonly StringBuilder _trace = new();

        public ShuttleGridWatch(ShuttleGrid grid, Entity rider, Entity host)
        {
            (_grid, _rider, _host) = (grid, rider, host);
            _riderGrid = GridRider.Of(rider.gameObject);
            _hostHips = host.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            foreach (Item item in grid.GetComponentsInChildren<Item>())
            {
                _cargo[item.transform] = grid.Shown.PointToLocal(item.transform.position);
            }

            foreach (Draggable furniture in grid.GetComponentsInChildren<Draggable>())
            {
                _cargo[furniture.transform] = grid.Shown.PointToLocal(furniture.transform.position);
            }
        }

        public float RiderDrift { get; private set; }

        public float HostDrift { get; private set; }

        public float CargoDrift { get; private set; }

        /// <summary>The furthest the rider was drawn off the way it was going for one frame (metres; <see cref="OffPath"/>).</summary>
        public float Snap { get; private set; }

        /// <summary>The same, up to a second after the rider changed grids: what stepping on or off costs.</summary>
        public float CrossingSnap { get; private set; }

        /// <summary>This peer's longest frame (seconds).</summary>
        public float LongestFrame => _longest;

        /// <summary>How often the rider went to another grid, or the world.</summary>
        public int Changes { get; private set; }

        /// <summary>At the end of a frame, when everything stands as drawn.</summary>
        public void Frame()
        {
            Vector3 gridAt = _grid.transform.position;
            Vector3 riderAt = _rider.transform.position;
            Vector3 onDeck = _grid.Shown.PointToLocal(riderAt);
            Vector3 host = _grid.Shown.PointToLocal(HostRagdolled ? _hostHips.position : _host.transform.position);
            if (_riderAt == null)
            {
                (_riderAt, _hostAt, _lastId) = (onDeck, host, _riderGrid.GridId);
            }
            else
            {
                float seconds = Time.deltaTime;
                (_frames, _seconds, _longest) = (_frames + 1, _seconds + seconds, Mathf.Max(_longest, seconds));
                RiderDrift = Mathf.Max(RiderDrift, Vector3.Distance(onDeck, _riderAt.Value));
                float hostDrift = Vector3.Distance(host, _hostAt);
                if (hostDrift > HostDrift)
                {
                    (HostDrift, _hostDriftAt) = (hostDrift, _seconds);
                }

                foreach ((Transform item, Vector3 at) in _cargo)
                {
                    float drift = item != null ? Vector3.Distance(_grid.Shown.PointToLocal(item.position), at) : float.PositiveInfinity;
                    if (drift > CargoDrift)
                    {
                        CargoDrift = drift;
                        _strayed = item != null ? FormattableString.Invariant($"{item.name}:{at}->{_grid.Shown.PointToLocal(item.position)}@{_seconds:F1}").Replace(" ", string.Empty) : "gone";
                    }
                }

                // The grid's own step against the speed it says it has: an uneven clock shows as a surplus.
                float step = _grid.Shown.Velocity.magnitude * seconds;
                float error = Mathf.Abs(Vector3.Distance(gridAt, _lastGrid) - step);
                if (error > _gridErrorWorst)
                {
                    (_gridErrorWorst, _gridErrorAt) = (error, _seconds);
                }

                _gridErrors.Add(error);
                _gridShares.Add(error / Mathf.Max(step, UsualStep));
                bool same = _riderGrid.GridId != ShuttleGrid.NoGrid && _riderGrid.GridId == _lastId;
                if (_frames > 1)
                {
                    // On one grid, against its deck; across a change, in the world.
                    Vector3 moved = same ? onDeck - _lastOnDeck : riderAt - _lastRider;
                    Vector3 velocity = same ? _lastOnDeckVelocity : _lastVelocity;

                    // A jump leaves the way it was going and comes back to it in the next frame. Only leaving it is a change of
                    // speed: a deck picking up a floating body, or the start of the owner's easing.
                    float jump = Mathf.Min(_lastOff, (moved - (velocity * seconds)).magnitude);
                    if (jump > Snap)
                    {
                        Snap = jump;
                        SnapAt = _seconds;
                    }

                    if (Changes == 0 || _seconds < ChangedAt + 1f)
                    {
                        // Later, coasting at 15 m/s, one late input is half a metre, grid or no grid.
                        CrossingSnap = Mathf.Max(CrossingSnap, jump);
                    }

                    _lastOff = OffPath(moved, velocity, seconds);
                }

                _lastOnDeckVelocity = seconds > 0f ? (onDeck - _lastOnDeck) / seconds : Vector3.zero;
                _lastVelocity = seconds > 0f ? (riderAt - _lastRider) / seconds : Vector3.zero;
                if (_riderGrid.GridId != _lastId)
                {
                    Changes++;
                    ChangedAt = _seconds;
                    _lastId = _riderGrid.GridId;
                }
            }

            (_lastGrid, _lastRider, _lastOnDeck) = (gridAt, riderAt, onDeck);
            Note(FormattableString.Invariant($"frame grid={_riderGrid.GridId} deck={onDeck:F3} world={riderAt:F3}"));
        }

        /// <summary>Every frame, and what else was noted between them, for when the numbers don't explain themselves.</summary>
        public string Trace => _trace.ToString();

        /// <summary>The item that strayed furthest, from where to where on the deck, and when.</summary>
        public string Strayed => _strayed;

        public void Note(string what) => _trace.AppendLine(FormattableString.Invariant($"{_seconds:F3} {what}"));

        private float SnapAt { get; set; }

        private float ChangedAt { get; set; }

        private bool HostRagdolled => _host.GetComponent<Ragdoll>().IsRagdollPhase;

        /// <summary>
        /// How far a frame's step goes sideways or back from the way the last one went, or half as far again. A step along
        /// the way isn't held to the last one's speed: at 14 frames a second and 14 m/s, a frame a little longer than the last
        /// is already most of a metre.
        /// </summary>
        private static float OffPath(Vector3 step, Vector3 velocity, float seconds)
        {
            float speed = velocity.magnitude;
            if (speed < 0.5f)
            {
                return step.magnitude;
            }

            float along = Vector3.Dot(step, velocity / speed);
            float sideways = (step - (velocity / speed * along)).magnitude;
            return Mathf.Max(sideways, -along, along - (1.5f * speed * seconds));
        }

        public string Report()
        {
            _gridShares.Sort();
            float share = _gridShares.Count > 0 ? _gridShares[(int)(_gridShares.Count * 0.95f)] : 0f;
            _gridErrors.Sort();
            float worst = _gridErrors.Count > 0 ? _gridErrors[^1] : 0f;
            float usual = _gridErrors.Count > 0 ? _gridErrors[(int)(_gridErrors.Count * 0.95f)] : 0f;
            return FormattableString.Invariant($"frames={_frames} fps={_frames / Mathf.Max(_seconds, 0.001f):F1} longestFrame={_longest:F3} ")
                + FormattableString.Invariant($"drift={RiderDrift:F4} otherDrift={HostDrift:F4} otherDriftAt={_hostDriftAt:F2} cargo={_cargo.Count} cargoDrift={CargoDrift:F4} ")
                + FormattableString.Invariant($"gridStepError={usual:F4} gridStepWorst={worst:F4} gridStepAt={_gridErrorAt:F2} gridStepShare={share:F4} snap={Snap:F3} snapAt={SnapAt:F2} crossingSnap={CrossingSnap:F3} changes={Changes} changedAt={ChangedAt:F2}");
        }
    }
}
