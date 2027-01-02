#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo.Bounties;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the bounty cube (cargo.md §7a), on the parcel tools' base: a glowing gold box with a lid line and the
    /// credit sign on its sides, after /tg/'s sprite. Built from boxes, a stand-in until it has a model. Idempotent.
    /// </summary>
    public static class BountyCubeSetup
    {
        public const string Name = "BountyCube";

        private const string MeshPath = "Assets/Art/Models/Items/Functional/Tools/Supply/BountyCubeMesh.asset";
        private const string Materials = "Assets/Art/Models/Items/Functional/Tools/Supply/";
        private const float Edge = 0.24f;
        private const float Raised = 0.004f;
        private const float Stroke = 0.02f;

        public static ObjectAssetReference SetupAll()
        {
            Color gold = new(1f, 0.76f, 0.2f);
            Material body = CargoRecipeKit.FlatMaterial(Materials + "BountyCubeGold.mat", gold, gold * 0.35f);
            Material mark = CargoRecipeKit.FlatMaterial(Materials + "BountyCubeMark.mat", new Color(0.36f, 0.22f, 0.04f), null);
            return DisposalParcelPrefabSetup.Build(Name, "Bounty Cube", "items.tools.bounty_cube",
                "A bundle of compressed hardlight data, containing a completed bounty. Sell this on the cargo shuttle to claim it!",
                BuildMesh(), new Material[] { body, mark }, keepContainer: false, (root, reference) =>
                {
                    if (!root.TryGetComponent(out BountyCube _))
                    {
                        root.AddComponent<BountyCube>();
                    }
                });
        }

        private static Mesh BuildMesh()
        {
            Mesh box = new();
            box.CombineMeshes(new CombineInstance[] { Box(Vector3.zero, Vector3.one * Edge, Quaternion.identity) });

            List<CombineInstance> marks = new() { Box(new Vector3(0f, Edge * 0.27f, 0f), new Vector3(Edge + Raised, 0.008f, Edge + Raised), Quaternion.identity) };
            for (int side = 0; side < 4; side++)
            {
                Quaternion turn = Quaternion.Euler(0f, 90f * side, 0f);
                void Bar(float x, float y, float width, float height) =>
                    marks.Add(Box(turn * new Vector3(x, y - 0.02f, Edge / 2f), new Vector3(width, height, Raised * 2f), turn));

                // The C, and the bar through it.
                Bar(0.036f, 0f, Stroke, 0.09f);
                Bar(0f, 0.045f, 0.09f, Stroke);
                Bar(0f, -0.045f, 0.09f, Stroke);
                Bar(-0.004f, 0f, 0.012f, 0.13f);
            }

            Mesh lines = new();
            lines.CombineMeshes(marks.ToArray());

            Mesh mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (mesh == null)
            {
                mesh = new Mesh();
                ImportedItemPrefab.EnsureFolder(System.IO.Path.GetDirectoryName(MeshPath).Replace('\\', '/'));
                UnityEditor.AssetDatabase.CreateAsset(mesh, MeshPath);
            }

            mesh.Clear();
            mesh.CombineMeshes(new CombineInstance[]
            {
                new() { mesh = box, transform = Matrix4x4.Translate(new Vector3(0f, Edge / 2f, 0f)) },
                new() { mesh = lines, transform = Matrix4x4.Translate(new Vector3(0f, Edge / 2f, 0f)) },
            }, mergeSubMeshes: false);
            mesh.name = Name + "Mesh";
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            Object.DestroyImmediate(box);
            Object.DestroyImmediate(lines);
            return mesh;
        }

        private static CombineInstance Box(Vector3 at, Vector3 size, Quaternion turn) => new()
        {
            mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx"), transform = Matrix4x4.TRS(at, turn, size),
        };
    }
}
#endif
