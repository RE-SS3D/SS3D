using SS3D.Core;
using SS3D.Systems.Area;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Server: the machines and lights standing in rooms that need no power (<see cref="AreaRecord.NeedsNoPower"/>: a
    /// shuttle's). They run without an APC, a cable or a cell, and draw on none.
    /// </summary>
    internal sealed class UnmeteredRooms
    {
        private readonly List<IPowerConsumer> _consumers = new();
        private readonly List<IPowerConsumer> _before = new();

        /// <summary>Switches a room's need for power on or off. Its lights and machines follow on the next electricity tick.</summary>
        public static void Set(AreaRecord room, bool needsNoPower)
        {
            if (room.NeedsNoPower == needsNoPower)
                return;

            room.NeedsNoPower = needsNoPower;
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
                electricity.InvalidateAreaConsumerIndex();
        }

        /// <summary>The consumer index is about to be worked out again.</summary>
        public void BeginRebuild()
        {
            _before.Clear();
            _before.AddRange(_consumers);
            _consumers.Clear();
        }

        /// <summary>Takes the consumer when it stands in such a room, and lists it as fed by its room.</summary>
        public bool TryTake(AreaSubSystem areas, IElectricDevice device, IPowerConsumer consumer, ICollection<IPowerConsumer> areaScoped)
        {
            if (!areas.TryGetAreaForDevice(device.TileObject, out AreaRecord room) || !room.NeedsNoPower)
                return false;

            Add(consumer);
            areaScoped.Add(consumer);
            return true;
        }

        internal void Add(IPowerConsumer consumer) => _consumers.Add(consumer);

        /// <summary>
        /// Switches off what no longer stands in such a room: with no APC and no cable, nothing else would. An APC or a
        /// cable that does feed it switches it on again in the same tick.
        /// </summary>
        public void EndRebuild()
        {
            foreach (IPowerConsumer consumer in _before)
            {
                if (!_consumers.Contains(consumer))
                    SetStatus(consumer, PowerStatus.Inactive);
            }

            _before.Clear();
        }

        /// <summary>Every electricity tick: they are powered, and a machine that works off grid power is given its share.</summary>
        public void Tick(float tickSeconds)
        {
            for (int i = 0; i < _consumers.Count; i++)
            {
                IPowerConsumer consumer = _consumers[i];
                SetStatus(consumer, PowerStatus.Powered);
                if (consumer is IGridOnlyConsumer gridOnly && IsLive(consumer))
                    gridOnly.ServerOnFunded(consumer.PowerNeeded, tickSeconds);
            }
        }

        private static void SetStatus(IPowerConsumer consumer, PowerStatus status)
        {
            // Only on a change: setting it every tick would flicker the synced state (AreaApcPowerDistribution).
            if (!IsLive(consumer) || consumer.PowerStatus == status)
                return;

            consumer.PowerStatus = status;
            PowerStateVersion.Bump();
        }

        private static bool IsLive(IPowerConsumer consumer) => consumer is not UnityEngine.Object unityObject || unityObject;
    }
}
