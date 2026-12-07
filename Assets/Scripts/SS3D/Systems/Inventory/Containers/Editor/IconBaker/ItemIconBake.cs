#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>What one bake writes: the icon's size, its smoothing and whether clothing also gets its worn form.</summary>
    [Serializable]
    public struct ItemIconBakeSettings
    {
        /// <summary>The game's own icon size (<see cref="Item.GenerateIcon"/>).</summary>
        public const int GameSize = 128;

        /// <summary>The largest render the supersampling asks for; past it the factor drops.</summary>
        public const int MaxRenderSize = 2048;

        public static readonly int[] Sizes = { 128, 256, 512, 1024 };
        public static readonly int[] Smoothings = { 1, 2, 4 };

        public int Size;
        public int Smoothing;
        public bool WornForms;
        public string OutputFolder;
        public ItemIconLook Look;

        public static ItemIconBakeSettings Default => new()
        {
            Size = 256,
            Smoothing = 2,
            WornForms = false,
            OutputFolder = ItemIconBake.DefaultOutputFolder,
            Look = ItemIconLook.GameLook,
        };

        /// <summary>The supersampling factor actually used at this size (the render stays at most <see cref="MaxRenderSize"/>).</summary>
        public int EffectiveSmoothing => Mathf.Max(1, Mathf.Min(Smoothing, MaxRenderSize / Mathf.Max(1, Size)));
    }

    /// <summary>
    /// The item icon baker's export (SS3D → Inventory → Item Icon Baker; Documents/architecture/systems/inventory.md):
    /// renders an Item prefab's icon in the <see cref="ItemIconStudio"/>, framed as the game frames it and in the
    /// settings' look, at any size and supersampled, and writes it as a transparent PNG with a JSON manifest beside it.
    /// Export only: the game still generates its icons at runtime and reads nothing written here.
    /// </summary>
    public static class ItemIconBake
    {
        /// <summary>Gitignored, like the contact sheet's folder: baked icons are generated files.</summary>
        public const string DefaultOutputFolder = "artifacts/item-icons";

        public const string ManifestFileName = "item-icons.json";
        public const string WornSuffix = "-worn";

        /// <summary>One baked file, as the manifest lists it.</summary>
        [Serializable]
        public sealed class BakedIcon
        {
            public string File;
            public string Prefab;
            public string Guid;
            public string Form;
            public int Size;
            public Vector3 IconRotation;
            public bool IconRotationOverridden;
            public float Zoom;
            public Vector2 Offset;
            public float FieldOfView;
        }

        [Serializable]
        private sealed class Manifest
        {
            public string Baked;
            public int Size;
            public int Smoothing;
            public string Look;
            public ItemIconLook LookSettings;
            public List<BakedIcon> Icons = new();
        }

        /// <summary>
        /// The icon at <paramref name="size"/> px in <paramref name="look"/>: rendered by the studio at size ×
        /// smoothing, averaged down, then sharpened. Lines and outlines are as wide, in proportion, as at
        /// <paramref name="referenceSize"/> (the bake size, when the window previews larger; 0 for this size). Null when
        /// the item has nothing to draw. Caller destroys the texture.
        /// </summary>
        public static Texture2D Render(Item prefab, int size, int smoothing, bool wornForm, ItemIconLook look, int referenceSize = 0)
        {
            if (prefab == null || size <= 0)
            {
                return null;
            }

            int factor = Mathf.Max(1, smoothing);
            ItemIconStudio.Shot shot = ItemIconStudio.Capture(prefab, size * factor, wornForm, look);
            if (shot == null)
            {
                return null;
            }

            Texture2D result = new(size, size, TextureFormat.RGBA32, false)
            {
                name = prefab.name,
                hideFlags = HideFlags.HideAndDontSave,
            };
            result.SetPixels32(Finish(shot, size, factor, look, referenceSize));
            result.Apply(false, false);
            return result;
        }

        /// <summary>
        /// The CPU part of <see cref="Render"/>: the studio's effects on <paramref name="shot"/> (rendered at size ×
        /// <paramref name="factor"/>), averaged down to <paramref name="size"/> and sharpened. Uses no Unity objects, so the
        /// window runs it on a worker thread.
        /// </summary>
        public static Color32[] Finish(ItemIconStudio.Shot shot, int size, int factor, ItemIconLook look, int referenceSize = 0)
        {
            float lineScale = factor * (referenceSize > 0 ? size / (float)referenceSize : 1f);
            Color32[] pixels = ItemIconStudio.Compose(shot, look, lineScale);
            if (factor > 1)
            {
                pixels = Downsample(pixels, shot.Size, shot.Size, factor);
            }

            return ItemIconEffects.Sharpen(pixels, size, size, look.SharpenAmount);
        }

        /// <summary>
        /// Averages each <paramref name="factor"/> × <paramref name="factor"/> block into one pixel, weighting colour by
        /// alpha: a plain average mixes in the transparent background's black and leaves a dark fringe on every edge.
        /// </summary>
        public static Color32[] Downsample(Color32[] source, int width, int height, int factor)
        {
            if (factor <= 1)
            {
                return (Color32[])source.Clone();
            }

            int outWidth = width / factor;
            int outHeight = height / factor;
            int samples = factor * factor;
            Color32[] result = new Color32[outWidth * outHeight];
            for (int y = 0; y < outHeight; y++)
            {
                for (int x = 0; x < outWidth; x++)
                {
                    long r = 0, g = 0, b = 0, a = 0;
                    for (int dy = 0; dy < factor; dy++)
                    {
                        int row = ((y * factor) + dy) * width;
                        for (int dx = 0; dx < factor; dx++)
                        {
                            Color32 c = source[row + (x * factor) + dx];
                            r += c.r * c.a;
                            g += c.g * c.a;
                            b += c.b * c.a;
                            a += c.a;
                        }
                    }

                    result[(y * outWidth) + x] = a == 0
                        ? new Color32(0, 0, 0, 0)
                        : new Color32(
                            (byte)((r + (a / 2)) / a),
                            (byte)((g + (a / 2)) / a),
                            (byte)((b + (a / 2)) / a),
                            (byte)((a + (samples / 2)) / samples));
                }
            }

            return result;
        }

        /// <summary>
        /// A file name from the prefab's: lower-case, words joined by hyphens (<c>ScrewdriverBlue</c> → <c>screwdriver-blue</c>).
        /// A capital starts a word after a lower-case letter, or after a capital or digit when a lower-case letter follows it
        /// (<c>PDAHolder</c> → <c>pda-holder</c>, <c>Tank3Oxygen</c> → <c>tank3-oxygen</c>), so <c>C20R</c> stays whole.
        /// </summary>
        public static string FileStem(string prefabName)
        {
            StringBuilder builder = new(prefabName.Length + 8);
            for (int i = 0; i < prefabName.Length; i++)
            {
                char c = prefabName[i];
                if (char.IsLetterOrDigit(c))
                {
                    char previous = i > 0 ? prefabName[i - 1] : '\0';
                    char next = i + 1 < prefabName.Length ? prefabName[i + 1] : '\0';
                    bool wordStart = char.IsUpper(c)
                        && (char.IsLower(previous) || ((char.IsUpper(previous) || char.IsDigit(previous)) && char.IsLower(next)));
                    if (wordStart && builder.Length > 0 && builder[^1] != '-')
                    {
                        builder.Append('-');
                    }

                    builder.Append(char.ToLowerInvariant(c));
                }
                else if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }
            }

            string stem = builder.ToString().Trim('-');
            return stem.Length > 0 ? stem : "item";
        }

        /// <summary>
        /// Bakes <paramref name="entries"/> into the settings' folder with a progress bar and writes the manifest.
        /// Returns a one-line report; <paramref name="written"/> holds the files written.
        /// </summary>
        public static string BakeMany(IReadOnlyList<ItemIconEntry> entries, ItemIconBakeSettings settings, out List<string> written)
        {
            written = new List<string>();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return "No graphics device: baking needs a GPU.";
            }

            string folder = ResolveFolder(settings.OutputFolder);
            Directory.CreateDirectory(folder);
            Manifest manifest = new()
            {
                Baked = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                Size = settings.Size,
                Smoothing = settings.EffectiveSmoothing,
                Look = settings.Look.ToString(),
                LookSettings = settings.Look,
            };
            HashSet<string> stems = new(StringComparer.OrdinalIgnoreCase);
            List<string> failed = new();
            try
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    ItemIconEntry entry = entries[i];
                    if (EditorUtility.DisplayCancelableProgressBar(
                            "Bake item icons", entry.Name, i / (float)Mathf.Max(1, entries.Count)))
                    {
                        failed.Add("(cancelled)");
                        break;
                    }

                    Item prefab = AssetDatabase.LoadAssetAtPath<Item>(entry.Path);
                    string stem = UniqueStem(FileStem(entry.Name), entry, stems);
                    if (!BakeOne(prefab, entry, stem, false, settings, folder, manifest, written))
                    {
                        failed.Add(entry.Name);
                    }

                    if (settings.WornForms && entry.IsClothing
                        && !BakeOne(prefab, entry, stem + WornSuffix, true, settings, folder, manifest, written))
                    {
                        failed.Add(entry.Name + WornSuffix);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            WriteManifest(folder, manifest);
            string report = $"Baked {written.Count} icon(s) at {settings.Size} px into {settings.OutputFolder}";
            return failed.Count == 0 ? report + "." : report + $"; nothing to draw for {string.Join(", ", failed)}.";
        }

        /// <summary>Bakes one item (and nothing else) into the folder, merging it into the manifest there.</summary>
        public static string BakeSingle(ItemIconEntry entry, ItemIconBakeSettings settings, bool wornForm, out string file)
        {
            file = null;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return "No graphics device: baking needs a GPU.";
            }

            string folder = ResolveFolder(settings.OutputFolder);
            Directory.CreateDirectory(folder);
            Manifest manifest = ReadManifest(folder) ?? new Manifest();
            manifest.Baked = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            manifest.Size = settings.Size;
            manifest.Smoothing = settings.EffectiveSmoothing;
            manifest.Look = settings.Look.ToString();
            manifest.LookSettings = settings.Look;
            string stem = FileStem(entry.Name) + (wornForm ? WornSuffix : string.Empty);
            manifest.Icons.RemoveAll(icon => string.Equals(icon.File, stem + ".png", StringComparison.OrdinalIgnoreCase));
            List<string> written = new();
            Item prefab = AssetDatabase.LoadAssetAtPath<Item>(entry.Path);
            if (!BakeOne(prefab, entry, stem, wornForm, settings, folder, manifest, written))
            {
                return $"{entry.Name}: nothing to draw.";
            }

            WriteManifest(folder, manifest);
            file = written[0];
            return $"Baked {Path.GetFileName(file)} at {settings.Size} px into {settings.OutputFolder}.";
        }

        /// <summary>
        /// BatchMode, with a GPU: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.ItemIconBake.BakeAllBatch</c>.
        /// Bakes every item with the window's saved settings.
        /// </summary>
        public static void BakeAllBatch()
        {
            string report = BakeMany(ItemIconCatalog.FindAll(), ItemIconBakerPrefs.Load(), out List<string> written);
            bool ok = written.Count > 0;
            if (ok)
            {
                Debug.Log("[ItemIconBake] " + report);
            }
            else
            {
                Debug.LogError("[ItemIconBake] " + report);
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(ok ? 0 : 1);
            }
        }

        /// <summary>A project-relative folder resolved against the project root; an absolute one as it is.</summary>
        public static string ResolveFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = DefaultOutputFolder;
            }

            return Path.IsPathRooted(folder)
                ? folder
                : Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName, folder));
        }

        private static bool BakeOne(Item prefab, ItemIconEntry entry, string stem, bool wornForm, ItemIconBakeSettings settings,
            string folder, Manifest manifest, List<string> written)
        {
            Texture2D texture = Render(prefab, settings.Size, settings.EffectiveSmoothing, wornForm, settings.Look);
            if (texture == null)
            {
                return false;
            }

            try
            {
                string fileName = stem + ".png";
                string path = Path.Combine(folder, fileName);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                written.Add(path);
                manifest.Icons.Add(new BakedIcon
                {
                    File = fileName,
                    Prefab = entry.Path,
                    Guid = AssetDatabase.AssetPathToGUID(entry.Path),
                    Form = wornForm ? "worn" : "default",
                    Size = settings.Size,
                    IconRotation = ItemPoseEdit.CleanEuler(prefab.IconRotation),
                    IconRotationOverridden = prefab.OverridesIconRotation,
                    Zoom = ItemIconCamera.Framing(prefab).Zoom,
                    Offset = ItemIconCamera.Framing(prefab).Offset,
                    FieldOfView = ItemIconCamera.Framing(prefab).FieldOfView,
                });
                return true;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        /// <summary>Two prefabs with one name in different folders get the parent folder's name as a prefix.</summary>
        private static string UniqueStem(string stem, ItemIconEntry entry, HashSet<string> taken)
        {
            if (taken.Add(stem))
            {
                return stem;
            }

            string parent = FileStem(Path.GetFileName(Path.GetDirectoryName(entry.Path)) ?? "item");
            string candidate = parent + "-" + stem;
            for (int n = 2; !taken.Add(candidate); n++)
            {
                candidate = $"{parent}-{stem}-{n}";
            }

            return candidate;
        }

        private static Manifest ReadManifest(string folder)
        {
            string path = Path.Combine(folder, ManifestFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<Manifest>(File.ReadAllText(path));
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static void WriteManifest(string folder, Manifest manifest)
        {
            manifest.Icons.Sort((a, b) => string.CompareOrdinal(a.File, b.File));
            File.WriteAllText(Path.Combine(folder, ManifestFileName), JsonUtility.ToJson(manifest, true));
        }
    }
}
#endif
