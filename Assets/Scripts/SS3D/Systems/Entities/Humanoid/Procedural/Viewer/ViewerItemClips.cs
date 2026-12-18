using System;
using System.Collections.Generic;
using System.Text;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The actions made from an item's hold, drinking it and opening a can, and the clip each item does them with: the one its
    /// kind shares (the soda cans', the mug's), or its own once it has been given one. The Actions list has one entry per clip in
    /// use.
    /// </summary>
    internal sealed class ViewerItemClips
    {
        /// <summary>The point on a can's lid its other hand opens it at, placed on the prefab.</summary>
        internal const string LidSocket = "socket_lid";

        private const string Soda = "SodaCan";
        private const string Mug = ItemActionClips.Mug;

        private static readonly ViewerBasicActionKind[] Kinds = { ViewerBasicActionKind.Drink, ViewerBasicActionKind.Open };

        private readonly List<GameObject> _items = new();
        private readonly List<ViewerBasicActionKind> _kinds = new();
        private readonly List<bool> _unique = new();
        private int _catalogTotal = -1;

        /// <summary>The viewer offers <paramref name="kind"/> for the item: a drink for soda cans and the mug, opening for what has a lid socket.</summary>
        internal static bool Can(ViewerBasicActionKind kind, GameObject prefab) => prefab != null && (kind == ViewerBasicActionKind.Open
            ? prefab.transform.Find(LidSocket) != null
            : prefab.name.StartsWith(Soda, StringComparison.Ordinal) || prefab.name.StartsWith(Mug, StringComparison.Ordinal));

        /// <summary>The clip the item uses unless it has its own, as the game picks it (<see cref="ItemActionClips"/>).</summary>
        internal static string SharedClip(ViewerBasicActionKind kind, GameObject prefab) => ItemActionClips.Shared(Interaction(kind), prefab.name);

        /// <summary>The name the item's own clip has in the action library.</summary>
        internal static string OwnClip(ViewerBasicActionKind kind, GameObject prefab) => ItemActionClips.Own(Interaction(kind), prefab.name);

        /// <summary>The item in a few words: "BEEPS SODA" for SodaCanBeepsSoda.</summary>
        internal static string ShortName(GameObject prefab)
        {
            string name = prefab.name;
            if (name.Length > Soda.Length && name.StartsWith(Soda, StringComparison.Ordinal))
            {
                name = name.Substring(Soda.Length);
            }

            StringBuilder words = new();
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                {
                    words.Append(' ');
                }

                words.Append(char.ToUpperInvariant(name[i]));
            }

            return words.ToString();
        }

        /// <summary>The clip <paramref name="action"/> starts as, made from the held item's hold; null without an item or a hand.</summary>
        internal static ActionClip Build(ProceduralRig rig, HumanoidAction take, ViewerActionItem item, ViewerBasicAction action) =>
            action.Kind == ViewerBasicActionKind.Open ? ViewerOpenClip.Build(rig, take, item, action.ClipName)
                : ViewerDrinkClip.Build(rig, take, item, action.ClipName);

        /// <summary>Reads which items have a clip of their own; true when the entries are no longer right. Cheap enough for every frame.</summary>
        internal bool Changed(ViewerHoldCatalog catalog, HumanoidActionLibrary library)
        {
            bool changed = false;
            if (catalog.Total != _catalogTotal)
            {
                _catalogTotal = catalog.Total;
                _items.Clear();
                _kinds.Clear();
                _unique.Clear();
                foreach (ViewerBasicActionKind kind in Kinds)
                {
                    foreach (ViewerHoldCatalog.Entry entry in catalog.All)
                    {
                        if (Can(kind, entry.Prefab))
                        {
                            _items.Add(entry.Prefab);
                            _kinds.Add(kind);
                            _unique.Add(false);
                        }
                    }
                }

                changed = true;
            }

            for (int i = 0; i < _items.Count; i++)
            {
                string own = OwnClip(_kinds[i], _items[i]);
                bool unique = own != SharedClip(_kinds[i], _items[i]) && library.TryGetClip(own, out _);
                changed |= unique != _unique[i];
                _unique[i] = unique;
            }

            return changed;
        }

        /// <summary>One entry for each clip in use, with the items that use it: for each action, the shared ones first.</summary>
        internal List<ViewerBasicAction> Entries()
        {
            List<ViewerBasicAction> entries = new();
            foreach (ViewerBasicActionKind kind in Kinds)
            {
                foreach (bool own in new[] { false, true })
                {
                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (_kinds[i] != kind || _unique[i] != own)
                        {
                            continue;
                        }

                        GameObject item = _items[i];
                        string clip = own ? OwnClip(kind, item) : SharedClip(kind, item);
                        ViewerBasicAction entry = entries.Find(action => action.ClipName == clip);
                        if (entry == null)
                        {
                            string detail = own ? ShortName(item) : item.name.StartsWith(Mug, StringComparison.Ordinal) ? "MUG" : "SODA CANS";
                            entry = ViewerBasicAction.OfItem(kind, clip, detail, own, !own && OwnClip(kind, item) != clip);
                            entries.Add(entry);
                        }

                        entry.Items.Add(item);
                    }
                }
            }

            return entries;
        }

        private static int Interaction(ViewerBasicActionKind kind) => kind == ViewerBasicActionKind.Open
            ? InteractionAnimation.OpenCan
            : InteractionAnimation.Drink;
    }
}
