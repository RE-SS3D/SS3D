#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable setup for paper (Documents/plans/paper.plan.md): the <see cref="PaperSettings"/> asset (handwriting
    /// fonts, odds and role rules, stamp marks), the black, blue and red pens and the fifteen rubber stamps from
    /// SS3D-Art (exported by Tools/export_item_meshes.py), the two-sided sheet with its crumpled and plane shapes
    /// (PaperCrafts blend), the paper bundle, and the paper bin (Paper blend). Run through <c>execute_code</c>
    /// (<see cref="SetupAll"/>); there is no menu item.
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
        private const string StampArt = "Assets/Art/Models/Items/Functional/Generic/";
        private const string StampFolder = "Assets/Content/WorldObjects/Items/Functional/Generic/Stamps/";
        private const string StampExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Generic/Stamps/";
        private const string StampImages = "Assets/Art/Textures/Items/Paper/Stamps/";
        public const string BundlePath = Folder + "PaperBundle.prefab";
        public const string BinPath = Folder + "PaperBin.prefab";

        /// <summary>
        /// The SS3D-Art stamps and their marks (Eiko's 2019 stamp art; Mime is the bare ring). Id is stored in stamped
        /// pages: never renumber. Ink follows each stamp's handle colour. Approved and Denied set the flags cargo
        /// slips read.
        /// </summary>
        private static readonly (string Name, byte Id, string Display, string Label, Color32 Ink, string Flag, string Image)[] Stamps =
        {
            ("Stamp", 1, "Rubber stamp", "RECEIVED", new Color32(46, 46, 54, 255), "received", "Cargo.png"),
            ("StampAccepted", 2, "Approved stamp", "APPROVED", new Color32(46, 140, 64, 255), "approved", "Approve.png"),
            ("StampDenied", 3, "Denied stamp", "DENIED", new Color32(176, 40, 40, 255), "denied", "Deny.png"),
            ("StampCaptain", 4, "Captain's stamp", "CAPTAIN", new Color32(38, 70, 160, 255), "captain", "Capitan.png"),
            ("StampCE", 5, "Chief engineer's stamp", "CHIEF ENGINEER", new Color32(196, 150, 22, 255), "chief_engineer", "Engineering.png"),
            ("StampCentcom", 6, "CentCom stamp", "CENTCOM", new Color32(30, 110, 60, 255), "centcom", "Nanotrasen.png"),
            ("StampClown", 7, "Clown's stamp", "HONK!", new Color32(226, 92, 150, 255), "clown", "Clown.png"),
            ("StampCMO", 8, "Chief medical officer's stamp", "CHIEF MEDICAL OFFICER", new Color32(58, 148, 190, 255), "chief_medical_officer", "Medical.png"),
            ("StampHOP", 9, "Head of personnel's stamp", "HEAD OF PERSONNEL", new Color32(48, 88, 170, 255), "head_of_personnel", "Personnel.png"),
            ("StampHOS", 10, "Head of security's stamp", "HEAD OF SECURITY", new Color32(160, 30, 30, 255), "head_of_security", "sec3.png"),
            ("StampMime", 11, "Mime's stamp", "...", new Color32(150, 150, 150, 255), "mime", "Mime.png"),
            ("StampQM", 12, "Quartermaster's stamp", "QUARTERMASTER", new Color32(128, 84, 40, 255), "quartermaster", "Quartermaster.png"),
            ("StampRD", 13, "Research director's stamp", "RESEARCH DIRECTOR", new Color32(120, 50, 160, 255), "research_director", "Research.png"),
            ("StampSyndicate", 14, "Syndicate stamp", "SYNDICATE", new Color32(110, 20, 20, 255), "syndicate", "Sec2.png"),
            ("StampWarden", 15, "Warden's stamp", "WARDEN", new Color32(180, 50, 40, 255), "warden", "Security.png"),
        };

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

            foreach ((string name, byte id, string display, string label, Color32 ink, string flag, string image) in Stamps)
            {
                BuildStamp(name, id, display);
            }

            // The bundle first (the sheet points at it), the bin last (it points at the sheet).
            BuildStack(BundlePath, "PaperBundle", "Paper bundle", isBundle: true,
                "Sheets of paper held together. Take the top sheet off, or add another on top.");
            BuildPaper();
            BuildStack(BinPath, "PaperBin", "Paper bin", isBundle: false,
                "A tray of blank paper. Take a sheet, or put one back.");
            SetupDoorMounts();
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
            return Pens.Length + Stamps.Length + 3;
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
                // Eiko's Nanotrasen script: decoration on printed forms only, never anyone's handwriting.
                Font(PackingSlip.ScriptFont, "F-01", "F01/F-01.ttf", 0f),
                Font(PackingSlip.ScriptFontAlt, "F-02", "F02/F-02.ttf", 0f),
            };

            List<HandwritingRoleRule> rules = new()
            {
                new HandwritingRoleRule { Role = "Engineer", Font = 3, Multiplier = 4f },
                new HandwritingRoleRule { Role = "Doctor", Font = 8, Multiplier = 180f },
            };

            List<PaperStampEntry> stamps = new();
            foreach ((string name, byte id, string display, string label, Color32 ink, string flag, string image) in Stamps)
            {
                stamps.Add(new PaperStampEntry
                {
                    Id = id,
                    Name = display,
                    Label = label,
                    Ink = ink,
                    Flag = flag,
                    Image = image != null ? DB.LoadAssetAtPath<Texture2D>(StampImages + image) : null,
                    Size = image != null ? new Vector2(240, 240) : new Vector2(Mathf.Clamp(150 + (label.Length * 30), 260, 620), 120),
                });
            }

            settings.EditorSet(fonts, rules, siliconFont: 9, printFont: 9, stamps);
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

        private static void BuildStamp(string name, byte id, string display)
        {
            string path = StampFolder + name + ".prefab";
            Mesh mesh = ImportedItemPrefab.BakeMesh(StampArt + name + ".fbx", name, StampArt + name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // Gripped by the handle like a pen held upright: thumb (U) up the handle, the inked face below the fist.
                grip.localPosition = new Vector3(0f, mesh.bounds.max.y - 0.045f, 0f);
                grip.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back);
                ImportedItemPrefab.SetItem(root, reference, display, 0.2f, grip, Vector3.zero, true, null);
                if (!root.TryGetComponent(out WritingUtensil utensil))
                {
                    utensil = root.AddComponent<WritingUtensil>();
                }

                Color32 ink = Stamps.First(stamp => stamp.Name == name).Ink;
                utensil.EditorSet(WritingModes.Stamp, Vector2Int.zero, ink, 5, 40, id);
                ImportedItemPrefab.WireExamine(root, "items.stamps." + name.ToLowerInvariant(), StampExamineFolder + name + ".asset", display,
                    "A rubber stamp. Use it on paper to stamp it; some stamps mark the page as approved or denied.");
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>The way the plane's nose points in its mesh: the narrow end of its long (Z) axis.</summary>
        private static Vector3 PlaneNose(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            float min = vertices.Min(v => v.z);
            float max = vertices.Max(v => v.z);
            float WidthAt(float z)
            {
                Vector3[] end = vertices.Where(v => Mathf.Abs(v.z - z) < 0.01f).ToArray();
                return end.Length == 0 ? 0f : end.Max(v => v.x) - end.Min(v => v.x);
            }

            return WidthAt(max) <= WidthAt(min) ? Vector3.forward : Vector3.back;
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

                GameObject flat = new("Flat");
                flat.transform.SetParent(root.transform, false);
                Renderer frontRenderer = SheetChild(flat, "PageFront", front, page);
                Renderer backRenderer = SheetChild(flat, "PageBack", back, page);
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(SheetSize.x, 0.004f, SheetSize.y);

                Mesh ball = ImportedItemPrefab.BakeMesh(Art + "PaperBall.fbx", "PaperBall", Art + "PaperBallMesh.asset", true,
                    out _, out Material[] ballMaterials);
                Mesh plane = ImportedItemPrefab.BakeMesh(Art + "PaperAirplane.fbx", "PaperAirplane", Art + "PaperAirplaneMesh.asset", true,
                    out _, out Material[] planeMaterials);
                GameObject crumpled = ImportedItemPrefab.EnsureMeshChild(root, "Crumpled", ball, ImportedItemPrefab.PaletteMaterials(ballMaterials), Vector3.zero).gameObject;
                GameObject folded = ImportedItemPrefab.EnsureMeshChild(root, "Plane", plane, ImportedItemPrefab.PaletteMaterials(planeMaterials), Vector3.zero).gameObject;
                crumpled.SetActive(false);
                folded.SetActive(false);

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // Pinched by the side edge (the Pinch hold), the written face toward the thumb.
                grip.localPosition = PaperForm.FlatGripPosition;
                grip.localRotation = PaperForm.FlatGripRotation;
                ImportedItemPrefab.SetItem(root, reference, "Paper", 0.1f, grip, Vector3.zero, false, null);
                EnsurePinch(root);

                if (!root.TryGetComponent(out NetworkedCanvas _))
                {
                    root.AddComponent<NetworkedCanvas>();
                }

                if (!root.TryGetComponent(out PaperSurface surface))
                {
                    surface = root.AddComponent<PaperSurface>();
                }

                surface.EditorSetSides(new[] { frontRenderer, backRenderer });
                if (!root.TryGetComponent(out PaperForm form))
                {
                    form = root.AddComponent<PaperForm>();
                }

                form.EditorSet(flat, crumpled, folded, box, grip, PlaneNose(plane));
                if (!root.TryGetComponent(out SS3D.Systems.Paper.Paper paper))
                {
                    paper = root.AddComponent<SS3D.Systems.Paper.Paper>();
                }

                paper.EditorSetBundle(DB.LoadAssetAtPath<GameObject>(BundlePath));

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

        /// <summary>
        /// A paper bundle (a pile of sheets showing the top page) or the paper bin (the SS3D-Art tray with a pile of
        /// blank sheets in it). Either keeps its sheets in a hidden container (<see cref="PaperStack"/>).
        /// </summary>
        private static void BuildStack(string path, string name, string display, bool isBundle, string description)
        {
            Material page = EnsurePageMaterial();
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                float pileBase;
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (isBundle)
                {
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

                    BoxCollider box = root.AddComponent<BoxCollider>();
                    box.size = new Vector3(SheetSize.x, 0.012f, SheetSize.y);
                    pileBase = -0.006f;
                    // Pinched by the side edge like a single sheet.
                    grip.localPosition = PaperForm.FlatGripPosition;
                    grip.localRotation = PaperForm.FlatGripRotation;
                    EnsurePinch(root);
                }
                else
                {
                    Mesh tray = ImportedItemPrefab.BakeMesh(Art + "PaperBin.fbx", "PaperBin", Art + "PaperBinMesh.asset", true,
                        out _, out Material[] trayMaterials);
                    ImportedItemPrefab.ReplaceVisual(root, tray, ImportedItemPrefab.PaletteMaterials(trayMaterials), "Attachment");
                    pileBase = tray.bounds.min.y + 0.012f;
                    // Carried at the side by one end of the tray, like a briefcase.
                    grip.localPosition = new Vector3(0f, tray.bounds.max.y - 0.01f, tray.bounds.max.z - 0.02f);
                    grip.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.down);
                }

                Transform pile = root.transform.Find("Pile");
                if (pile == null)
                {
                    pile = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    pile.name = "Pile";
                    Object.DestroyImmediate(pile.GetComponent<Collider>());
                    pile.SetParent(root.transform, false);
                }

                pile.localScale = new Vector3(SheetSize.x, 0.002f, SheetSize.y);
                pile.localPosition = new Vector3(0f, pileBase, 0f);
                pile.GetComponent<MeshRenderer>().sharedMaterial = page;

                PaperSurface topSurface = null;
                if (isBundle)
                {
                    Mesh front = EnsureSheetMesh(Art + "PaperSheetFront.asset", back: false);
                    Transform top = root.transform.Find("TopPage");
                    if (top == null)
                    {
                        Renderer renderer = SheetChild(root, "TopPage", front, page);
                        top = renderer.transform;
                    }

                    top.localPosition = new Vector3(0f, pileBase + 0.002f, 0f);
                    if (!top.TryGetComponent(out topSurface))
                    {
                        topSurface = top.gameObject.AddComponent<PaperSurface>();
                    }

                    topSurface.EditorSetSides(new[] { top.GetComponent<Renderer>() });
                }

                ImportedItemPrefab.SetItem(root, reference, display, isBundle ? 0.1f : 0.6f, grip, Vector3.zero, false, null);

                if (!root.TryGetComponent(out AttachedContainer container))
                {
                    container = root.AddComponent<AttachedContainer>();
                }

                SerializedObject settings = new(container);
                settings.FindProperty("_size").vector2IntValue = new Vector2Int(6, 5);
                settings.FindProperty("_hideItems").boolValue = true;
                settings.FindProperty("_attachItems").boolValue = true;
                settings.FindProperty("_isInteractive").boolValue = false;
                settings.FindProperty("_hasUi").boolValue = false;
                settings.FindProperty("_hasCustomInteraction").boolValue = true;
                settings.FindProperty("_maxSizeClass").intValue = (int)SizeClass.Tiny;
                settings.FindProperty("_maxWeight").floatValue = 5f;
                // A bin fills itself with blank sheets when spawned, so its contents aren't saved with the map (they'd
                // come back on top of the refill). A bundle's sheets are the bundle, so they are.
                settings.FindProperty("_saveContents").boolValue = isBundle;
                settings.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out PaperStack stack))
                {
                    stack = root.AddComponent<PaperStack>();
                }

                stack.EditorSet(isBundle, isBundle ? 0 : 15, isBundle ? null : DB.LoadAssetAtPath<GameObject>(PaperPath), 30, topSurface, pile, pileBase);
                ImportedItemPrefab.WireExamine(root, "items.paper." + name.ToLowerInvariant(), ExamineFolder + name + ".asset", display, description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>
        /// A place a sheet of paper can be stuck (<see cref="PaperMount"/>), as a child <paramref name="name"/> of
        /// <paramref name="parent"/> at the given pose (+Z out of the surface, +Y up): a one-slot container that shows
        /// its sheet at a display point, and the mount that turns the display. Rebuilt each run.
        /// </summary>
        public static PaperMount EnsureMount(Transform parent, string name, Vector3 localPosition, Quaternion localRotation,
            bool onParcel = false)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                Object.DestroyImmediate(existing.gameObject);
            }

            GameObject mountObject = new(name);
            mountObject.transform.SetParent(parent, false);
            mountObject.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            Transform display = new GameObject("Display").transform;
            display.SetParent(mountObject.transform, false);

            AttachedContainer container = mountObject.AddComponent<AttachedContainer>();
            ContainerItemDisplay shown = mountObject.AddComponent<ContainerItemDisplay>();
            shown.attachedContainer = container;
            shown.Mirrored = false;
            container.ContainerItemDisplay = shown;

            SerializedObject settings = new(container);
            settings.FindProperty("_size").vector2IntValue = new Vector2Int(1, 1);
            settings.FindProperty("_attachItems").boolValue = true;
            settings.FindProperty("_hideItems").boolValue = false;
            settings.FindProperty("_isInteractive").boolValue = false;
            settings.FindProperty("_hasUi").boolValue = false;
            settings.FindProperty("_hasCustomInteraction").boolValue = true;
            settings.FindProperty("_hasCustomDisplay").boolValue = true;
            settings.FindProperty("_numberDisplay").intValue = 1;
            SerializedProperty displays = settings.FindProperty("_displays");
            displays.arraySize = 1;
            displays.GetArrayElementAtIndex(0).objectReferenceValue = display;
            settings.FindProperty("_maxSizeClass").intValue = (int)SizeClass.Tiny;
            settings.FindProperty("_maxWeight").floatValue = 1f;
            settings.ApplyModifiedPropertiesWithoutUndo();

            PaperMount mount = mountObject.AddComponent<PaperMount>();
            mount.EditorSet(display, onParcel);
            mount.PlaceDisplay();
            return mount;
        }

        /// <summary>
        /// A parcel's place for its note (<see cref="PaperMount.OnParcel"/>), as a child of <paramref name="parent"/>,
        /// added to whatever <paramref name="root"/> already offers.
        /// </summary>
        public static void EnsureParcelMount(GameObject root, Transform parent, Vector3 localPosition, Quaternion localRotation)
        {
            // One that is there already is only moved, so a rerun rewrites nothing.
            Transform child = parent.Find("ParcelNote");
            PaperMount note;
            if (child != null && child.TryGetComponent(out note))
            {
                child.SetLocalPositionAndRotation(localPosition, localRotation);
                note.PlaceDisplay();
            }
            else
            {
                note = EnsureMount(parent, "ParcelNote", localPosition, localRotation, onParcel: true);
            }
            PaperMounts target = root.TryGetComponent(out PaperMounts existing) ? existing : root.AddComponent<PaperMounts>();
            SerializedObject data = new(target);
            SerializedProperty list = data.FindProperty("_mounts");
            PaperMount[] mounts = target.Mounts.Where(mount => mount != null && !mount.OnParcel).Append(note).ToArray();
            list.arraySize = mounts.Length;
            for (int i = 0; i < mounts.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = mounts[i];
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The placeable doors (every prefab in the Doors folder but the access panel and the unused test and double doors).</summary>
        public const string DoorFolder = "Assets/Content/WorldObjects/Structures/Doors/";

        private static readonly string[] NotDoors = { "AirlockPanel", "CivillianAirlockDouble", "UnmarkedAirlockTesting" };

        /// <summary>The gap between a note and the door's middle seam.</summary>
        private const float NoteSeamGap = 0.03f;

        /// <summary>
        /// A note mount on each face of every placeable door (<see cref="AddDoorMounts"/>). Run after the door
        /// recipes (AirlockSkinSetup, ExternalAirlockSetup), which rebuild the doors. Returns how many doors it did.
        /// </summary>
        public static int SetupDoorMounts()
        {
            int done = 0;
            foreach (string guid in DB.FindAssets("t:Prefab", new[] { DoorFolder.TrimEnd('/') }))
            {
                string path = DB.GUIDToAssetPath(guid);
                if (NotDoors.Contains(Path.GetFileNameWithoutExtension(path)))
                {
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!AddDoorMounts(root))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    done++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return done;
        }

        /// <summary>
        /// A note mount on each face of a door (+Z and -Z in the door's space), riding what moves when it opens: an
        /// airlock's notes sit against the middle seam of the leaf on your left as you face it (the front's on its left
        /// leaf, the back's on its right, clear of the access panels), the
        /// external airlock's on the bone its door sinks with. False when the door has neither.
        /// </summary>
        public static bool AddDoorMounts(GameObject root)
        {
            // A rerun replaces the notes wherever they ended up (the external airlock's move onto its bone).
            foreach (Transform old in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == "NoteFront" || t.name == "NoteBack").ToArray())
            {
                Object.DestroyImmediate(old.gameObject);
            }

            Transform left = root.transform.Find("LeftDoor");
            Transform right = root.transform.Find("RightDoor");
            PaperMount front;
            PaperMount back;
            if (left != null && right != null && left.TryGetComponent(out MeshFilter leftMesh) && right.TryGetComponent(out MeshFilter rightMesh))
            {
                Bounds l = leftMesh.sharedMesh.bounds;
                Bounds r = rightMesh.sharedMesh.bounds;
                // Against the middle seam of the leaf on your left as you face the door, from either side.
                float inset = (SheetSize.x * 0.5f) + NoteSeamGap;
                // Halfway up the leaf, which reads more naturally than eye height.
                front = EnsureMount(left, "NoteFront", new Vector3(l.min.x + inset, l.center.y, l.max.z + 0.002f), Quaternion.identity);
                back = EnsureMount(right, "NoteBack", new Vector3(r.max.x - inset, r.center.y, r.min.z - 0.002f), Quaternion.Euler(0f, 180f, 0f));
            }
            else
            {
                Transform blocker = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Blocker");
                if (blocker == null || !blocker.TryGetComponent(out BoxCollider box))
                {
                    return false;
                }

                // The external airlock sinks into the floor: the notes ride the bone its door moves with.
                Vector3 centre = root.transform.InverseTransformPoint(blocker.TransformPoint(box.center));
                float depth = Vector3.Scale(box.size, blocker.lossyScale).z * 0.5f;
                front = EnsureMount(root.transform, "NoteFront", new Vector3(centre.x, centre.y, centre.z + depth + 0.002f), Quaternion.identity);
                back = EnsureMount(root.transform, "NoteBack", new Vector3(centre.x, centre.y, centre.z - depth - 0.002f), Quaternion.Euler(0f, 180f, 0f));
                front.transform.SetParent(blocker, true);
                back.transform.SetParent(blocker, true);
            }

            EnsureMounts(root, new PaperMount[] { front, back }, "a note");
            return true;
        }

        /// <summary>
        /// The root's <see cref="PaperMounts"/>, offering stick-on and take-off for <paramref name="mounts"/>. With
        /// <paramref name="clickTakesOff"/> an empty-hand click takes a sheet off (a crate's slip); without, that's in the
        /// radial menu only, so the object's own click (a door opening) stays the default.
        /// </summary>
        public static PaperMounts EnsureMounts(GameObject root, PaperMount[] mounts, string noun, bool clickTakesOff = false)
        {
            if (!root.TryGetComponent(out PaperMounts target))
            {
                target = root.AddComponent<PaperMounts>();
            }

            // A parcel's note mount is another recipe's (EnsureParcelMount): it stays.
            PaperMount[] parcel = target.Mounts.Where(mount => mount != null && mount.OnParcel).ToArray();
            target.EditorSet(mounts.Concat(parcel).ToArray(), noun, clickTakesOff);
            return target;
        }

        /// <summary>A flat sheet or a bundle is held in the Pinch; a sheet turns it off while crumpled or folded (PaperForm).</summary>
        private static void EnsurePinch(GameObject root)
        {
            if (!root.TryGetComponent(out ItemHoldStyle hold))
            {
                hold = root.AddComponent<ItemHoldStyle>();
            }

            hold.SetStyle(HoldStyle.Pinch);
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
