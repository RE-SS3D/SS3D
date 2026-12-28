using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>
    /// Shades the body sliders of the human, its hair and its outfits as the surface turns. Unity's own <c>Calculate</c> replaces every
    /// normal of a slider's shape with a smoothed one, so a hard-edged mesh (a backpack, a hardsuit) shades wrong even where
    /// the slider moves nothing, and <c>None</c> leaves a bigger chest shaded flat. This turns each vertex's own normal by as
    /// much as the slider turns the surface around it. It runs on the files <see cref="HumanModelImport"/> imports
    /// whose blend shape normals are set to <c>Calculate</c>.
    /// </summary>
    public sealed class HumanMorphNormals : AssetPostprocessor
    {
        // Vertices closer than this in place (metres) and normal share one surface: the import splits them at UV seams.
        private const float PlaceStep = 0.00005f;
        private const float NormalStep = 0.02f;

        public override uint GetVersion() => 1;

        private void OnPostprocessModel(GameObject root)
        {
            if (assetImporter is not ModelImporter { importBlendShapeNormals: ModelImporterNormals.Calculate }
                || (assetPath != HumanModelImport.Model && !assetPath.StartsWith(HumanModelImport.HairFolder)
                    && !HumanModelImport.OutfitModels.Contains(assetPath)))
            {
                return;
            }

            IEnumerable<Mesh> meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.sharedMesh)
                .Concat(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh));
            foreach (Mesh mesh in meshes.Where(m => m != null && m.blendShapeCount > 0).Distinct())
            {
                Shade(mesh);
            }
        }

        private static void Shade(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.triangles;
            int[] surface = Surfaces(vertices, normals);
            Vector3[] facing = Facing(vertices, triangles, surface);

            List<(string Name, float Weight, Vector3[] Move, Vector3[] Turn, Vector3[] Tangent)> frames = new();
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            {
                for (int frame = 0; frame < mesh.GetBlendShapeFrameCount(shape); frame++)
                {
                    Vector3[] move = new Vector3[vertices.Length];
                    Vector3[] turn = new Vector3[vertices.Length];
                    Vector3[] tangent = new Vector3[vertices.Length];
                    mesh.GetBlendShapeFrameVertices(shape, frame, move, turn, tangent);
                    Vector3[] moved = Facing(vertices.Select((v, i) => v + move[i]).ToArray(), triangles, surface);
                    for (int i = 0; i < turn.Length; i++)
                    {
                        turn[i] = Quaternion.FromToRotation(facing[surface[i]], moved[surface[i]]) * normals[i] - normals[i];
                    }

                    frames.Add((mesh.GetBlendShapeName(shape), mesh.GetBlendShapeFrameWeight(shape, frame), move, turn, tangent));
                }
            }

            mesh.ClearBlendShapes();
            foreach ((string name, float weight, Vector3[] move, Vector3[] turn, Vector3[] tangent) in frames)
            {
                mesh.AddBlendShapeFrame(name, weight, move, turn, tangent);
            }
        }

        /// <summary>Which smooth stretch of surface each vertex is on: one number for the copies a UV seam makes, another past a hard edge.</summary>
        private static int[] Surfaces(Vector3[] vertices, Vector3[] normals)
        {
            Dictionary<(Vector3Int, Vector3Int), int> numbers = new();
            return vertices.Select((v, i) =>
            {
                (Vector3Int, Vector3Int) key = (Vector3Int.RoundToInt(v / PlaceStep), Vector3Int.RoundToInt(normals[i] / NormalStep));
                return numbers.TryGetValue(key, out int number) ? number : numbers[key] = numbers.Count;
            }).ToArray();
        }

        /// <summary>Which way each surface point faces: its triangles' normals, weighted by the angle each has there.</summary>
        private static Vector3[] Facing(Vector3[] vertices, int[] triangles, int[] surface)
        {
            Vector3[] facing = new Vector3[surface.Max() + 1];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                facing[surface[triangles[i]]] += normal * Vector3.Angle(b - a, c - a);
                facing[surface[triangles[i + 1]]] += normal * Vector3.Angle(c - b, a - b);
                facing[surface[triangles[i + 2]]] += normal * Vector3.Angle(a - c, b - c);
            }

            return facing.Select(n => n.normalized).ToArray();
        }
    }
}
