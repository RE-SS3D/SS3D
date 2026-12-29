using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// Server: opens the linked blast doors, fires the linked mass drivers through them and shuts the doors again, at the
    /// delays of the control that began it. Every control with the number works the same one (<see cref="LaunchSequences"/>). A door that <see cref="BlastDoor.SealsFor"/> the link
    /// is shut first and opened again last, so the room keeps its air.
    /// </summary>
    internal sealed class LaunchSequence
    {
        private readonly List<BlastDoor> _doors = new();
        private readonly List<MassDriver> _drivers = new();

        // The doors this opened, to be shut again whatever their number is by then.
        private readonly List<BlastDoor> _opened = new();

        // The doors this shut to keep the air in, still to be opened again.
        private readonly List<BlastDoor> _sealed = new();
        private float _openAt = float.PositiveInfinity;
        private float _fireAt = float.PositiveInfinity;
        private float _shutAt = float.PositiveInfinity;
        private float _unsealAt = float.PositiveInfinity;
        private float _power;

        public LaunchSequence(int id, int map)
        {
            Id = id;
            Map = map;
        }

        public int Id { get; }

        public int Map { get; }

        public bool IsRunning => !float.IsPositiveInfinity(_shutAt);

        /// <summary>Whether anything answers to the number; <see cref="Doors"/> and <see cref="HasDriver"/> are fresh after it.</summary>
        public void Find()
        {
            MachineLink.Collect(Id, Map, _doors);
            MachineLink.Collect(Id, Map, _drivers);
        }

        public IReadOnlyList<BlastDoor> Doors => _doors;

        public bool HasDriver => _drivers.Count > 0;

        public void Begin(float power, float fireSeconds, float shutSeconds)
        {
            Find();
            _power = power;
            _unsealAt = float.PositiveInfinity;
            _openAt = Time.time + (Seal() ? BlastDoor.MoveSeconds : 0f);
            _fireAt = _openAt + fireSeconds;
            _shutAt = _openAt + shutSeconds;
            Tick();
        }

        /// <summary>A button's press: all of them go the way the first one can (/tg/ <c>sync_doors</c>).</summary>
        public void ToggleDoors()
        {
            Find();
            if (_doors.Count > 0)
            {
                SetDoors(!_doors[0].IsOpen);
            }
        }

        /// <summary>The launch console's: each door goes the other way (/tg/ <c>computer/pod</c>).</summary>
        public void FlipDoors()
        {
            Find();
            foreach (BlastDoor door in _doors)
            {
                door.ServerSetOpen(!door.IsOpen);
            }
        }

        public void Fire(float power)
        {
            Find();
            foreach (MassDriver driver in _drivers)
            {
                driver.ServerFire(power);
            }
        }

        public void Tick()
        {
            if (Time.time >= _openAt)
            {
                _openAt = float.PositiveInfinity;
                Find();
                SetDoors(true);
                _opened.AddRange(_doors);
            }

            if (Time.time >= _fireAt)
            {
                _fireAt = float.PositiveInfinity;
                Fire(_power);
            }

            if (Time.time >= _shutAt)
            {
                _shutAt = float.PositiveInfinity;
                foreach (BlastDoor door in _opened)
                {
                    if (door != null)
                    {
                        door.ServerSetOpen(false);
                    }
                }

                _opened.Clear();
                _unsealAt = Time.time + BlastDoor.MoveSeconds;
            }

            if (Time.time >= _unsealAt)
            {
                Unseal();
            }
        }

        /// <summary>Shuts the open doors that seal for this link. False if there was none to wait for.</summary>
        private bool Seal()
        {
            bool any = false;
            foreach (BlastDoor door in SceneRegistry<BlastDoor>.All)
            {
                if (Id != 0 && door.SealsFor == Id && door.IsOpen && TileMaps.TileOf(door.transform).MapId == Map)
                {
                    door.ServerSetOpen(false);
                    _sealed.Add(door);
                    any = true;
                }
            }

            return any;
        }

        /// <summary>Opens them again, once no launch door stands open: another control may have opened one meanwhile.</summary>
        private void Unseal()
        {
            Find();
            foreach (BlastDoor door in _doors)
            {
                if (door.IsOpen)
                {
                    _unsealAt = Time.time + BlastDoor.MoveSeconds;
                    return;
                }
            }

            _unsealAt = float.PositiveInfinity;
            foreach (BlastDoor door in _sealed)
            {
                if (door != null)
                {
                    door.ServerSetOpen(true);
                }
            }

            _sealed.Clear();
        }

        private void SetDoors(bool open)
        {
            foreach (BlastDoor door in _doors)
            {
                door.ServerSetOpen(open);
            }
        }
    }
}
