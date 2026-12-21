#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: the side textures of every written page, capped at <see cref="CanvasLimits.MaxBakedTextures"/>.
    /// Asking for one past the cap frees the least recently seen that is off screen; its owner is told so it draws
    /// the page again the next time it's on screen. Pages still on screen are never freed: with more than the cap in
    /// view the pool grows instead (redrawing them every check made a bay full of slips flicker). Blank sides never
    /// take one.
    /// </summary>
    public static class CanvasTexturePool
    {
        /// <summary>Whoever holds pooled textures.</summary>
        public interface IOwner
        {
            /// <summary>The pool took this texture back.</summary>
            void OnTextureReclaimed(RenderTexture texture);
        }

        private sealed class Entry
        {
            public IOwner Owner;
            public RenderTexture Texture;
            public float LastSeen;
        }

        private static readonly List<Entry> Entries = new();

        public static int Count => Entries.Count;

        public static RenderTexture Rent(IOwner owner, int width, int height)
        {
            if (Entries.Count >= CanvasLimits.MaxBakedTextures)
            {
                Entry oldest = null;
                float onScreenSince = Time.unscaledTime - CanvasLimits.OnScreenSeconds;
                foreach (Entry entry in Entries)
                {
                    if (entry.LastSeen < onScreenSince && (oldest == null || entry.LastSeen < oldest.LastSeen))
                    {
                        oldest = entry;
                    }
                }

                if (oldest != null)
                {
                    Entries.Remove(oldest);
                    oldest.Owner?.OnTextureReclaimed(oldest.Texture);
                    Destroy(oldest.Texture);
                }
            }

            RenderTexture texture = new(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "CanvasSide",
                hideFlags = HideFlags.DontSave,
                useMipMap = true,
                autoGenerateMips = true,
            };
            texture.Create();
            Entries.Add(new Entry { Owner = owner, Texture = texture, LastSeen = Time.unscaledTime });
            return texture;
        }

        /// <summary>The texture is on screen: it's the last to be reclaimed.</summary>
        public static void Touch(RenderTexture texture)
        {
            foreach (Entry entry in Entries)
            {
                if (entry.Texture == texture)
                {
                    entry.LastSeen = Time.unscaledTime;
                    return;
                }
            }
        }

        public static void Return(RenderTexture texture)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].Texture == texture)
                {
                    Entries.RemoveAt(i);
                    Destroy(texture);
                    return;
                }
            }
        }

        private static void Destroy(RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            Object.Destroy(texture);
        }
    }
}
