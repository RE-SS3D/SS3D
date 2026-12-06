using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// The game cursor: in a round the Windows arrow is replaced by a small dot the size of the zone reticle's centre
    /// dot, by an open or closed hand over something a click would grab or drag, by a pointing hand while the body
    /// points, or by a placing cross where the held item would go. Where the reticle is drawn over the world, the pointer is hidden instead, because the reticle's
    /// own centre dot is the cursor there. All of it is a
    /// real OS cursor (not a UI element), so it can never end up behind a panel, which would leave the player with no
    /// pointer. What to show is decided by <see cref="GameCursorRules"/>; this class only talks to Unity's cursor API,
    /// and only when the mode or the HUD scale changes.
    /// </summary>
    public sealed class GameCursor
    {
        private GameCursorMode _applied = GameCursorMode.System;
        private Texture2D _texture;
        private int _textureScaleKey;

        private bool _catalogLoaded;
        private Texture2D _handOpen;
        private Texture2D _handClosed;
        private Texture2D _handPoint;
        private Texture2D _handPointTilted;
        private Color32[] _handPointPixels;
        private int _appliedTilt;
        private Texture2D _place;
        private readonly List<Texture2D> _handCopies = new(2);

        /// <param name="pixelsPerPanelUnit">
        /// Screen pixels per HUD panel unit. Only read in <see cref="GameCursorMode.Dot"/>, where it sizes the dot.
        /// </param>
        /// <param name="pointTiltDegrees">
        /// Degrees clockwise the pointing hand is turned. Only read in <see cref="GameCursorMode.Point"/>, where the cursor
        /// is re-made whenever the tilt changes by a whole degree.
        /// </param>
        public void Apply(GameCursorMode mode, float pixelsPerPanelUnit = 1f, float pointTiltDegrees = 0f)
        {
            int scaleKey = GameCursorRules.ScaleKey(pixelsPerPanelUnit);
            int tilt = mode == GameCursorMode.Point ? Mathf.RoundToInt(pointTiltDegrees) : 0;
            if (_applied == mode && (mode != GameCursorMode.Dot || scaleKey == _textureScaleKey) && tilt == _appliedTilt)
            {
                return;
            }

            _applied = mode;
            _appliedTilt = tilt;
            switch (mode)
            {
                case GameCursorMode.Dot:
                    ShowDot(scaleKey);
                    break;
                case GameCursorMode.HandOpen:
                case GameCursorMode.HandClosed:
                case GameCursorMode.Point:
                case GameCursorMode.Place:
                    ShowCatalogCursor(mode, scaleKey);
                    break;
                case GameCursorMode.Hidden:
                    Cursor.visible = false;
                    break;
                default:
                    Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                    Cursor.visible = true;
                    DestroyTexture();
                    DestroyCatalogCopies();
                    break;
            }
        }

        /// <summary>Gives the Windows arrow back. Safe to call any number of times.</summary>
        public void Release()
        {
            Apply(GameCursorMode.System);
        }

        private void ShowDot(int scaleKey)
        {
            // The texture survives a Hidden spell, so moving on and off the world does not rebuild it.
            if (_texture == null || scaleKey != _textureScaleKey)
            {
                Texture2D previous = _texture;
                _texture = BuildDotTexture(scaleKey);
                _textureScaleKey = scaleKey;
                if (previous != null)
                {
                    Object.Destroy(previous);
                }
            }

            SetCursorCentred(_texture);
        }

        private void ShowCatalogCursor(GameCursorMode mode, int scaleKey)
        {
            EnsureCatalogLoaded();
            Texture2D texture = mode switch
            {
                GameCursorMode.HandOpen => _handOpen,
                GameCursorMode.HandClosed => _handClosed,
                GameCursorMode.Point => TiltedPoint(_appliedTilt),
                _ => _place,
            };
            if (texture == null)
            {
                // No catalog entry (an old catalog): the dot is still a fine pointer.
                ShowDot(scaleKey);
                return;
            }

            SetCursorCentred(texture);
        }

        /// <summary>
        /// The pointing hand turned <paramref name="tiltDegrees"/> clockwise. The OS cursor is made from a texture, so a turn
        /// is a rotated copy (32 px, about the hotspot, so the hand stays inside the canvas the OS stretches to); the one
        /// texture is rewritten for each new angle.
        /// </summary>
        private Texture2D TiltedPoint(int tiltDegrees)
        {
            if (_handPoint == null || tiltDegrees == 0)
            {
                return _handPoint;
            }

            int size = _handPoint.width;
            if (_handPointTilted == null)
            {
                _handPointPixels = _handPoint.GetPixels32();
                _handPointTilted = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "GameCursorPointTilted",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }

            _handPointTilted.SetPixels32(GameCursorRules.Rotate(_handPointPixels, size, tiltDegrees));
            _handPointTilted.Apply(false, false);
            return _handPointTilted;
        }

        private static void SetCursorCentred(Texture2D texture)
        {
            // The dot, the hands and the cross are all 32 px with their point in the middle, so the pointer stays where
            // the reticle's centre would be.
            Vector2 hotspot = new(texture.width * 0.5f, texture.height * 0.5f);
            Cursor.SetCursor(texture, hotspot, CursorMode.Auto);
            Cursor.visible = true;
        }

        private static Texture2D BuildDotTexture(int scaleKey)
        {
            float scale = GameCursorRules.ScaleFromKey(scaleKey);
            int size = GameCursorRules.TexturePx;

            // It stays readable: Cursor.SetCursor rejects a texture the CPU can't read.
            Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
            {
                name = "GameCursorDot",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixels32(GameCursorRules.BuildPixels(size, scale));
            texture.Apply(false, false);
            return texture;
        }

        /// <summary>
        /// The hands and the cross come from the committed HUD catalog (baked from the SVGs, imported readable). A
        /// texture that came in unreadable is copied through a render target, since the OS cursor needs CPU access.
        /// </summary>
        private void EnsureCatalogLoaded()
        {
            if (_catalogLoaded)
            {
                return;
            }

            _catalogLoaded = true;
            MainHudAssetCatalog catalog = Resources.Load<MainHudAssetCatalog>(MainHudAssetPaths.ResourcesCatalogName);
            if (catalog == null)
            {
                return;
            }

            _handOpen = Readable(catalog.CursorHandOpen);
            _handClosed = Readable(catalog.CursorHandClosed);
            _handPoint = Readable(catalog.CursorHandPoint);
            _place = Readable(catalog.CursorPlace);
        }

        private Texture2D Readable(Texture2D source)
        {
            if (source == null || source.isReadable)
            {
                return source;
            }

            RenderTexture target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            Texture2D copy = new(source.width, source.height, TextureFormat.RGBA32, false)
            {
                name = source.name + "_Readable",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            copy.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
            copy.Apply(false, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            _handCopies.Add(copy);
            return copy;
        }

        private void DestroyTexture()
        {
            // Unity's own null check: the texture is also gone after a play mode exit.
            if (_texture != null)
            {
                Object.Destroy(_texture);
            }

            _texture = null;
        }

        private void DestroyCatalogCopies()
        {
            for (int i = 0; i < _handCopies.Count; i++)
            {
                if (_handCopies[i] != null)
                {
                    Object.Destroy(_handCopies[i]);
                }
            }

            _handCopies.Clear();
            if (_handPointTilted != null)
            {
                Object.Destroy(_handPointTilted);
            }

            _handPointTilted = null;
            _handPointPixels = null;
            _catalogLoaded = false;
            _handOpen = null;
            _handClosed = null;
            _handPoint = null;
            _place = null;
        }
    }
}
