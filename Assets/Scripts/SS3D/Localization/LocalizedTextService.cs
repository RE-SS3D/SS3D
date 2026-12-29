#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Localization.Fluent;
using SS3D.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SS3D.Localization
{
    /// <summary>
    /// Shared accessor for code-driven localization lookups backed by Project Fluent (.ftl) bundles.
    /// </summary>
    public static class LocalizedTextService
    {
        private const string DefaultLocale = "en";
        private const string LocalizationFolder = "Localization";

        public static event Action LocaleChanged;

        private static readonly Dictionary<string, FluentBundle> Bundles = new();
        private static bool Initialized;
        private static string CurrentLocale = DefaultLocale;

        public static string Locale => CurrentLocale;

        public static void EnsureInitialized()
        {
            if (Initialized)
            {
                return;
            }

            Initialized = true;
            CurrentLocale = DetectLocale();
            LoadBundles();
        }

        public static void ResetForTests()
        {
            Initialized = false;
            CurrentLocale = DefaultLocale;
            Bundles.Clear();
            LocaleChanged = null;
        }

        public static void Reload()
        {
            Bundles.Clear();
            if (Initialized)
            {
                LoadBundles();
            }
        }

        public static void SetLocale(string localeCode)
        {
            EnsureInitialized();
            string normalized = NormalizeLocale(localeCode);
            if (normalized == CurrentLocale)
            {
                return;
            }

            CurrentLocale = normalized;
            LoadBundle(normalized);
            LocaleChanged?.Invoke();
        }

        public static string Get(string key, params (string Name, object Value)[] arguments)
        {
            return Format(key, ToDictionary(arguments), null);
        }

        public static string GetString(string key, string englishFallback = null)
        {
            return Format(key, null, englishFallback);
        }

        /// <summary>
        /// Legacy positional format arguments (<c>arg0</c>, <c>arg1</c>, ...) used by the examine fallback tables.
        /// </summary>
        public static string GetFormattedString(string tableCollectionName, string key, object[] arguments, string englishFallback = null)
        {
            return Format(key, ToDictionary(arguments), englishFallback);
        }

        public static string GetAttribute(string key, string attribute, params (string Name, object Value)[] arguments)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            string id = NormalizeKey(key);
            string value = FormatAttribute(id, attribute, ToDictionary(arguments));
            return value ?? FormatMissing(key, key);
        }

        public static bool HasKey(string key)
        {
            EnsureInitialized();
            string id = NormalizeKey(key);
            return (Bundles.TryGetValue(CurrentLocale, out FluentBundle selected) && selected.HasMessage(id))
                || (Bundles.TryGetValue(DefaultLocale, out FluentBundle english) && english.HasMessage(id));
        }

        public static string GetEnglishString(string key, params object[] positionalArguments)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(key) || !Bundles.TryGetValue(DefaultLocale, out FluentBundle english))
            {
                return null;
            }

            string id = NormalizeKey(key);
            if (!english.HasMessage(id))
            {
                return null;
            }

            return english.FormatMessage(id, ToDictionary(positionalArguments));
        }

        public static string NormalizeKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            char[] chars = key.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool valid = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!valid)
                {
                    chars[i] = '-';
                }
            }

            return new string(chars);
        }

        private static string Format(string key, IReadOnlyDictionary<string, object> arguments, string englishFallback)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            string id = NormalizeKey(key);
            string value = FormatInBundle(CurrentLocale, id, arguments);
            if (value != null)
            {
                return value;
            }

            if (CurrentLocale != DefaultLocale)
            {
                value = FormatInBundle(DefaultLocale, id, arguments);
                if (value != null)
                {
                    return value;
                }
            }

            return FormatMissing(key, englishFallback ?? key);
        }

        private static string FormatInBundle(string locale, string id, IReadOnlyDictionary<string, object> arguments)
        {
            if (!Bundles.TryGetValue(locale, out FluentBundle bundle) || !bundle.HasMessage(id))
            {
                return null;
            }

            try
            {
                return bundle.FormatMessage(id, arguments);
            }
            catch (Exception exception)
            {
                Log.Warning(typeof(LocalizedTextService), "Failed to format localization key '{key}': {message}", Logs.Generic, id, exception.Message);
                return null;
            }
        }

        private static string FormatAttribute(string id, string attribute, IReadOnlyDictionary<string, object> arguments)
        {
            if (Bundles.TryGetValue(CurrentLocale, out FluentBundle selected))
            {
                string value = selected.FormatAttribute(id, attribute, arguments);
                if (value != null)
                {
                    return value;
                }
            }

            if (CurrentLocale != DefaultLocale && Bundles.TryGetValue(DefaultLocale, out FluentBundle english))
            {
                return english.FormatAttribute(id, attribute, arguments);
            }

            return null;
        }

        private static IReadOnlyDictionary<string, object> ToDictionary((string Name, object Value)[] arguments)
        {
            if (arguments == null || arguments.Length == 0)
            {
                return null;
            }

            Dictionary<string, object> result = new(arguments.Length);
            foreach ((string name, object value) in arguments)
            {
                if (!string.IsNullOrEmpty(name))
                {
                    result[name] = value;
                }
            }

            return result;
        }

        private static IReadOnlyDictionary<string, object> ToDictionary(object[] positionalArguments)
        {
            if (positionalArguments == null || positionalArguments.Length == 0)
            {
                return null;
            }

            Dictionary<string, object> result = new(positionalArguments.Length);
            for (int i = 0; i < positionalArguments.Length; i++)
            {
                result["arg" + i] = positionalArguments[i];
            }

            return result;
        }

        private static void LoadBundles()
        {
            Bundles.Clear();
            LoadBundle(DefaultLocale);
            if (CurrentLocale != DefaultLocale)
            {
                LoadBundle(CurrentLocale);
            }
        }

        private static void LoadBundle(string locale)
        {
            if (Bundles.ContainsKey(locale))
            {
                return;
            }

            FluentBundle bundle = new(locale);
            string directory = Path.Combine(ResolveLocalizationRoot(), locale);
            if (Directory.Exists(directory))
            {
                foreach (string file in Directory.GetFiles(directory, "*.ftl"))
                {
                    try
                    {
                        bundle.AddResource(File.ReadAllText(file));
                    }
                    catch (Exception exception)
                    {
                        Log.Warning(typeof(LocalizedTextService), "Failed to load localization file '{file}': {message}", Logs.Generic, file, exception.Message);
                    }
                }
            }

            Bundles[locale] = bundle;
        }

        private static string ResolveLocalizationRoot()
        {
            string root = Application.streamingAssetsPath;
            if (!string.IsNullOrEmpty(root))
            {
                return Path.Combine(root, LocalizationFolder);
            }

            return Path.Combine(Application.dataPath, "StreamingAssets", LocalizationFolder);
        }

        private static string DetectLocale()
        {
            foreach (string argument in Environment.GetCommandLineArgs())
            {
                const string prefix = "-language=";
                if (argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return NormalizeLocale(argument.Substring(prefix.Length));
                }
            }

            return NormalizeLocale(Application.systemLanguage switch
            {
                SystemLanguage.French => "fr",
                SystemLanguage.Portuguese => "pt-BR",
                SystemLanguage.Russian => "ru-RU",
                _ => DefaultLocale,
            });
        }

        private static string NormalizeLocale(string localeCode)
        {
            if (string.IsNullOrEmpty(localeCode))
            {
                return DefaultLocale;
            }

            string normalized = localeCode.Replace('_', '-').Trim();
            string folder = Path.Combine(ResolveLocalizationRoot(), normalized);
            if (Directory.Exists(folder))
            {
                return normalized;
            }

            string language = normalized.Split('-')[0].ToLowerInvariant();
            if (language == "en")
            {
                return DefaultLocale;
            }

            foreach (string candidate in new[] { normalized, language, language + "-" + language.ToUpperInvariant() })
            {
                if (Directory.Exists(Path.Combine(ResolveLocalizationRoot(), candidate)))
                {
                    return candidate;
                }
            }

            return DefaultLocale;
        }

        private static string FormatMissing(string key, string fallback)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Log.Warning(typeof(LocalizedTextService), "Missing localization key '{key}'", Logs.Generic, key);
            return $"[MISSING: {key}]";
#else
            return fallback;
#endif
        }
    }
}
