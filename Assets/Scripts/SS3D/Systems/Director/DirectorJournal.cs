using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Logging;

namespace SS3D.Systems.Director
{
    /// <summary>
    /// What the director decided this round and why (event-director.md §7): one structured line per decision in the server log,
    /// and the last ones in words for the <c>director log</c> command.
    /// </summary>
    public sealed class DirectorJournal
    {
        private const int MaxLines = 200;

        private readonly List<string> _lines = new();

        /// <summary>The newest last.</summary>
        public IReadOnlyList<string> Lines => _lines;

        /// <summary>An event was picked, cancelled or dropped: what an admin who asked to watch is told.</summary>
        public event Action<string> Announced;

        public void RoundBegan(float now, int seed, string storyteller, bool shadow)
        {
            Log.Information(this, "DirectorRound began at {seconds} s: storyteller {storyteller}, shadow {shadow}, seed {seed}", Logs.ServerOnly,
                Whole(now), storyteller, shadow, seed);
            Keep(now, $"{storyteller} takes the round{(shadow ? " in shadow mode" : string.Empty)}");
        }

        public void RoundOver(float now, int wave, IReadOnlyDictionary<string, int> work)
        {
            string perJob = string.Join(", ", work.OrderByDescending(job => job.Value).Select(job => $"{job.Key} {job.Value}"));
            Log.Information(this, "DirectorRound over at {seconds} s in wave {wave}. Events per job: {work}", Logs.ServerOnly, Whole(now), wave, perJob);
        }

        public void Phase(float now, DirectorWave wave, in Tension tension)
        {
            Log.Information(this, "DirectorPhase {phase} at {seconds} s, wave {wave}: {why}. Tension {tension}", Logs.ServerOnly,
                wave.Phase, Whole(now), wave.Number, wave.Why, tension.ToString());
            Keep(now, $"{wave.Phase}, wave {wave.Number}: {wave.Why}. Tension {tension}");
        }

        public void Tension(float now, DirectorWave wave, in Tension tension)
        {
            Log.Information(this, "DirectorTension {tension} at {seconds} s, {phase}, wave {wave}", Logs.ServerOnly,
                tension.ToString(), Whole(now), wave.Phase, wave.Number);
        }

        public void Picked(float now, IStationEvent stationEvent, EventPlan plan, bool shadow, in Tension tension, IReadOnlyList<PassedOver> passed)
        {
            Log.Information(this, "DirectorPick {event} ({size}) at {seconds} s, shadow {shadow}: {plan}. Tension {tension}. Passed over: {passed}",
                Logs.ServerOnly, stationEvent.Id, stationEvent.Size, Whole(now), shadow, plan.ToString(), tension.ToString(), Join(passed));
            Keep(now, $"Picked {stationEvent.Id}{Mark(shadow)}: {plan}. Tension {tension}");
            Announced?.Invoke($"{stationEvent.DisplayName} in {DirectorTuning.Warning:0} s{Mark(shadow)}: {plan}. \"director cancel\" stops it.");
        }

        public void NothingToPick(float now, DirectorWave wave, IReadOnlyList<PassedOver> passed)
        {
            string reasons = Join(passed);
            Log.Information(this, "DirectorPick none at {seconds} s, {phase}. Passed over: {passed}", Logs.ServerOnly, Whole(now), wave.Phase, reasons);
            Keep(now, $"Nothing to pick. {reasons}");
        }

        public void NoTarget(float now, IStationEvent stationEvent, string whyNot)
        {
            Log.Information(this, "DirectorNoTarget {event} at {seconds} s: {reason}", Logs.ServerOnly, stationEvent.Id, Whole(now), whyNot);
            Keep(now, $"No target for {stationEvent.Id}: {whyNot}");
        }

        public void Dropped(float now, IStationEvent stationEvent, string why)
        {
            Log.Information(this, "DirectorDropped {event} at {seconds} s: {reason}", Logs.ServerOnly, stationEvent.Id, Whole(now), why);
            Keep(now, $"Dropped {stationEvent.Id}: {why}");
            Announced?.Invoke($"{stationEvent.DisplayName} won't come: {why}.");
        }

        public void Started(float now, IStationEvent stationEvent, bool shadow)
        {
            Log.Information(this, "DirectorEventStarted {event} at {seconds} s, shadow {shadow}", Logs.ServerOnly, stationEvent.Id, Whole(now), shadow);
            Keep(now, $"Started {stationEvent.Id}{Mark(shadow)}");
        }

        public void Over(float now, IStationEvent stationEvent, float lasted, bool shadow)
        {
            Log.Information(this, "DirectorEventOver {event} at {seconds} s after {lasted} s, shadow {shadow}", Logs.ServerOnly,
                stationEvent.Id, Whole(now), Whole(lasted), shadow);
            Keep(now, $"Over: {stationEvent.Id}{Mark(shadow)}");
        }

        public void Told(float now, string what) => Keep(now, what);

        /// <summary>The server settings changed how it goes on.</summary>
        public void Changed(float now, string what)
        {
            Log.Information(this, "DirectorChanged at {seconds} s: {what}", Logs.ServerOnly, Whole(now), what);
            Keep(now, what);
        }

        /// <summary>"7:05".</summary>
        public static string Clock(float seconds) =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)seconds / 60, (int)seconds % 60);

        /// <summary>"too few crew alive: carp-migration, gas-leak; switched off: space-dust".</summary>
        public static string Join(IReadOnlyList<PassedOver> passed) =>
            passed.Count == 0 ? "none" : string.Join("; ", passed.GroupBy(each => each.Reason).OrderBy(reason => reason.Key, StringComparer.Ordinal)
                .Select(reason => $"{reason.Key}: {string.Join(", ", reason.Select(each => each.Event.Id).OrderBy(id => id, StringComparer.Ordinal))}"));

        private static int Whole(float seconds) => (int)seconds;

        private static string Mark(bool shadow) => shadow ? " (shadow: nothing happens)" : string.Empty;

        private void Keep(float now, string line)
        {
            _lines.Add($"{Clock(now)} {line}");
            if (_lines.Count > MaxLines)
            {
                _lines.RemoveAt(0);
            }
        }
    }
}
