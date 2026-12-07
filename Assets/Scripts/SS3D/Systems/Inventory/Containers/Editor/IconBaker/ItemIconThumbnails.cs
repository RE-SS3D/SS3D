#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The Item Icon Baker's game icons: each item's <see cref="Item.GenerateIcon"/> at 128 px (rotation and framing from
    /// the prefab), rendered a few at a time within a frame budget so the grid fills in while the window stays
    /// responsive. Owns the textures; <see cref="Clear"/> destroys them.
    /// </summary>
    internal sealed class ItemIconThumbnails
    {
        private const float FrameBudgetMs = 24f;

        private readonly Dictionary<string, Texture2D> _textures = new();
        private readonly HashSet<string> _failed = new();
        private readonly List<string> _queue = new();
        private int _total;

        /// <summary>A path whose icon was rendered (or came out empty).</summary>
        public event Action<string> Rendered;

        public bool Working => _queue.Count > 0;

        public int Done => _total - _queue.Count;

        public int Total => _total;

        public Texture2D Get(string path) => _textures.TryGetValue(path, out Texture2D texture) ? texture : null;

        public bool HasFailed(string path) => _failed.Contains(path);

        /// <summary>Queues every path in <paramref name="order"/> that has no icon yet, in that order.</summary>
        public void QueueMissing(IEnumerable<string> order)
        {
            _queue.Clear();
            foreach (string path in order)
            {
                if (!_textures.ContainsKey(path) && !_failed.Contains(path) && !_queue.Contains(path))
                {
                    _queue.Add(path);
                }
            }

            _total = _queue.Count;
        }

        /// <summary>Drops the paths' icons and renders them next.</summary>
        public void Invalidate(IEnumerable<string> paths)
        {
            foreach (string path in paths)
            {
                Destroy(path);
                _failed.Remove(path);
                _queue.Remove(path);
                _queue.Insert(0, path);
            }

            _total = Mathf.Max(_total, _queue.Count);
        }

        /// <summary>Drops the icons of prefabs that are gone.</summary>
        public void Prune(ICollection<string> present)
        {
            List<string> gone = new();
            foreach (string path in _textures.Keys)
            {
                if (!present.Contains(path))
                {
                    gone.Add(path);
                }
            }

            foreach (string path in gone)
            {
                Destroy(path);
            }
        }

        public void Clear()
        {
            foreach (Texture2D texture in _textures.Values)
            {
                if (texture != null)
                {
                    Object.DestroyImmediate(texture);
                }
            }

            _textures.Clear();
            _failed.Clear();
            _queue.Clear();
            _total = 0;
        }

        /// <summary>Renders queued icons until the frame budget runs out.</summary>
        public void RenderSome()
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (_queue.Count > 0 && clock.Elapsed.TotalMilliseconds < FrameBudgetMs)
            {
                string path = _queue[0];
                _queue.RemoveAt(0);
                Destroy(path);
                Item prefab = AssetDatabase.LoadAssetAtPath<Item>(path);
                Texture2D texture = prefab != null ? ItemPoseRenderer.RenderIcon(prefab) : null;
                if (texture != null)
                {
                    texture.hideFlags = HideFlags.HideAndDontSave;
                    _textures[path] = texture;
                }
                else
                {
                    _failed.Add(path);
                }

                Rendered?.Invoke(path);
            }
        }

        private void Destroy(string path)
        {
            if (_textures.TryGetValue(path, out Texture2D texture))
            {
                if (texture != null)
                {
                    Object.DestroyImmediate(texture);
                }

                _textures.Remove(path);
            }
        }
    }
}
#endif
