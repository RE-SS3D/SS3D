using SS3D.Attributes;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Draws the liquid on the floor tiles that the server sends (<see cref="FloorLiquidSubSystem"/>). Each wet tile shows
    /// a mound of liquid round where it came in, as wide as its litres cover at <see cref="FloorLiquidCatalog.Thickness"/>
    /// and lobed by the tile, and the mounds of tiles side by side run together into one pool. What is drawn eases toward
    /// what the server says, so a pool is seen to spread. In wind a mound slides downwind, drawn out along it, and its
    /// surface breaks into streaks that run the same way. Each mound has the look of the liquids mixed in it
    /// (<see cref="FloorLiquidLook"/>), carried by the mesh, so every liquid is drawn with the one material
    /// (<see cref="FloorLiquidMeshes"/>). Only tiles still easing are looked at each frame: a settled flood costs nothing here.
    /// </summary>
    public static class FloorLiquidView
    {
        private static readonly ProfilerMarker EaseMarker = new("FloorLiquidView.Ease");

        // Litres a tile must move by on screen before the meshes round it are built again, where its litres show only as
        // such: running off into space. Elsewhere they show as its mound's reach and level and its middle (ShapeOf). Its
        // litres stop easing within this, or within ShownRiseShare of them if more: a deep tile's last 1% doesn't show, and
        // easing it kept nearly every tile of a levelling flood easing (2026-12-12).
        private const float ShownChange = 0.002f;

        // Metres it must slide or reach further by, metres its level must rise by (or this share of the level, if more: a
        // deep pool levelling out over a minute rose a millimetre several times a second, unseen), and metres per second its
        // run must change by, for the same.
        private const float ShownSlide = 0.004f;
        private const float ShownRise = 0.001f;
        private const float ShownRiseShare = 0.01f;
        private const float ShownRun = 0.02f;

        // How much its look must change by, for the same.
        private const float ShownLook = 0.004f;

        // Metres per second: liquid running this fast is drawn out as far as the catalog says.
        internal const float FullRun = 0.8f;

        // Metres off a tile's floor that a foot still treads on it.
        private const float FootHeight = 0.3f;

        // As the catalog's ease, under a mop: what it wiped is gone with the stroke, not shrinking away after it.
        private const float WipedEase = 0.06f;

        [RoundScoped]
        private static readonly CellMap<Wet> Tiles = new();

        // The wet tiles still easing toward what the server last said, or with a change yet to show.
        [RoundScoped]
        private static readonly List<Wet> Easing = new();

        /// <summary>Wet tiles this client knows of, and the tile meshes drawn for them (the performance run's leak check).</summary>
        internal static int WetTileCount => Tiles.Count;

        internal static int ChunkCount => FloorLiquidMeshes.Count;

        /// <summary>Every wet tile as drawn now.</summary>
        internal static Dictionary<TileCoord, Wet>.ValueCollection Wets => Tiles.Values;

        internal sealed class Wet
        {
            public TileCoord Tile;
            public bool IsEasing;
            public float Target;
            public float Litres;
            public float Built;

            // What its litres showed as when its meshes were last built (ShapeOf).
            public Vector4 BuiltShape;
            public bool Changed;
            public Vector2 Entry;
            public Vector2 BuiltEntry;
            public Vector2 TargetEntry;
            public Vector2 Run;
            public Vector2 BuiltRun;

            // What it read off its neighbours when it last marked its chunks (FloorLiquidMeshes.Snapshot).
            public Vector2 BuiltFlow;
            public float BuiltWhole;
            public int BuiltReaches;
            public Vector2 TargetRun;
            public float FloorY;
            public byte Open;
            public byte Spill;
            public byte Solid;
            public bool IsWiped;

            // What the server says lies here, and how far it has dried; its look is worked out when it is next drawn.
            [MatterCopy("the client's picture of a tile")]
            public FloorLiquidMix Mix;
            public float Dryness;
            public float2 Heat;
            public bool IsLookStale;
            public bool HasLook;
            public FloorLiquidLook Look;
            public FloorLiquidLook BuiltLook;
            public FloorLiquidLook TargetLook;

            public bool HasMoved => (Entry - BuiltEntry).sqrMagnitude >= ShownSlide * ShownSlide
                                    || (Run - BuiltRun).sqrMagnitude >= ShownRun * ShownRun || (Run == Vector2.zero && BuiltRun != Run)
                                    || FloorLiquidLook.Difference(Look, BuiltLook) >= ShownLook;

            // Nothing left to ease toward: it is drawn as the server last said until it says something else.
            public bool IsSettled => Litres == Target && Entry == TargetEntry && Run == TargetRun && !IsLookStale && !Changed
                                     && FloorLiquidLook.Difference(Look, TargetLook) <= 0f;
        }

        /// <summary>False without a graphics device (a dedicated server): nothing is drawn there.</summary>
        public static bool IsSupported => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>Wet tiles drawn or easing away.</summary>
        public static int WetTiles => Tiles.Count;

        /// <summary>Litres drawn now, over every tile.</summary>
        internal static float ShownLitres
        {
            get
            {
                float litres = 0f;
                foreach (Wet wet in Tiles.Values)
                {
                    litres += wet.Litres;
                }

                return litres;
            }
        }

        /// <summary>The fastest any of it runs in the wind, in metres per second.</summary>
        internal static float FastestRun
        {
            get
            {
                float fastest = 0f;
                foreach (Wet wet in Tiles.Values)
                {
                    fastest = Mathf.Max(fastest, wet.Run.magnitude);
                }

                return fastest;
            }
        }


        /// <summary>Floor tiles with a mesh drawn this frame.</summary>
        public static int DrawnChunks => FloorLiquidMeshes.DrawnCount;

        /// <summary>
        /// Litres of a reagent (its registry index) lying on the floor tile under <paramref name="foot"/>, less as they dry, and 0 where its floor
        /// isn't at that height.
        /// </summary>
        public static float WetLitresUnder(Vector3 foot, ushort reagent)
        {
            return Tiles.TryGetValue(TileUnder(foot), out Wet wet) && wet.Target > 0f && Mathf.Abs(wet.FloorY - foot.y) < FootHeight
                                                                   && FloorLiquidKinds.Current is { } kinds
                                                                   && kinds.TryGetKind(reagent, out byte kind)
                ? wet.Mix.LitresOf(kind) * (1f - wet.Dryness)
                : 0f;
        }

        /// <summary>
        /// Litres lying on the floor tile under <paramref name="foot"/>, less as they dry, and in <paramref name="level"/> the
        /// metres its level is drawn over its film; 0 where its floor isn't at that height.
        /// </summary>
        internal static float WetUnder(Vector3 foot, FloorLiquidCatalog catalog, out float level)
        {
            level = 0f;
            if (catalog == null || !Tiles.TryGetValue(TileUnder(foot), out Wet wet) || Mathf.Abs(wet.FloorY - foot.y) >= FootHeight)
            {
                return 0f;
            }

            level = FloorLiquidMound.Level(catalog, wet.Litres, wet.Look.Thickness);
            return wet.Litres * (1f - wet.Dryness);
        }

        /// <summary>What lies on the floor tile under <paramref name="point"/>, and how far what stains there has dried. False if it is dry.</summary>
        internal static bool TryGetAt(Vector3 point, out FloorLiquidMix mix, out float dryness)
        {
            bool isWet = Tiles.TryGetValue(TileUnder(point), out Wet wet) && wet.Target > 0f;
            mix = isWet ? wet.Mix : default;
            dryness = isWet ? wet.Dryness : 0f;
            return isWet;
        }

        internal static TileCoord TileUnder(Vector3 point) => TileSubSystem.TileUnder(point);

        /// <summary>Any floor tile is drawn wet.</summary>
        internal static bool HasAny => Tiles.Count > 0;

        /// <summary>Metres the liquid drawn on the tile under <paramref name="point"/> stands over its film (<see cref="FloorLiquidMound.Level"/>).</summary>
        internal static float LevelAt(Vector3 point, FloorLiquidCatalog catalog) =>
            Tiles.TryGetValue(TileUnder(point), out Wet wet) ? FloorLiquidMound.Level(catalog, wet.Litres, wet.Look.Thickness) : 0f;

        /// <summary>Every tile dries up on screen: the server cleared the floors, or is about to send all that is wet.</summary>
        public static void Dry()
        {
            foreach (Wet wet in Tiles.Values)
            {
                wet.Target = 0f;
                StartEasing(wet);
            }

            FloorLiquidFire.Clear();
        }

        /// <summary>A mop went over a tile: what lies there goes at once.</summary>
        internal static void Wipe(TileCoord tile)
        {
            if (Tiles.TryGetValue(tile, out Wet wet))
            {
                wet.Target = 0f;
                wet.IsWiped = true;
                StartEasing(wet);
            }
        }


        /// <summary>Takes the tiles that changed on the server; one with no litres dries up on screen.</summary>
        public static void Sync(FloorLiquidTileSnapshot[] changes)
        {
            if (!IsSupported || !UnityEngine.Application.isPlaying || changes == null)
            {
                return;
            }

            FloorLiquidRunner.Ensure();
            foreach (FloorLiquidTileSnapshot tile in changes)
            {
                if (tile.Litres <= 0f)
                {
                    if (Tiles.TryGetValue(tile.Tile, out Wet dried))
                    {
                        dried.Target = 0f;
                        StartEasing(dried);
                    }

                    continue;
                }

                Vector2 entry = new(tile.EntryX / 254f, tile.EntryZ / 254f);
                Vector2 run = new Vector2(tile.RunX, tile.RunZ) * (FloorLiquidTiles.MostRun / 127f);
                if (!Tiles.TryGetValue(tile.Tile, out Wet wet))
                {
                    wet = new Wet { Tile = tile.Tile, Changed = true, Entry = entry, Run = run };
                    Tiles[tile.Tile] = wet;
                }

                wet.Changed |= tile.Open != wet.Open || tile.Spill != wet.Spill || tile.Solid != wet.Solid;
                wet.Target = tile.Litres;
                wet.IsWiped = false;
                wet.TargetEntry = entry;
                wet.TargetRun = run;
                wet.FloorY = tile.FloorY;
                wet.Open = tile.Open;
                wet.Spill = tile.Spill;
                wet.Solid = tile.Solid;
                wet.Mix = tile.GetMix();
                wet.Dryness = tile.Dryness / 255f;
                wet.Heat = new float2(tile.Frozen, tile.Burning) / 255f;
                wet.IsLookStale = true;
                StartEasing(wet);
            }

            FloorLiquidFire.Sync(changes);
        }

        /// <summary>Dries every floor at once (play stops, the client leaves).</summary>
        public static void Clear()
        {
            FloorLiquidFire.Clear();
            Tiles.Clear();
            Easing.Clear();
            FloorLiquidMeshes.Clear();
        }

        /// <summary>A round's floors go with its station; the next station's sync draws them again.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "client-local view of the station's floor liquid")]
        private static int ClearRound()
        {
            int found = Tiles.Count;
            Clear();
            return found;
        }

        internal static void Tick(float deltaTime)
        {
            FloorLiquidMeshes.Finish();
            if (Tiles.Count == 0 && FloorLiquidMeshes.Count == 0)
            {
                return;
            }

            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (catalog == null || kinds == null)
            {
                return;
            }

            EaseAll(catalog, kinds, deltaTime);
            FloorLiquidMeshes.Tick(catalog, deltaTime);
        }

        internal static void Draw(float headroom) => FloorLiquidMeshes.Draw(null, headroom);

        internal static void Dispose()
        {
            Clear();
            FloorLiquidMeshes.Dispose();
        }

        /// <summary>The liquid on a floor tile as drawn now, if any.</summary>
        internal static bool TryGetWet(TileCoord tile, out Wet wet) => Tiles.TryGetValue(tile, out wet);

        // A tile's open sides, none if it is dry.
        internal static byte OpenAt(TileCoord tile) => Tiles.TryGetValue(tile, out Wet wet) ? wet.Open : (byte)0;

        private static void StartEasing(Wet wet)
        {
            if (!wet.IsEasing)
            {
                wet.IsEasing = true;
                Easing.Add(wet);
            }
        }

        // Eases the tiles still easing, has the meshes round any whose change shows built again, and lets go of those that
        // have settled or dried. A settled flood of 540 tiles was looked at whole every frame (2026-12-12).
        private static void EaseAll(FloorLiquidCatalog catalog, FloorLiquidKinds kinds, float deltaTime)
        {
            if (Easing.Count == 0)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = EaseMarker.Auto();
            float usual = 1f - Mathf.Exp(-deltaTime / Mathf.Max(catalog.Ease, 0.01f));
            float wiped = 1f - Mathf.Exp(-deltaTime / WipedEase);
            bool hasDried = false;
            for (int i = Easing.Count - 1; i >= 0; i--)
            {
                Wet wet = Easing[i];
                float ease = wet.IsWiped ? wiped : usual;
                wet.Litres = Mathf.Abs(wet.Target - wet.Litres) < Mathf.Max(ShownChange, wet.Litres * ShownRiseShare)
                    ? wet.Target
                    : wet.Litres + (wet.Target - wet.Litres) * ease;

                wet.Entry = Ease(wet.Entry, wet.TargetEntry, ease);
                wet.Run = Ease(wet.Run, wet.TargetRun, ease);
                EaseLook(kinds, wet, ease);

                // Once eased, what is left of the change doesn't show, unless the tile has just dried. A deep pool's litres
                // change all the time without showing: its level and reach are at their most.
                Vector4 shape = ShapeOf(catalog, wet);
                if (wet.Changed || wet.HasMoved || IsReshaped(shape, wet.BuiltShape) || (wet.Litres <= 0f && wet.Built > 0f)
                    || (wet.Spill != 0 && Mathf.Abs(wet.Litres - wet.Built) >= ShownChange))
                {
                    wet.Built = wet.Litres;
                    wet.BuiltShape = shape;
                    wet.BuiltEntry = wet.Entry;
                    wet.BuiltRun = wet.Run;
                    wet.BuiltLook = wet.Look;
                    wet.Changed = false;
                    FloorLiquidMeshes.Snapshot(wet, catalog);
                    FloorLiquidMeshes.MarkAround(wet.Tile, wet.FloorY, wet.Spill);
                }

                bool hasDriedUp = wet.Target <= 0f && wet.Litres <= 0f;
                if (hasDriedUp && Tiles.TryGetValue(wet.Tile, out Wet live) && live == wet)
                {
                    Tiles.Remove(wet.Tile);
                    hasDried = true;
                }

                if (hasDriedUp || wet.IsSettled)
                {
                    // Built once more as still, so it stops being drawn running (FloorLiquidMeshes.FlowOf).
                    wet.IsEasing = false;
                    if (!hasDriedUp)
                    {
                        FloorLiquidMeshes.Snapshot(wet, catalog);
                        FloorLiquidMeshes.MarkAround(wet.Tile, wet.FloorY, wet.Spill);
                    }

                    Easing[i] = Easing[^1];
                    Easing.RemoveAt(Easing.Count - 1);
                }
            }

            if (hasDried)
            {
                FloorLiquidMeshes.DropUnwanted();
            }
        }

        private static Vector2 Ease(Vector2 from, Vector2 to, float ease) =>
            (to - from).sqrMagnitude < 1e-6f ? to : from + (to - from) * ease;

        // What a tile's litres show as: how far its mound reaches, how high its level stands, and where its middle lies.
        private static Vector4 ShapeOf(FloorLiquidCatalog catalog, Wet wet)
        {
            float thickness = wet.Look.Thickness;
            Vector2 centre = FloorLiquidMound.Centre(catalog, wet.Entry, wet.Litres, thickness, Mathf.Clamp01(wet.Run.magnitude / FullRun));
            return new Vector4(FloorLiquidMound.Reach(catalog, wet.Litres, thickness), FloorLiquidMound.Level(catalog, wet.Litres, thickness),
                centre.x, centre.y);
        }

        private static bool IsReshaped(Vector4 shape, Vector4 built)
        {
            return Mathf.Abs(shape.x - built.x) >= ShownSlide
                || Mathf.Abs(shape.y - built.y) >= Mathf.Max(ShownRise, built.y * ShownRiseShare)
                || new Vector2(shape.z - built.z, shape.w - built.w).sqrMagnitude >= ShownSlide * ShownSlide;
        }

        // A tile's look follows what lies there as its litres do; one newly wet has it at once.
        private static void EaseLook(FloorLiquidKinds kinds, Wet wet, float ease)
        {
            if (wet.IsLookStale)
            {
                wet.TargetLook = FloorLiquidLook.Of(kinds, wet.Mix, wet.Dryness, wet.Heat.x, wet.Heat.y);
                wet.IsLookStale = false;
            }

            if (!wet.HasLook)
            {
                wet.Look = wet.TargetLook;
                wet.HasLook = true;
                return;
            }

            if (FloorLiquidLook.Difference(wet.Look, wet.TargetLook) > 0f)
            {
                wet.Look = FloorLiquidLook.Difference(wet.Look, wet.TargetLook) < ShownLook
                    ? wet.TargetLook
                    : FloorLiquidLook.Lerp(wet.Look, wet.TargetLook, ease);
            }
        }
    }
}
