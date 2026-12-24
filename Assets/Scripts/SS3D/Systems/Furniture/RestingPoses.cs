using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The poses one <see cref="RestingSkin"/> rests in, on its plain mesh's object. Every door of a kind shares one copy of
    /// a pose; the last to go takes it along.
    /// </summary>
    [ExecuteAlways] // For OnDestroy in EditMode tests.
    [DisallowMultipleComponent]
    public sealed class RestingPoses : MonoBehaviour
    {
        [SessionScoped]
        private static readonly Dictionary<(Mesh Skin, int Pose), Shared> Copies = new();

        private readonly Dictionary<int, Shared> _held = new();

        /// <summary>The copy of <paramref name="pose"/>, made from how <paramref name="skin"/> stands now if it is the first.</summary>
        public Mesh Hold(SkinnedMeshRenderer skin, int pose)
        {
            if (_held.TryGetValue(pose, out Shared held))
                return held.Copy;

            (Mesh, int) key = (skin.sharedMesh, pose);
            if (!Copies.TryGetValue(key, out Shared shared))
            {
                shared = new Shared { Key = key, Copy = Bake(skin, pose) };
                Copies.Add(key, shared);
            }

            shared.Users++;
            _held.Add(pose, shared);
            return shared.Copy;
        }

        private static Mesh Bake(SkinnedMeshRenderer skin, int pose)
        {
            Mesh copy = new() { name = $"{skin.sharedMesh.name} at rest {pose}", hideFlags = HideFlags.HideAndDontSave };
            skin.BakeMesh(copy, true);
            // Without bones the copy comes with empty bounds, and would be culled.
            copy.RecalculateBounds();
            return copy;
        }

        private void OnDestroy()
        {
            foreach (Shared shared in _held.Values)
            {
                if (--shared.Users > 0)
                    continue;

                // A reset may have dropped it, and a later door made another.
                if (Copies.TryGetValue(shared.Key, out Shared current) && current == shared)
                    Copies.Remove(shared.Key);

                DestroyImmediate(shared.Copy);
            }

            _held.Clear();
        }

        /// <summary>The doors are the session's and let go as they are destroyed; one left is a leak, and frees its own copy.</summary>
        [SessionReset(StateScope.Session)]
        private static int DropCopies()
        {
            int found = Copies.Count;
            Copies.Clear();
            return found;
        }

        private sealed class Shared
        {
            public (Mesh, int) Key;
            public Mesh Copy;
            public int Users;
        }
    }
}
