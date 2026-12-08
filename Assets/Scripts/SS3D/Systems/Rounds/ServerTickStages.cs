using System.Collections.Generic;
using System.Text;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Where one server frame's network ticks went, for the <c>Server hitch</c> line: the time inside FishNet's ticks
    /// (<c>OnPreTick</c> to <c>OnPostTick</c>: incoming messages, every <c>OnTick</c> subscriber, physics) and the
    /// simulation channels that fired in them (atmos, electricity, health, …). The player-loop phases from
    /// <see cref="SS3D.Systems.PlayerControl.ClientFrameProbe"/> only say "script update" for all of that. Pure, so EditMode
    /// tests can feed it numbers: the caller passes each channel's running total every frame and this keeps the difference.
    /// </summary>
    public sealed class ServerTickStages
    {
        /// <summary>Channels named per line, slowest first.</summary>
        public const int ChannelsShown = 3;

        /// <summary>A channel under this share of a frame isn't worth naming.</summary>
        public const double MinChannelMs = 1d;

        private readonly List<string> _names = new();
        private readonly List<double> _totals = new();
        private readonly List<double> _frameMs = new();
        private double _tickMs;

        /// <summary>Milliseconds inside network ticks in the last closed frame.</summary>
        public double FrameTickMs { get; private set; }

        /// <summary>Adds the length of one network tick to the open frame.</summary>
        public void AddTickMs(double ms) => _tickMs += ms;

        /// <summary>
        /// Records channel <paramref name="index"/>'s running total of fire time (<c>SimulationChannel.FireMs</c>); the
        /// open frame's share is the rise since the previous call. A channel's first call counts its whole total.
        /// </summary>
        public void RecordChannel(int index, string name, double totalMs)
        {
            while (_totals.Count <= index)
            {
                _names.Add(string.Empty);
                _totals.Add(0d);
                _frameMs.Add(0d);
            }

            _names[index] = name;
            _frameMs[index] = totalMs - _totals[index];
            _totals[index] = totalMs;
        }

        /// <summary>Ends the open frame: <see cref="Describe"/> now reports it.</summary>
        public void CloseFrame()
        {
            FrameTickMs = _tickMs;
            _tickMs = 0d;
        }

        /// <summary><c>tick 450 ms (atmos 400 ms, electricity 30 ms)</c> for the last closed frame.</summary>
        public string Describe()
        {
            StringBuilder text = new StringBuilder("tick ").Append(FrameTickMs.ToString("F0")).Append(" ms");
            bool[] used = new bool[_frameMs.Count];
            int shown = 0;
            for (int rank = 0; rank < ChannelsShown; rank++)
            {
                int best = -1;
                for (int i = 0; i < _frameMs.Count; i++)
                {
                    if (!used[i] && _frameMs[i] >= MinChannelMs && (best < 0 || _frameMs[i] > _frameMs[best]))
                    {
                        best = i;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                used[best] = true;
                text.Append(shown == 0 ? " (" : ", ").Append(_names[best]).Append(' ').Append(_frameMs[best].ToString("F0")).Append(" ms");
                shown++;
            }

            return shown > 0 ? text.Append(')').ToString() : text.ToString();
        }
    }
}
