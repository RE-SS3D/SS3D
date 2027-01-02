using System;
using System.Collections.Generic;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Director
{
    /// <summary>The part of the station an event hits. Two events never hit the same one at once.</summary>
    public enum StationSystem
    {
        Power,
        Pipes,
        Hull,

        /// <summary>What climbs out of them.</summary>
        Vents,

        /// <summary>What comes in from outside. Apart from <see cref="Vents"/>: a few rats mustn't keep a school of carp away.</summary>
        Space,
        Gravity,

        /// <summary>The station AI, in its core.</summary>
        Ai,
    }

    /// <summary>Something Central Command tells the station.</summary>
    public sealed class StationNews
    {
        public StationNews(string text, string sound = null)
        {
            Text = text;
            Sound = sound;
        }

        public string Text { get; }

        /// <summary>The announcer's clip that follows the chime (<see cref="SS3D.Systems.Comms.CommsAudioTrackIds"/>); null for the chime alone.</summary>
        public string Sound { get; }
    }

    /// <summary>
    /// What an event would hit: a real thing on this station, found when it was picked. An event that has to remember more than
    /// the tile (the pipe, the creatures it let in) plans with a subclass of its own.
    /// </summary>
    public class EventPlan
    {
        public EventPlan(TileCoord tile, string where, string what)
        {
            Tile = tile;
            Where = where;
            What = what;
        }

        public TileCoord Tile { get; }

        /// <summary>The room, for the log and admins.</summary>
        public string Where { get; }

        /// <summary>What it does there, in a few words.</summary>
        public string What { get; }

        public override string ToString() => $"{What}, {Where} {Tile}";
    }

    /// <summary>
    /// One thing that can go wrong with the station: an event of its own, or one of the effects of a larger one
    /// (<see cref="Events.ElectricalStormEvent"/>). It keeps no state; what it hits is in its <see cref="EventPlan"/>.
    /// </summary>
    public interface IStationFault
    {
        /// <summary>Looks for something to hit. False says why there is nothing.</summary>
        bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot);

        /// <summary>
        /// Does it to the station: null, or why it couldn't after all. The plan may be minutes old, so what it hits may be gone.
        /// </summary>
        string Start(EventPlan plan);

        /// <summary>Once a second while it is under way, for what unfolds over time.</summary>
        /// <param name="seconds">Since it started.</param>
        void Step(EventPlan plan, float seconds);

        /// <summary>Whether what it started is dealt with: repaired, reset, dead or gone. Asked once a second.</summary>
        bool IsOver(EventPlan plan);
    }

    /// <summary>
    /// One event the director can pick (event-director.md §5). A new event is a new class with a parameterless constructor:
    /// <see cref="StationEvents.All"/> finds it by type. It keeps no state; what it hits is in its <see cref="EventPlan"/>.
    /// </summary>
    public interface IStationEvent : IStationFault
    {
        /// <summary>Unique: <c>carp-migration-large</c>.</summary>
        string Id { get; }

        /// <summary>Shared by an event's sizes: what the server settings switch off, and what the cap and the gap count.</summary>
        string Family { get; }

        string DisplayName { get; }

        StationEventSize Size { get; }

        /// <summary>It asks something of the crew instead of breaking something.</summary>
        bool IsRequest { get; }

        /// <summary>The job it is for. A medium or large event needs someone alive in it.</summary>
        string MainJob { get; }

        /// <summary>Every job it gives work to, <see cref="MainJob"/> included.</summary>
        IReadOnlyList<string> Jobs { get; }

        /// <summary>How often it is drawn against the others.</summary>
        float Weight { get; }

        int MaxPerRound { get; }

        /// <summary>Seconds between two of its family.</summary>
        float MinGap { get; }

        int MinCrew { get; }

        /// <summary>
        /// The share of rounds it can come in at all, 0 to 1, drawn as the round begins: 1 for most, a few in a hundred for a
        /// surprise nobody is warned of.
        /// </summary>
        float RoundChance { get; }

        /// <summary>
        /// Seconds from <see cref="AnnouncementOf"/> to its start: the crew's time to prepare. It is on top of an admin's time to
        /// cancel it (<see cref="DirectorTuning.Warning"/>), which nobody else hears of. 0 announces it as it starts.
        /// </summary>
        float Lead { get; }

        StationSystem Occupies { get; }

        /// <summary>What Central Command says <see cref="Lead"/> seconds before it starts; null when the crew has to find it. The cause, not the damage.</summary>
        StationNews AnnouncementOf(EventPlan plan);

        /// <summary>What it says once it is over; null for most, whose end the crew sees for itself.</summary>
        StationNews EndAnnouncement { get; }

        /// <summary>
        /// False while only its description is built (2026-12_event-director.md): shadow mode can pick it, and nothing can start it.
        /// </summary>
        bool CanAct { get; }

        /// <summary>A cheap check whether this station has what it needs: null, or why not in words that don't change from second to second.</summary>
        string WhyNot(in StationReading reading);
    }
}
