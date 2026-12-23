using FishNet;
using FishNet.Broadcast;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Transporting;
using SS3D.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// Client: the saved tile groups as the editor knows them, the one held for placing, and the choice what empty cells
    /// do. The Tile Groups panel changes it and <see cref="MapEditorSelectTool"/> carries it out on the map.
    /// </summary>
    public sealed class MapEditorTileGroups : IDisposable
    {
        private ClientManager _client;
        private bool _clearUnderEmpty = true;

        /// <summary>The list, the held group or the choice changed.</summary>
        public event Action Changed;

        /// <summary>The select tool's cells changed.</summary>
        public event Action SelectionChanged;

        public IReadOnlyList<TileGroupSummary> Groups { get; private set; } = Array.Empty<TileGroupSummary>();

        /// <summary>The group under the cursor, to be placed with a click; null when none.</summary>
        public TileGroupSummary? Held { get; private set; }

        /// <summary>The clockwise quarter turns the held group is placed with.</summary>
        public int Quarters { get; private set; }

        /// <summary>The select tool's cells.</summary>
        public IReadOnlyCollection<Vector2Int> Selection { get; private set; } = Array.Empty<Vector2Int>();

        /// <summary>Whether the empty cells of a placed group, or of a moved selection, delete what is on the tiles they land on.</summary>
        public bool ClearUnderEmpty
        {
            get => _clearUnderEmpty;
            set
            {
                if (_clearUnderEmpty == value)
                    return;

                _clearUnderEmpty = value;
                Changed?.Invoke();
            }
        }

        public void SetSelection(IReadOnlyCollection<Vector2Int> cells)
        {
            Selection = cells;
            SelectionChanged?.Invoke();
        }

        public bool Contains(string name) =>
            Groups.Any(group => string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase));

        public void Hold(TileGroupSummary group)
        {
            Held = group;
            Quarters = 0;
            Changed?.Invoke();
        }

        public void Drop()
        {
            if (Held == null)
                return;

            Held = null;
            Changed?.Invoke();
        }

        /// <summary>Turns the held group; negative is counter-clockwise.</summary>
        public void Turn(int quarters) => Quarters = (Quarters + quarters) & 3;

        public void RequestList() => Send(new TileGroupListRequest());

        public void Save(string name)
        {
            if (Selection.Count > MapEditorPlacementRules.MaxDragCells)
                Toast("That selection is too big to save.");
            else
                Send(new TileGroupSaveRequest { Name = name, Cells = Selection.ToArray() });
        }

        public void Delete(string name) => Send(new TileGroupDeleteRequest { Name = name });

        public void Dispose()
        {
            if (_client != null)
                _client.UnregisterBroadcast<TileGroupListReply>(HandleReply);
            _client = null;
        }

        private void Send<T>(T message) where T : struct, IBroadcast
        {
            if (NetworkManager.Instances.Count == 0 || InstanceFinder.ClientManager == null)
                return;

            if (_client != InstanceFinder.ClientManager)
            {
                Dispose();
                _client = InstanceFinder.ClientManager;
                _client.RegisterBroadcast<TileGroupListReply>(HandleReply);
            }

            _client.Broadcast(message);
        }

        private void HandleReply(TileGroupListReply reply, Channel channel)
        {
            Toast(reply.Notice);
            if (reply.Groups == null)
                return;

            Groups = reply.Groups;
            if (Held is { } held)
            {
                // Saved again or deleted while held: hold what it is now, or nothing.
                int index = Array.FindIndex(reply.Groups, group => group.Name == held.Name);
                Held = index >= 0 ? reply.Groups[index] : null;
            }

            Changed?.Invoke();
        }

        private static void Toast(string message)
        {
            if (!string.IsNullOrEmpty(message) && SubSystems.TryGet(out MapEditorSubSystem editor))
                editor.ShowLocalToast(message);
        }
    }
}
