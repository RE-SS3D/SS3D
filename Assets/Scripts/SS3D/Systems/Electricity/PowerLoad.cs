using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// The machines and lights one APC or one cable circuit feeds, with what they draw kept as a sum per channel. Most
    /// draws are constant, so a tick whose supply covers the sum has nothing to work out per machine: only a changed
    /// draw (<see cref="DrawChanged"/>), a channel switched or a shortage makes it look at them again.
    /// </summary>
    /// <remarks>
    /// Who is in it changes only by a rebuild (<see cref="PowerLoads"/>, <see cref="Circuit"/>). Server main thread only.
    /// </remarks>
    public sealed class PowerLoad
    {
        private readonly List<IPowerConsumer> _consumers = new();
        private readonly List<IGridOnlyConsumer> _gridOnly = new();

        // kW per channel, indexed by PowerChannel.
        private readonly float[] _regularKw = new float[ChannelCount];
        private readonly float[] _gridOnlyKw = new float[ChannelCount];
        private bool _sumsStale = true;

        // Set while exactly the consumers on these channels are powered (the grid-only ones as _gridOnlyPowered says); null
        // after a shortage picked some of them.
        private ApcControlFlags? _powered;
        private bool _gridOnlyPowered;

        private const int ChannelCount = 3;

        public PowerLoad()
        {
        }

        public PowerLoad(IEnumerable<IPowerConsumer> consumers)
        {
            foreach (IPowerConsumer consumer in consumers)
            {
                Add(consumer);
            }
        }

        public IReadOnlyList<IPowerConsumer> Consumers => _consumers;

        public void Add(IPowerConsumer consumer)
        {
            _consumers.Add(consumer);
            if (consumer is IGridOnlyConsumer gridOnly)
            {
                _gridOnly.Add(gridOnly);
            }

            _sumsStale = true;
            _powered = null;
        }

        public void Clear()
        {
            _consumers.Clear();
            _gridOnly.Clear();
            _sumsStale = true;
            _powered = null;
        }

        /// <summary>One of its consumers draws more or less than it did: the sums are added up again when next read.</summary>
        public void DrawChanged() => _sumsStale = true;

        /// <summary>What one channel draws, whether or not it is switched on.</summary>
        public float ChannelKw(PowerChannel channel)
        {
            EnsureSums();
            return _regularKw[(int)channel] + _gridOnlyKw[(int)channel];
        }

        /// <summary>What everything on these channels draws.</summary>
        public float DemandKw(ApcControlFlags channels) => RegularDemandKw(channels) + Sum(_gridOnlyKw, channels);

        /// <summary><see cref="DemandKw"/> without the machines that run on grid power alone (<see cref="IGridOnlyConsumer"/>).</summary>
        public float RegularDemandKw(ApcControlFlags channels)
        {
            EnsureSums();
            return Sum(_regularKw, channels);
        }

        /// <summary>
        /// Powers everything on these channels and switches the rest off. Costs nothing while that is already so, and writes a
        /// status once and only when it changes: Inactive then Powered would restart airlock timers.
        /// </summary>
        /// <param name="gridOnly">False when no grid power is left for the machines that run on it alone: those go off.</param>
        public void PowerChannels(ApcControlFlags channels, bool gridOnly = true)
        {
            if (_powered == channels && (_gridOnlyPowered == gridOnly || _gridOnly.Count == 0))
            {
                return;
            }

            for (int i = 0; i < _consumers.Count; i++)
            {
                IPowerConsumer consumer = _consumers[i];
                bool fed = gridOnly || consumer is not IGridOnlyConsumer;
                SetStatus(consumer, fed && PowerGate.IsChannelEnabled(consumer.Channel, channels));
            }

            _powered = channels;
            _gridOnlyPowered = gridOnly;
        }

        /// <summary>In a shortage: powers these consumers and switches the rest off.</summary>
        public void PowerOnly(HashSet<IPowerConsumer> powered)
        {
            for (int i = 0; i < _consumers.Count; i++)
            {
                SetStatus(_consumers[i], powered.Contains(_consumers[i]));
            }

            _powered = null;
        }

        /// <summary>Gives every grid-only machine on these channels what it draws for this tick.</summary>
        public void FundGridOnly(ApcControlFlags channels, float tickSeconds)
        {
            for (int i = 0; i < _gridOnly.Count; i++)
            {
                IGridOnlyConsumer consumer = _gridOnly[i];
                if (PowerGate.IsChannelEnabled(consumer.Channel, channels))
                {
                    consumer.ServerOnFunded(consumer.PowerNeeded, tickSeconds);
                }
            }
        }

        private static void SetStatus(IPowerConsumer consumer, bool powered)
        {
            PowerStatus target = powered ? PowerStatus.Powered : PowerStatus.Inactive;
            if (consumer.PowerStatus == target)
            {
                return;
            }

            consumer.PowerStatus = target;
            PowerStateVersion.Bump();
        }

        private static float Sum(float[] kwByChannel, ApcControlFlags channels)
        {
            float sum = 0f;
            for (int i = 0; i < ChannelCount; i++)
            {
                if (PowerGate.IsChannelEnabled((PowerChannel)i, channels))
                {
                    sum += kwByChannel[i];
                }
            }

            return sum;
        }

        private void EnsureSums()
        {
            if (!_sumsStale)
            {
                return;
            }

            for (int i = 0; i < ChannelCount; i++)
            {
                _regularKw[i] = 0f;
                _gridOnlyKw[i] = 0f;
            }

            for (int i = 0; i < _consumers.Count; i++)
            {
                IPowerConsumer consumer = _consumers[i];
                (consumer is IGridOnlyConsumer ? _gridOnlyKw : _regularKw)[(int)consumer.Channel] += consumer.PowerNeeded;
            }

            _sumsStale = false;
        }
    }
}
