#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable setup for paper (Documents/plans/paper.plan.md): the <see cref="PaperSettings"/> asset (handwriting
    /// fonts, odds and role rules), the black, blue and red pens from the SS3D-Art Pens blend (exported by
    /// Tools/export_item_meshes.py) with ink baked from Palette05, and the two-sided paper sheet. Run through
    /// <c>execute_code</c> (<see cref="SetupAll"/>); there is no menu item.
    /// </summary>
    public static class PaperPrefabSetup
    {
        public const string Folder = "Assets/Content/WorldObjects/Items/Functional/Generic/Paper/";
        public const string PaperPath = Folder + "Paper.prefab";
        public const string SettingsPath = "Assets/Settings/PaperSettings.asset";
        public const string PalettePath = "Assets/Art/Textures/World/Palette05.png";

        private const string Art = "Assets/Art/Models/Items/Functional/Generic/BooksPapersPens/";
        private const string Fonts = "Assets/Art/Font/Fonts/Paper/";
        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Generic";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Generic/Paper/";
        private const string PageMaterialPath = "Assets/Art/Materials/Items/PaperPage.mat";

        /// <summary>The sheet's size in metres, from the SS3D-Art Paper blend.</summary>
        public static readonly Vector2 SheetSize = new(0.246f, 0.323f);

        private static readonly (string Name, string Display, Vector2Int Cell, string Description)[] Pens =
        {
            ("PenBlack", "Black pen", new Vector2Int(1, 0), "A black ballpoint pen. Use it on paper to write or draw."),
            ("PenBlue", "Blue pen", new Vector2Int(6, 7), "A blue ballpoint pen. Use it on paper to write or draw."),
            ("PenRed", "Red pen", new Vector2Int(4, 3), "A red ballpoint pen. Use it on paper to write or draw."),
        };

        public static int SetupAll()
        {
            SetupSettings();
            foreach ((string name, string display, Vector2Int cell, string description) in Pens)
            {
                BuildPen(name, display, cell, description);
            }

            BuildPaper();
            // The catalog reads the item assets just registered, so they must be saved first.
            DB.SaveAssets();
            SS3D.Systems.Tile.MapEditor.MapEditorCatalogSo catalog =
                DB.LoadAssetAtPath<SS3D.Systems.Tile.MapEditor.MapEditorCatalogSo>(SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.CatalogPath);
            if (catalog != null)
            {
                catalog.Entries = SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.BuildEntries();
                EditorUtility.SetDirty(catalog);
            }

            DB.SaveAssets();
            return Pens.Length + 2;
        }

        /// <summary>The Palette05 colour at (column, row from the top).</summary>
        public static Color32 PaletteColor(Vector2Int cell)
        {
            Texture2D palette = new(2, 2, TextureFormat.RGBA32, false);
            palette.LoadImage(File.ReadAllBytes(PalettePath));
            int cellSize = palette.width / 16;
            Color32 color = palette.GetPixel((cell.x * cellSize) + (cellSize / 2), palette.height - 1 - ((cell.y * cellSize) + (cellSize / 2)));
            Object.DestroyImmediate(palette);
            color.a = 255;
            return color;
        }

        public static void SetupSettings()
        {
            PaperSettings settings = DB.LoadAssetAtPath<PaperSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PaperSettings>();
                DB.CreateAsset(settings, SettingsPath);
            }

            List<PaperFontEntry> fonts = new()
            {
                Font(0, "Caveat", "Caveat/Caveat-VariableWeight.ttf", 20f),
                Font(1, "Indie Flower", "IndieFlower/IndieFlower-Regular.ttf", 18f),
                Font(2, "Reenie Beanie", "ReenieBeanie/ReenieBeanie-Regular.ttf", 18f),
                Font(3, "Rock Salt", "RockSalt/RockSalt-Regular.ttf", 10f),
                Font(4, "Cedarville Cursive", "CedarvilleCursive/CedarvilleCursive-Regular.ttf", 12f),
                Font(5, "Qwitcher Grypen", "QwitcherGrypen/QwitcherGrypen-Regular.ttf", 4f),
                Font(6, "Water Brush", "WaterBrush/WaterBrush-Regular.ttf", 4f),
                Font(7, "Cherish", "Cherish/Cherish-Regular.ttf", 3f),
                Font(8, "Redacted Script", "RedactedScript/RedactedScript-Regular.ttf", 0.5f),
                Font(9, "Courier Prime", "CourierPrime/CourierPrime-Regular.ttf", 0f),
            };

            List<HandwritingRoleRule> rules = new()
            {
                new HandwritingRoleRule { Role = "Engineer", Font = 3, Multiplier = 4f },
                new HandwritingRoleRule { Role = "Doctor", Font = 8, Multiplier = 180f },
            };

            settings.EditorSet(fonts, rules, siliconFont: 9, printFont: 9, settings.Stamps.ToList());
            EditorUtility.SetDirty(settings);

            List<Object> preloaded = PlayerSettings.GetPreloadedAssets().ToList();
            if (!preloaded.Contains(settings))
            {
                preloaded.Add(settings);
                PlayerSettings.SetPreloadedAssets(preloaded.ToArray());
            }
        }

        private static PaperFontEntry Font(byte id, string name, string file, float weight) =>
            new() { Id = id, Name = name, Font = DB.LoadAssetAtPath<Font>(Fonts + file), Weight = weight };

        private static void BuildPen(string name, string display, Vector2Int cell, string description)
        {
            string path = Folder + name + ".prefab";
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + name + ".fbx", name, Art + name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // Held upright in the fist like the other hand tools: the thumb (U) up the pen's length.
                grip.localPosition = Vector3.zero;
                grip.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
                ImportedItemPrefab.SetItem(root, reference, display, 0.1f, grip, new Vector3(90f, 0f, 0f), false, null);
                if (!root.TryGetComponent(out WritingUtensil utensil))
                {
                    utensil = root.AddComponent<WritingUtensil>();
                }

                utensil.EditorSet(WritingModes.Text | WritingModes.Freehand, cell, PaletteColor(cell), 5, 40, 0);
                ImportedItemPrefab.WireExamine(root, "items.paper." + name.ToLowerInvariant(), ExamineFolder + name + ".asset", display, description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        private static void BuildPaper()
        {
            Material page = EnsurePageMaterial();
            Mesh front = EnsureSheetMesh(Art + "PaperSheetFront.asset", back: false);
            Mesh back = EnsureSheetMesh(Art + "PaperSheetBack.asset", back: true);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, PaperPath, "Paper");
            GameObject root = PrefabUtility.LoadPrefabContents(PaperPath);
            try
            {
                root.name = "Paper";
                foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                {
                    if (child.name != "Attachment")
                    {
                        Object.DestroyImmediate(child.gameObject);
                    }
                }

                foreach (Collider collider in root.GetComponents<Collider>())
                {
                    Object.DestroyImmediate(collider);
                }

                if (root.TryGetComponent(out MeshRenderer rootRenderer))
                {
                    Object.DestroyImmediate(rootRenderer);
                }

                if (root.TryGetComponent(out MeshFilter rootFilter))
                {
                    Object.DestroyImmediate(rootFilter);
                }

                Renderer frontRenderer = SheetChild(root, "PageFront", front, page);
                Renderer backRenderer = SheetChild(root, "PageBack", back, page);
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(SheetSize.x, 0.004f, SheetSize.y);

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // Carried at the side by the top edge (Briefcase): knuckles (F) down the page, thumb (U) along the
                // top edge, the front facing out.
                grip.localPosition = new Vector3(0f, 0f, (SheetSize.y * 0.5f) - 0.015f);
                grip.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.down);
                ImportedItemPrefab.SetItem(root, reference, "Paper", 0.1f, grip, Vector3.zero, false, null);

                if (!root.TryGetComponent(out NetworkedCanvas _))
                {
                    root.AddComponent<NetworkedCanvas>();
                }

                if (!root.TryGetComponent(out PaperSurface surface))
                {
                    surface = root.AddComponent<PaperSurface>();
                }

                surface.EditorSetSides(new[] { frontRenderer, backRenderer });
                if (!root.TryGetComponent(out SS3D.Systems.Paper.Paper _))
                {
                    root.AddComponent<SS3D.Systems.Paper.Paper>();
                }

                ImportedItemPrefab.WireExamine(root, "items.paper.paper", ExamineFolder + "Paper.asset", "Paper",
                    "A sheet of paper. Write or draw on it with a pen; turn it over to use the back.");
                PrefabUtility.SaveAsPrefabAsset(root, PaperPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, PaperPath, "Paper", MapFolder);
        }

        private static Renderer SheetChild(GameObject root, string name, Mesh mesh, Material material)
        {
            GameObject child = new(name);
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        /// <summary>
        /// One face of the sheet, lying flat: the front faces up (+Y), the back down. The page's top edge is +Z. Both
        /// read the right way round from their own side.
        /// </summary>
        private static Mesh EnsureSheetMesh(string path, bool back)
        {
            Mesh mesh = DB.LoadAssetAtPath<Mesh>(path);
            bool created = mesh == null;
            if (created)
            {
                mesh = new Mesh();
            }

            mesh.Clear();
            float halfX = SheetSize.x * 0.5f;
            float halfZ = SheetSize.y * 0.5f;
            float y = back ? -0.0005f : 0.0005f;
            mesh.vertices = new[]
            {
                new Vector3(-halfX, y, -halfZ),
                new Vector3(halfX, y, -halfZ),
                new Vector3(-halfX, y, halfZ),
                new Vector3(halfX, y, halfZ),
            };
            // Front: u runs left to right seen from above. Back: seen from below, left and right swap.
            mesh.uv = back
                ? new[] { new Vector2(1, 0), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1) }
                : new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.triangles = back ? new[] { 0, 1, 2, 2, 1, 3 } : new[] { 0, 2, 1, 2, 3, 1 };
            mesh.normals = Enumerable.Repeat(back ? Vector3.down : Vector3.up, 4).ToArray();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (created)
            {
                DB.CreateAsset(mesh, path);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        private static Material EnsurePageMaterial()
        {
            Material material = DB.LoadAssetAtPath<Material>(PageMaterialPath);
            if (material != null)
            {
                return material;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(PageMaterialPath)!);
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.957f, 0.945f, 0.91f));
            material.SetFloat("_Smoothness", 0.05f);
            DB.CreateAsset(material, PageMaterialPath);
            return material;
        }
    }
}
#endif
