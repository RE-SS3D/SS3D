using System;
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
    /// The session owns it (<see cref="MapEditorGasSession.Clouds"/>), so what it knows goes with the session.
    /// </summary>
    public sealed class MapEditorGasCloudView : IDisposable
    {
        private readonly Dictionary<Vector2Int, MapEditorGasCloudSnapshot> _known = new();
        private readonly Dictionary<Vector2Int, MapEditorGasCloudObject> _shown = new();
        private readonly StringBuilder _words = new();
        private readonly Func<bool> _isShowingReleased;

        /// <param name="isShowingReleased">Whether this client has the editor open on the Gases tab.</param>
        public MapEditorGasCloudView(Func<bool> isShowingReleased) => _isShowingReleased = isShowingReleased;

        public int Count => _known.Count;

        /// <summary>
        /// Whether this client has the map editor open on the Gases tab, where clouds that were let go are drawn too. Every
        /// cloud asks each frame, so it reads the editor straight, with no look-up in the subsystem registry.
        /// </summary>
        public bool IsShowingReleased => _isShowingReleased?.Invoke() == true;

        /// <summary>The puffs every cloud and the placing ghost are drawn with.</summary>
        internal MapEditorGasCloudShape Shape { get; } = new();

        public void Receive(MapEditorGasCloudsMessage message, Channel channel) => Apply(message);

        /// <summary>
        /// Takes in what the server sent. A whole list (<see cref="MapEditorGasCloudsMessage.IsAll"/>) drops the clouds it leaves
        /// out; those it still has stay as they are drawn, so asking again shows nothing twice.
        /// </summary>
        public void Apply(MapEditorGasCloudsMessage message)
        {
            MapEditorGasCloudSnapshot[] clouds = message.Clouds ?? Array.Empty<MapEditorGasCloudSnapshot>();
            if (message.IsAll)
                ForgetAllBut(clouds);

            foreach (MapEditorGasCloudSnapshot cloud in clouds)
            {
                bool wasFloating = _known.TryGetValue(cloud.Tile, out MapEditorGasCloudSnapshot was) && !was.IsReleased;
                if (cloud.IsGone)
                    _known.Remove(cloud.Tile);
                else
                    _known[cloud.Tile] = cloud;

                Show(cloud.Tile, isLetGo: wasFloating && !cloud.IsGone && cloud.IsReleased);
            }
        }

        /// <summary>The gas there is most of in the cloud over a tile, by registry index, and its moles. False if there is none.</summary>
        public bool TryGetAt(Vector2Int tile, out ushort mainReagent, out float moles)
        {
            mainReagent = ReagentRegistry.None;
            moles = 0f;
            if (!_known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud))
                return false;

            mainReagent = Main(cloud);
            moles = cloud.Total;
            return true;
        }

        /// <summary>"Cloud: 50 mol Plasma, 10 mol Carbon Dioxide", and whether it was let go. Empty where there is none.</summary>
        public string Describe(Vector2Int tile)
        {
            if (!_known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud) || Registry() is not { } registry)
                return string.Empty;

            _words.Clear().Append("Cloud: ");
            for (int i = 0; i < cloud.Moles.Length; i++)
            {
                if (i > 0)
                    _words.Append(", ");

                string name = registry.Get(cloud.Reagents[i])?.DisplayName ?? "?";
                _words.Append(cloud.Moles[i].ToString("0.#", CultureInfo.InvariantCulture)).Append(" mol ").Append(name);
            }

            if (cloud.IsReleased)
                _words.Append(" · in the air");

            return _words.ToString();
        }

        /// <summary>The clouds go, and so does the puffs' material.</summary>
        public void Dispose()
        {
            foreach (MapEditorGasCloudObject cloud in _shown.Values)
            {
                if (cloud != null)
                    cloud.gameObject.Dispose(true);
            }

            _known.Clear();
            _shown.Clear();
            Shape.Dispose();
        }

        private void ForgetAllBut(MapEditorGasCloudSnapshot[] clouds)
        {
            HashSet<Vector2Int> gone = new(_known.Keys);
            foreach (MapEditorGasCloudSnapshot cloud in clouds)
                gone.Remove(cloud.Tile);

            foreach (Vector2Int tile in gone)
            {
                _known.Remove(tile);
                Show(tile, isLetGo: false);
            }
        }

        private void Show(Vector2Int tile, bool isLetGo)
        {
            if (!UnityEngine.Application.isPlaying)
                return;

            _shown.TryGetValue(tile, out MapEditorGasCloudObject shown);
            if (!_known.TryGetValue(tile, out MapEditorGasCloudSnapshot cloud))
            {
                _shown.Remove(tile);
                if (shown != null)
                    shown.Vanish();

                return;
            }

            if (shown == null)
            {
                shown = MapEditorGasCloudObject.Create(tile, this);
                _shown[tile] = shown;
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
    }
}
