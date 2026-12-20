using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Coimbra;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// Client: the clouds of gas placed in the map editor, as the server sends them (<see cref="MapEditorGasCloudsMessage"/>),
    /// one object each. Everyone sees those that float; those let go are shown faint, and only to who has the Gases tab open.
    /// </summary>
    internal static class MapEditorGasCloudView
    {
        private static readonly Dictionary<Vector2Int, MapEditorGasCloudSnapshot> Known = new();
        private static readonly Dictionary<Vector2Int, MapEditorGasCloudObject> Shown = new();
        private static readonly StringBuilder Words = new();

        public static int Count => Known.Count;

        public static void Receive(MapEditorGasCloudsMessage message, Channel channel) => Apply(message);

        public static void Apply(MapEditorGasCloudsMessage message)
        {
            if (message.IsAll)
                Clear();

            foreach (MapEditorGasCloudSnapshot cloud in message.Clouds ?? System.Array.Empty<MapEditorGasCloudSnapshot>())
            {
                bool wasFloating = Known.TryGetValue(cloud.Tile, out MapEditorGasCloudSnapshot was) && !was.IsReleased;
                if (cloud.IsGone)
                    Known.Remove(cloud.Tile);
                else
                    Known[cloud.Tile] = cloud;

                Show(cloud.Tile, isLetGo: wasFloating && !cloud.IsGone && cloud.IsReleased);
            }
        }

        /// <summary>The gas there is most of in the cloud over a tile, by registry index, and its moles. False if there is none.</summary>
        public static bool TryGetAt(Vector2Int tile, out ushort mainReagent, out float moles)
        {
            mainReagent = ReagentRegistry.None;
            moles = 0f;
            if (!Known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud))
                return false;

            mainReagent = Main(cloud);
            moles = cloud.Total;
            return true;
        }

        /// <summary>"Cloud: 50 mol Plasma, 10 mol Carbon Dioxide", and whether it was let go. Empty where there is none.</summary>
        public static string Describe(Vector2Int tile)
        {
            if (!Known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud) || Registry() is not { } registry)
                return string.Empty;

            Words.Clear().Append("Cloud: ");
            for (int i = 0; i < cloud.Moles.Length; i++)
            {
                if (i > 0)
                    Words.Append(", ");

                string name = registry.Get(cloud.Reagents[i])?.DisplayName ?? "?";
                Words.Append(cloud.Moles[i].ToString("0.#", CultureInfo.InvariantCulture)).Append(" mol ").Append(name);
            }

            if (cloud.IsReleased)
                Words.Append(" · in the air");

            return Words.ToString();
        }

        public static void Clear()
        {
            foreach (MapEditorGasCloudObject cloud in Shown.Values)
            {
                if (cloud != null)
                    cloud.gameObject.Dispose(true);
            }

            ResetStatics();
        }

        private static void Show(Vector2Int tile, bool isLetGo)
        {
            if (!UnityEngine.Application.isPlaying)
                return;

            Shown.TryGetValue(tile, out MapEditorGasCloudObject shown);
            if (!Known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud))
            {
                Shown.Remove(tile);
                if (shown != null)
                    shown.Vanish();

                return;
            }

            if (shown == null)
            {
                // Outside the editor's session there is nothing to draw with: the next message draws it.
                if (MapEditorGases.Shape is not { } shape)
                    return;

                shown = MapEditorGasCloudObject.Create(tile, shape);
                Shown[tile] = shown;
            }

            Color color = Registry()?.Get(Main(cloud)) is { } gas ? gas.Color : Color.white;
            shown.Fill(color, cloud.Total, cloud.FloorY, cloud.IsReleased, isLetGo);
        }

        private static ushort Main(in MapEditorGasCloudSnapshot cloud)
        {
            int most = 0;
            for (int i = 1; i < cloud.Moles.Length; i++)
            {
                if (cloud.Moles[i] > cloud.Moles[most])
                    most = i;
            }

            return cloud.Reagents.Length > most ? cloud.Reagents[most] : ReagentRegistry.None;
        }

        private static ReagentRegistry Registry() => SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Known.Clear();
            Shown.Clear();
        }
    }
}
