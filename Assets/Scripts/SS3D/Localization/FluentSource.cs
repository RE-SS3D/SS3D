using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SS3D.Localization
{
    /// <summary>
    /// Editor-side helper for writing English messages into a Fluent source file.
    /// Used by the content audit/setup recipes that used to seed the Unity Localization table.
    /// </summary>
    public static class FluentSource
    {
        public static void UpsertEnglish(string key, string value)
        {
            UpsertEnglish("Examine", key, value);
        }

        public static void UpsertEnglish(string table, string key, string value)
        {
            string id = LocalizedTextService.NormalizeKey(key);
            string path = Path.Combine(Application.streamingAssetsPath, "Localization", "en", table + ".ftl");
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string line = id + " = " + EscapePattern(value ?? string.Empty);
            string[] lines = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            bool replaced = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith(id + " =", StringComparison.Ordinal))
                {
                    lines[i] = line;
                    replaced = true;
                    break;
                }
            }

            StringBuilder builder = new();
            foreach (string existing in lines)
            {
                builder.Append(existing).Append('\n');
            }

            if (!replaced)
            {
                builder.Append(line).Append('\n');
            }

            File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
            LocalizedTextService.Reload();
        }

        public static string EscapePattern(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder builder = new(text.Length + 8);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '{')
                {
                    int digits = i + 1;
                    while (digits < text.Length && text[digits] >= '0' && text[digits] <= '9')
                    {
                        digits++;
                    }

                    if (digits > i + 1 && digits < text.Length && text[digits] == '}')
                    {
                        builder.Append("{ $arg").Append(text, i + 1, digits - i - 1).Append(" }");
                        i = digits + 1;
                        continue;
                    }

                    builder.Append("\\{");
                }
                else if (c == '}')
                {
                    builder.Append("\\}");
                }
                else if (c == '\\')
                {
                    builder.Append("\\\\");
                }
                else if (c == '\n')
                {
                    builder.Append(' ');
                }
                else
                {
                    builder.Append(c);
                }

                i++;
            }

            return builder.ToString();
        }
    }
}
