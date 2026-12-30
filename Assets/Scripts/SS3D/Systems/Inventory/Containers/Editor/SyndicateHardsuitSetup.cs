#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Localization;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Import adaptation and content recipe for the Drive hardsuit. After a re-export, <see cref="BakeMeshes"/> (which
    /// the human model export runs) takes the new art into the meshes and leaves the prefabs alone; <see cref="SetupAll"/>
    /// also rebuilds the prefabs from their templates, keeping the poses set in the Item Pose Editor (<see cref="TunedItemPoses"/>).
    /// The Atmospherics, Engineering and Medical hardsuits are authored prefabs that no recipe writes; after a re-export
    /// <see cref="BakeMeshes"/> rebakes their meshes too.
    /// </summary>
    public static class SyndicateHardsuitSetup
    {
        public const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string Art = "Assets/Art/Models/Items/Clothing/Syndicate/";

        /// <summary>The hardsuit, helmet and magboots, written by Tools/human/export_human.py from the human blend.</summary>
        public const string Model = Art + "SyndicateHardsuit.fbx";

        private const string ClothingArt = "Assets/Art/Models/Items/Clothing/";

        private static readonly string[] DepartmentSets = { "Atmos", "Engineer", "Medical" };

        /// <summary>The department hardsuits' files, which export_human.py writes beside <see cref="Model"/>.</summary>
        public static IEnumerable<string> DepartmentModels => DepartmentSets.Select(ModelOf);

        private static string ModelOf(string set) => ClothingArt + set + "/" + set + "Hardsuit.fbx";
        private const string Clothing = "Assets/Content/WorldObjects/Items/Clothing/";
        private const string Suit = "SyndicateHardsuit";
        private const string Helmet = "SyndicateHardsuitHelmet";
        private const string Magboots = "SyndicateMagboots";

        /// <summary>
        /// Bakes every hardsuit set's worn and preview meshes from its FBX into the assets the prefabs already use, and
        /// leaves the prefabs as they are, with the hold points tuned on them.
        /// </summary>
        public static int BakeMeshes() => BakeMeshes("Syndicate") + DepartmentSets.Sum(BakeMeshes);

        private static int BakeMeshes(string set)
        {
            string art = ClothingArt + set + "/";
            string suit = set + "Hardsuit", helmet = suit + "Helmet", magboots = set + "Magboots";
            GameObject model = LoadModel(ModelOf(set));
            SkinnedMeshRenderer target = BodyRenderer();
            ShapedMeshes(model, target, art, suit);
            ShapedMeshes(model, target, art, helmet);
            MagbootMeshes(model, target, art, magboots);
            DB.SaveAssets();
            // As in ClothingImportSetup: the editor's loaded prefabs can keep pointing at the replaced meshes until reimported.
            foreach (string name in new[] { suit, helmet, magboots })
                DB.ImportAsset(Clothing + name + ".prefab", ImportAssetOptions.ForceUpdate);
            return 3;
        }

        /// <summary>Human's torso renderer, whose bones every worn mesh is remapped onto.</summary>
        internal static SkinnedMeshRenderer BodyRenderer() =>
            DB.LoadAssetAtPath<GameObject>(HumanPath).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "HumanTorso");

        private static GameObject LoadModel(string path)
        {
            var model = DB.LoadAssetAtPath<GameObject>(path);
            if (model == null) throw new InvalidOperationException($"Missing hardsuit FBX ({path}); run Tools/human/export_human_to_unity.py");
            return model;
        }

        /// <summary>The worn mesh on Human's bones and the worn shape baked for the hand, floor and icon.</summary>
        private static (Mesh Worn, Mesh Preview) ShapedMeshes(GameObject model, SkinnedMeshRenderer target, string art, string name)
        {
            var source = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == name);
            return (SaveMesh(AdaptMesh(source, target), art + name + "Worn.asset"),
                SaveMesh(BakePreview(model, source, name + "Preview"), art + name + "Preview.asset"));
        }

        /// <summary>The pair in the FBX as a worn mesh per side.</summary>
        private static (Mesh Left, Mesh Right) MagbootMeshes(GameObject model, SkinnedMeshRenderer target, string art, string magboots)
        {
            var source = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == magboots);
            bool[] left = source.sharedMesh.boneWeights.Select(w => source.bones[w.boneIndex0].name.EndsWith("_l")).ToArray();
            var adapted = AdaptMesh(source, target);
            var leftMesh = SaveMesh(KeepVertices(adapted, i => left[i], magboots + "WornLeft"), art + magboots + "WornLeft.asset");
            var rightMesh = SaveMesh(KeepVertices(adapted, i => !left[i], magboots + "WornRight"), art + magboots + "WornRight.asset");
            UnityEngine.Object.DestroyImmediate(adapted);
            return (leftMesh, rightMesh);
        }

        /// <summary>
        /// Puts the jetpack on the suit and the lamp on the helmet (the gear switches of <c>armor.md</c> §6), and leaves
        /// everything else on the two prefabs as it is. <see cref="SetupAll"/> does the same when it rebuilds them. Returns
        /// how many prefabs it changed.
        /// </summary>
        public static int WireGear() =>
            (AddGearMarker<JetpackItemExtension>(Clothing + Suit + ".prefab") ? 1 : 0)
            + (AddGearMarker<HelmetLightItemExtension>(Clothing + Helmet + ".prefab") ? 1 : 0);

        private static bool AddGearMarker<T>(string path) where T : Component
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<T>() != null) return false;
                root.AddComponent<T>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Builds the meshes and prefabs from their templates; a rebuild keeps each prefab's tuned poses.</summary>
        public static int SetupAll()
        {
            GameObject model = LoadModel(Model);
            SkinnedMeshRenderer target = BodyRenderer();
            var palette = DB.LoadAssetAtPath<Material>("Assets/Content/WorldObjects/World/Materials/Palette.mat");
            const string emissionPath = Art + "SyndicateEmission.mat";
            var emission = DB.LoadAssetAtPath<Material>(emissionPath);
            if (emission == null)
            {
                emission = new Material(palette);
                DB.CreateAsset(emission, emissionPath);
            }
            emission.SetTexture("_EmissionMap", palette.GetTexture("_MainTex"));
            emission.SetColor("_EmissionColor", Color.white);
            EditorUtility.SetDirty(emission);
            var materials = new[] { palette, emission };
            var trait = EnsureAsset<Trait>("Assets/Content/Data/Traits/Wearables/ExoSuit.asset");
            var filter = EnsureAsset<Filter>("Assets/Content/Data/Filters/Wearables/ExoSuit.asset");
            var filterSo = new SerializedObject(filter);
            var accepted = filterSo.FindProperty("acceptedTraits");
            accepted.arraySize = 1;
            accepted.GetArrayElementAtIndex(0).objectReferenceValue = trait;
            filterSo.FindProperty("deniedTraits").arraySize = 0;
            filterSo.ApplyModifiedPropertiesWithoutUndo();
            var helmet = Build(model, target, Helmet, null, "TruckerCap", ClothType.Head,
                DB.LoadAssetAtPath<Trait>("Assets/Content/Data/Traits/Wearables/Hat.asset"), materials);
            var suit = Build(model, target, Suit, "SyndicateHardsuitItem", "JumpsuitGrey", ClothType.ExoSuit, trait, materials, helmet);
            var magboot = BuildMagboot(model, target, materials);
            var loadout = DB.LoadAssetAtPath<RoleLoadout>("Assets/Content/Data/Roles/Loadouts/OperativeLoadout.asset");
            loadout.EquipmentAssets[ContainerType.ExoSuit] = suit;
            loadout.EquipmentAssets.Remove(ContainerType.Head);
            loadout.EquipmentAssets[ContainerType.ShoeLeft] = magboot;
            EditorUtility.SetDirty(loadout);
            DB.SaveAssets();
            return 3;
        }

        internal static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            var asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>
        /// Writes standard full-coverage occlusion onto a hardsuit suit (<see cref="ClothType.ExoSuit"/>)
        /// or enclosed hardsuit helmet (<see cref="ClothType.Head"/>). Reusable by future hardsuit recipes.
        /// </summary>
        internal static void ApplyHardsuitOcclusion(SerializedObject clothSo, ClothType type)
        {
            string[] hiddenRenderers = type == ClothType.ExoSuit ? Cloth.HardsuitBodyRenderers : Array.Empty<string>();
            SerializedProperty occludedRenderers = clothSo.FindProperty("_occludedBodyRenderers");
            occludedRenderers.arraySize = hiddenRenderers.Length;
            for (int i = 0; i < hiddenRenderers.Length; i++)
                occludedRenderers.GetArrayElementAtIndex(i).stringValue = hiddenRenderers[i];

            ClothType[] hiddenSlots = type switch
            {
                ClothType.ExoSuit => Cloth.HardsuitOccludedClothTypes,
                ClothType.Head => Cloth.HardsuitHelmetOccludedClothTypes,
                _ => Array.Empty<ClothType>(),
            };
            SerializedProperty occludedSlots = clothSo.FindProperty("_occludedClothTypes");
            occludedSlots.arraySize = hiddenSlots.Length;
            for (int i = 0; i < hiddenSlots.Length; i++)
                occludedSlots.GetArrayElementAtIndex(i).intValue = (int)hiddenSlots[i];

            clothSo.FindProperty("_hidesFacialStyle").boolValue = type == ClothType.Head;
        }

        /// <summary>Wires an integrated deployable helmet onto a hardsuit prefab. Reusable by future hardsuit recipes.</summary>
        internal static void WireIntegratedHelmet(GameObject suitRoot, ObjectAssetReference helmetAsset, bool startsDeployedOnLoadout = true)
        {
            var integrated = suitRoot.GetComponent<IntegratedHelmetItemExtension>();
            if (integrated == null) integrated = suitRoot.AddComponent<IntegratedHelmetItemExtension>();
            var so = new SerializedObject(integrated);
            so.FindProperty("_helmetAsset").objectReferenceValue = helmetAsset;
            so.FindProperty("_startsDeployedOnLoadout").boolValue = startsDeployedOnLoadout;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Marks a helmet prefab as physically part of its hardsuit (non-removable, non-spawnable).</summary>
        internal static void WireSuitBoundItem(GameObject helmetRoot)
        {
            if (helmetRoot.GetComponent<SuitBoundItem>() == null) helmetRoot.AddComponent<SuitBoundItem>();
        }

        private static ObjectAssetReference Build(GameObject model, SkinnedMeshRenderer target, string name,
            string foldedName, string template, ClothType type, Trait trait, Material[] materials,
            ObjectAssetReference integratedHelmet = null)
        {
            (Mesh mesh, Mesh preview) = ShapedMeshes(model, target, Art, name);
            TunedItemPoses poses = TunedItemPoses.Read(Clothing + name + ".prefab");
            var reference = EnsurePrefab(name, template, out string path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                // A helmet does not fold, so it looks the same on the head, in the hand and on the floor.
                var folded = foldedName != null
                    ? model.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == foldedName)
                    : null;
                ReplaceShapes(root, preview, folded != null ? folded.sharedMesh : preview, folded != null ? folded.transform : root.transform,
                    materials, out var worn, out var world, out var attachment);
                // The folded pile lies flat; hold it on edge against the leg rather than as a tray across the body.
                if (folded != null) attachment.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var item = root.GetComponent<Item>();
                var itemSo = new SerializedObject(item);
                itemSo.FindProperty("_name").stringValue = type == ClothType.Head ? "Syndicate Hardsuit Helmet" : "Syndicate Hardsuit";
                itemSo.FindProperty("_asset").objectReferenceValue = reference;
                itemSo.FindProperty("_weight").floatValue = ItemSizeWeightTable.WeightOf("Clothing/" + name);
                itemSo.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf("Clothing/" + name);
                var traits = itemSo.FindProperty("_startingTraits"); traits.arraySize = 1; traits.GetArrayElementAtIndex(0).objectReferenceValue = trait;
                itemSo.FindProperty("AttachmentPoint").objectReferenceValue = attachment.transform;
                itemSo.FindProperty("AttachmentPointAlt").objectReferenceValue = attachment.transform;
                itemSo.ApplyModifiedPropertiesWithoutUndo();
                var cloth = root.GetComponent<Cloth>();
                if (cloth == null) cloth = root.AddComponent<Cloth>();
                var so = new SerializedObject(cloth);
                var list = so.FindProperty("_clothMeshes._list"); list.arraySize = 1;
                list.GetArrayElementAtIndex(0).FindPropertyRelative("_key").intValue = (int)type;
                list.GetArrayElementAtIndex(0).FindPropertyRelative("_value").objectReferenceValue = mesh;
                var mats = so.FindProperty("_wornMaterials"); mats.arraySize = materials.Length;
                for (int i = 0; i < materials.Length; i++) mats.GetArrayElementAtIndex(i).objectReferenceValue = materials[i];
                ApplyHardsuitOcclusion(so, type);
                so.ApplyModifiedPropertiesWithoutUndo();
                WirePresentation(root, world, worn);
                var armor = root.GetComponent<ArmorItemExtension>();
                if (armor == null) armor = root.AddComponent<ArmorItemExtension>();
                so = new SerializedObject(armor);
                so.FindProperty("_profile.BruteAbsorption").floatValue = 8f;
                so.FindProperty("_profile.BurnAbsorption").floatValue = 5f;
                so.FindProperty("_profile.MaxIntegrity").floatValue = type == ClothType.Head ? 80f : 160f;
                so.FindProperty("_profile.CoveredZones").intValue = (int)(type == ClothType.Head ? BodyZoneMask.Head : ArmorProfile.SecurityJumpsuit.CoveredZones);
                so.FindProperty("_profile.BlocksStun").boolValue = true;
                so.FindProperty("_profile.BombArmor").floatValue = 0.35f;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (root.GetComponent<SealedGearItemExtension>() == null) root.AddComponent<SealedGearItemExtension>();
                if (type == ClothType.ExoSuit && integratedHelmet != null) WireIntegratedHelmet(root, integratedHelmet);
                else if (type == ClothType.Head) WireSuitBoundItem(root);
                if (type == ClothType.ExoSuit && root.GetComponent<JetpackItemExtension>() == null) root.AddComponent<JetpackItemExtension>();
                else if (type == ClothType.Head && root.GetComponent<HelmetLightItemExtension>() == null) root.AddComponent<HelmetLightItemExtension>();
                WireExamine(root, name, type == ClothType.Head ? "syndicate_hardsuit_helmet" : "syndicate_hardsuit");
                poses?.Apply(root, attachment.transform);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            RegisterItem(reference, path, name);
            return reference;
        }

        /// <summary>One Item is the whole pair, like every shoe; the pair in the FBX becomes a mesh per side.</summary>
        private static ObjectAssetReference BuildMagboot(GameObject model, SkinnedMeshRenderer target, Material[] materials)
        {
            const string name = Magboots;
            (Mesh leftMesh, Mesh rightMesh) = MagbootMeshes(model, target, Art, Magboots);
            TunedItemPoses poses = TunedItemPoses.Read(Clothing + name + ".prefab");
            var reference = EnsurePrefab(name, "ShoeJackboots", out string path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                // The worn stance puts the boots in line with the icon camera, so both forms use the item pose.
                var item = model.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == name + "Item");
                ReplaceShapes(root, item.sharedMesh, item.sharedMesh, item.transform, materials, out var worn, out var world, out var attachment);
                worn.transform.SetLocalPositionAndRotation(world.transform.localPosition, world.transform.localRotation);
                worn.transform.localScale = world.transform.localScale;

                var itemSo = new SerializedObject(root.GetComponent<Item>());
                itemSo.FindProperty("_name").stringValue = "Syndicate Magboots";
                itemSo.FindProperty("_asset").objectReferenceValue = reference;
                itemSo.FindProperty("_weight").floatValue = ItemSizeWeightTable.WeightOf("Clothing/" + name);
                itemSo.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf("Clothing/" + name);
                itemSo.FindProperty("AttachmentPoint").objectReferenceValue = attachment.transform;
                itemSo.FindProperty("AttachmentPointAlt").objectReferenceValue = attachment.transform;
                itemSo.ApplyModifiedPropertiesWithoutUndo();

                var so = new SerializedObject(root.GetComponent<Cloth>());
                var list = so.FindProperty("_clothMeshes._list");
                list.arraySize = 2;
                list.GetArrayElementAtIndex(0).FindPropertyRelative("_key").intValue = (int)ClothType.ShoeLeft;
                list.GetArrayElementAtIndex(0).FindPropertyRelative("_value").objectReferenceValue = leftMesh;
                list.GetArrayElementAtIndex(1).FindPropertyRelative("_key").intValue = (int)ClothType.ShoeRight;
                list.GetArrayElementAtIndex(1).FindPropertyRelative("_value").objectReferenceValue = rightMesh;
                var mats = so.FindProperty("_wornMaterials");
                mats.arraySize = materials.Length;
                for (int i = 0; i < materials.Length; i++) mats.GetArrayElementAtIndex(i).objectReferenceValue = materials[i];
                so.ApplyModifiedPropertiesWithoutUndo();

                WirePresentation(root, world, worn);
                if (root.GetComponent<MagbootItemExtension>() == null) root.AddComponent<MagbootItemExtension>();
                WireExamine(root, name, "syndicate_magboots");
                poses?.Apply(root, attachment.transform);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            RegisterItem(reference, path, name);
            return reference;
        }

        internal static ObjectAssetReference EnsurePrefab(string name, string template, out string path)
        {
            path = Clothing + name + ".prefab";
            if (DB.LoadAssetAtPath<GameObject>(path) == null)
                DB.CopyAsset(Clothing + template + ".prefab", path);
            var reference = EnsureAsset<ObjectAssetReference>("Assets/Content/Data/ObjectAssetReferences/" + name + ".asset");
            reference.Id = DB.AssetPathToGUID(path);
            reference.Database = "c2644d7b34e956743a0bc485e7ca5e37";
            EditorUtility.SetDirty(reference);
            return reference;
        }

        internal static void RegisterItem(ObjectAssetReference reference, string path, string name)
        {
            var db = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Items.asset");
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            settings.CreateOrMoveEntry(reference.Id, db.AssetGroup).address = name;
            db.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(db);
        }

        /// <summary>Retains root physics/network/item; replaces the template's visual and attachment children.</summary>
        internal static void ReplaceShapes(GameObject root, Mesh preview, Mesh worldMesh, Transform worldPose, Material[] materials,
            out GameObject worn, out GameObject world, out GameObject attachment)
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            foreach (var collider in root.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(collider);
            // Some templates draw on their root, and that mesh would stay on over the new shapes.
            foreach (var renderer in root.GetComponents<MeshRenderer>()) UnityEngine.Object.DestroyImmediate(renderer);
            foreach (var filter in root.GetComponents<MeshFilter>()) UnityEngine.Object.DestroyImmediate(filter);
            worn = new GameObject("WornShape");
            worn.transform.SetParent(root.transform, false);
            worn.AddComponent<MeshFilter>().sharedMesh = preview;
            worn.AddComponent<MeshRenderer>().sharedMaterials = materials;
            world = new GameObject("WorldShape"); world.transform.SetParent(root.transform, false);
            world.transform.localScale = worldPose.lossyScale;
            world.transform.localRotation = worldPose.rotation;
            world.AddComponent<MeshFilter>().sharedMesh = worldMesh;
            var worldRenderer = world.AddComponent<MeshRenderer>(); worldRenderer.sharedMaterials = materials;
            world.transform.position -= worldRenderer.bounds.center - root.transform.position;
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.zero; box.size = worldRenderer.bounds.size;
            attachment = new GameObject("Attachment"); attachment.transform.SetParent(root.transform, false);
        }

        /// <summary>The template's key names the template, so each piece gets its own. Text lives in ExamineIdentificationKeySetup.</summary>
        internal static void WireExamine(GameObject root, string name, string key)
        {
            var data = EnsureAsset<ExamineData>("Assets/Content/Data/Examine/String/Items/Clothing/" + name + ".asset");
            data.Name = new LocalizedString("Examine", "items.clothing." + key + ".name");
            data.Description = new LocalizedString("Examine", "items.clothing." + key + ".desc");
            EditorUtility.SetDirty(data);
            var examine = new SerializedObject(root.GetComponent<SimpleExaminable>());
            examine.FindProperty("key").objectReferenceValue = data;
            examine.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void WirePresentation(GameObject root, GameObject world, GameObject worn)
        {
            var presentation = root.GetComponent<ClothingItemPresentation>();
            if (presentation == null) presentation = root.AddComponent<ClothingItemPresentation>();
            var so = new SerializedObject(presentation);
            so.FindProperty("_worldRoot").objectReferenceValue = world;
            so.FindProperty("_wornShapedRoot").objectReferenceValue = worn;
            so.ApplyModifiedPropertiesWithoutUndo(); worn.SetActive(false);
        }

        internal static Mesh BakePreview(GameObject model, SkinnedMeshRenderer source, string name)
        {
            var baked = new Mesh(); source.BakeMesh(baked);
            baked.name = name;
            // BakeMesh is in source local coordinates (FBX units); adapt the display into metres.
            var previewVertices = baked.vertices;
            for (int i = 0; i < previewVertices.Length; i++) previewVertices[i] = model.transform.worldToLocalMatrix.MultiplyPoint3x4(source.transform.TransformPoint(previewVertices[i]));
            baked.vertices = previewVertices; baked.RecalculateBounds(); baked.RecalculateNormals();
            return baked;
        }

        /// <summary>
        /// Writes the mesh asset, replacing any earlier one, and returns the asset as loaded from that path; assign that
        /// one, never <paramref name="built"/>. CreateAsset over the path keeps the GUID, but replacing a loaded asset can
        /// leave the passed-in object dead in memory. Copying onto the loaded mesh with CopySerialized instead left its
        /// GPU data stale for the rest of the editor session, so a skinned renderer drew nothing until a restart.
        /// </summary>
        internal static Mesh SaveMesh(Mesh built, string path)
        {
            DB.CreateAsset(built, path);
            return DB.LoadAssetAtPath<Mesh>(path);
        }

        /// <summary>Copies the triangles whose corners all pass, keeping submeshes, skinning and vertex order.</summary>
        internal static Mesh KeepVertices(Mesh mesh, Func<int, bool> keep, string name)
        {
            int[] remap = new int[mesh.vertexCount];
            int kept = 0;
            for (int i = 0; i < remap.Length; i++) remap[i] = keep(i) ? kept++ : -1;
            T[] Pick<T>(T[] all) => all.Length == 0 ? all : all.Where((_, i) => remap[i] >= 0).ToArray();

            var part = new Mesh { name = name };
            part.vertices = Pick(mesh.vertices);
            part.normals = Pick(mesh.normals);
            part.tangents = Pick(mesh.tangents);
            part.uv = Pick(mesh.uv);
            part.boneWeights = Pick(mesh.boneWeights);
            part.bindposes = mesh.bindposes;
            part.subMeshCount = mesh.subMeshCount;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] triangles = mesh.GetTriangles(sub);
                var indices = new System.Collections.Generic.List<int>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    if (remap[triangles[i]] >= 0 && remap[triangles[i + 1]] >= 0 && remap[triangles[i + 2]] >= 0)
                        indices.AddRange(new[] { remap[triangles[i]], remap[triangles[i + 1]], remap[triangles[i + 2]] });
                }
                part.SetTriangles(indices, sub);
            }
            part.RecalculateBounds();
            return part;
        }

        /// <summary>
        /// The source mesh on the target's bones, in the target's bind space. The two spaces can differ in scale (the
        /// Syndicate suit's is 0.87 of Human's), so the body sliders' offsets are carried over with the vertices.
        /// </summary>
        internal static Mesh AdaptMesh(SkinnedMeshRenderer source, SkinnedMeshRenderer target)
        {
            var mesh = UnityEngine.Object.Instantiate(source.sharedMesh);
            mesh.name = source.name + "Worn";
            // Every influence, not the legacy four: the radiation gear is exported with up to 12 per vertex.
            BoneWeight1[] weights = mesh.GetAllBoneWeights().ToArray();
            byte[] counts = mesh.GetBonesPerVertex().ToArray();
            var map = source.bones.Select(b => {
                var bone = b;
                while (bone != null && !target.bones.Any(t => t.name == bone.name)) bone = bone.parent;
                if (bone == null) throw new InvalidOperationException("Unmapped bone " + b.name);
                return Array.FindIndex(target.bones, t => t.name == bone.name);
            }).ToArray();
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var transforms = source.bones.Select((b, i) => target.sharedMesh.bindposes[map[i]].inverse * source.sharedMesh.bindposes[i]).ToArray();
            // How each vertex goes from one bind space to the other: its bones' moves, blended by weight.
            var carry = new Matrix4x4[vertices.Length];
            int start = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                for (int j = start; j < start + counts[i]; j++)
                {
                    BoneWeight1 w = weights[j];
                    for (int cell = 0; cell < 16; cell++) carry[i][cell] += transforms[w.boneIndex][cell] * w.weight;
                    w.boneIndex = map[w.boneIndex];
                    weights[j] = w;
                }
                start += counts[i];
            }
            CarryBlendShapes(mesh, carry, normals);
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = carry[i].MultiplyPoint3x4(vertices[i]);
                normals[i] = carry[i].MultiplyVector(normals[i]).normalized;
            }
            mesh.vertices = vertices; mesh.normals = normals;
            using (var perVertex = new Unity.Collections.NativeArray<byte>(counts, Unity.Collections.Allocator.Temp))
            using (var all = new Unity.Collections.NativeArray<BoneWeight1>(weights, Unity.Collections.Allocator.Temp))
                mesh.SetBoneWeights(perVertex, all);
            mesh.bindposes = target.sharedMesh.bindposes;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Rewrites the blend shapes with each vertex's offsets carried over by its matrix. <paramref name="normals"/> are
        /// the mesh's own, before the move: a normal is unit length again after it, so its offset loses the scale too.
        /// </summary>
        private static void CarryBlendShapes(Mesh mesh, Matrix4x4[] carry, Vector3[] normals)
        {
            float[] scale = normals.Select((n, i) => Mathf.Max(carry[i].MultiplyVector(n).magnitude, 1e-6f)).ToArray();
            var frames = new System.Collections.Generic.List<(string Name, float Weight, Vector3[] Move, Vector3[] Turn, Vector3[] Tangent)>();
            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            {
                for (int frame = 0; frame < mesh.GetBlendShapeFrameCount(shape); frame++)
                {
                    var move = new Vector3[carry.Length];
                    var turn = new Vector3[carry.Length];
                    var tangent = new Vector3[carry.Length];
                    mesh.GetBlendShapeFrameVertices(shape, frame, move, turn, tangent);
                    for (int i = 0; i < carry.Length; i++)
                    {
                        move[i] = carry[i].MultiplyVector(move[i]);
                        turn[i] = carry[i].MultiplyVector(turn[i]) / scale[i];
                    }
                    frames.Add((mesh.GetBlendShapeName(shape), mesh.GetBlendShapeFrameWeight(shape, frame), move, turn, tangent));
                }
            }
            mesh.ClearBlendShapes();
            foreach (var frame in frames) mesh.AddBlendShapeFrame(frame.Name, frame.Weight, frame.Move, frame.Turn, frame.Tangent);
        }
    }
}
#endif
