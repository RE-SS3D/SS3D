using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>A gas the Gases tab offers: its reagent id, its name, and the colour its cloud is drawn in.</summary>
    public readonly struct MapEditorGas
    {
        public MapEditorGas(string id, string name, Color color)
        {
            Id = id;
            Name = name;
            Color = color;
        }

        public string Id { get; }
        public string Name { get; }
        public Color Color { get; }
    }

    /// <summary>Moles of one gas in a cloud, as the map file keeps them.</summary>
    [Serializable]
    public struct MapEditorGasPortion
    {
        public string GasId;
        public float Moles;

        /// <summary>How many of them have gone into the tile's air already, this round.</summary>
        [NonSerialized]
        public float Released;
    }

    /// <summary>A cloud of gas somebody placed: the floor under its middle and what is in it, as the map file keeps it.</summary>
    [Serializable]
    public struct MapEditorGasCloud
    {
        public Vector3 Position;
        public MapEditorGasPortion[] Gases;
    }

    /// <summary>The clouds in a station file.</summary>
    [Serializable]
    public sealed class SavedGasCloudChunkPayload
    {
        public MapEditorGasCloud[] clouds;
    }

    /// <summary>
    /// The map editor's clouds of gas (creative-mode.md §2, Substances › Gases): one a tile, floating over it while the map is
    /// edited, let into the tile's air once the round runs again. A cloud that was let go stays part of the map, and is saved
    /// with it, until it is erased. It is one of the simulations the editor's pause holds.
    /// </summary>
    public interface IMapEditorGases : ISystemsViewSimulation
    {
        /// <summary>What can be placed: atmos's gases, in slot order. Empty until the reagents are loaded.</summary>
        IReadOnlyList<MapEditorGas> Kinds { get; }

        /// <summary>Client: the cloud over the tile under <paramref name="point"/>: what there is most of in it, and its moles.</summary>
        bool TryGetCloud(Vector3 point, out string gasId, out float moles);

        /// <summary>Client: the cloud over the tile under <paramref name="point"/>, in words. Empty where there is none.</summary>
        string DescribeTile(Vector3 point);

        /// <summary>
        /// Server: adds gas to the cloud over the tile under <paramref name="point"/>, making it if there is none. Returns the
        /// moles that went in: 0 where there is no floor, the gas is unknown or the cloud is full.
        /// </summary>
        float ServerAddToCloud(Vector3 point, string gasId, float moles);

        /// <summary>Server: takes gas back out of the cloud there. What was let go stays in the air.</summary>
        void ServerTakeFromCloud(Vector3 point, string gasId, float moles);

        /// <summary>Server: takes the whole cloud over a point away. False if there is none.</summary>
        bool ServerRemoveCloud(Vector3 point, out MapEditorGasCloud cloud);

        /// <summary>Server: puts a cloud over a tile, in place of any other there.</summary>
        void ServerPutCloud(in MapEditorGasCloud cloud);

        /// <summary>Server: every cloud on the map, let go or not.</summary>
        IReadOnlyList<MapEditorGasCloud> ServerClouds();

        /// <summary>
        /// Server: the clouds of a map that was just loaded. They float if someone has the editor open; otherwise they are let
        /// go as soon as the station's air runs. Returns the ids of gases this build doesn't have, one for each place they were in.
        /// </summary>
        IReadOnlyList<string> ServerLoadClouds(IReadOnlyList<MapEditorGasCloud> clouds);

        /// <summary>Server: the map is cleared or replaced: its clouds go.</summary>
        void ServerMapCleared();

        /// <summary>Server: someone closed the editor. The clouds are let go, unless the round is still paused.</summary>
        void ServerEditorClosed();
    }

    /// <summary>
    /// The running station's <see cref="IMapEditorGases"/> and what it asks the editor, read from the session's
    /// <see cref="MapEditorGasSession"/>; and how big a cloud is drawn.
    /// </summary>
    public static class MapEditorGases
    {
        /// <summary>About a tile's worth of air: 2500 L at 101 kPa and 20 °C.</summary>
        public const float DefaultMoles = 100f;

        /// <summary>Metres from the floor to a cloud's middle: over a ball of liquid on the same tile, under a door's top.</summary>
        public const float CloudHeight = 1.15f;

        // Metres: a mole's cloud, and a full one's, which fills its tile.
        private const float LeastRadius = 0.18f;
        private const float WidestRadius = 0.5f;

        /// <summary>The clouds while the map editor exists (both sides); null otherwise.</summary>
        public static IMapEditorGases Current => Session?.Gases;

        /// <summary>Whether this client has the map editor open on the Gases tab, where clouds that were let go are drawn too.</summary>
        public static bool IsShowingReleased => Session?.IsShowingReleased == true;

        /// <summary>Server: whether anybody has the map editor open, so a loaded map's clouds float.</summary>
        public static bool IsAnyoneEditing => Session?.IsAnyoneEditing == true;

        /// <summary>The puffs clouds are drawn with while the map editor exists; null otherwise.</summary>
        internal static MapEditorGasCloudShape Shape => Session?.Shape;

        private static MapEditorGasSession Session => SubSystems.GetOrNull<MapEditorGasSession>();

        /// <summary>Metres: the radius a cloud of <paramref name="moles"/> is drawn at, growing with their cube root.</summary>
        public static float CloudRadius(float moles)
        {
            float share = Mathf.Clamp01(Mathf.Max(moles, 0f) / MapEditorSubstances.MostAmount);
            return Mathf.Lerp(LeastRadius, WidestRadius, Mathf.Pow(share, 1f / 3f));
        }
    }
}
