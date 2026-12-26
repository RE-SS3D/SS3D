using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// The soft dark shadow under an <see cref="InventorySlot"/>'s item: its sprite's shape in this element's USS
    /// <c>color</c>, blurred 2.5 px. It is the sprite drawn <see cref="Copies"/> times, each faint and a little off, spread as that blur spreads a pixel, in one
    /// mesh drawn once; <see cref="SlotLineShadow"/> says why it is not a USS filter.
    /// </summary>
    public sealed class SlotItemShadow : VisualElement
    {
        private const int Copies = 20;
        private const float Sigma = 2.5f;

        /// <summary>Turns each copy this much past the last, which spreads them evenly over the disc.</summary>
        private const float GoldenAngle = 2.39996f;

        private Sprite _sprite;

        public SlotItemShadow()
        {
            AddToClassList("inventory-slot__item-shadow");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>The item's sprite, or null for no shadow. This element's box is the icon's.</summary>
        public Sprite Sprite
        {
            get => _sprite;
            set
            {
                if (_sprite == value)
                {
                    return;
                }

                _sprite = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>
        /// Where copy <paramref name="index"/> is drawn, from the sprite's place: the copies' distances split a Gaussian of
        /// <see cref="Sigma"/> into equal shares.
        /// </summary>
        public static Vector2 Offset(int index)
        {
            float share = (index + 0.5f) / Copies;
            float distance = Sigma * Mathf.Sqrt(-2f * Mathf.Log(1f - share));
            float angle = index * GoldenAngle;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        }

        /// <summary><paramref name="size"/> fitted into <paramref name="box"/> and centred, as the icon's Image draws its sprite.</summary>
        public static Rect Fit(Vector2 size, Rect box)
        {
            float scale = Mathf.Min(box.width / size.x, box.height / size.y);
            Vector2 fitted = size * scale;
            return new Rect(box.center - (fitted * 0.5f), fitted);
        }

        /// <summary>
        /// Where the part of a sprite that is on its texture goes, with the whole sprite at <paramref name="whole"/>. A sprite
        /// imported with a Tight mesh, as the item icons are, keeps only what its transparent margins leave, and the icon's Image
        /// draws that in its place within the whole.
        /// </summary>
        /// <param name="whole">The whole sprite's place, y down.</param>
        /// <param name="size">The whole sprite's size, in texture pixels.</param>
        /// <param name="kept">The part on the texture, in the whole sprite's pixels, y up.</param>
        public static Rect Trimmed(Rect whole, Vector2 size, Rect kept)
        {
            Vector2 scale = whole.size / size;
            return new Rect(whole.x + (kept.x * scale.x), whole.yMax - (kept.yMax * scale.y), kept.width * scale.x, kept.height * scale.y);
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect box = contentRect;
            if (_sprite == null || _sprite.texture == null || !(box.width > 0f) || !(box.height > 0f))
            {
                return;
            }

            Texture2D texture = _sprite.texture;
            Rect source = _sprite.textureRect;
            Rect uv = new(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
            Rect place = Trimmed(Fit(_sprite.rect.size, box), _sprite.rect.size, new Rect(_sprite.textureRectOffset, source.size));
            Color tint = resolvedStyle.color;
            tint.a = 1f - Mathf.Pow(1f - tint.a, 1f / Copies);

            MeshWriteData mesh = context.Allocate(Copies * 4, Copies * 6, texture);
            for (int i = 0; i < Copies; i++)
            {
                Vector2 offset = Offset(i);
                Rect at = new(place.position + offset, place.size);
                AddCorner(mesh, at.xMin, at.yMin, uv.xMin, uv.yMax, tint);
                AddCorner(mesh, at.xMax, at.yMin, uv.xMax, uv.yMax, tint);
                AddCorner(mesh, at.xMax, at.yMax, uv.xMax, uv.yMin, tint);
                AddCorner(mesh, at.xMin, at.yMax, uv.xMin, uv.yMin, tint);
            }

            for (int i = 0; i < Copies; i++)
            {
                int first = i * 4;
                mesh.SetNextIndex((ushort)first);
                mesh.SetNextIndex((ushort)(first + 1));
                mesh.SetNextIndex((ushort)(first + 2));
                mesh.SetNextIndex((ushort)first);
                mesh.SetNextIndex((ushort)(first + 2));
                mesh.SetNextIndex((ushort)(first + 3));
            }
        }

        private static void AddCorner(MeshWriteData mesh, float x, float y, float u, float v, Color tint) =>
            mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), uv = new Vector2(u, v), tint = tint });
    }
}
