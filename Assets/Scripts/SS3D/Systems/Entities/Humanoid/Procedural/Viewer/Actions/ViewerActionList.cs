using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The actions the Actions mode lists and which is picked: the fixed ones, then an entry per clip an item's drink or opening
    /// plays, which are made again as items get clips of their own. Each keeps its target's distance: a point is at someone across
    /// the room, a punch at someone near.
    /// </summary>
    internal sealed class ViewerActionList
    {
        private readonly List<ViewerBasicAction> _all = ViewerBasicAction.All();
        private readonly List<float> _distances = new();
        private readonly ViewerItemClips _itemClips = new();
        private readonly int _fixed;

        private int _index;

        internal ViewerActionList()
        {
            _fixed = _all.Count;
            foreach (ViewerBasicAction action in _all)
            {
                _distances.Add(action.Distance);
            }
        }

        internal IReadOnlyList<ViewerBasicAction> All => _all;

        /// <summary>Goes up each time the list's entries are made again.</summary>
        internal int Version { get; private set; }

        internal int Index
        {
            get => _index;
            set => _index = Mathf.Clamp(value, 0, _all.Count - 1);
        }

        internal ViewerBasicAction Selected => _all[_index];

        /// <summary>How far away the picked action's target stands, metres.</summary>
        internal float Distance
        {
            get => _distances[_index];
            set => _distances[_index] = Mathf.Clamp(value, 0.3f, 4f);
        }

        internal int IndexOf(ViewerBasicActionKind kind, GameObject item) =>
            _all.FindIndex(action => action.Kind == kind && action.Items.Contains(item));

        /// <summary>
        /// The items' entries follow which have a clip of their own, the selection staying on its clip, else going to that of
        /// <paramref name="item"/>. True when it had to move.
        /// </summary>
        internal bool Refresh(ViewerItemCatalog catalog, HumanoidActionLibrary library, GameObject item)
        {
            if (library == null || !_itemClips.Changed(catalog, library))
            {
                return false;
            }

            ViewerBasicAction was = Selected;
            _all.RemoveRange(_fixed, _all.Count - _fixed);
            _distances.RemoveRange(_fixed, _distances.Count - _fixed);
            foreach (ViewerBasicAction action in _itemClips.Entries())
            {
                _all.Add(action);
                _distances.Add(action.Distance);
            }

            Version++;
            if (!was.MadeFromHold)
            {
                return false;
            }

            int index = _all.FindIndex(action => action.ClipName == was.ClipName);
            Index = index >= 0 ? index : IndexOf(was.Kind, item);
            return index < 0;
        }
    }
}
