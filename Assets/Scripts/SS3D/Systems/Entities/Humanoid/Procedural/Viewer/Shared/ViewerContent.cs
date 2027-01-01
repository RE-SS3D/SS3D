using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The game's item and seat prefabs, found in one pass over the project's content the first time a mode asks: loading every prefab
    /// takes a while, so no mode searches by itself.
    /// </summary>
    internal sealed class ViewerContent
    {
        internal const string Root = "Assets/Content";

        private readonly List<Asset> _items = new();
        private readonly List<Asset> _seats = new();
        private bool _searched;

        internal readonly struct Asset
        {
            internal Asset(string path, GameObject prefab)
            {
                Path = path;
                Prefab = prefab;
            }

            internal string Path { get; }

            internal GameObject Prefab { get; }
        }

        /// <summary>Every prefab with an <see cref="Item"/> on its root.</summary>
        internal IReadOnlyList<Asset> Items
        {
            get
            {
                Search();
                return _items;
            }
        }

        /// <summary>Every prefab with an <see cref="ISeat"/> that has a place to sit.</summary>
        internal IReadOnlyList<Asset> Seats
        {
            get
            {
                Search();
                return _seats;
            }
        }

        private void Search()
        {
            if (_searched)
            {
                return;
            }

            _searched = true;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    continue;
                }

                if (prefab.TryGetComponent(out Item _))
                {
                    _items.Add(new Asset(path, prefab));
                }

                ISeat seat = prefab.GetComponentInChildren<ISeat>(true);
                if (seat != null && seat.SitTransform != null)
                {
                    _seats.Add(new Asset(path, prefab));
                }
            }
        }
    }
}
