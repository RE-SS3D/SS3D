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
    /// Client: what the Templates tool works on. The saved templates as the server last listed them, which of them the dock
    /// shows, the one held for placing, and the box being saved (<see cref="Draft"/>). The dock and the save form change it;
    /// <see cref="MapEditorTemplateTool"/> carries it out on the map.
    /// </summary>
    public sealed class MapEditorTileGroups : IDisposable
    {
        private ClientManager _client;
        private bool _clearUnderEmpty = true;
        private int _previewId;

        /// <summary>The list, what is shown, the held template, the draft or the choice about empty cells changed.</summary>
        public event Action Changed;

        /// <summary>The builder let go of everything, or left the tool.</summary>
        public event Action Dropped;

        public IReadOnlyList<TileGroupSummary> Groups { get; private set; } = Array.Empty<TileGroupSummary>();

        /// <summary>The server may change official templates.</summary>
        public bool CanEditOfficial { get; private set; }

        /// <summary>The open list: rooms or shuttles.</summary>
        public TileGroupUse Use { get; private set; }

        /// <summary>The open list's kind; null for all of them.</summary>
        public string Kind { get; private set; }

        public string Search { get; private set; } = string.Empty;

        /// <summary>The template last saved, whose page the dock opens.</summary>
        public string ShowName { get; private set; }

        /// <summary>The template under the cursor, to be placed with a click; null when none.</summary>
        public TileGroupSummary? Held { get; private set; }

        /// <summary>The clockwise quarter turns the held template is placed with.</summary>
        public int Quarters { get; private set; }

        /// <summary>The box being saved; null while the form is closed.</summary>
        public TemplateDraft Draft { get; private set; }

        /// <summary>The template the next box is saved over; null for a new one.</summary>
        public TileGroupSummary? Over { get; private set; }

        /// <summary>Whether the empty cells of a placed template, or of a moved selection, delete what is on the tiles they land on.</summary>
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

        /// <summary>What the dock lists: the open list, or with a search every template it fits.</summary>
        public IReadOnlyList<TileGroupSummary> Shown()
        {
            string search = Search.Trim();
            return Groups.Where(group => search.Length == 0
                ? group.Use == Use && (Kind == null || group.Kind == Kind)
                : Fits(group.Name, search) || Fits(group.Kind, search) || Fits(group.Use.ToString(), search)).ToArray();
        }

        public bool Contains(string name) => Find(name) != null;

        public TileGroupSummary? Find(string name)
        {
            foreach (TileGroupSummary group in Groups)
            {
                if (string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase))
                    return group;
            }

            return null;
        }

        /// <summary>An official template on a server that can't change them: it can only be placed.</summary>
        public bool IsLocked(TileGroupSummary group) => group.Official && !CanEditOfficial;

        /// <summary>Opens a list, which ends a search.</summary>
        public void Browse(TileGroupUse use, string kind)
        {
            Use = use;
            Kind = kind;
            Search = string.Empty;
            Changed?.Invoke();
        }

        public void SetSearch(string search)
        {
            Search = search ?? string.Empty;
            Changed?.Invoke();
        }

        public void Hold(TileGroupSummary group)
        {
            Held = group;
            Quarters = 0;
            Draft = null;
            Over = null;
            Changed?.Invoke();
        }

        /// <summary>Lets go of the held template, the box and the one to save over.</summary>
        public void Drop()
        {
            Held = null;
            Draft = null;
            Over = null;
            Dropped?.Invoke();
            Changed?.Invoke();
        }

        /// <summary>Turns the held template; negative is counter-clockwise.</summary>
        public void Turn(int quarters) => Quarters = (Quarters + quarters) & 3;

        /// <summary>The next box dragged takes the place of <paramref name="group"/>.</summary>
        public void SaveOver(TileGroupSummary group)
        {
            Held = null;
            Draft = null;
            Over = group;
            Changed?.Invoke();
        }

        /// <summary>Opens the save form on these cells, or gives an open one another box; the rest of the form stays.</summary>
        public void DraftFrom(IReadOnlyCollection<Vector2Int> cells)
        {
            if (cells.Count == 0 || cells.Count > MapEditorPlacementRules.MaxDragCells)
                return;

            Held = null;
            Draft ??= new TemplateDraft(Use, Kind ?? TemplateKind.Of(Use).Last().Id, Over);
            Draft.SetCells(cells);
            AskPreview();
        }

        public void SetDraftUse(TileGroupUse use)
        {
            if (Draft == null || Draft.Use == use)
                return;

            Draft.SetUse(use);
            AskPreview();
        }

        public void SetDraftKind(TemplateKind kind)
        {
            Draft?.SetKind(kind);
            Changed?.Invoke();
        }

        public bool PickDoor(Vector2Int cell)
        {
            if (Draft == null || !Draft.PickDoor(cell))
                return false;

            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// The editor changes tool: Templates starts on the box the select tool held, and leaving it lets go of everything.
        /// </summary>
        public void SwitchTool(MapEditorTool tool, IReadOnlyCollection<Vector2Int> selected)
        {
            if (tool != MapEditorTool.Templates)
                Drop();
            else if (selected is { Count: > 1 })
                DraftFrom(selected);
        }

        public void RequestList() => Send(new TileGroupListRequest());

        public void SaveDraft()
        {
            if (Draft is not { IsReady: true } draft)
                return;

            Send(new TileGroupSaveRequest
            {
                Name = draft.Name,
                Cells = draft.Cells,
                Use = draft.Use,
                Kind = draft.Kind.Id,
                Dock = draft.Dock ?? default,
                Over = draft.Over ?? string.Empty,
            });
        }

        public void Edit(string name, TileGroupEdit edit, string newName = "") =>
            Send(new TileGroupEditRequest { Name = name, Edit = edit, NewName = newName });

        public void Dispose()
        {
            if (_client != null)
            {
                _client.UnregisterBroadcast<TileGroupListReply>(HandleList);
                _client.UnregisterBroadcast<TileGroupPreviewReply>(HandlePreview);
            }

            _client = null;
        }

        internal void HandleList(TileGroupListReply reply, Channel channel)
        {
            Toast(reply.Notice);
            if (reply.Groups == null)
                return;

            Groups = reply.Groups;
            CanEditOfficial = reply.CanEditOfficial;
            if (Held is { } held)
            {
                // Saved again or deleted while held: hold what it is now, or nothing.
                int index = Array.FindIndex(reply.Groups, group => group.Name == held.Name);
                Held = index >= 0 ? reply.Groups[index] : null;
            }

            if (Over is { } over && Draft == null && !Contains(over.Name))
                Over = null;

            if (!string.IsNullOrEmpty(reply.Saved) && Find(reply.Saved) is { } saved)
            {
                Draft = null;
                Over = null;
                Use = saved.Use;
                Kind = null;
                Search = string.Empty;
                ShowName = saved.Name;
            }

            // The last of a kind is gone: its tab goes with it.
            if (Kind != null && !Groups.Any(group => group.Use == Use && group.Kind == Kind))
                Kind = null;

            Changed?.Invoke();
            ShowName = null;
        }

        internal void HandlePreview(TileGroupPreviewReply reply, Channel channel)
        {
            if (Draft != null && Draft.Answer(reply))
                Changed?.Invoke();
        }

        private static bool Fits(string text, string search) =>
            text != null && text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;

        private void AskPreview()
        {
            Draft.Ask(++_previewId);
            Changed?.Invoke();
            Send(new TileGroupPreviewRequest { Cells = Draft.Cells, Use = Draft.Use, Id = _previewId });
        }

        private void Send<T>(T message) where T : struct, IBroadcast
        {
            if (NetworkManager.Instances.Count == 0 || InstanceFinder.ClientManager == null)
                return;

            if (_client != InstanceFinder.ClientManager)
            {
                Dispose();
                _client = InstanceFinder.ClientManager;
                _client.RegisterBroadcast<TileGroupListReply>(HandleList);
                _client.RegisterBroadcast<TileGroupPreviewReply>(HandlePreview);
            }

            _client.Broadcast(message);
        }

        private static void Toast(string message)
        {
            if (!string.IsNullOrEmpty(message) && SubSystems.TryGet(out MapEditorSubSystem editor))
                editor.ShowLocalToast(message);
        }
    }
}
