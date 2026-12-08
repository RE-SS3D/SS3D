using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The shader side of an airlock's doorway clip (<c>DoorwayClip</c> in Furniture sets it per door). A material with
    /// <see cref="Keyword"/> on draws only what lies inside a box, sent as the three rows of the matrix that takes a world
    /// position into the box's unit cube (<c>_DoorwayClipRow0..2</c>). All zero keeps everything. Code that draws a
    /// clipped renderer's mesh again (the hover outline, the selection pick) reads the rows from its material here and
    /// clips the same way, or it draws the part of the leaf that slid into the wall.
    /// </summary>
    public static class DoorwayClipShader
    {
        /// <summary>The keyword the <c>*Doorway</c> materials ship with.</summary>
        public const string Keyword = "_DOORWAY_CLIP";

        public static readonly int Row0Id = Shader.PropertyToID("_DoorwayClipRow0");
        public static readonly int Row1Id = Shader.PropertyToID("_DoorwayClipRow1");
        public static readonly int Row2Id = Shader.PropertyToID("_DoorwayClipRow2");

        /// <summary>Smallest box side, so the box stays invertible while a size is typed in.</summary>
        private const float MinSide = 0.001f;

        /// <summary>The rows of world space to a box at <paramref name="center"/>, <paramref name="size"/> in the space of <paramref name="localToWorld"/>.</summary>
        public static void BoxRows(Matrix4x4 localToWorld, Vector3 center, Vector3 size, out Vector4 row0, out Vector4 row1, out Vector4 row2)
        {
            Vector3 sides = new(Side(size.x), Side(size.y), Side(size.z));
            Matrix4x4 worldToBox = (localToWorld * Matrix4x4.TRS(center, Quaternion.identity, sides)).inverse;
            row0 = worldToBox.GetRow(0);
            row1 = worldToBox.GetRow(1);
            row2 = worldToBox.GetRow(2);
        }

        /// <summary>Whether the shaders keep <paramref name="point"/> (world space) for these rows.</summary>
        public static bool Keeps(Vector4 row0, Vector4 row1, Vector4 row2, Vector3 point)
        {
            Vector4 p = new(point.x, point.y, point.z, 1f);
            return Mathf.Max(Mathf.Abs(Vector4.Dot(row0, p)), Mathf.Max(Mathf.Abs(Vector4.Dot(row1, p)), Mathf.Abs(Vector4.Dot(row2, p)))) <= 0.5f;
        }

        /// <summary>The box <paramref name="material"/> draws in; false, with zero rows (keep everything), when it isn't clipped.</summary>
        public static bool TryGetRows(Material material, out Vector4 row0, out Vector4 row1, out Vector4 row2)
        {
            if (material == null || !material.IsKeywordEnabled(Keyword))
            {
                row0 = row1 = row2 = Vector4.zero;
                return false;
            }

            row0 = material.GetVector(Row0Id);
            row1 = material.GetVector(Row1Id);
            row2 = material.GetVector(Row2Id);
            return true;
        }

        public static void SetRows(Material material, Vector4 row0, Vector4 row1, Vector4 row2)
        {
            material.SetVector(Row0Id, row0);
            material.SetVector(Row1Id, row1);
            material.SetVector(Row2Id, row2);
        }

        public static void SetRows(MaterialPropertyBlock block, Vector4 row0, Vector4 row1, Vector4 row2)
        {
            block.SetVector(Row0Id, row0);
            block.SetVector(Row1Id, row1);
            block.SetVector(Row2Id, row2);
        }

        private static float Side(float side) => Mathf.Max(Mathf.Abs(side), MinSide);
    }
}
