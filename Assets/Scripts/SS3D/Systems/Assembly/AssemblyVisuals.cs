using System;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Visuals seam for in-between assembly stages (decision 27). Maps a frame node (single name or
    /// <c>|</c>-separated list such as <c>FrameWired|FrameBoarded</c>) or installed part asset name to one or
    /// more child GameObjects and toggles them whenever <see cref="FrameAssembly.StateChanged"/> fires.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AssemblyVisuals : MonoBehaviour
    {
        public enum VisualMatchKind : byte
        {
            Node = 0,
            InstalledPart = 1,
        }

        [Serializable]
        public struct Entry
        {
            public VisualMatchKind Kind;

            [Tooltip("Node name (single or '|'-separated list, e.g. FrameWired|FrameBoarded) or part catalog name (e.g. Capacitor).")]
            public string Key;

            [Tooltip("Minimum installed part count when Kind is InstalledPart (ignored for Node).")]
            public int MinCount;

            public GameObject Target;
        }

        [SerializeField] private FrameAssembly _frame;
        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        private void OnEnable()
        {
            if (_frame == null)
            {
                _frame = GetComponent<FrameAssembly>();
            }

            if (_frame != null)
            {
                _frame.StateChanged += Refresh;
                Refresh();
            }
        }

        private void OnDisable()
        {
            if (_frame != null)
            {
                _frame.StateChanged -= Refresh;
            }
        }

        public void Refresh()
        {
            if (_frame == null || _entries == null || _entries.Length == 0)
            {
                return;
            }

            for (int i = 0; i < _entries.Length; i++)
            {
                Entry entry = _entries[i];
                if (entry.Target == null)
                {
                    continue;
                }

                bool active = entry.Kind switch
                {
                    VisualMatchKind.Node => MatchesNode(_frame.Node, entry.Key),
                    VisualMatchKind.InstalledPart => AssemblyRecipes.GetInstalledPartCount(_frame, entry.Key) >= Math.Max(1, entry.MinCount),
                    _ => false,
                };

                if (entry.Target.activeSelf != active)
                {
                    entry.Target.SetActive(active);
                }
            }
        }

        private static bool MatchesNode(string current, string key)
        {
            if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(key))
            {
                return false;
            }

            int start = 0;
            while (start <= key.Length)
            {
                int bar = key.IndexOf('|', start);
                int length = bar < 0 ? key.Length - start : bar - start;
                if (length == current.Length && string.CompareOrdinal(key, start, current, 0, length) == 0)
                {
                    return true;
                }

                if (bar < 0)
                {
                    break;
                }

                start = bar + 1;
            }

            return false;
        }
    }
}
