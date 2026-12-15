using System.Collections.Generic;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Examine provider on circuit board items: lists every part the board asks for
    /// (construction.md §9a; /tg/ <c>circuitboard.dm</c>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AssemblyCircuitBoard : MonoBehaviour, IExamineContentProvider
    {
        [Tooltip("Optional override for the board catalog name; when empty, resolved from the Item asset.")]
        [SerializeField] private string _boardAssetName = string.Empty;

        public string BoardAssetName
        {
            get
            {
                if (!string.IsNullOrEmpty(_boardAssetName))
                {
                    return _boardAssetName;
                }

                return TryGetComponent(out Item item) ? AssemblyToolCheck.ResolveAssetName(item) : string.Empty;
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections == null || !AssemblyRecipes.TryGetBoard(BoardAssetName, out AssemblyBoardRecipe board)
                || board.Parts == null || board.Parts.Count == 0)
            {
                return;
            }

            string list = FormatParts(board.Parts);
            sections.Add(new ExamineSection(
                ExamineText.Get(AssemblyExamineKeys.BoardParts, AssemblyExamineKeys.BoardPartsFallback, list)));
        }

        public static string FormatParts(IReadOnlyList<AssemblyPartRequirement> parts)
        {
            if (parts == null || parts.Count == 0)
            {
                return string.Empty;
            }

            string[] labels = new string[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                labels[i] = AssemblyNames.FormatCount(parts[i].AssetName, parts[i].Count);
            }

            return string.Join(", ", labels);
        }
    }
}
