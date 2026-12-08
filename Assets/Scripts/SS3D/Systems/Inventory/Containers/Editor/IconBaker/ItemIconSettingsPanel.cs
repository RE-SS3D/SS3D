#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The Item Icon Baker's settings sections: the look every bake uses (<see cref="ItemIconLook"/>; bake only) and the
    /// export (size, smoothing, worn forms, folder, the focused item's bake). Saved per user (<see cref="ItemIconBakerPrefs"/>).
    /// </summary>
    internal sealed class ItemIconSettingsPanel
    {
        private static readonly string[] SmoothLabels = { "OFF", "2×", "4×" };

        private readonly IItemIconHost _host;

        public ItemIconSettingsPanel(IItemIconHost host)
        {
            _host = host;
        }

        public void BuildLook(VisualElement detail)
        {
            VisualElement heading = ItemIconBakerUi.Section("Look · all icons");
            heading.Add(ItemIconBakerUi.Chip("Bake only"));
            detail.Add(heading);
            ItemIconLook look = _host.Settings.Look;
            AddLookRow(detail, "Shade", ItemIconLook.ShadingLabels, (int)look.Shading, (ref ItemIconLook l, int pick) => l.Shading = (ItemIconShading)pick,
                new[] { "The game's ObjectIcon shading.", "Albedo only: flat colour, best with AO.", "Albedo under one soft key light." });
            AddLookRow(detail, "AO", ItemIconLook.AmbientLabels, look.Ambient, (ref ItemIconLook l, int pick) => l.Ambient = pick,
                new[] { "No ambient occlusion.", "Ambient occlusion: darkens creases and contact.", null, null });
            AddLookRow(detail, "Edges", ItemIconLook.EdgeLabels, look.Edges, (ref ItemIconLook l, int pick) => l.Edges = pick,
                new[] { "No inner lines.", "Lines where the surface folds or steps behind itself.", null });
            AddLookRow(detail, "Outline", ItemIconLook.OutlineLabels, look.Outline, (ref ItemIconLook l, int pick) => l.Outline = pick,
                new[] { "No silhouette outline.", "A dark line around the silhouette.", "A light line around the silhouette." });
            if (look.HasOutline)
            {
                AddLookRow(detail, "Width", ItemIconLook.WidthLabels, look.OutlineWidth, (ref ItemIconLook l, int pick) => l.OutlineWidth = pick, null);
            }

            AddLookRow(detail, "Sharpen", ItemIconLook.SharpenLabels, look.Sharpen, (ref ItemIconLook l, int pick) => l.Sharpen = pick,
                new[] { "No sharpening.", "Unsharp mask after averaging down.", null });

            VisualElement row = ItemIconBakerUi.Element("icon-baker__row");
            Button reset = ItemIconBakerUi.Button("GAME LOOK", () => Change(s => s.Look = ItemIconLook.GameLook, true),
                "Back to the game's shading with no effects: a bake that matches the HUD icon.");
            reset.SetEnabled(!look.Equals(ItemIconLook.GameLook));
            row.Add(reset);
            detail.Add(row);
        }

        public void BuildExport(VisualElement detail, ItemIconEntry entry)
        {
            ItemIconBakeSettings settings = _host.Settings;
            detail.Add(ItemIconBakerUi.Section("Bake"));
            int sizeIndex = Mathf.Max(0, Array.IndexOf(ItemIconBakeSettings.Sizes, settings.Size));
            string[] sizeLabels = Array.ConvertAll(ItemIconBakeSettings.Sizes, size => size.ToString());
            detail.Add(ItemIconBakerUi.Row("Size", ItemIconBakerUi.Segments(sizeLabels, sizeIndex,
                pick => Change(s => s.Size = ItemIconBakeSettings.Sizes[pick], true), new[] { "The game's own size.", null, null, null })));

            int smoothIndex = Mathf.Max(0, Array.IndexOf(ItemIconBakeSettings.Smoothings, settings.Smoothing));
            detail.Add(ItemIconBakerUi.Row("Smooth", ItemIconBakerUi.Segments(SmoothLabels, smoothIndex,
                pick => Change(s => s.Smoothing = ItemIconBakeSettings.Smoothings[pick], true),
                new[] { "One render at the size: the game's hard edges.", "Render at 2× and average down.", "Render at 4× and average down." })));
            if (settings.EffectiveSmoothing != settings.Smoothing)
            {
                detail.Add(ItemIconBakerUi.Label(
                    $"At {settings.Size} px smoothing stops at {settings.EffectiveSmoothing}× (renders stay under "
                    + $"{ItemIconBakeSettings.MaxRenderSize} px).", "icon-baker__note"));
            }

            detail.Add(ItemIconBakerUi.Row("Worn", ItemIconBakerUi.Segments(new[] { "SKIP", "ALSO BAKE" }, settings.WornForms ? 1 : 0,
                pick => Change(s => s.WornForms = pick == 1, false),
                new[] { "Batch bakes write each item's default icon only.", $"Batch bakes also write clothing's worn form as <name>{ItemIconBake.WornSuffix}.png." })));

            TextField folder = new() { value = settings.OutputFolder, isDelayed = true };
            folder.AddToClassList("icon-baker__folder");
            folder.RegisterValueChangedCallback(evt => Change(
                s => s.OutputFolder = string.IsNullOrWhiteSpace(evt.newValue) ? ItemIconBake.DefaultOutputFolder : evt.newValue.Trim(), false));
            VisualElement folderRow = ItemIconBakerUi.Element("icon-baker__row");
            folderRow.Add(folder);
            folderRow.Add(ItemIconBakerUi.Button("…", BrowseOutputFolder, "Pick the folder."));
            folderRow.Add(ItemIconBakerUi.Button("SHOW", OpenOutputFolder, "Show the folder in the file browser."));
            detail.Add(ItemIconBakerUi.Row("Folder", folderRow));

            string fileName = ItemIconBake.FileStem(entry.Name) + (_host.WornPreview ? ItemIconBake.WornSuffix : string.Empty) + ".png";
            VisualElement bakeRow = ItemIconBakerUi.Element("icon-baker__row");
            bakeRow.style.marginTop = 6;
            Button bake = ItemIconBakerUi.Button($"BAKE {fileName.ToUpperInvariant()}", _host.BakeFocused,
                "Write this icon (as previewed above) into the folder and update item-icons.json there.",
                "icon-baker__button--primary");
            bake.style.flexGrow = 1;
            bakeRow.Add(bake);
            detail.Add(bakeRow);
            detail.Add(ItemIconBakerUi.Label(
                "PNG with a transparent background, plus item-icons.json (prefab, GUID, rotation, framing, look). Export only: the "
                + "game keeps rendering its icons at runtime.", "icon-baker__note"));
        }

        private delegate void LookSetter(ref ItemIconLook look, int pick);

        private void AddLookRow(VisualElement detail, string caption, string[] labels, int selected, LookSetter set, string[] tooltips)
        {
            detail.Add(ItemIconBakerUi.Row(caption, ItemIconBakerUi.Segments(labels, selected, pick => Change(s =>
            {
                ItemIconLook look = s.Look;
                set(ref look, pick);
                s.Look = look;
            }, true), tooltips)));
        }

        private void Change(Action<SettingsBox> edit, bool rerenderPreview)
        {
            SettingsBox box = new() { Value = _host.Settings };
            edit(box);
            _host.Settings = box.Value;
            _host.SettingsChanged(rerenderPreview);
        }

        private void OpenOutputFolder()
        {
            string folder = ItemIconBake.ResolveFolder(_host.Settings.OutputFolder);
            Directory.CreateDirectory(folder);
            EditorUtility.RevealInFinder(folder + Path.DirectorySeparatorChar);
        }

        private void BrowseOutputFolder()
        {
            string current = ItemIconBake.ResolveFolder(_host.Settings.OutputFolder);
            string picked = EditorUtility.OpenFolderPanel("Bake item icons into", current, string.Empty);
            if (!string.IsNullOrEmpty(picked))
            {
                Change(s => s.OutputFolder = ItemIconBakerPrefs.ToProjectRelative(picked), false);
            }
        }

        /// <summary>The settings struct, boxed so a lambda can edit it in place.</summary>
        private sealed class SettingsBox
        {
            public ItemIconBakeSettings Value;

            public int Size { set => Value.Size = value; }

            public int Smoothing { set => Value.Smoothing = value; }

            public bool WornForms { set => Value.WornForms = value; }

            public string OutputFolder { set => Value.OutputFolder = value; }

            public ItemIconLook Look { get => Value.Look; set => Value.Look = value; }
        }
    }
}
#endif
