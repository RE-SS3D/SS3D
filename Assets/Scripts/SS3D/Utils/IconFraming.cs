using UnityEngine;

namespace SS3D.Utils
{
    /// <summary>
    /// How an icon is framed: a zoom about its centre, an offset in icon widths, and a lens (0 orthographic, else a
    /// perspective field of view in degrees). The default is the plain fit: 100 %, centred on the bounds, orthographic.
    /// </summary>
    public readonly struct IconFrame
    {
        public readonly float Zoom;
        public readonly Vector2 Offset;
        public readonly float FieldOfView;

        public IconFrame(float zoom, Vector2 offset, float fieldOfView)
        {
            Zoom = Mathf.Clamp(zoom, IconFraming.MinZoom, IconFraming.MaxZoom);
            Offset = new Vector2(
                Mathf.Clamp(offset.x, -IconFraming.MaxOffset, IconFraming.MaxOffset),
                Mathf.Clamp(offset.y, -IconFraming.MaxOffset, IconFraming.MaxOffset));
            FieldOfView = fieldOfView <= 0f ? 0f : Mathf.Clamp(fieldOfView, 5f, 90f);
        }

        public static IconFrame Default => new(1f, Vector2.zero, 0f);

        public bool Orthographic => FieldOfView <= 0f;

        /// <summary>Zoom and offset leave the render as it is (the lens may still differ).</summary>
        public bool Uncropped => Mathf.Abs(Zoom - 1f) < 0.001f && Offset.sqrMagnitude < 0.000001f;

        public bool IsDefault => Uncropped && Orthographic;

        public IconFrame WithZoom(float zoom) => new(zoom, Offset, FieldOfView);

        public IconFrame WithOffset(Vector2 offset) => new(Zoom, offset, FieldOfView);

        public IconFrame WithFieldOfView(float fieldOfView) => new(Zoom, Offset, fieldOfView);
    }

    /// <summary>
    /// How an object's generated icon is framed (<see cref="IconFrame"/>): zoom, offset and lens.
    /// <see cref="IconPreviewGenerator"/> applies it to every icon it renders (inventory HUD icons, map editor palette
    /// icons). Added by the Item Icon Baker only to prefabs whose icon needs it; without it, or at its defaults, the icon
    /// fits the object's bounds orthographically as before.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IconFraming : MonoBehaviour
    {
        public const float MinZoom = 0.25f;
        public const float MaxZoom = 16f;

        /// <summary>Offsets reach past the icon's edge: at high zoom a small part far from the bounds' centre needs them.</summary>
        public const float MaxOffset = 10f;

        [Tooltip("Above 1 the object fills more of its icon (2 = twice as large); below 1 it shrinks.")]
        [SerializeField] private float _zoom = 1f;

        [Tooltip("Moves the object in its icon, in icon widths: +X right, +Y up.")]
        [SerializeField] private Vector2 _offset;

        [Tooltip("0: orthographic, as the default icons. Above 0: a perspective lens of this field of view, in degrees.")]
        [SerializeField] private float _fieldOfView;

        public IconFrame Frame => new(_zoom, _offset, _fieldOfView);

        public bool IsDefault => Frame.IsDefault;

        public void Set(IconFrame frame)
        {
            _zoom = frame.Zoom;
            _offset = frame.Offset;
            _fieldOfView = frame.FieldOfView;
        }

        /// <summary>
        /// The <paramref name="width"/> × <paramref name="height"/> window of a render made <c>zoom</c> times larger
        /// (or smaller) than the icon, moved by <paramref name="offset"/> icon widths. Pixels outside the render are
        /// transparent. Rows run bottom to top, as Unity stores them.
        /// </summary>
        public static Color32[] Crop(Color32[] source, int sourceWidth, int sourceHeight, int width, int height, Vector2 offset)
        {
            Color32[] result = new Color32[width * height];
            int left = Mathf.RoundToInt(((sourceWidth - width) * 0.5f) - (offset.x * width));
            int bottom = Mathf.RoundToInt(((sourceHeight - height) * 0.5f) - (offset.y * height));
            for (int y = 0; y < height; y++)
            {
                int sy = y + bottom;
                if (sy < 0 || sy >= sourceHeight)
                {
                    continue;
                }

                for (int x = 0; x < width; x++)
                {
                    int sx = x + left;
                    if (sx >= 0 && sx < sourceWidth)
                    {
                        result[(y * width) + x] = source[(sy * sourceWidth) + sx];
                    }
                }
            }

            return result;
        }
    }
}
