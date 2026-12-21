#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>A liquid the Liquids tab offers: its reagent id, its name, and its colour on a floor.</summary>
    public readonly struct MapEditorLiquid
    {
        public MapEditorLiquid(string id, string name, Color color)
        {
            Id = id;
            Name = name;
            Color = color;
        }

        public string Id { get; }
        public string Name { get; }
        public Color Color { get; }
    }

    /// <summary>Litres of one liquid in a ball, as the map file keeps them.</summary>
    [Serializable]
    public struct MapEditorLiquidPortion
    {
        public string LiquidId;
        public float Litres;

        /// <summary>How many of them have spilled on the floor already, this round.</summary>
        [NonSerialized]
        public float Spilled;
    }

    /// <summary>A ball of liquid somebody placed: the floor under its middle and what is in it, as the map file keeps it.</summary>
    [Serializable]
    public struct MapEditorLiquidBall
    {
        public Vector3 Position;
        public MapEditorLiquidPortion[] Liquids;
    }

    /// <summary>The balls in a station file.</summary>
    [Serializable]
    public sealed class SavedLiquidChunkPayload
    {
        public MapEditorLiquidBall[] balls;
    }

    /// <summary>
    /// What the map editor asks of the station's floor liquid (<c>SS3D.Systems.Liquids</c>, which depends on this folder, so
    /// the editor knows it only by this): balls of liquid that float over a floor tile, one a tile, and fall on it as a spill
    /// once the round runs again. A ball that fell stays part of the map, and is saved with it, until it is erased. It is one
    /// of the simulations the editor's pause holds.
    /// </summary>
    public interface IMapEditorLiquids : ISystemsViewSimulation
    {
        /// <summary>What can be placed. Empty until the reagents are loaded.</summary>
        IReadOnlyList<MapEditorLiquid> Kinds { get; }

        /// <summary>Client: the ball over the tile under <paramref name="point"/>: what there is most of in it, and its litres.</summary>
        bool TryGetBall(Vector3 point, out string liquidId, out float litres);

        /// <summary>
        /// Server: adds liquid to the ball over the tile under <paramref name="point"/>, making it if there is none. Returns
        /// the litres that went in: 0 where there is no open floor or the ball is full.
        /// </summary>
        float ServerAddToBall(Vector3 point, string liquidId, float litres);

        /// <summary>Server: takes liquid back out of the ball there. What has spilled stays on the floor.</summary>
        void ServerTakeFromBall(Vector3 point, string liquidId, float litres);

        /// <summary>Server: takes the whole ball over a point away. False if there is none.</summary>
        bool ServerRemoveBall(Vector3 point, out MapEditorLiquidBall ball);

        /// <summary>Server: puts a ball over a tile, in place of any other there.</summary>
        void ServerPutBall(in MapEditorLiquidBall ball);

        /// <summary>Client: liquid lies on the floor of the tile under <paramref name="point"/>: a pool, prints, drips or a film.</summary>
        bool HasFloorLiquidAt(Vector3 point);

        /// <summary>
        /// Client: what the tile under <paramref name="point"/> holds, in words, one line each: the ball over it, the pool on its
        /// floor with each liquid's litres and its depth, its prints, drips and film. Empty where there is nothing.
        /// </summary>
        string DescribeTile(Vector3 point);

        /// <summary>
        /// Server: wipes the floor of the tile under <paramref name="point"/> clean of liquid, as a mop does but leaving it dry.
        /// <paramref name="pool"/> is what lay in its pool, for <see cref="ServerRestoreFloor"/>. False if it was clean.
        /// </summary>
        bool ServerWipeFloor(Vector3 point, out MapEditorLiquidBall pool);

        /// <summary>
        /// Server: takes up to <paramref name="litres"/> off the floor of the tile under <paramref name="point"/>, in the shares
        /// it's mixed. Litres enough for all its pool wipe it as <see cref="ServerWipeFloor"/> does, prints, drips and film too.
        /// <paramref name="taken"/> is what went, for <see cref="ServerRestoreFloor"/>. False if nothing did.
        /// </summary>
        bool ServerTakeFromFloor(Vector3 point, float litres, out MapEditorLiquidBall taken);

        /// <summary>Server: pours a wiped pool back where it lay. Its prints and drips don't come back.</summary>
        void ServerRestoreFloor(in MapEditorLiquidBall pool);

        /// <summary>Server: every ball on the map, spilled or not.</summary>
        IReadOnlyList<MapEditorLiquidBall> ServerBalls();

        /// <summary>
        /// Server: the balls of a map that was just loaded. They float if someone has the editor open; otherwise they spill as
        /// soon as the station runs. Returns the ids of liquids this build doesn't have, one for each place they were in.
        /// </summary>
        IReadOnlyList<string> ServerLoadBalls(IReadOnlyList<MapEditorLiquidBall> balls);

        /// <summary>Server: the map is cleared or replaced: its balls go, and what lies on its floors.</summary>
        void ServerMapCleared();

        /// <summary>Server: someone closed the editor. The balls fall, unless the round is still paused.</summary>
        void ServerEditorClosed();
    }

    /// <summary>The running station's <see cref="IMapEditorLiquids"/>, and how big a ball is.</summary>
    public static class MapEditorLiquids
    {
        public const float LeastLitres = 1f;
        public const float MostLitres = 1000f;
        public const float DefaultLitres = 10f;

        // Metres between a ball and the floor under it.
        private const float Clearance = 0.35f;

        // A ball is drawn this many times as wide as its litres are, so a litre is seen from the editor's camera.
        private const float Oversize = 2f;

        // Metres: past this radius, about 25 L, a ball grows ever more slowly toward its tile's half-width, so a flood's ball
        // stays over its tile and still looks bigger than a bucket's; its label gives the litres.
        private const float SlowingRadius = 0.36f;
        private const float WidestRadius = 0.5f;

        /// <summary>Set by the floor liquid subsystem while it is on the network; null otherwise.</summary>
        public static IMapEditorLiquids Current { get; set; }

        /// <summary>
        /// Set by the map editor while it exists: whether this client has it open on the Liquids tab, where balls that
        /// already spilled are drawn too. The liquids read it, so they never look up the editor itself.
        /// </summary>
        public static Func<bool> IsShowingSpilled { get; set; }

        /// <summary>Set by the map editor while it exists, server side: whether anybody has it open, so a loaded map's balls float.</summary>
        public static Func<bool> IsAnyoneEditing { get; set; }

        /// <summary>Metres: the radius a ball of <paramref name="litres"/> is drawn at.</summary>
        public static float BallRadius(float litres)
        {
            float radius = Oversize * Mathf.Pow(Mathf.Max(litres, 0f) * 0.001f * 3f / (4f * Mathf.PI), 1f / 3f);
            float room = WidestRadius - SlowingRadius;
            return radius <= SlowingRadius ? radius : SlowingRadius + room * (1f - Mathf.Exp((SlowingRadius - radius) / room));
        }

        /// <summary>
        /// <paramref name="litres"/> to a step that suits their size, for the amount slider: whole litres under 20, then 5 L
        /// under 100, 10 L under 500, and 50 L.
        /// </summary>
        public static float Round(float litres)
        {
            float step = StepAt(litres);
            return Mathf.Clamp(Mathf.Round(litres / step) * step, LeastLitres, MostLitres);
        }

        /// <summary>
        /// <paramref name="litres"/> turned <paramref name="notches"/> of the wheel: a notch is a step of <see cref="Round"/>'s
        /// at that amount, and ten of them with <paramref name="fast"/> (Shift).
        /// </summary>
        public static float Scrolled(float litres, int notches, bool fast)
        {
            for (int notch = 0; notch < Mathf.Abs(notches); notch++)
            {
                // Down from 20 L is to 19 L, not 15 L: the step below the amount.
                float step = StepAt(notches > 0 ? litres : litres - 0.5f) * (fast ? 10f : 1f);
                litres = Round(litres + (notches > 0 ? step : -step));
            }

            return litres;
        }

        private static float StepAt(float litres) => litres < 20f ? 1f : litres < 100f ? 5f : litres < 500f ? 10f : 50f;

        /// <summary>
        /// Litres a client asks to take away, as the server takes them: an amount a ball can be given, or else all of it.
        /// </summary>
        public static float Removing(float litres) => litres is >= LeastLitres and <= MostLitres ? litres : MostLitres;

        /// <summary>Metres from the floor to the middle of a floating ball.</summary>
        public static float BallHeight(float litres) => Clearance + BallRadius(litres);

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "the map editor's liquids view of the session")]
        private static int ResetStatics()
        {
            int found = Current != null ? 1 : 0;
            Current = null;
            return found;
        }
    }
}
