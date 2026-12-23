#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Rendering;
using DB = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Gravity.Editor
{
    /// <summary>
    /// Tier-B recipe for the gravity generator (design gravity.md §5): SS3D-Art's <c>GravityGenerator</c> pillar, exported
    /// three times in a T round a centre by <c>Tools/export_gravity_generator.py</c>, on a 3 × 3 tile footprint. The
    /// footprint runs from the anchor tile toward local -X and -Z (<see cref="TileObjectSo.GetGridOffsetList"/>), so the mesh
    /// is moved a tile that way on both axes to sit over its middle. The core stands in the open middle: three rings of
    /// charge on a gimbal round a black hole (<c>Assets/Art/Graphics/Gravity</c>'s shaders), and a light.
    /// A copy of the gas pump stripped to its machine base, like the supermatter machines. Run by
    /// <see cref="GravityContentPrefabRecipes"/>. Idempotent.
    /// </summary>
    public static class GravityGeneratorPrefabSetup
    {
        public const string Name = "GravityGenerator";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/GasPump/GasPump.prefab";
        private const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/" + Name + ".prefab";
        private const string TilePath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/" + Name + ".asset";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Engineering/" + Name + ".asset";
        private const string Art = "Assets/Art/Models/Furniture/Machines/Engineering/";
        private const string Model = Art + Name + ".fbx";
        private const string MeshPath = Art + Name + "Mesh.asset";
        private const string Vfx = "Assets/Art/Graphics/Gravity/";
        private const string RingMeshPath = Vfx + "GravityRing.asset";
        private const string WellMeshPath = Vfx + "GravityWell.asset";
        private const string RingMaterialPath = Vfx + "GravityRing.mat";
        private const string WellMaterialPath = Vfx + "GravityWell.mat";
        private const string RingShader = "SS3D/Gravity/GravityRing";
        private const string WellShader = "SS3D/Gravity/GravityWell";

        /// <summary>How far round the core the black hole bends the scene, metres: past the rings, to the pillars' inner faces.</summary>
        private const float WellRadius = 1.1f;
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string EmissionMaterial = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";

        /// <summary>The footprint's middle from the anchor tile: a tile toward local -X and -Z.</summary>
        private static readonly Vector3 FootprintCentre = new(-1f, 0f, -1f);

        /// <summary>The model faces away from the machine's front as exported, so it is turned round its middle (owner, 2026-12-20).</summary>
        private const float ModelYaw = 180f;

        /// <summary>Height of the core between the pillars, level with their panels.</summary>
        private const float CoreHeight = 1f;

        /// <summary>Steps round each ring's circle.</summary>
        private const int RingSegments = 96;

        /// <summary>
        /// The rings, outermost first: radius (m), the tilt they start at, and their tumble (axis in their own frame, length
        /// degrees a second at full charge). The outer one stays clear of the pillars' inner faces, half a metre out.
        /// </summary>
        private static readonly (float Radius, Vector3 Tilt, Vector3 Tumble)[] Rings =
        {
            (0.44f, new Vector3(0f, 0f, 0f), new Vector3(38f, 0f, 0f)),
            (0.36f, new Vector3(0f, 0f, 60f), new Vector3(0f, 0f, -52f)),
            (0.28f, new Vector3(35f, 0f, 0f), new Vector3(70f, 0f, 0f)),
        };

        /// <summary>/tg/'s core overlay green, bright enough to bloom.</summary>
        private static readonly Color CoreColour = new(0.45f, 1f, 0.55f);

        private static readonly string[] Keep =
        {
            nameof(MeshFilter), nameof(MeshRenderer), "NetworkObject", "NetworkObserver", "Selectable", nameof(PlacedTileObject),
            nameof(BasicPowerConsumer), "ElectricDeviceAdjacencyConnector",
        };

        public static void SetupAll()
        {
            DB.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport);
            Mesh mesh = ImportedItemPrefab.BakeMesh(Model, Name, MeshPath, false, out _, out Material[] source);
            MoveOntoFootprint(mesh);
            CoreAssets core = CoreAssets.Ensure();

            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                StripTo(root, Keep);
                Wire(root, mesh, source, core);
                SerializedObject placed = new(root.GetComponent<PlacedTileObject>());
                placed.FindProperty("_asset").objectReferenceValue = null;
                placed.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = Name;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(database);

            TileObjectSo tile = ImportedItemPrefab.EnsureAsset<TileObjectSo>(TilePath);
            tile.PrefabAsset = reference;
            tile.layer = TileLayer.FurnitureBase;
            tile.width = 3;
            tile.height = 3;
            tile.placementYOffset = 0f;
            // /tg/: the generator is indestructible to everything but a devastating blast, which isn't built (gravity.md §6).
            tile.indestructible = true;
            tile.structuralDamageEnabled = false;
            tile.blocksWalls = true;
            tile.airtight = false;
            tile.blocksVision = false;
            tile.blocksWalkers = true;
            EditorUtility.SetDirty(tile);
            DB.SaveAssets();
        }

        private static void Wire(GameObject root, Mesh mesh, Material[] source, CoreAssets coreAssets)
        {
            Material[] materials = Palette(source, out int stripIndex);
            root.GetOrAdd<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = root.GetOrAdd<MeshRenderer>();
            renderer.sharedMaterials = materials;

            // One box over the three pillars and the core between them: the whole footprint blocks walkers anyway, and a
            // click anywhere on the machine opens its panel.
            BoxCollider box = root.GetOrAdd<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;

            SerializedObject power = new(root.GetComponent<BasicPowerConsumer>());
            power.FindProperty("_powerConsumption").floatValue = 0f;
            power.FindProperty("_channel").enumValueIndex = (int)PowerChannel.Environment;
            power.ApplyModifiedPropertiesWithoutUndo();

            Transform core = Child(root, "Core");
            core.localPosition = FootprintCentre + Vector3.up * CoreHeight;
            Transform gimbal = Child(core.gameObject, "Gimbal");
            Renderer[] rings = new Renderer[Rings.Length];
            Vector3[] tumble = new Vector3[Rings.Length];
            for (int i = 0; i < Rings.Length; i++)
            {
                Transform ring = Child(gimbal.gameObject, "Ring" + i);
                ring.localRotation = Quaternion.Euler(Rings[i].Tilt);
                ring.localScale = Vector3.one * Rings[i].Radius;
                rings[i] = Draw(ring.gameObject, coreAssets.RingMesh, coreAssets.RingMaterial);
                ring.gameObject.SetActive(false);
                tumble[i] = Rings[i].Tumble;
            }

            Transform well = Child(core.gameObject, "Well");
            Renderer wellRenderer = Draw(well.gameObject, coreAssets.WellMesh, coreAssets.WellMaterial);
            well.gameObject.SetActive(false);

            Light light = core.gameObject.GetOrAdd<Light>();
            light.type = LightType.Point;
            light.color = CoreColour;
            light.range = 4f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;

            SerializedObject generator = new(root.GetOrAdd<GravityGenerator>());
            generator.FindProperty("_core").objectReferenceValue = core;
            generator.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject view = new(root.GetOrAdd<GravityGeneratorView>());
            view.FindProperty("_renderer").objectReferenceValue = renderer;
            view.FindProperty("_stripMaterialIndex").intValue = stripIndex;
            view.FindProperty("_gimbal").objectReferenceValue = gimbal;
            SerializedProperty ringsProperty = view.FindProperty("_rings");
            SerializedProperty tumbleProperty = view.FindProperty("_ringTumble");
            ringsProperty.arraySize = rings.Length;
            tumbleProperty.arraySize = tumble.Length;
            for (int i = 0; i < rings.Length; i++)
            {
                ringsProperty.GetArrayElementAtIndex(i).objectReferenceValue = rings[i];
                tumbleProperty.GetArrayElementAtIndex(i).vector3Value = tumble[i];
            }

            view.FindProperty("_well").objectReferenceValue = wellRenderer;
            view.FindProperty("_light").objectReferenceValue = light;
            view.ApplyModifiedPropertiesWithoutUndo();

            root.GetOrAdd<GravityGeneratorInterfaceController>();
            ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.gravity_generator", ExaminePath, "Gravity Generator",
                "A device which produces a graviton field when set up. Its panel shows the charge; give it room, the field is heavy up close.");
        }

        /// <summary>Turns the baked model by <see cref="ModelYaw"/> round its middle, then moves it onto the footprint.</summary>
        private static void MoveOntoFootprint(Mesh mesh)
        {
            Quaternion turn = Quaternion.Euler(0f, ModelYaw, 0f);
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = (turn * vertices[i]) + FootprintCentre;

            Vector3[] normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++)
                normals[i] = turn * normals[i];

            Vector4[] tangents = mesh.tangents;
            for (int i = 0; i < tangents.Length; i++)
            {
                Vector3 along = turn * new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                tangents[i] = new Vector4(along.x, along.y, along.z, tangents[i].w);
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            if (tangents.Length > 0)
                mesh.tangents = tangents;

            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }

        /// <summary>The station palette per slot; the strips (the source's emission slot) get the emissive palette.</summary>
        private static Material[] Palette(Material[] source, out int stripIndex)
        {
            Material palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
            Material emission = DB.LoadAssetAtPath<Material>(EmissionMaterial);
            int strips = Array.FindIndex(source, m => m != null && m.name.Contains("Emission"));
            stripIndex = strips;
            return source.Select((_, i) => i == strips ? emission : palette).ToArray();
        }

        private static MeshRenderer Draw(GameObject go, Mesh mesh, Material material)
        {
            go.GetOrAdd<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.GetOrAdd<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        /// <summary>The core's meshes and materials, shared by every generator.</summary>
        private sealed class CoreAssets
        {
            public Mesh RingMesh;
            public Mesh WellMesh;
            public Material RingMaterial;
            public Material WellMaterial;

            public static CoreAssets Ensure()
            {
                CoreAssets assets = new()
                {
                    RingMesh = SaveMesh(RingMeshPath, BuildRing()),
                    WellMesh = SaveMesh(WellMeshPath, BuildWell()),
                    RingMaterial = EnsureMaterial(RingMaterialPath, RingShader),
                    WellMaterial = EnsureMaterial(WellMaterialPath, WellShader),
                };

                assets.RingMaterial.SetColor("_Color", CoreColour);
                assets.WellMaterial.SetColor("_Color", CoreColour);
                assets.WellMaterial.SetFloat("_Size", WellRadius);
                EditorUtility.SetDirty(assets.RingMaterial);
                EditorUtility.SetDirty(assets.WellMaterial);
                return assets;
            }

            /// <summary>
            /// The unit circle in XZ as a strip, two vertices per step at the same point (uv.y 0 and 1): the ring shader
            /// spreads them into a ribbon facing the camera, so the bounds are padded for its width.
            /// </summary>
            private static Mesh BuildRing()
            {
                const int count = (RingSegments + 1) * 2;
                Vector3[] vertices = new Vector3[count];
                Vector2[] uvs = new Vector2[count];
                int[] triangles = new int[RingSegments * 6];
                for (int i = 0; i <= RingSegments; i++)
                {
                    float u = (float)i / RingSegments;
                    float angle = u * 2f * Mathf.PI;
                    Vector3 point = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    vertices[i * 2] = point;
                    vertices[i * 2 + 1] = point;
                    uvs[i * 2] = new Vector2(u, 0f);
                    uvs[i * 2 + 1] = new Vector2(u, 1f);
                    if (i == RingSegments)
                        continue;

                    int t = i * 6;
                    int v = i * 2;
                    triangles[t] = v;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 1;
                    triangles[t + 4] = v + 3;
                    triangles[t + 5] = v + 2;
                }

                Mesh mesh = new() { name = "GravityRing", vertices = vertices, uv = uvs, triangles = triangles };
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(2.5f, 0.5f, 2.5f));
                return mesh;
            }

            /// <summary>A quad the well shader turns to the camera; padded bounds, as it isn't drawn where it sits.</summary>
            private static Mesh BuildWell()
            {
                Mesh mesh = new()
                {
                    name = "GravityWell",
                    vertices = new Vector3[] { new(-0.5f, -0.5f, 0f), new(0.5f, -0.5f, 0f), new(0.5f, 0.5f, 0f), new(-0.5f, 0.5f, 0f) },
                    uv = new Vector2[] { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) },
                    triangles = new int[] { 0, 2, 1, 0, 3, 2 },
                };
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * ((WellRadius * 2f) + 0.2f));
                return mesh;
            }

            private static Mesh SaveMesh(string path, Mesh built)
            {
                Mesh existing = DB.LoadAssetAtPath<Mesh>(path);
                if (existing == null)
                {
                    DB.CreateAsset(built, path);
                    return built;
                }

                existing.Clear();
                existing.vertices = built.vertices;
                existing.uv = built.uv;
                existing.triangles = built.triangles;
                existing.bounds = built.bounds;
                Object.DestroyImmediate(built);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            private static Material EnsureMaterial(string path, string shaderName)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                    throw new InvalidOperationException($"Shader {shaderName} not found; import {Vfx} first.");

                Material material = DB.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    DB.CreateAsset(material, path);
                }

                material.shader = shader;
                // The shader's own queue: the black hole before the rings.
                material.renderQueue = -1;
                return material;
            }
        }

        /// <summary>Drops child objects and every component not named in <paramref name="keep"/>; repeats for [RequireComponent] chains.</summary>
        private static void StripTo(GameObject root, string[] keep)
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                Object.DestroyImmediate(child.gameObject);

            HashSet<string> kept = new(keep) { nameof(Transform), nameof(BoxCollider), nameof(GravityGenerator),
                nameof(GravityGeneratorView), nameof(GravityGeneratorInterfaceController) };
            for (int pass = 0; pass < 8; pass++)
            {
                bool removed = false;
                Component[] components = root.GetComponents<Component>();
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    if (components[i] != null && !kept.Contains(components[i].GetType().Name))
                    {
                        Object.DestroyImmediate(components[i], true);
                        removed = true;
                    }
                }

                if (!removed)
                    break;
            }
        }

        private static Transform Child(GameObject root, string name)
        {
            Transform child = root.transform.Find(name);
            if (child != null)
                return child;

            child = new GameObject(name).transform;
            child.SetParent(root.transform, false);
            return child;
        }

        private static T GetOrAdd<T>(this GameObject go) where T : Component =>
            go.TryGetComponent(out T existing) ? existing : go.AddComponent<T>();
    }
}
#endif
