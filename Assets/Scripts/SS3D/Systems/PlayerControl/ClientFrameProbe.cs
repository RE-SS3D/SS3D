#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine.LowLevel;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Times every phase of the player loop on a remote client or a server player build, so a hitch in a release build names its phase
    /// (<c>PostLateUpdate.FinishFrameRendering</c>, <c>EarlyUpdate.UpdatePreloading</c>, <c>Update.ScriptRunBehaviourUpdate</c>, …)
    /// without the profiler, which release builds lack. It puts a marker system before each second-level player-loop
    /// system and one after the last; each marker charges the time since the previous marker to that marker's phase. The
    /// first marker closes the frame and hands it to a <see cref="ClientFrameWindow"/>. Cost: one timestamp per phase,
    /// about a hundred a frame.
    /// </summary>
    public sealed class ClientFrameProbe
    {
        /// <summary>Time after the loop's last system and before the next frame's first one.</summary>
        public const string OutsidePlayerLoop = "OutsidePlayerLoop";

        private static ClientFrameProbe Active;

        private readonly ClientFrameWindow _window;
        private readonly Action<float, string> _onHitch;
        private readonly Func<double> _takeTickMs;
        private readonly List<string> _names = new();
        private long[] _ticks;
        private int _current = -1;
        private long _last;
        private long _frameStart;
        private int _gcAtFrameStart;
        private FrameWatcher _watcher;

        private ClientFrameProbe(ClientFrameWindow window, Action<float, string> onHitch, Func<double> takeTickMs)
        {
            _window = window;
            _onHitch = onHitch;
            _takeTickMs = takeTickMs;
        }

        /// <summary>Every frame's phases, in <see cref="Stopwatch"/> ticks; the array is the probe's own, read it at once.</summary>
        public delegate void FrameWatcher(IReadOnlyList<string> phases, long[] ticks);

        /// <summary>Type tag of the marker systems, so <see cref="Strip"/> takes out exactly those.</summary>
        public struct Marker
        {
        }

        /// <summary>
        /// Instruments the current player loop and feeds <paramref name="window"/>, if any, one frame per loop.
        /// <paramref name="onHitch"/> gets each frame of <see cref="ClientFrameWindow.HitchMs"/> or more, with its slowest phases.
        /// <paramref name="takeTickMs"/>, if any, returns the time spent in network ticks since its last call and starts
        /// over; it is called once a frame and its frame's share is added to the breakdown, because ticks (incoming
        /// messages and spawns among them) run inside <c>Update.ScriptRunBehaviourUpdate</c> with every script's Update.
        /// </summary>
        public static void Install(ClientFrameWindow window, Action<float, string> onHitch, Func<double> takeTickMs = null)
        {
            Uninstall();
            ClientFrameProbe probe = new(window, onHitch, takeTickMs);
            PlayerLoopSystem root = Strip(PlayerLoop.GetCurrentPlayerLoop());
            PlayerLoopSystem instrumented = Instrument(root, probe.MarkerFor, probe._names);
            probe._ticks = new long[probe._names.Count];
            probe._gcAtFrameStart = GC.CollectionCount(0);
            PlayerLoop.SetPlayerLoop(instrumented);
            Active = probe;
        }

        /// <summary>
        /// Hands every frame to <paramref name="watcher"/> as well (a performance run). False while no probe is installed;
        /// one installed later starts without a watcher, so ask again each frame.
        /// </summary>
        public static bool Watch(FrameWatcher watcher)
        {
            if (Active == null)
            {
                return false;
            }

            Active._watcher = watcher;
            return true;
        }

        public static void Uninstall()
        {
            if (Active == null)
            {
                return;
            }

            Active = null;
            PlayerLoop.SetPlayerLoop(Strip(PlayerLoop.GetCurrentPlayerLoop()));
        }

        /// <summary>
        /// A copy of <paramref name="root"/> with a marker before each second-level system and one after the last.
        /// Appends one phase name per marker to <paramref name="names"/>; the last is <see cref="OutsidePlayerLoop"/>.
        /// </summary>
        public static PlayerLoopSystem Instrument(PlayerLoopSystem root, Func<int, PlayerLoopSystem.UpdateFunction> markerFor, List<string> names)
        {
            if (root.subSystemList == null)
            {
                return root;
            }

            PlayerLoopSystem[] top = (PlayerLoopSystem[])root.subSystemList.Clone();
            int lastWithChildren = -1;
            for (int t = 0; t < top.Length; t++)
            {
                PlayerLoopSystem[] children = top[t].subSystemList;
                if (children == null || children.Length == 0)
                {
                    continue;
                }

                List<PlayerLoopSystem> marked = new(children.Length * 2 + 1);
                foreach (PlayerLoopSystem child in children)
                {
                    marked.Add(MarkerSystem(markerFor(names.Count)));
                    names.Add(NameOf(top[t]) + "." + NameOf(child));
                    marked.Add(child);
                }

                top[t].subSystemList = marked.ToArray();
                lastWithChildren = t;
            }

            if (lastWithChildren >= 0)
            {
                List<PlayerLoopSystem> last = new(top[lastWithChildren].subSystemList)
                {
                    MarkerSystem(markerFor(names.Count)),
                };
                names.Add(OutsidePlayerLoop);
                top[lastWithChildren].subSystemList = last.ToArray();
            }

            root.subSystemList = top;
            return root;
        }

        /// <summary>A copy of <paramref name="system"/> without any <see cref="Marker"/> system, at any depth.</summary>
        public static PlayerLoopSystem Strip(PlayerLoopSystem system)
        {
            if (system.subSystemList == null)
            {
                return system;
            }

            List<PlayerLoopSystem> kept = new(system.subSystemList.Length);
            foreach (PlayerLoopSystem child in system.subSystemList)
            {
                if (child.type != typeof(Marker))
                {
                    kept.Add(Strip(child));
                }
            }

            system.subSystemList = kept.ToArray();
            return system;
        }

        private static PlayerLoopSystem MarkerSystem(PlayerLoopSystem.UpdateFunction update) =>
            new() { type = typeof(Marker), updateDelegate = update };

        private static string NameOf(PlayerLoopSystem system) => system.type != null ? system.type.Name : "?";

        private PlayerLoopSystem.UpdateFunction MarkerFor(int index) => () => OnMarker(index);

        private void OnMarker(int index)
        {
            long now = Stopwatch.GetTimestamp();
            if (_current >= 0)
            {
                _ticks[_current] += now - _last;
            }

            _last = now;
            _current = index;
            if (index != 0)
            {
                return;
            }

            if (_frameStart != 0)
            {
                FinishFrame(now);
            }

            _frameStart = now;
        }

        private void FinishFrame(long now)
        {
            int gc = GC.CollectionCount(0);
            int gcDelta = gc - _gcAtFrameStart;
            _gcAtFrameStart = gc;

            double msPerTick = 1000d / Stopwatch.Frequency;
            int slowest = 0;
            for (int i = 1; i < _ticks.Length; i++)
            {
                if (_ticks[i] > _ticks[slowest])
                {
                    slowest = i;
                }
            }

            float frameMs = (float)((now - _frameStart) * msPerTick);
            double tickMs = _takeTickMs?.Invoke() ?? -1d;
            string breakdown = frameMs >= ClientFrameWindow.HitchMs ? Breakdown(gcDelta, msPerTick, tickMs) : null;
            _window?.AddFrame(frameMs, gcDelta, _names[slowest], (float)(_ticks[slowest] * msPerTick), breakdown);
            if (breakdown != null)
            {
                _onHitch?.Invoke(frameMs, breakdown);
            }

            _watcher?.Invoke(_names, _ticks);
            Array.Clear(_ticks, 0, _ticks.Length);
        }

        /// <summary>
        /// The three slowest phases of the frame just finished, plus its garbage collections and, when known
        /// (<paramref name="tickMs"/> not negative), its time in network ticks.
        /// </summary>
        private string Breakdown(int gcCollections, double msPerTick, double tickMs)
        {
            StringBuilder text = new();
            bool[] used = new bool[_ticks.Length];
            for (int rank = 0; rank < 3; rank++)
            {
                int best = -1;
                for (int i = 0; i < _ticks.Length; i++)
                {
                    if (!used[i] && (best < 0 || _ticks[i] > _ticks[best]))
                    {
                        best = i;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                used[best] = true;
                text.Append(rank == 0 ? string.Empty : ", ").Append(_names[best]).Append(' ').Append((_ticks[best] * msPerTick).ToString("F0")).Append(" ms");
            }

            text.Append(", gc ").Append(gcCollections);
            if (tickMs >= 0d)
            {
                text.Append("; tick ").Append(tickMs.ToString("F0")).Append(" ms");
            }

            return text.ToString();
        }
    }
}
