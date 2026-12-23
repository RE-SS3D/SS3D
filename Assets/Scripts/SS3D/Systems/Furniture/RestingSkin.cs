using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Draws a skinned door part as a plain mesh while it stands still, which is nearly always. A skinned renderer costs the
    /// CPU every frame whether it moves or not, and a station has hundreds in its doors; plain ones are instanced. The plain
    /// mesh is a second renderer under the skinned one, and <see cref="RendererHiding"/> shows one of the two.
    /// <para>
    /// Make it in Awake, before anything lists the door's renderers to hide or tint them: they then treat both alike.
    /// </para>
    /// </summary>
    public sealed class RestingSkin
    {
        // One mesh for every door of a kind standing in the same pose.
        [SessionScoped]
        private static readonly Dictionary<(Mesh Mesh, int Pose), Mesh> Poses = new();

        private readonly SkinnedMeshRenderer _skin;
        private readonly MeshRenderer _still;
        private readonly MeshFilter _filter;

        private RestingSkin(SkinnedMeshRenderer skin)
        {
            _skin = skin;

            GameObject still = new(skin.name + " (still)") { layer = skin.gameObject.layer };
            still.transform.SetParent(skin.transform, false);
            _filter = still.AddComponent<MeshFilter>();
            _still = still.AddComponent<MeshRenderer>();
            _still.sharedMaterials = skin.sharedMaterials;
            _still.renderingLayerMask = skin.renderingLayerMask;
            _still.shadowCastingMode = skin.shadowCastingMode;
            _still.receiveShadows = skin.receiveShadows;
            _still.lightProbeUsage = skin.lightProbeUsage;
            _still.reflectionProbeUsage = skin.reflectionProbeUsage;
            Move();
        }

        /// <summary>The plain mesh is what draws.</summary>
        public bool IsResting { get; private set; }

        /// <summary>For <paramref name="skin"/>, moving until told otherwise; null without one, or where nothing is drawn.</summary>
        public static RestingSkin For(SkinnedMeshRenderer skin) =>
            skin == null || skin.sharedMesh == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ? null : new RestingSkin(skin);

        /// <summary>
        /// It stands still in <paramref name="pose"/>, a number of the caller's for each pose the part rests in. The first of
        /// a kind to rest in one is copied for all of them, bones and blend shapes, so call it only once it has really got there.
        /// </summary>
        public void Rest(int pose = 0)
        {
            if (_skin == null || _still == null)
                return;

            _filter.sharedMesh = PoseOf(pose);
            Show(true);
        }

        /// <summary>It is about to move: back to the skinned mesh.</summary>
        public void Move()
        {
            if (_skin != null && _still != null)
                Show(false);
        }

        private void Show(bool resting)
        {
            IsResting = resting;
            RendererHiding.Set(_skin, RendererHiding.Reason.OtherMesh, resting);
            RendererHiding.Set(_still, RendererHiding.Reason.OtherMesh, !resting);
        }

        private Mesh PoseOf(int pose)
        {
            (Mesh, int) key = (_skin.sharedMesh, pose);
            if (Poses.TryGetValue(key, out Mesh mesh) && mesh != null)
                return mesh;

            mesh = new Mesh { name = $"{_skin.sharedMesh.name} at rest {pose}", hideFlags = HideFlags.HideAndDontSave };
            _skin.BakeMesh(mesh, true);
            // Without bones the copy comes with empty bounds, and would be culled.
            mesh.RecalculateBounds();
            Poses[key] = mesh;
            return mesh;
        }

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "copies shared by every door of a kind, a few in all; no door owns one")]
        private static int DropPoses()
        {
            int found = Poses.Count;
            foreach (Mesh mesh in Poses.Values)
                Object.DestroyImmediate(mesh);

            Poses.Clear();
            return found;
        }
    }
}
