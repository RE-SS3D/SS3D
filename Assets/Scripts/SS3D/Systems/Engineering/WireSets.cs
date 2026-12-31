#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Engineering
{
    /// <summary>Which wire set a machine has behind its maintenance panel (after /tg/'s code/datums/wires).</summary>
    public enum WireKind : byte
    {
        Airlock = 0,
        Vending = 1,
        Mule = 2,
    }

    /// <summary>Insulation colours. The panel draws them; the order is the wire bay's palette.</summary>
    public enum WireColour : byte
    {
        Red = 0,
        Pink = 1,
        Yellow = 2,
        Blue = 3,
        Purple = 4,
        Green = 5,
        Orange = 6,
        Cyan = 7,
        White = 8,
        Brown = 9,
    }

    /// <summary>What a wire does when it's cut, mended or pulsed.</summary>
    public enum WireJob : byte
    {
        Dud = 0,
        Power = 1,
        Backup = 2,
        Bolts = 3,
        Shock = 4,
        Safety = 5,
        Timer = 6,
        Ai = 7,
        Open = 8,
        Throw = 9,
        Speaker = 10,
        Contraband = 11,
        IdScan = 12,
        Power2 = 13,
        Avoidance = 14,
        LoadCheck = 15,
        Motor1 = 16,
        Motor2 = 17,
        Receive = 18,
        Transmit = 19,
        Beacon = 20,
    }

    /// <summary>What a status lamp shows. Off is dark; the rest are the bible's ok / warn / danger tones.</summary>
    public enum WireLampTone : byte
    {
        Off = 0,
        Ok = 1,
        Warn = 2,
        Danger = 3,
    }

    /// <summary>
    /// One wire's job and name. <see cref="Colour"/> is only the reference colour the UI bible draws it in: in game each
    /// round deals the colours out afresh (<see cref="WireSchemes"/>).
    /// </summary>
    public readonly struct WireSpec
    {
        public WireSpec(WireColour colour, WireJob job, string name)
        {
            Colour = colour;
            Job = job;
            Name = name;
        }

        public WireColour Colour { get; }

        public WireJob Job { get; }

        /// <summary>Its name on the panel for someone who knows the wiring. A dud has none, as in /tg/.</summary>
        public string Name { get; }
    }

    /// <summary>
    /// The wires each machine kind has. /tg/'s airlock has two of each power wire and more; this first pass keeps one of
    /// each and one dud per machine, as the UI bible's wire-panel card does.
    /// </summary>
    public static class WireSets
    {
        public const int MaxWires = 12;

        private static readonly WireSpec[] Airlock =
        {
            new(WireColour.Red, WireJob.Power, "Power"),
            new(WireColour.Pink, WireJob.Backup, "Backup"),
            new(WireColour.Yellow, WireJob.Bolts, "Bolts"),
            new(WireColour.Blue, WireJob.Shock, "Shock"),
            new(WireColour.Purple, WireJob.Safety, "Safety"),
            new(WireColour.Green, WireJob.Timer, "Timer"),
            new(WireColour.Orange, WireJob.Ai, "AI"),
            new(WireColour.Cyan, WireJob.Open, "Open"),
            new(WireColour.White, WireJob.Dud, string.Empty),
        };

        private static readonly WireSpec[] Vending =
        {
            new(WireColour.Green, WireJob.Throw, "Feed"),
            new(WireColour.Red, WireJob.Shock, "Shock"),
            new(WireColour.White, WireJob.Speaker, "Speaker"),
            new(WireColour.Yellow, WireJob.Contraband, "Stock"),
            new(WireColour.Blue, WireJob.IdScan, "ID"),
            new(WireColour.Brown, WireJob.Dud, string.Empty),
        };

        /// <summary>/tg/ <c>wires/mulebot.dm</c>, with every wire it has there.</summary>
        private static readonly WireSpec[] Mule =
        {
            new(WireColour.Red, WireJob.Power, "Power 1"),
            new(WireColour.Pink, WireJob.Power2, "Power 2"),
            new(WireColour.Yellow, WireJob.Avoidance, "Avoidance"),
            new(WireColour.Blue, WireJob.LoadCheck, "Load check"),
            new(WireColour.Purple, WireJob.Motor1, "Motor 1"),
            new(WireColour.Green, WireJob.Motor2, "Motor 2"),
            new(WireColour.Orange, WireJob.Receive, "Receiver"),
            new(WireColour.Cyan, WireJob.Transmit, "Transmitter"),
            new(WireColour.White, WireJob.Beacon, "Beacon"),
        };

        private static readonly string[] AirlockLamps = { "Power", "AI link", "Check wiring", "Timer", "Fast close" };

        private static readonly string[] VendingLamps = { "Charge", "Feed", "Extra stock", "ID check", "Speaker" };

        private static readonly string[] MuleLamps = { "Power", "Avoidance", "Load check", "Motors", "Radio" };

        public static IReadOnlyList<WireSpec> For(WireKind kind) => kind switch
        {
            WireKind.Vending => Vending,
            WireKind.Mule => Mule,
            _ => Airlock,
        };

        /// <summary>The status lamps down the panel's right side, top to bottom.</summary>
        public static IReadOnlyList<string> LampLabels(WireKind kind) => kind switch
        {
            WireKind.Vending => VendingLamps,
            WireKind.Mule => MuleLamps,
            _ => AirlockLamps,
        };

        public static string ColourName(WireColour colour) => colour.ToString().ToLowerInvariant();
    }

    /// <summary>
    /// How one group of machines is wired this round: each wire's colour and where its top and bottom nodes sit. As in
    /// /tg/ (<c>GLOB.wire_color_directory</c>), colours are dealt out fresh every round and shared by every machine in a
    /// group (all maintenance airlocks, all command airlocks, all vending machines...): work out one and you know the rest
    /// until the round ends. The node rows are shuffled the same way, so wires cross the bay.
    /// </summary>
    public readonly struct WireScheme
    {
        public WireScheme(byte[] colours, byte[] top, byte[] bottom)
        {
            Colours = colours;
            Top = top;
            Bottom = bottom;
        }

        /// <summary>Each wire's <see cref="WireColour"/>, in <see cref="WireSets.For"/> order.</summary>
        public byte[] Colours { get; }

        /// <summary>Slot index (0 = leftmost) of each wire's top node.</summary>
        public byte[] Top { get; }

        /// <summary>Slot index (0 = leftmost) of each wire's bottom node.</summary>
        public byte[] Bottom { get; }

        public WireColour ColourOf(int wire) => (WireColour)Colours[wire];
    }

    /// <summary>Deals out <see cref="WireScheme"/>s on the server, one per wire group per round.</summary>
    public static class WireSchemes
    {
        /// <summary>The group a machine falls back to when its prefab names none.</summary>
        public const string DefaultGroup = "generic";

        private static readonly Dictionary<(WireKind, string, int), WireScheme> Schemes = new();

        /// <summary>A per-process salt, so the same round number on another server (or after a restart) deals differently.</summary>
        private static readonly int Salt = Environment.TickCount;

        public static WireScheme Get(WireKind kind, string group, int roundId)
        {
            group = string.IsNullOrEmpty(group) ? DefaultGroup : group;
            if (Schemes.TryGetValue((kind, group, roundId), out WireScheme scheme))
            {
                return scheme;
            }

            int count = WireSets.For(kind).Count;
            Random random = new(HashCode.Combine(Salt, (int)kind, StableHash(group), roundId));

            // A different colour for every wire, drawn from the whole palette (/tg/ randomize()).
            byte[] palette = Shuffled(Enum.GetValues(typeof(WireColour)).Length, random);
            byte[] colours = new byte[count];
            Array.Copy(palette, colours, count);

            scheme = new WireScheme(colours, Shuffled(count, random), Shuffled(count, random));
            Schemes[(kind, group, roundId)] = scheme;
            return scheme;
        }

        /// <summary>string.GetHashCode differs between runs; this one doesn't (the salt already varies per process).</summary>
        private static int StableHash(string text)
        {
            unchecked
            {
                int hash = 23;
                foreach (char c in text)
                {
                    hash = (hash * 31) + c;
                }

                return hash;
            }
        }

        private static byte[] Shuffled(int count, Random random)
        {
            byte[] slots = new byte[count];
            for (int i = 0; i < count; i++)
            {
                slots[i] = (byte)i;
            }

            for (int i = count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }

            return slots;
        }
    }
}
