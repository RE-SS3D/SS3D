#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet.Object;
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Finds the surface a bullet reached as it is drawn, once, when it lands. A collider need not match: an airlock's is 23 cm in
    /// front of its door, and a wall's box fills its whole tile. The meshes of the object hit are drawn into one pixel looked
    /// along the bullet's path (<c>Resources/Combat/BulletSurfaceProbe.shader</c>) and read back, so no mesh needs to be readable;
    /// the answer comes a few frames later.
    /// </summary>
    internal static class BulletHoleSurface
    {
        private const string ShaderPath = "Combat/BulletSurfaceProbe";

        /// <summary>The look starts this far back from the collider's hit, and goes this far.</summary>
        private const float Back = 0.2f;
        private const float Reach = 0.9f;

        private const float HalfPixel = 0.005f;
        private const int MaxRenderers = 64;

        private static readonly int FromId = Shader.PropertyToID("_ProbeFrom");
        private static readonly int WayId = Shader.PropertyToID("_ProbeWay");

        [RoundScoped]
        private static readonly List<MeshRenderer> Renderers = new();

        private static Material Probe;
        private static RenderTexture Target;

        /// <summary>
        /// Looks along <paramref name="way"/> (into the surface) at what the collider hit at <paramref name="point"/> draws, or
        /// <paramref name="on"/> when that is known (its colliders lag behind its drawing while it moves).
        /// <paramref name="done"/> gets whether something was found, where, and its normal.
        /// </summary>
        public static void Find(Vector3 point, Vector3 normal, Vector3 way, Transform on, Action<bool, Vector3, Vector3> done)
        {
            RaycastHit hit = default;
            if (!SystemInfo.supportsAsyncGPUReadback || !Load()
                || (on == null && !Physics.Raycast(point + (normal * 0.05f), -normal, out hit, 0.15f, ~0, QueryTriggerInteraction.Ignore)))
            {
                done(false, point, normal);
                return;
            }

            Transform drawn = on;
            if (drawn == null)
            {
                NetworkObject owner = hit.collider.GetComponentInParent<NetworkObject>();
                drawn = owner != null ? owner.transform : hit.collider.transform;
            }

            drawn.GetComponentsInChildren(false, Renderers);
            if (on == null && Renderers.Count > MaxRenderers)
            {
                hit.collider.transform.GetComponentsInChildren(false, Renderers);
            }

            Vector3 from = point - (way * Back);
            Matrix4x4 view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f))
                * Matrix4x4.TRS(from, Quaternion.LookRotation(way), Vector3.one).inverse;
            using CommandBuffer commands = new() { name = "BulletHoleSurface" };
            commands.SetRenderTarget(Target);
            commands.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, -1f));
            commands.SetViewProjectionMatrices(view, Matrix4x4.Ortho(-HalfPixel, HalfPixel, -HalfPixel, HalfPixel, 0f, Reach));
            commands.SetGlobalVector(FromId, from);
            commands.SetGlobalVector(WayId, way);
            foreach (MeshRenderer renderer in Renderers)
            {
                // An earlier hole's dent, standing on its decal, is not the surface.
                if (!renderer.enabled || renderer.forceRenderingOff || renderer.GetComponentInParent<DecalProjector>() != null || !renderer.TryGetComponent(out MeshFilter filter)
                    || filter.sharedMesh == null)
                {
                    continue;
                }

                for (int subMesh = 0; subMesh < filter.sharedMesh.subMeshCount; subMesh++)
                {
                    commands.DrawMesh(filter.sharedMesh, renderer.localToWorldMatrix, Probe, subMesh, 0);
                }
            }

            commands.RequestAsyncReadback(Target, request =>
            {
                Color seen = request.hasError ? new Color(0f, 0f, 0f, -1f) : request.GetData<Color>()[0];
                if (seen.a < 0f)
                {
                    done(false, point, normal);
                    return;
                }

                done(true, from + (way * seen.a), new Vector3(seen.r, seen.g, seen.b).normalized);
            });
            Graphics.ExecuteCommandBuffer(commands);
        }

        private static bool Load()
        {
            if (Probe == null)
            {
                Shader shader = Resources.Load<Shader>(ShaderPath);
                if (shader == null)
                {
                    return false;
                }

                Probe = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            if (Target == null)
            {
                Target = new RenderTexture(1, 1, 24, RenderTextureFormat.ARGBFloat) { hideFlags = HideFlags.HideAndDontSave };
            }

            return true;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Renderers.Clear();
            return 0;
        }
    }
}
