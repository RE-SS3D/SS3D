#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Double doors: every skin's <c>AirlockDouble…</c> leaves from <c>SS13Airlocks.fbx</c> on a copy of
    /// <c>CivillianAirlock</c>, made two tiles wide. The tile covers its anchor and the tile toward its local -X
    /// (<see cref="TileObjectSo.GetGridOffsetList"/>), so everything shifts half a tile that way to sit over both,
    /// and the leaves slide about twice as far. Each double is a Double / Double Glass variant in its skin's family.
    /// </summary>
    public static partial class AirlockSkinSetup
    {
        private const string BaseController = DoorFolder + "AirlockAnimator.controller";
        private const string DoubleController = DoorFolder + "AirlockDoubleAnimator.overrideController";

        /// <summary>Half a tile toward local -X: the middle of the two tiles the door covers.</summary>
        private const float DoubleShift = -0.5f;

        /// <summary>A single leaf slides 0.45 m; a double leaf, about twice as wide, slides 0.95 m.</summary>
        private const float DoubleTravelScale = 0.95f / 0.45f;

        /// <summary>Prefab name: the single door's name plus <c>Double</c> (and <c>Glass</c>), Civilian's spelling kept.</summary>
        public static string DoublePrefabName(Skin skin, bool glass) =>
            (skin.Mesh == "Civilian" ? "CivillianAirlock" : skin.Label + "Airlock") + "Double" + (glass ? "Glass" : "");

        /// <summary>Tile name, beside the skin's <see cref="Skin.TileName"/> so the palette labels it Double.</summary>
        public static string DoubleTileName(Skin skin, bool glass) => "Airlock" + skin.Mesh + "Double" + (glass ? "Glass" : "");

        private static string DoubleLeafMesh(Skin skin, bool glass, char side) =>
            "AirlockDouble" + skin.Mesh + (glass ? "Glass" : "") + side;

        private static void BuildDoubles(Dictionary<string, Mesh> meshes, Material glassMaterial, TileObjectSo baseTile)
        {
            RuntimeAnimatorController controller = EnsureDoubleController();

            foreach (Skin skin in Skins)
            {
                foreach (bool glass in new bool[] { false, true })
                {
                    string name = DoublePrefabName(skin, glass);
                    string path = DoorFolder + name + ".prefab";
                    ExamineData examine = WireExamine(skin, glass, name, wide: true);
                    Mesh left = LeafMesh(meshes, DoubleLeafMesh(skin, glass, 'L'), glass, "AirlockDoubleEngineeringGlassL", name);
                    Mesh right = LeafMesh(meshes, DoubleLeafMesh(skin, glass, 'R'), glass, "AirlockDoubleEngineeringGlassR", name);
                    BuildPrefab(name, path, left, right, glass ? glassMaterial : null, skin.Access, examine,
                        root => Widen(root, controller));
                    RegisterTile(skin, glass, name, path, baseTile, DoubleTileName(skin, glass), width: 2);
                }
            }
        }

        private static void Widen(GameObject root, RuntimeAnimatorController controller)
        {
            // First: assigning a controller rebinds the animator, which writes back the leaf poses it captured.
            root.GetComponent<Animator>().runtimeAnimatorController = controller;

            Transform leftDoor = root.transform.Find("LeftDoor");
            Transform rightDoor = root.transform.Find("RightDoor");
            foreach (Transform leaf in new Transform[] { leftDoor, rightDoor })
            {
                // The animator writes the leaves' positions, so their rest pose moves in the clips too.
                leaf.localPosition = new Vector3(DoubleShift, 0f, 0f);
                Bounds mesh = leaf.GetComponent<MeshFilter>().sharedMesh.bounds;
                BoxCollider box = leaf.GetComponent<BoxCollider>();
                box.center = new Vector3(mesh.center.x, box.center.y, box.center.z);
                box.size = new Vector3(mesh.size.x, box.size.y, box.size.z);
            }

            // Panels at the leaves' outer edges, where the double model has its slots; notes stay mid-leaf.
            Shift(rightDoor.Find("RightPanel"), -0.5f);
            Shift(leftDoor.Find("LeftPanel"), 0.5f);
            Shift(rightDoor.Find("RightWires"), -0.5f);
            Shift(leftDoor.Find("LeftWires"), 0.5f);
            Shift(rightDoor.Find("NoteBack"), -0.25f);
            Shift(leftDoor.Find("NoteFront"), 0.25f);

            Transform lintel = root.transform.Find("Lintel");
            Shift(lintel, DoubleShift);
            BoxCollider lintelBox = lintel.GetComponent<BoxCollider>();
            lintelBox.size = new Vector3(lintelBox.size.x * 2f, lintelBox.size.y, lintelBox.size.z);

            // The proximity trigger also decides who stands in the doorway (AirLockOpener).
            BoxCollider trigger = root.GetComponent<BoxCollider>();
            trigger.center += new Vector3(DoubleShift, 0f, 0f);
            trigger.size += new Vector3(1f, 0f, 0f);

        }

        private static void Shift(Transform transform, float x)
        {
            if (transform != null)
                transform.localPosition += new Vector3(x, 0f, 0f);
        }

        /// <summary>The single door's controller with every clip swapped for its double copy.</summary>
        private static RuntimeAnimatorController EnsureDoubleController()
        {
            RuntimeAnimatorController baseController = DB.LoadAssetAtPath<RuntimeAnimatorController>(BaseController);
            AnimatorOverrideController controller = DB.LoadAssetAtPath<AnimatorOverrideController>(DoubleController);
            if (controller == null)
            {
                controller = new AnimatorOverrideController(baseController);
                DB.CreateAsset(controller, DoubleController);
            }

            controller.runtimeAnimatorController = baseController;
            List<KeyValuePair<AnimationClip, AnimationClip>> overrides = new();
            foreach (AnimationClip clip in baseController.animationClips)
                overrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(clip, DoubleClip(clip)));

            controller.ApplyOverrides(overrides);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        // AirlockOpening → AirlockDoubleOpening: the leaves rest half a tile over and slide twice as far.
        private static AnimationClip DoubleClip(AnimationClip source)
        {
            string name = source.name.Replace("Airlock", "AirlockDouble");
            string path = DoorFolder + name + ".anim";
            AnimationClip clip = DB.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                DB.CreateAsset(clip, path);
            }

            EditorUtility.CopySerialized(source, clip);
            clip.name = name;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.path is not ("LeftDoor" or "RightDoor") || binding.propertyName != "m_LocalPosition.x")
                    continue;

                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                Keyframe[] keys = curve.keys;
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].value = DoubleShift + keys[i].value * DoubleTravelScale;
                    keys[i].inTangent *= DoubleTravelScale;
                    keys[i].outTangent *= DoubleTravelScale;
                }

                curve.keys = keys;
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }

            EditorUtility.SetDirty(clip);
            return clip;
        }
    }
}
#endif
