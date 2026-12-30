using System;
using System.Collections.Generic;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Utils;

namespace SS3D.Systems.Director.Events
{
    /// <summary>The lights of one room blow, and it stays dark until they are replaced (event-director.md §5).</summary>
    public sealed class BlownLightsEvent : StationEvent
    {
        /// <summary>One dead light in a room is hardly noticed.</summary>
        private const int Fewest = 2;

        /// <summary>Fewer than a new light replacer holds, so that one trip mends the room.</summary>
        private const int Most = 8;

        public override string Id => "blown-lights";

        public override string DisplayName => "Blown lights";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Janitor };

        public override StationSystem Occupies => StationSystem.Lights;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            Dictionary<AreaRecord, List<LightFixtureBulb>> lit = new();
            foreach (LightFixtureBulb light in LightFixtureBulb.All)
            {
                // Not a shuttle's, nor over the engine or the gravity generator: people shouldn't go in there for a small event.
                TileCoord tile = TileOf(light);
                if (tile.MapId == TileMapRegistry.StationId && IsLit(light) && StationRooms.TryRoom(tile, out AreaRecord room)
                    && !StationRooms.NeedsItsPower(room))
                {
                    if (!lit.TryGetValue(room, out List<LightFixtureBulb> its))
                    {
                        lit.Add(room, its = new List<LightFixtureBulb>());
                    }

                    its.Add(light);
                }
            }

            List<AreaRecord> rooms = new();
            foreach (KeyValuePair<AreaRecord, List<LightFixtureBulb>> room in lit)
            {
                if (room.Value.Count >= Fewest)
                {
                    rooms.Add(room.Key);
                }
            }

            if (rooms.Count == 0)
            {
                return Refuse("no room with lights to blow", out plan, out whyNot);
            }

            AreaRecord picked = rooms[random.Next(rooms.Count)];
            List<LightFixtureBulb> lights = lit[picked];
            lights.Shuffle(random);
            if (lights.Count > Most)
            {
                lights.RemoveRange(Most, lights.Count - Most);
            }

            plan = new LightsPlan(lights, TileOf(lights[0]), picked.DisplayName);
            whyNot = null;
            return true;
        }

        public override string Start(EventPlan plan)
        {
            bool any = false;
            foreach (LightFixtureBulb light in ((LightsPlan)plan).Lights)
            {
                any |= IsLit(light) && light.ServerBreak();
            }

            return any ? null : "its lights are out already";
        }

        public override bool IsOver(EventPlan plan)
        {
            foreach (LightFixtureBulb light in ((LightsPlan)plan).Lights)
            {
                if (light != null && !light.IsIntact)
                {
                    return false;
                }
            }

            return true;
        }

        // On by the APC: one that is switched off or on its emergency cell has no current to blow it.
        private static bool IsLit(LightFixtureBulb light) =>
            light != null && light.IsIntact && light.TryGetComponent(out LightPower power) && power.ServerHasMainsPower
            && power.Visual == LightPower.FixtureVisual.Normal;

        private static TileCoord TileOf(LightFixtureBulb light) => TileMaps.TileUnder(light.FrontPoint);

        private sealed class LightsPlan : EventPlan
        {
            public LightsPlan(List<LightFixtureBulb> lights, TileCoord tile, string where)
                : base(tile, where, $"blows {lights.Count} lights") => Lights = lights;

            public IReadOnlyList<LightFixtureBulb> Lights { get; }
        }
    }
}
