using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>
    /// The Unity half of the human model export (tier B, rerunnable). <c>Tools/human/export_human_to_unity.py</c> writes
    /// <c>Human.fbx</c>, the outfit files and the files of unskinned meshes (hair, the folded starter jumpsuits, the gib
    /// chunks) from SS3D-Art's human blend and then runs this; after copying exports in by hand, run it from the menu. It reimports them and checks what the game relies on: a valid humanoid
    /// avatar, every skinned mesh in <c>Human.fbx</c> on <c>Human.prefab</c>'s bones in their order (so a clothing mesh can be swapped
    /// onto the body's renderer), every outfit mesh on bones the body has, and every reference into the files from a
    /// prefab, scene or asset still resolving (they find meshes by name). Only then does it rebuild what is made from
    /// them: the gib parts (<see cref="BodyPartBakeRecipe"/>), the grey jumpsuit's ankle meshes
    /// (<see cref="ClothingPrefabSetup"/>) and the outfit meshes (<see cref="ClothingImportSetup.BakeMeshes"/>,
    /// <see cref="SyndicateHardsuitSetup.BakeMeshes"/>), which keep the outfit prefabs and the hold points tuned on them.
    /// The report also names meshes added, removed or moved since the last import.
    /// </summary>
    public static class HumanModelImport
    {
        public const string Model = "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx";

        /// <summary>How a report starts when a check failed and nothing was rebuilt.</summary>
        public const string Stopped = "Stopped: ";

        private const string HumanPrefab = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>One unskinned file per hair and beard style, which the style prefabs draw: the export's HAIR_FILES.</summary>
        public const string HairFolder = "Assets/Art/Models/Entities/Humanoids/Human/Hair";

        // The export's other files of unskinned meshes, its STATIC_FILES.
        private static readonly string[] StaticModels =
        {
            "Assets/Art/Models/Items/Clothing/JumpsuitsFolded.fbx",
            "Assets/Art/Models/Entities/Humanoids/Human/GibChunks.fbx",
        };

        // The body renderer whose bone list every skinned mesh must match.
        private const string BoneSource = "HumanTorso";

        // The model's prefab object: a prefab nesting the model names it, but the import doesn't list it.
        private const long ModelPrefabId = 100100000;

        // How far a mesh's bounds may shift between imports before the report names it, in metres.
        private const float MoveTolerance = 0.005f;

        private const int ListedNames = 12;

        private static readonly string[] ReferencingExtensions = { ".prefab", ".unity", ".asset" };

        private static readonly Regex Reference = new(@"fileID: (-?\d+), guid: ([0-9a-f]{32})");

        /// <summary>The files the outfit importers read, which export_human.py writes (its OUTFIT_FILES).</summary>
        public static IEnumerable<string> OutfitModels =>
            ClothingImportSetup.Garments.Select(g => ClothingImportSetup.Art + g.Set + ".fbx").Distinct().Append(SyndicateHardsuitSetup.Model)
                .Concat(SyndicateHardsuitSetup.DepartmentModels);

        private static IEnumerable<string> HairModels =>
            Directory.EnumerateFiles(HairFolder, "*.fbx", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p);

        [MenuItem("SS3D/Entities/Import Human Model")]
        public static void RunMenu() => EditorUtility.DisplayDialog("Import Human Model", Run(), "OK");

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Health.Editor.HumanModelImport.RunBatch</c>; exits 1 when stopped.</summary>
        public static void RunBatch()
        {
            string report = Run();
            Debug.Log("[HumanModelImport] " + report.Replace("\n", "\n[HumanModelImport] "));
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(report.StartsWith(Stopped) ? 1 : 0);
            }
        }

        /// <summary>Reimports, checks and rebuilds; returns the report, which starts with <see cref="Stopped"/> if a check failed.</summary>
        public static string Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return Stopped + "leave Play mode first. Nothing changed.";
            }

            string[] skinnedModels = OutfitModels.Prepend(Model).ToArray();
            string[] hairModels = HairModels.ToArray();
            string[] models = skinnedModels.Concat(hairModels).Concat(StaticModels).ToArray();
            Dictionary<string, Contents> before = models.ToDictionary(m => m, Read);
            foreach (string model in models)
            {
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            }

            Dictionary<string, Contents> after = models.ToDictionary(m => m, Read);

            List<string> problems = new();
            bool avatarValid = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().Any(a => a.isValid && a.isHuman);
            if (!avatarValid)
            {
                problems.Add("Human.fbx's humanoid avatar didn't build: check the bone names and the rest pose.");
            }

            string[] bones = BodyBones(problems);
            int skinned = bones.Length > 0 ? CheckBones(skinnedModels, bones, problems) : 0;
            int users = CheckReferences(before, after, problems);
            if (problems.Count > 0)
            {
                return Stopped + "the files are imported, but nothing was rebuilt:\n- " + string.Join("\n- ", problems);
            }

            List<string> report = new()
            {
                $"{models.Length} files, {after.Values.Sum(c => c.Meshes.Count)} meshes, {skinned} skinned to the body's {bones.Length} bones; avatar valid.",
                $"{users} prefabs, scenes and assets point into them, and every reference resolves.",
            };
            foreach (string model in models)
            {
                report.AddRange(Changes(Path.GetFileName(model), before[model].Meshes, after[model].Meshes));
            }

            if (hairModels.Any(m => Changes(Path.GetFileName(m), before[m].Meshes, after[m].Meshes).Any()))
            {
                report.Add("Hair changed: redo its tiles in the character window with SS3D > Data > Bake Character Style Thumbnails.");
            }

            report.Add("Gib parts rebuilt: " + BodyPartBakeRecipe.BakeAll());
            report.Add($"Jumpsuit ankle meshes rebuilt ({ClothingPrefabSetup.SetupAll()} prefab).");
            report.Add($"Outfit meshes rebaked: {ClothingImportSetup.BakeMeshes()} department garments, {SyndicateHardsuitSetup.BakeMeshes()} hardsuit pieces (prefabs kept).");
            return string.Join("\n", report);
        }

        /// <summary>Every object in a file by its local file ID, and its meshes' names and bounds.</summary>
        private sealed class Contents
        {
            public readonly Dictionary<long, string> Labels = new();
            public readonly Dictionary<long, (string Name, Bounds Bounds)> Meshes = new();
        }

        private static Contents Read(string model)
        {
            Contents contents = new();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(model))
            {
                if (asset == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long id))
                {
                    continue;
                }

                contents.Labels[id] = $"{asset.GetType().Name} '{asset.name}'";
                if (asset is Mesh mesh)
                {
                    contents.Meshes[id] = (mesh.name, mesh.bounds);
                }
            }

            return contents;
        }

        private static string[] BodyBones(List<string> problems)
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefab);
            SkinnedMeshRenderer body = System.Array.Find(human.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == BoneSource);
            if (body == null)
            {
                problems.Add($"Human.prefab has no {BoneSource} renderer to read the bone list from.");
                return System.Array.Empty<string>();
            }

            return body.bones.Select(b => b.name).ToArray();
        }

        /// <summary>
        /// A Human.fbx clothing mesh is worn by swapping it onto a body renderer that keeps its bones, so the lists must
        /// match. The outfit importers remap by bone name, so an outfit mesh only needs bones the body has.
        /// </summary>
        private static int CheckBones(string[] models, string[] bones, List<string> problems)
        {
            int skinned = 0;
            foreach (string model in models)
            {
                foreach (SkinnedMeshRenderer renderer in AssetDatabase.LoadAssetAtPath<GameObject>(model).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    skinned++;
                    string[] names = renderer.bones.Select(b => b != null ? b.name : "").ToArray();
                    if (model == Model && !names.SequenceEqual(bones))
                    {
                        problems.Add($"'{renderer.name}' is skinned to {names.Length} bones, not Human.prefab's {bones.Length} in order, so it can't be worn.");
                    }
                    else if (model != Model && names.Except(bones).Any())
                    {
                        problems.Add($"'{renderer.name}' in {Path.GetFileName(model)} uses bones the body lacks: {string.Join(", ", names.Except(bones))}.");
                    }
                }
            }

            return skinned;
        }

        /// <summary>Finds every file that points into the models and checks each object it names still exists; returns how many files.</summary>
        private static int CheckReferences(Dictionary<string, Contents> before, Dictionary<string, Contents> after, List<string> problems)
        {
            Dictionary<string, string> models = after.Keys.ToDictionary(AssetDatabase.AssetPathToGUID, m => m);
            Dictionary<(string Model, long Id), List<string>> broken = new();
            int users = 0;
            foreach (string path in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories))
            {
                if (!ReferencingExtensions.Contains(Path.GetExtension(path)))
                {
                    continue;
                }

                bool uses = false;
                foreach (Match match in Reference.Matches(File.ReadAllText(path)))
                {
                    if (!models.TryGetValue(match.Groups[2].Value, out string model))
                    {
                        continue;
                    }

                    uses = true;
                    long id = long.Parse(match.Groups[1].Value);
                    if (id == ModelPrefabId || after[model].Labels.ContainsKey(id))
                    {
                        continue;
                    }

                    if (!broken.TryGetValue((model, id), out List<string> files))
                    {
                        files = new List<string>();
                        broken[(model, id)] = files;
                    }

                    string name = Path.GetFileName(path);
                    if (!files.Contains(name))
                    {
                        files.Add(name);
                    }
                }

                users += uses ? 1 : 0;
            }

            foreach (((string model, long id), List<string> files) in broken)
            {
                string what = before[model].Labels.TryGetValue(id, out string label) ? label : $"Object {id}";
                problems.Add($"{what} is gone from {Path.GetFileName(model)} but is used by {Listed(files)}. Name it back in the blend, or repoint them.");
            }

            return users;
        }

        private static IEnumerable<string> Changes(string file, Dictionary<long, (string Name, Bounds Bounds)> before, Dictionary<long, (string Name, Bounds Bounds)> after)
        {
            List<string> added = after.Keys.Except(before.Keys).Select(id => after[id].Name).ToList();
            List<string> removed = before.Keys.Except(after.Keys).Select(id => before[id].Name).ToList();
            List<string> moved = after.Keys.Intersect(before.Keys).Where(id => Moved(before[id].Bounds, after[id].Bounds))
                .Select(id => after[id].Name).ToList();
            if (added.Count > 0)
            {
                yield return $"{file}: new meshes: {Listed(added)}.";
            }

            if (removed.Count > 0)
            {
                yield return $"{file}: removed meshes, which nothing used: {Listed(removed)}.";
            }

            if (moved.Count > 0)
            {
                yield return $"{file}: moved or reshaped since the last import (prefabs that show them unskinned move with them): {Listed(moved)}.";
            }
        }

        private static bool Moved(Bounds before, Bounds after) =>
            Vector3.Distance(before.center, after.center) > MoveTolerance || Vector3.Distance(before.size, after.size) > MoveTolerance;

        private static string Listed(List<string> names) =>
            string.Join(", ", names.OrderBy(n => n).Take(ListedNames)) + (names.Count > ListedNames ? $" and {names.Count - ListedNames} more" : "");
    }
}
