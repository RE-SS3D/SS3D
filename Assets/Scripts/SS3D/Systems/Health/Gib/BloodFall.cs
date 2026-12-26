#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A burst body's blood, standing for a moment where the body did and in its shape, then coming down
    /// (<see cref="GibRemains"/>): the body's meshes are copied as it stood, once, and <c>SS3D/Station Blood Fall</c> lets
    /// them go in strands, tears them open and spreads them over the floor, where the pools the server pours
    /// (<see cref="GibPools"/>) take over. The GPU does the falling; a frame costs a draw a mesh for about a second.
    /// Purely a look, kept on each machine.
    /// </summary>
    internal static class BloodFall
    {
        // Bodies coming down at once. One more takes the oldest one's place, which is nearest the floor.
        private const int MostFalling = 6;

        // How far down a body falls where there is no floor, before it has torn away to nothing.
        private const float NoFloor = 8f;

        private static readonly int MiddleId = Shader.PropertyToID("_FallMiddle");
        private static readonly int FallId = Shader.PropertyToID("_Fall");
        private static readonly int ShareId = Shader.PropertyToID("_FallShare");

        private static readonly List<Body> Bodies = new();

        private sealed class Body
        {
            /// <summary>Kept and baked into again, so a later body allocates nothing.</summary>
            public readonly List<Mesh> Skins = new();
            public readonly List<Matrix4x4> Places = new();

            public MaterialPropertyBlock Block;
            public Bounds Bounds;
            public Vector4 Middle;
            public float Share;
            public float Seed;
            public float Started;
            public float Lasts;
            public bool IsFalling;
        }

        /// <summary>How many bodies' blood is coming down.</summary>
        public static int Falling
        {
            get
            {
                int falling = 0;
                foreach (Body body in Bodies)
                {
                    falling += body.IsFalling ? 1 : 0;
                }

                return falling;
            }
        }

        /// <summary>
        /// Stands the blood of <paramref name="from"/> up in its shape and lets it fall. Call it before the body is hidden:
        /// it copies what is drawn of it. A body that bled out (<paramref name="share"/> near 0) has little left to show.
        /// </summary>
        public static void Add(GibVfxCatalog catalog, GameObject from, Bounds whole, float share, float seed)
        {
            if (catalog.BloodFall == null || share <= 0.05f || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            Body body = Take();
            body.Places.Clear();
            foreach (SkinnedMeshRenderer skin in from.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || RendererHiding.IsHidden(skin, RendererHiding.Gone) || skin.sharedMesh == null
                    || skin.GetComponentInParent<Item>() != null)
                {
                    continue;
                }

                // Hair and beards hang off the head with no bones of their own: the blood keeps the body's shape.
                if (skin.sharedMesh.bindposeCount == 0)
                {
                    continue;
                }

                int place = body.Places.Count;
                if (body.Skins.Count <= place)
                {
                    body.Skins.Add(new Mesh { name = "Blood Fall", hideFlags = HideFlags.HideAndDontSave });
                }

                skin.BakeMesh(body.Skins[place], true);
                body.Places.Add(skin.localToWorldMatrix);
            }

            float floor = FloorLiquidGround.TryFloorUnder(whole.center, out float found) ? found : whole.min.y - NoFloor;
            float drop = Mathf.Max(whole.max.y - floor, 0f);
            float gravity = Mathf.Max(-Physics.gravity.y, 0.1f);

            body.IsFalling = body.Places.Count > 0;
            body.Started = Time.time;
            body.Lasts = catalog.FallHold + Mathf.Sqrt(2f * Mathf.Min(drop, NoFloor) / gravity) + catalog.FallRunOut;
            body.Middle = new Vector4(whole.center.x, whole.center.y, whole.center.z, floor);
            body.Share = Mathf.Clamp01(share);
            body.Seed = seed;
            body.Block ??= new MaterialPropertyBlock();

            Bounds reach = whole;
            reach.Encapsulate(new Vector3(whole.center.x, floor, whole.center.z));
            reach.Expand(3f);
            body.Bounds = reach;
        }

        /// <summary>Once a frame: draws the ones coming down.</summary>
        public static void Tick()
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            if (Bodies.Count == 0 || catalog == null || catalog.BloodFall == null)
            {
                return;
            }

            foreach (Body body in Bodies)
            {
                float seconds = Time.time - body.Started;
                if (!body.IsFalling || seconds > body.Lasts)
                {
                    body.IsFalling = false;
                    continue;
                }

                body.Block.SetVector(MiddleId, body.Middle);
                body.Block.SetVector(FallId, new Vector4(seconds, catalog.FallHold, catalog.FallRunOut, body.Seed));
                body.Block.SetFloat(ShareId, body.Share);
                RenderParams render = new(catalog.BloodFall)
                {
                    matProps = body.Block,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = 0,
                    worldBounds = body.Bounds,
                };

                for (int i = 0; i < body.Places.Count; i++)
                {
                    Mesh skin = body.Skins[i];
                    for (int part = 0; part < skin.subMeshCount; part++)
                    {
                        Graphics.RenderMesh(render, skin, part, body.Places[i]);
                    }
                }
            }
        }

        /// <summary>Takes what is still coming down away (a round's end).</summary>
        public static void Clear()
        {
            foreach (Body body in Bodies)
            {
                body.IsFalling = false;
            }
        }

        // One that is done, a new one, or the oldest.
        private static Body Take()
        {
            Body oldest = null;
            foreach (Body body in Bodies)
            {
                if (!body.IsFalling)
                {
                    return body;
                }

                if (oldest == null || body.Started < oldest.Started)
                {
                    oldest = body;
                }
            }

            if (Bodies.Count < MostFalling)
            {
                oldest = new Body();
                Bodies.Add(oldest);
            }

            return oldest;
        }

        /// <summary>Play keeps nothing from the last session (meshes made in play are gone).</summary>
        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Bodies.Count;
            Bodies.Clear();
            return found;
        }
    }
}
