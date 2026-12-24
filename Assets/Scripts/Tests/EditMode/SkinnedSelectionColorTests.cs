using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.Rendering;

namespace EditorTests
{
    /// <summary>
    /// The pick colour is a shader global set before each draw. It used to live in a property block on every skinned mesh,
    /// which cost the SRP Batcher every draw of every person, and was lost behind a per-material block (power emission on
    /// the external airlock's Palette material), leaving only the door's frame pickable.
    /// </summary>
    public sealed class SkinnedSelectionColorTests
    {
        private static readonly int PickColorId = Shader.PropertyToID("_SelectionPickColor");

        [Test]
        public void SkinnedMesh_IsPickedWithoutAPropertyBlock()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(go.GetComponent<MeshFilter>());
                SkinnedMeshRenderer renderer = go.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                Selectable selectable = go.AddComponent<Selectable>();
                selectable.SelectionColor = new Color32(12, 34, 56, 255);

                List<SelectionPickContext.PickDraw> draws = new();
                selectable.CollectPickDraws(draws);

                Assert.That(draws, Has.Count.EqualTo(1));
                Assert.That(draws[0].SkinnedRenderer, Is.SameAs(renderer));
                Assert.That(draws[0].Color.ToString(), Is.EqualTo(selectable.SelectionColor.ToString()));
                Assert.That(renderer.HasPropertyBlock(), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PickColour_ComesBackExactly_WhateverBlockTheRendererHas()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Needs a graphics device.");
            }

            // Every value of a channel, spread over the three so each pixel is its own colour.
            const int size = 256;
            RenderTexture target = new(size, 1, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            Texture2D read = new(size, 1, target.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.None);
            Material material = new(Shader.Find("Custom/Selection"));
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            RenderTexture previous = RenderTexture.active;
            CommandBuffer commands = new();
            try
            {
                Renderer renderer = quad.GetComponent<Renderer>();
                MaterialPropertyBlock emission = new();
                emission.SetColor("_EmissionColor", Color.green);
                renderer.SetPropertyBlock(emission, 0);

                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(false, true, Color.black);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-0.5f, 0.5f, -0.5f, 0.5f, -1f, 1f));
                for (int i = 0; i < size; i++)
                {
                    commands.SetViewport(new Rect(i, 0, 1, 1));
                    commands.SetGlobalVector(PickColorId, SelectionPickRendererFeature.ShaderColor(ColorAt(i)));
                    commands.DrawRenderer(renderer, material, 0, i % 2);
                }

                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, size, 1), 0, 0, false);
                for (int i = 0; i < size; i++)
                {
                    Assert.That(((Color32)read.GetPixel(i, 0)).ToString(), Is.EqualTo(ColorAt(i).ToString()), "picks match by exact Color32");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                commands.Release();
                Object.DestroyImmediate(quad);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(read);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        private static Color32 ColorAt(int i) => new((byte)i, (byte)(255 - i), (byte)((i * 7) & 255), 255);
    }
}
