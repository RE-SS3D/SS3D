using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// The tile views' picture over the ground around the player, which the mask pass reads (systems/fov.md Rooms). Each
    /// frame the GPU rounds the outline of what is lit and moves last frame's picture toward it, so a change fades
    /// quickly where it is, with no edge travelling across the floor.
    /// </summary>
    internal sealed class VisionHistory : IDisposable
    {
        /// <summary>The same as <c>VisionHistory.shader</c>'s.</summary>
        private const int TexelsPerTile = 8;

        private static readonly int HistoryId = Shader.PropertyToID("_VisionHistory");
        private static readonly int PreviousId = Shader.PropertyToID("_VisionPrevious");
        private static readonly int PreviousOriginId = Shader.PropertyToID("_VisionPreviousOrigin");
        private static readonly int FadeStepId = Shader.PropertyToID("_VisionFadeStep");

        private Material _material;
        private CommandBuffer _commands;
        private RenderTexture _shown;
        private RenderTexture _previous;
        private Vector2 _origin;
        private bool _holdsPicture;

        /// <summary>The next picture is drawn whole, with no fade from whatever was last shown.</summary>
        public void Forget() => _holdsPicture = false;

        /// <summary>
        /// Draws this frame's picture of the <paramref name="size"/> tile square whose entry 0 is the world tile
        /// <paramref name="origin"/>, and publishes it. The seconds are what a change takes from black to lit and back.
        /// The globals it is drawn from must be set.
        /// </summary>
        public void Draw(int size, Vector2Int origin, float showSeconds, float hideSeconds)
        {
            if (!EnsureTargets(size))
                return;

            (_shown, _previous) = (_previous, _shown);
            Vector2 corner = new(origin.x - 0.5f, origin.y - 0.5f);
            // A jump across the station, as on a respawn, isn't something to fade over.
            bool fade = _holdsPicture && (corner - _origin).sqrMagnitude < 16f;
            float Step(float seconds) => fade && seconds > 0f ? Time.unscaledDeltaTime / seconds : 1f;

            _material.SetVector(FadeStepId, new Vector4(Step(showSeconds), Step(hideSeconds)));
            _material.SetVector(PreviousOriginId, _origin);

            _commands.Clear();
            _commands.SetGlobalTexture(PreviousId, _previous);
            _commands.SetRenderTarget(_shown);
            _commands.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(_commands);

            Shader.SetGlobalTexture(HistoryId, _shown);
            _origin = corner;
            _holdsPicture = true;
        }

        public void Dispose()
        {
            ReleaseTargets();
            _commands?.Release();
            _commands = null;
            if (_material != null)
                Object.Destroy(_material);

            _material = null;
        }

        private bool EnsureTargets(int size)
        {
            if (_material == null)
            {
                Shader shader = Shader.Find("Vision/VisionHistory");
                if (shader == null)
                    return false;

                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _commands = new CommandBuffer { name = "VisionHistory" };
            }

            int width = size * TexelsPerTile;
            // A lost graphics device empties the textures: start over.
            if (_shown != null && _shown.width == width && _shown.IsCreated() && _previous.IsCreated())
                return true;

            ReleaseTargets();
            _shown = Create(width, "VisionHistoryA");
            _previous = Create(width, "VisionHistoryB");
            return true;
        }

        private void ReleaseTargets()
        {
            Release(ref _shown);
            Release(ref _previous);
            _holdsPicture = false;
        }

        private static RenderTexture Create(int width, string name)
        {
            RenderTexture texture = new(width, width, 0, GraphicsFormat.R8G8_UNorm)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.Create();
            return texture;
        }

        private static void Release(ref RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }

            texture = null;
        }
    }
}
