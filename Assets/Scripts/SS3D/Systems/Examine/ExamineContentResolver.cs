#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Interactions.Interfaces;
using SS3D.Localization;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Resolves static and dynamic examine text from <see cref="ExamineData"/> and optional providers.
    /// Any item also gets the generic size and stack lines; an item with no examinable, or one without
    /// data, resolves through <see cref="ItemFallbackExaminable"/> to its name, those lines and its providers.
    /// </summary>
    public class ExamineContentResolver
    {
        // Asked about every object examined: for what lies on it or round it but is no object of its own, such as the
        // liquid on a floor tile.
        private static readonly List<IExamineContentProvider> Everywhere = new();

        /// <summary>Asks <paramref name="provider"/> about every object examined from now on; it adds nothing where it has nothing to say.</summary>
        public static void AddEverywhere(IExamineContentProvider provider)
        {
            if (!Everywhere.Contains(provider))
            {
                Everywhere.Add(provider);
            }
        }

        public static void RemoveEverywhere(IExamineContentProvider provider) => Everywhere.Remove(provider);

        /// <summary>What it is, with the label a hand labeler stuck on it (<see cref="NameLabelSubSystem"/>).</summary>
        public ExamineContent Resolve(IExaminable examinable)
        {
            ExamineContent content = ResolvePlain(examinable);
            string label = LabelOn(examinable);
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(content.Name))
            {
                return content;
            }

            List<ExamineSection> sections = new(content.Sections)
            {
                new ExamineSection(ExamineText.Get(ExamineItemKeys.Labelled, ExamineItemKeys.LabelledFallback), ExamineBand.Close),
            };
            return new ExamineContent(NameLabelSubSystem.Labelled(content.Name, label), content.Description, sections);
        }

        /// <summary>Its name with no label.</summary>
        public string PlainName(IExaminable examinable) => ResolvePlain(examinable).Name;

        private static string LabelOn(IExaminable examinable)
        {
            if (examinable is ItemFallbackExaminable fallback)
            {
                return fallback.Item != null ? NameLabelSubSystem.LabelOf(fallback.Item.NetworkObject) : null;
            }

            return examinable is Component part
                ? NameLabelSubSystem.LabelOf(part.GetComponentInParent<NetworkObject>(), part.TryGetComponent(out IObjectCover cover) && cover.Covering)
                : null;
        }

        private static ExamineContent ResolvePlain(IExaminable examinable)
        {
            if (examinable is ItemFallbackExaminable fallback)
            {
                if (fallback.Item == null)
                {
                    return ExamineContent.Empty;
                }

                List<ExamineSection> itemSections = new();
                ItemExamineLines.Append(fallback.Item, itemSections);
                AppendProviders(fallback.Item.GetComponents<IExamineContentProvider>(), examinable, itemSections);
                return new ExamineContent(fallback.Item.PlainName, string.Empty, itemSections);
            }

            ExamineData data = examinable?.GetData();
            if (data == null)
            {
                return ExamineContent.Empty;
            }

            // Wrapped up, it is the parcel that is looked at, and nothing under the paper.
            if (examinable is Component covered && covered.TryGetComponent(out IObjectCover cover) && cover.Covering)
            {
                List<ExamineSection> paper = new();
                if (cover is IExamineContentProvider provider)
                {
                    provider.AppendSections(examinable, paper);
                }

                AppendProviders(Everywhere, examinable, paper);
                return new ExamineContent(cover.CoverName, cover.CoverDescription, paper);
            }

            string name = LocalizedTextService.GetString(data.NameKey);
            string description = LocalizedTextService.GetString(data.DescriptionKey);
            if (examinable is Component named && named.TryGetComponent(out IExamineNameProvider namer))
            {
                name = namer.ExamineName(name);
            }

            if (examinable is Component describer && describer.TryGetComponent(out IExamineDescriptionProvider reworder))
            {
                description = reworder.Describe(description);
            }

            List<ExamineSection> sections = new();
            if (examinable is Component owner && owner.TryGetComponent(out Item item))
            {
                ItemExamineLines.Append(item, sections);
            }

            AppendProviderSections(examinable, sections);

            return new ExamineContent(name, description, sections);
        }

        private static void AppendProviderSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (examinable is Component component)
            {
                AppendProviders(component.GetComponents<IExamineContentProvider>(), examinable, sections);
                AppendProviders(Everywhere, examinable, sections);
                return;
            }

            if (examinable is IExamineContentProvider provider)
            {
                provider.AppendSections(examinable, sections);
            }
        }

        private static void AppendProviders(IReadOnlyList<IExamineContentProvider> providers, IExaminable examinable, List<ExamineSection> sections)
        {
            for (int i = 0; i < providers.Count; i++)
            {
                providers[i].AppendSections(examinable, sections);
            }
        }
    }
}
