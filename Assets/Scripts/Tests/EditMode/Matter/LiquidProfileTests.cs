using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>How high liquid stands in a vessel for how much there is: a straight tube rises evenly, a cone doesn't.</summary>
    public sealed class LiquidProfileTests
    {
        [Test]
        public void ACube_CutsToItsFaceArea_AndFillsEvenly()
        {
            Cube(out Vector3[] vertices, out int[] triangles);

            Assert.That(LiquidProfile.CrossSection(vertices, triangles, 0.3f), Is.EqualTo(4f).Within(1e-4f), "a 2 x 2 face, whichever way the faces wind");
            float[] levels = LiquidProfile.Build(vertices, triangles, 5);
            Assert.That(levels, Has.Length.EqualTo(5));
            for (int i = 0; i < levels.Length; i++)
            {
                Assert.That(levels[i], Is.EqualTo(i / 4f).Within(0.01f), "a straight tube: half the water, half the height");
            }
        }

        [Test]
        public void ACone_PointingUp_NeedsMoreHeightForItsLastWater_ThanItsFirst()
        {
            Cone(out Vector3[] vertices, out int[] triangles);

            float[] levels = LiquidProfile.Build(vertices, triangles, 5);
            Assert.That(levels[2], Is.LessThan(0.5f), "the wide foot fills quickly: half the water is under half the height");
            Assert.That(levels[4] - levels[3], Is.GreaterThan(levels[1] - levels[0]), "and the narrow tip slowly");
        }

        [Test]
        public void HeightAt_ReadsTheTable_AndIsStraightWithNone()
        {
            float[] levels = { 0f, 0.8f, 1f };

            Assert.That(LiquidProfile.HeightAt(levels, 0.25f), Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(LiquidProfile.HeightAt(levels, 0.75f), Is.EqualTo(0.9f).Within(1e-5f));
            Assert.That(LiquidProfile.HeightAt(levels, 2f), Is.EqualTo(1f), "more than full is full");
            Assert.That(LiquidProfile.HeightAt(null, 0.3f), Is.EqualTo(0.3f).Within(1e-5f));
        }

        // A box two metres a side, wound outwards.
        private static void Cube(out Vector3[] vertices, out int[] triangles)
        {
            vertices = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                vertices[i] = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
            }

            int[][] quads =
            {
                new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }, // -z, +z
                new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 }, // -x, +x
                new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, // -y, +y
            };
            triangles = Wind(vertices, quads);
        }

        // A square-based pyramid, base on y = 0 and a point at y = 3, wound outwards.
        private static void Cone(out Vector3[] vertices, out int[] triangles)
        {
            vertices = new[]
            {
                new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(0f, 3f, 0f),
            };
            int[][] faces = { new[] { 0, 1, 2, 3 }, new[] { 0, 1, 4 }, new[] { 1, 2, 4 }, new[] { 2, 3, 4 }, new[] { 3, 0, 4 } };
            triangles = Wind(vertices, faces);
        }

        // Fans each face, turned to face away from the middle of the solid whatever order it was listed in.
        private static int[] Wind(Vector3[] vertices, int[][] faces)
        {
            Vector3 middle = Vector3.zero;
            foreach (Vector3 vertex in vertices)
            {
                middle += vertex / vertices.Length;
            }

            System.Collections.Generic.List<int> result = new();
            foreach (int[] face in faces)
            {
                for (int i = 1; i < face.Length - 1; i++)
                {
                    int a = face[0];
                    int b = face[i];
                    int c = face[i + 1];
                    Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                    if (Vector3.Dot(normal, vertices[a] - middle) < 0f)
                    {
                        (b, c) = (c, b);
                    }

                    result.AddRange(new[] { a, b, c });
                }
            }

            return result.ToArray();
        }
    }
}
