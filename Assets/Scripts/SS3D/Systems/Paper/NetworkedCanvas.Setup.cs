#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Data.Persistence;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// A written page saved with the map (a mapper's door note, a pre-filled form): every side's edits and the flags
    /// its stamps set. A blank page saves nothing. Who wrote or stamped it isn't saved; the page's edit log starts
    /// again with a line saying it came from the map.
    /// </summary>
    public sealed partial class NetworkedCanvas : IPersistentSetup
    {
        [Serializable]
        private sealed class CanvasSetup
        {
            public string[] sides;
            public string[] flags;
        }

        public string SetupKey => "canvas";

        public string CaptureSetup()
        {
            bool blank = _flags.Count == 0;
            for (int side = 0; side < _sides.Count && blank; side++)
            {
                blank = IsBlank(side);
            }

            if (blank)
            {
                return null;
            }

            CanvasSetup setup = new() { sides = new string[_sides.Count], flags = new string[_flags.Count] };
            for (int side = 0; side < _sides.Count; side++)
            {
                setup.sides[side] = Convert.ToBase64String(_sides[side] ?? CanvasSerializer.Empty());
            }

            int flag = 0;
            foreach (string name in _flags)
            {
                setup.flags[flag++] = name;
            }

            return JsonUtility.ToJson(setup);
        }

        [Server]
        public void RestoreSetup(string json)
        {
            CanvasSetup setup = string.IsNullOrEmpty(json) ? new CanvasSetup() : JsonUtility.FromJson<CanvasSetup>(json);
            if (setup == null)
            {
                throw new ArgumentException("Not a saved page", nameof(json));
            }

            // Read every side before changing any: a save that doesn't read leaves the page as it was.
            byte[][] sides = new byte[_sideCount][];
            List<CanvasOp> ops = new();
            for (int side = 0; side < _sideCount; side++)
            {
                string saved = setup.sides != null && side < setup.sides.Length ? setup.sides[side] : null;
                byte[] data = string.IsNullOrEmpty(saved) ? CanvasSerializer.Empty() : Convert.FromBase64String(saved);
                if (data.Length > CanvasLimits.MaxSideBytes || !CanvasSerializer.TryUnpack(data, ops))
                {
                    throw new ArgumentException($"The saved page's {CanvasEditLog.SideName(side)} doesn't read", nameof(json));
                }

                sides[side] = data;
            }

            while (_sides.Count < _sideCount)
            {
                _sides.Add(CanvasSerializer.Empty());
            }

            for (int side = 0; side < _sideCount; side++)
            {
                _sides[side] = sides[side];
                _decoded.Remove(side);
                SideChanged?.Invoke(side);
            }

            _flags.Clear();
            _stampers.Clear();
            if (setup.flags != null)
            {
                foreach (string name in setup.flags)
                {
                    if (!string.IsNullOrEmpty(name))
                    {
                        _flags.Add(name);
                    }
                }
            }

            _log.Clear();
            if (!string.IsNullOrEmpty(json))
            {
                _log.Add((Entity)null, "loaded from the map");
            }
        }
    }
}
