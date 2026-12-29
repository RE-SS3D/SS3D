using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Server: which APC feeds which machines and lights, one <see cref="PowerLoad"/> each, worked out again only when a
    /// device, a room or an APC comes or goes. Also finds the load a consumer is in, whether an APC's or a cable
    /// circuit's, so a changed draw reaches its sum.
    /// </summary>
    internal sealed class PowerLoads
    {
        private readonly Dictionary<IApcChannelSource, PowerLoad> _byApc = new();
        private readonly Dictionary<IPowerConsumer, IApcChannelSource> _apcOf = new();
        private readonly Dictionary<IPowerConsumer, PowerLoad> _loadOf = new();
        private readonly HashSet<IPowerConsumer> _roomFed = new();
        private readonly UnmeteredRooms _unmetered = new();
        private readonly PowerLoad _none = new();

        /// <summary>What this APC feeds; empty when it feeds nothing.</summary>
        public PowerLoad OfApc(IApcChannelSource apc) => _byApc.TryGetValue(apc, out PowerLoad load) ? load : _none;

        public bool TryGetApc(IPowerConsumer consumer, out IApcChannelSource apc) => _apcOf.TryGetValue(consumer, out apc);

        /// <summary>Its room feeds it (an APC, or a room that needs no power), so no cable does.</summary>
        public bool IsRoomFed(IPowerConsumer consumer) => _roomFed.Contains(consumer);

        public void TickUnmetered(float tickSeconds) => _unmetered.Tick(tickSeconds);

        /// <summary>A cable circuit feeds this consumer.</summary>
        public void Assign(IPowerConsumer consumer, PowerLoad load) => _loadOf[consumer] = load;

        public void DrawChanged(IPowerConsumer consumer)
        {
            if (_loadOf.TryGetValue(consumer, out PowerLoad load))
            {
                load.DrawChanged();
            }
        }

        public void Forget(IApcChannelSource apc) => _byApc.Remove(apc);

        public void Clear()
        {
            _byApc.Clear();
            _apcOf.Clear();
            _loadOf.Clear();
            _roomFed.Clear();
        }

        /// <summary>Works out who feeds what. Every circuit must sort its consumers again after this.</summary>
        public void Rebuild(IReadOnlyList<IPowerConsumer> consumers, AreaSubSystem areas)
        {
            foreach (KeyValuePair<IApcChannelSource, PowerLoad> entry in _byApc)
            {
                entry.Value.Clear();
            }

            _apcOf.Clear();
            _loadOf.Clear();
            _roomFed.Clear();
            _unmetered.BeginRebuild();
            for (int i = 0; i < consumers.Count; i++)
            {
                IPowerConsumer consumer = consumers[i];
                if (IsOnCable(consumer))
                {
                    continue;
                }

                if (_unmetered.TryTake(areas, consumer, consumer, _roomFed)
                    || !areas.TryGetEffectiveApcForDevice(consumer, out IApcChannelSource apc))
                {
                    continue;
                }

                if (!_byApc.TryGetValue(apc, out PowerLoad load))
                {
                    load = new PowerLoad();
                    _byApc[apc] = load;
                }

                load.Add(consumer);
                _apcOf[consumer] = apc;
                _loadOf[consumer] = load;
                _roomFed.Add(consumer);
            }

            _unmetered.EndRebuild();
        }

        private static bool IsOnCable(IPowerConsumer consumer) =>
            consumer is MachinePowerConsumer { PrefersCable: true } machine && machine.TileObject is PlacedTileObject tile
            && ElectricCableConnectivity.HasCable(TileMaps.MapOf(tile), tile.WorldOrigin);
    }
}
