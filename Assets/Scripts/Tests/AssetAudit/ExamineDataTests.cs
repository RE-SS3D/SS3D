using NUnit.Framework;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using SS3D.Localization;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;

namespace AssetAudit
{
    public class ExamineDataTests
    {
        private const string ExamineDataSearchTerm = "t:ExamineData";
        private const string FluentLocaleFolder = "Assets/StreamingAssets/Localization";

        #region Tests

        [Test, TestCaseSource(nameof(AllExamineData))]
        public void EveryExamineDataHasValidLocalizedStrings(ExamineData examineData)
        {
            Assert.IsFalse(string.IsNullOrEmpty(examineData.NameKey), $"ExamineData '{examineData.name}' is missing a name key.\n");
            Assert.IsFalse(string.IsNullOrEmpty(examineData.DescriptionKey), $"ExamineData '{examineData.name}' is missing a description key.\n");
        }

        [Test, TestCaseSource(nameof(AllExamineData))]
        public void EveryExamineKeyExistsInTable(ExamineData examineData)
        {
            StringBuilder errors = new();

            ValidateKeyExists(examineData, examineData.NameKey, errors);
            ValidateKeyExists(examineData, examineData.DescriptionKey, errors);

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        [Test, TestCaseSource(nameof(AllExamineData))]
        public void EveryExamineEnglishValueIsNonEmpty(ExamineData examineData)
        {
            StringBuilder errors = new();

            ValidateEnglishValue(examineData, examineData.NameKey, errors);
            ValidateEnglishValue(examineData, examineData.DescriptionKey, errors);

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        /// <summary>
        /// An asset copied from another and never repointed reads as the original: the gas canisters shipped
        /// examining as the air injector. Text written under an asset's own path key must be the text it shows, and
        /// two assets in different folders never share both their name and description (variants side by side may).
        /// </summary>
        [Test]
        public void EveryExamineDataShowsItsOwnText()
        {
            StringBuilder errors = new();
            Dictionary<(string Name, string Description), string> firstPaths = new();
            foreach (ExamineData examineData in AllExamineData())
            {
                string path = AssetDatabase.GetAssetPath(examineData);
                string name = examineData.NameKey;
                string description = examineData.DescriptionKey;
                ValidateOwnKey(path, name, ExamineCanonicalKeyGenerator.GetAssetPathKey(path) + ExamineCanonicalKeyGenerator.NameSuffix, errors);
                ValidateOwnKey(path, description, ExamineCanonicalKeyGenerator.GetDescriptionKey(path), errors);

                if (!firstPaths.TryAdd((name, description), path)
                    && Path.GetDirectoryName(firstPaths[(name, description)]) != Path.GetDirectoryName(path))
                {
                    errors.Append($"-> {path} shows the same text as {firstPaths[(name, description)]}.\n");
                }
            }

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        /// <summary>A line left out of the seed list or the table shows its English fallback in every language, with nothing logged.</summary>
        [Test]
        public void EverySubstanceLineIsInTheEnglishTable()
        {
            string[] keys = typeof(ExamineSubstanceKeys).GetFields()
                .Where(field => field.IsLiteral && !field.Name.EndsWith("Fallback"))
                .Select(field => (string)field.GetRawConstantValue()).ToArray();

            CollectionAssert.AreEquivalent(keys, ExamineSubstanceKeys.All.Select(line => line.Key), "ExamineSubstanceKeys.All");
            object[] arguments = { "A", "B", "C", "D" };
            foreach ((string key, string text) in ExamineSubstanceKeys.All)
            {
                string expected = text;
                for (int i = 0; i < arguments.Length; i++)
                {
                    expected = expected.Replace("{" + i + "}", arguments[i].ToString());
                }

                Assert.AreEqual(expected, LocalizedTextService.GetEnglishString(key, arguments), key);
            }
        }

        /// <summary>
        /// Every item prefab examines as something (examine feedback Decision 4): its examinable has data,
        /// or else it sets its own name, since the item fallback shows <c>Item.Name</c> and an empty name
        /// falls back to the GameObject name ("HumanBrain").
        /// </summary>
        [Test]
        public void EveryItemPrefabResolvesToAnExamineName()
        {
            StringBuilder errors = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || !prefab.TryGetComponent(out Item item))
                {
                    continue;
                }

                if (prefab.TryGetComponent(out ExaminableBase examinable) && examinable.GetData() != null)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(new SerializedObject(item).FindProperty("_name").stringValue))
                {
                    errors.Append($"-> {path}: no ExamineData and no Item name.\n");
                }
            }

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        /// <summary>Selectable prefabs that are never examined in play, each with the reason.</summary>
        private static readonly string[] NotExaminedPrefabs =
        {
            // Stripped visual/smoke-test body: no Entity, no inventory, never spawned as a player.
            "Assets/Content/WorldObjects/Entities/Humanoids/Human/TestHuman.prefab",
        };

        /// <summary>
        /// Every selectable world object that is not an item examines as something: it has
        /// an examinable, and that examinable points at <see cref="ExamineData"/>. Items are covered by
        /// <see cref="EveryItemPrefabResolvesToAnExamineName"/>, because they fall back to <c>Item.Name</c>.
        /// A missing examinable or a null key shows nothing on hover or Shift, with no error (reinforced
        /// walls and windows shipped like this).
        /// </summary>
        [Test]
        public void EverySelectableWorldObjectHasExamineData()
        {
            StringBuilder errors = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null
                    || System.Array.IndexOf(NotExaminedPrefabs, path) >= 0
                    || prefab.GetComponentInChildren<Selectable>(true) == null
                    || prefab.GetComponentInChildren<Item>(true) != null)
                {
                    continue;
                }

                ExaminableBase examinable = prefab.GetComponentInChildren<ExaminableBase>(true);
                if (examinable == null)
                {
                    errors.Append($"-> {path}: selectable but has no examinable.\n");
                }
                else if (examinable.GetData() == null)
                {
                    errors.Append($"-> {path}: {examinable.GetType().Name} has no ExamineData.\n");
                }
            }

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        /// <summary>
        /// Every <c>&lt;k=…&gt;</c> keyword tag in every Examine locale is one the formatter knows and is
        /// closed (examine.md §3). An unknown tag renders plain, so a typo would silently lose the colour.
        /// </summary>
        [Test]
        public void EveryExamineKeywordTagIsKnownAndClosed()
        {
            StringBuilder errors = new();
            string[] files = Directory.GetFiles(FluentLocaleFolder, "*.ftl", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files, $"No .ftl files under {FluentLocaleFolder}.");
            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                foreach (string line in File.ReadAllLines(file))
                {
                    if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#", System.StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int separator = line.IndexOf(" = ", System.StringComparison.Ordinal);
                    if (separator < 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, separator);
                    string value = line.Substring(separator + 3);
                    int opened = 0;
                    foreach (string tag in ExamineKeywordFormatter.EnumerateTags(value))
                    {
                        opened++;
                        if (!ExamineKeywordFormatter.IsKnownTag(tag))
                        {
                            errors.Append($"-> {fileName} '{key}': unknown keyword tag '{tag}'.\n");
                        }
                    }

                    int closed = CountOccurrences(value, "</k>");
                    if (opened != closed)
                    {
                        errors.Append($"-> {fileName} '{key}': {opened} keyword tags opened, {closed} closed.\n");
                    }
                }
            }

            Assert.IsTrue(errors.Length == 0, errors.ToString());
        }

        #endregion

        #region Helper functions

        private static int CountOccurrences(string text, string token)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(token, index, System.StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += token.Length;
            }

            return count;
        }

        private static ExamineData[] AllExamineData()
        {
            return AssetAuditUtilities.GetAssets<ExamineData>(ExamineDataSearchTerm);
        }

        private static void ValidateOwnKey(string path, string key, string ownKey, StringBuilder errors)
        {
            if (key != ownKey && LocalizedTextService.GetEnglishString(ownKey) != null)
            {
                errors.Append($"-> {path} shows '{key}', but its own text is '{ownKey}'.\n");
            }
        }

        private static void ValidateKeyExists(ExamineData examineData, string key, StringBuilder errors)
        {
            if (string.IsNullOrEmpty(key))
            {
                errors.Append($"-> ExamineData '{examineData.name}' has an empty localization key.\n");
                return;
            }

            if (!LocalizedTextService.HasKey(key))
            {
                errors.Append($"-> ExamineData '{examineData.name}' references missing key '{key}'.\n");
            }
        }

        private static void ValidateEnglishValue(ExamineData examineData, string key, StringBuilder errors)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(LocalizedTextService.GetEnglishString(key)))
            {
                errors.Append($"-> ExamineData '{examineData.name}' has empty English text for key '{key}'.\n");
            }
        }

        #endregion
    }
}
