using System;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Bots;
using SS3D.Systems.Engineering;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md) for the MULEbot (bots.md): the one-tile model from
    /// Tools/export_mulebot.py, its cell slot, hatch, wires, screen and the bed a crate rides on. Safe to rerun; the profile
    /// is filled only when first made. The crate that sells it is SupplyCatalogSetup's.
    /// </summary>
    public static class MuleBotRecipe
    {
        private const string Folder = "Assets/Content/WorldObjects/Entities/Silicon/MuleBot";
        private const string ModelPath = "Assets/Art/Models/Entities/Sillicon/Robots/MuleBotMini.fbx";
        private const string CellPath = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCellHigh.prefab";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string Icon = "Assets/Art/Icons/External/delapouite/tracked-robot.svg";
        private const int Wheels = 6;

        /// <summary>Where the model's flat top is, m.</summary>
        private const float BedHeight = 0.444f;

        /// <summary>As big as the model but for its bumpers, so it goes through a one-tile door.</summary>
        private static readonly Vector3 Box = new(0.8f, 0.44f, 0.9f);

        [MenuItem("SS3D/NPC/Run MULEbot Recipe")]
        public static void Setup()
        {
            NpcActor bot = NpcPrefabBuilder.Build(new NpcPrefabSpec
            {
                Name = "MuleBot",
                Folder = Folder,
                ModelPath = ModelPath,
                CatalogId = BotSpawns.MulebotId,
                IconPath = Icon,
                ExamineKey = "mulebot",
                ExamineName = "MULEbot",
                ExamineDescription = "A Multiple Utility Load Effector bot.",
                Collider = NpcColliderShape.Capsule,
                InitProfile = InitProfile,
                BuildController = (controller, _, _) =>
                {
                    NpcPrefabBuilder.AddDriverParameters(controller);
                    controller.layers[0].stateMachine.AddState("Idle");
                },
                Extend = Extend,
            });
            Debug.Log($"[MuleBotRecipe] Built {bot.name}");
        }

        /// <summary>/tg/ <c>mulebot.dm</c>: 50 health, and it takes half of a blow and seven tenths of a burn.</summary>
        private static void InitProfile(NpcProfile profile)
        {
            profile.DisplayName = "MULEbot";
            profile.ProperName = false;
            profile.NavMode = NavMode.Walker;
            profile.Temperament = NpcTemperament.Timid;
            profile.Solid = true;
            profile.BreaksObstacles = false;
            profile.CountsTowardCap = false;
            profile.CountsTowardBotCap = true;
            profile.MaxHealth = 50f;
            profile.BruteTaken = 0.5f;
            profile.BurnTaken = 0.7f;
            profile.Stuns = false;
            profile.CruiseSpeed = 2.2f;
            profile.ChaseSpeed = 2.2f;
            profile.HoverHeight = 0f;
            profile.LowHoverHeight = 0f;
            profile.CorpseHeight = 0f;
            profile.BodyRadius = 0.4f;
            profile.RegenPerSecond = 0f;
            profile.AtmosDamagePerSecond = 0f;
            profile.StepChancePerSecond = 0f;
            profile.SpinChancePerSecond = 0f;
            profile.BarkChancePerSecond = 0f;
        }

        private static void Extend(GameObject root)
        {
            Transform visual = root.transform.Find("Visual");
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = ImportedItemPrefab.PaletteMaterials(renderer.sharedMaterials);
            }

            Object.DestroyImmediate(root.GetComponent<CapsuleCollider>());
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.size = Box;
            box.center = Vector3.up * (Box.y * 0.5f);

            MaintenancePanel hatch = root.AddComponent<MaintenancePanel>();
            MachineWiring wiring = root.AddComponent<MachineWiring>();
            Set(wiring, "_panel", hatch);
            SetValue(wiring, wires =>
            {
                wires.FindProperty("_kind").intValue = (int)WireKind.Mule;
                wires.FindProperty("_wireGroup").stringValue = BotSpawns.MulebotId;
            });
            SetValue(root.AddComponent<WirePanelController>(), panel =>
            {
                panel.FindProperty("_title").stringValue = "MULEbot";
                panel.FindProperty("_deviceKind").stringValue = "MULEbot";
            });

            MuleCell cell = root.AddComponent<MuleCell>();
            Set(cell, "_cellSlot", AddSlot(root));
            Set(cell, "_startingCell", Load<GameObject>(CellPath));

            Transform bed = new GameObject("Bed") { layer = root.layer }.transform;
            bed.SetParent(root.transform, false);
            bed.localPosition = Vector3.up * BedHeight;
            Set(root.AddComponent<MuleLoad>(), "_bed", bed);
            root.AddComponent<MuleControls>();

            MuleMind mind = root.AddComponent<MuleMind>();
            Set(mind, "_sensor", Load<ObjectAssetReference>(References + "ProximitySensor.asset"));
            Set(mind, "_rod", Load<ObjectAssetReference>(References + "SteelRod.asset"));
            Set(mind, "_cable", Load<ObjectAssetReference>(References + "ElectricalCable.asset"));
            root.AddComponent<MuleTraffic>();

            Transform[] wheels = Enumerable.Range(0, Wheels).Select(index => Part(visual, "Wheel" + index)).ToArray();
            SetValue(root.AddComponent<MuleLook>(), look =>
            {
                SerializedProperty list = look.FindProperty("_wheels");
                list.arraySize = wheels.Length;
                for (int i = 0; i < wheels.Length; i++)
                {
                    list.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
                }
            });

            root.AddComponent<MulePanel>();
            root.AddComponent<MachinePanelInterfaceController>();
        }

        /// <summary>One cell, out of sight behind the hatch. What it starts with is packed when it spawns, so it isn't saved.</summary>
        private static AttachedContainer AddSlot(GameObject root)
        {
            GameObject holder = new("CellSlot") { layer = root.layer };
            holder.transform.SetParent(root.transform, false);
            holder.transform.localPosition = Vector3.up * (Box.y * 0.5f);
            AttachedContainer slot = holder.AddComponent<AttachedContainer>();
            SetValue(slot, so =>
            {
                so.FindProperty("_size").vector2IntValue = Vector2Int.one;
                so.FindProperty("_attachItems").boolValue = true;
                so.FindProperty("_hideItems").boolValue = true;
                so.FindProperty("_isInteractive").boolValue = false;
                so.FindProperty("_hasUi").boolValue = false;
                so.FindProperty("_hasCustomInteraction").boolValue = false;
                so.FindProperty("_hasCustomDisplay").boolValue = false;
                so.FindProperty("_isOpenable").boolValue = false;
                so.FindProperty("_saveContents").boolValue = false;
                so.FindProperty("_type").intValue = (int)ContainerType.None;
                so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Small;
                so.FindProperty("_maxWeight").floatValue = 1f;
            });
            return slot;
        }

        private static void Set(Object target, string field, Object value) =>
            SetValue(target, so => so.FindProperty(field).objectReferenceValue = value);

        private static void SetValue(Object target, Action<SerializedObject> set)
        {
            SerializedObject so = new(target);
            set(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Part(Transform visual, string name)
        {
            Transform found = Array.Find(visual.GetComponentsInChildren<Transform>(true), part => part.name == name);
            return found != null ? found : throw new InvalidOperationException($"{ModelPath} has no part called {name}");
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new InvalidOperationException("Missing asset: " + path);
        }
    }
}
