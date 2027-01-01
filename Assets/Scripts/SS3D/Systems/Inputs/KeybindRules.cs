using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inputs
{
    public sealed class KeybindRow
    {
        public KeybindRow(string id, string label, string group, string path, string modifierPath, int contextMask, bool readOnly,
            string defaultPath = null, string hint = null, string fixedText = null)
        {
            Id = id;
            Label = label;
            Group = group;
            Path = path;
            ModifierPath = modifierPath;
            ContextMask = contextMask;
            ReadOnly = readOnly;
            DefaultPath = defaultPath ?? path;
            Hint = hint;
            FixedText = fixedText;
        }

        public string Id { get; }
        public string Label { get; }
        public string Group { get; }
        public string Path { get; }
        public string ModifierPath { get; }
        public int ContextMask { get; }
        public bool ReadOnly { get; }

        /// <summary>The key before any override; the Controls tab marks rows that differ.</summary>
        public string DefaultPath { get; }

        /// <summary>A line under the label ("Hold"), or null.</summary>
        public string Hint { get; }

        /// <summary>What a read-only row shows instead of its key ("Hold Shift"), or null for the key's name.</summary>
        public string FixedText { get; }
    }

    public readonly struct KeybindChange
    {
        public KeybindChange(string rowId, string path)
        {
            RowId = rowId;
            Path = path;
        }

        public string RowId { get; }
        public string Path { get; }

        public override string ToString() => $"{RowId} -> {Path}";
    }

    public sealed class KeybindResult
    {
        public bool Accepted;
        public KeybindChange[] Changes = new KeybindChange[0];
        public string Notice;
    }

    /// <summary>
    /// Player rebinding rules (2026-10_player-settings Decisions 10–11), pure over a binding table. A chord is the
    /// fixed modifier plus the key; two rows conflict when they share a chord and some input context enables both.
    /// A conflict swaps: every row holding the new chord takes the rebound row's old key, or goes unbound when a third
    /// row still holds that one. Read-only rows are never moved, so taking their chord is refused. Rows that share a
    /// default key (Point and Mouse Rotation, on the middle button) may share it again. Shift, Ctrl and Alt overlap
    /// their left and right keys.
    /// </summary>
    public static class KeybindRules
    {
        public static KeybindResult Rebind(IReadOnlyList<KeybindRow> rows, string rowId, string newPath)
        {
            KeybindRow target = rows.FirstOrDefault(r => r.Id == rowId);
            if (target == null || target.ReadOnly) return new KeybindResult();
            // Pressing one Shift means the default "either Shift" to a row that has it.
            if (Overlaps(target.DefaultPath, newPath)) newPath = target.DefaultPath;
            if (SamePath(target.Path, newPath)) return new KeybindResult { Accepted = true };

            KeybindRow[] conflicts = rows.Where(r => r != target && Clash(r, target, newPath) && Overlaps(r.Path, newPath)).ToArray();

            KeybindRow reserved = conflicts.FirstOrDefault(r => r.ReadOnly);
            if (reserved != null)
                return new KeybindResult { Notice = $"{DisplayName(newPath, target.ModifierPath)} is reserved for {reserved.Label}" };

            List<KeybindChange> changes = new() { new KeybindChange(target.Id, newPath) };
            bool stillHeld = conflicts.Any(moved => rows.Any(r => r != target && !conflicts.Contains(r)
                && Clash(r, moved, target.Path) && Overlaps(r.Path, target.Path)));
            string freed = stillHeld ? string.Empty : target.Path;
            changes.AddRange(conflicts.Select(r => new KeybindChange(r.Id, freed)));
            string notice = conflicts.Length == 0 ? null
                : $"{JoinLabels(conflicts)} {(conflicts.Length == 1 ? "is" : "are")} now {DisplayName(freed, string.IsNullOrEmpty(freed) ? null : target.ModifierPath)}";
            return new KeybindResult { Accepted = true, Changes = changes.ToArray(), Notice = notice };
        }

        /// <summary>
        /// After saved keys are restored: a row still on its default, whose key the player gave another row before that default
        /// existed, goes unbound. The player's own choice stays.
        /// </summary>
        public static KeybindChange[] YieldToRebinds(IReadOnlyList<KeybindRow> rows) => rows
            .Where(row => !row.ReadOnly && SamePath(row.Path, row.DefaultPath)
                && rows.Any(r => !SamePath(r.Path, r.DefaultPath) && Clash(r, row, row.Path) && Overlaps(r.Path, row.Path)))
            .Select(row => new KeybindChange(row.Id, string.Empty)).ToArray();

        /// <summary>Both rows on <paramref name="path"/> would act on one press, and do not share it by default.</summary>
        private static bool Clash(KeybindRow a, KeybindRow b, string path) =>
            (a.ContextMask & b.ContextMask) != 0 && SamePath(a.ModifierPath, b.ModifierPath)
            && !(Overlaps(a.DefaultPath, path) && Overlaps(b.DefaultPath, path));

        /// <summary>"Ctrl + Q", "Caps Lock", "Forward": the binding as the Controls tab shows it.</summary>
        public static string DisplayName(string path, string modifierPath)
        {
            string key = Readable(path);
            return string.IsNullOrEmpty(modifierPath) ? key : $"{Readable(modifierPath)} + {key}";
        }

        private static string Readable(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Unbound";
            string text = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            // The Input System says "Control"; the HUD's modifier hints (main-hud.md §7) say Ctrl.
            return text.Replace("Control", "Ctrl");
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(a ?? string.Empty, b ?? string.Empty, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>One press can be both: the same key, or a modifier and its left or right key.</summary>
        private static bool Overlaps(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && (SamePath(a, b) || IsSideOf(a, b) || IsSideOf(b, a));

        private static bool IsSideOf(string side, string either)
        {
            const string keyboard = "<Keyboard>/";
            foreach (string modifier in new[] { "shift", "ctrl", "alt" })
            {
                if (SamePath(either, keyboard + modifier))
                    return SamePath(side, keyboard + "left" + modifier) || SamePath(side, keyboard + "right" + modifier);
            }
            return false;
        }

        private static string JoinLabels(IReadOnlyList<KeybindRow> rows) => rows.Count == 1 ? rows[0].Label
            : string.Join(", ", rows.Take(rows.Count - 1).Select(r => r.Label)) + " and " + rows[rows.Count - 1].Label;
    }
}
