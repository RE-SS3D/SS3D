using SS3D.Systems.Construction.Posters;
using UnityEngine;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Adds how a wall poster comes down to its description (construction.md §9c). Lives in Examine so the construction folder
    /// does not depend on examine (G4 folder-cycle ratchet); <c>PosterPrefabRecipe</c> adds it beside <see cref="WallPoster"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WallPoster))]
    public sealed class WallPosterExamineHint : MonoBehaviour, IExamineDescriptionProvider
    {
        /// <summary>Examine table key of the line that says how a poster comes down.</summary>
        public const string HintKey = "structures.wall_mounts.posters.hint";

        public const string HintEnglish = "Wirecutters take it down; a bare hand rips it.";

        public string Describe(string staticDescription)
        {
            string hint = ExamineText.Get(HintKey, HintEnglish);
            return string.IsNullOrEmpty(staticDescription) ? hint : staticDescription + "\n" + hint;
        }
    }
}
