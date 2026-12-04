#if UNITY_EDITOR
using System;
using FishNet.Object;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Makes the flashlight work: adds <see cref="HandheldLight"/> and its visuals, wires the model, lens and light,
    /// and registers the switch clicks. Safe to run again; it overwrites the values it owns.
    /// </summary>
    public static class HandheldLightPrefabSetup
    {
        public const string FlashlightPath =
            "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/FlashlightBlue.prefab";

        private const string OffMaterialPath = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string OnMaterialPath = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";
        private const string OnSoundPath = "Assets/Art/Sound/Items/Functional/FlashlightOn.wav";
        private const string OffSoundPath = "Assets/Art/Sound/Items/Functional/FlashlightOff.wav";

        public static int SetupAll()
        {
            ImportedItemPrefab.RegisterSound(OnSoundPath);
            ImportedItemPrefab.RegisterSound(OffSoundPath);

            GameObject root = PrefabUtility.LoadPrefabContents(FlashlightPath);
            try
            {
                Transform model = Require(root.transform, "Flashlight");
                Transform bulb = Require(model, "FlashlightBulb");
                Light light = Require(bulb, "Light").GetComponent<Light>();

                SetupLight(light, bulb.GetComponent<MeshFilter>().sharedMesh.bounds);

                MeshRenderer lens = bulb.GetComponent<MeshRenderer>();
                Material off = DB.LoadAssetAtPath<Material>(OffMaterialPath);
                lens.sharedMaterial = off;

                // The visuals require HandheldLight, so adding them brings both.
                if (!root.TryGetComponent(out HandheldLightVisuals _))
                {
                    root.AddComponent<HandheldLightVisuals>();
                }

                SerializedObject visuals = new(root.GetComponent<HandheldLightVisuals>());
                visuals.FindProperty("_light").objectReferenceValue = light;
                visuals.FindProperty("_model").objectReferenceValue = model;
                visuals.FindProperty("_grip").objectReferenceValue = root.GetComponent<Item>().AttachmentPoint;
                visuals.FindProperty("_body").objectReferenceValue = model.GetComponent<MeshRenderer>();
                visuals.FindProperty("_lens").objectReferenceValue = lens;
                visuals.FindProperty("_lensOff").objectReferenceValue = off;
                visuals.FindProperty("_lensOn").objectReferenceValue = DB.LoadAssetAtPath<Material>(OnMaterialPath);
                visuals.ApplyModifiedPropertiesWithoutUndo();

                StorageContainerPrefabSetup.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, FlashlightPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DB.SaveAssets();
            return 1;
        }

        /// <summary>A warm spot just in front of the lens: a bright middle with a soft rim.</summary>
        private static void SetupLight(Light light, Bounds lensBounds)
        {
            light.transform.localPosition = new Vector3(lensBounds.center.x, lensBounds.center.y, lensBounds.max.z + 0.01f);
            light.transform.localRotation = Quaternion.identity;
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.95f, 0.78f);
            light.intensity = 3f;
            light.range = 9f;
            light.spotAngle = 62f;
            light.innerSpotAngle = 24f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 1f;
            light.shadowNearPlane = 0.2f;
            light.enabled = false;
        }

        private static Transform Require(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                throw new InvalidOperationException($"{FlashlightPath}: no '{name}' under '{parent.name}'");
            }

            return child;
        }
    }
}
#endif
