using System;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>What a thing is made of, in sheets (/tg/ <c>custom_materials</c> over <c>SHEET_MATERIAL_AMOUNT</c>).</summary>
    [Serializable]
    public struct MaterialAmounts
    {
        public float Steel;
        public float Glass;
        public float Plasma;
        public float Wood;

        public MaterialAmounts(float steel, float glass = 0f, float plasma = 0f, float wood = 0f)
        {
            Steel = steel;
            Glass = glass;
            Plasma = plasma;
            Wood = wood;
        }

        public readonly bool IsNothing => Steel <= 0f && Glass <= 0f && Plasma <= 0f && Wood <= 0f;

        public readonly MaterialAmounts Plus(in MaterialAmounts other, float times) => new(Steel + (other.Steel * times),
            Glass + (other.Glass * times), Plasma + (other.Plasma * times), Wood + (other.Wood * times));

        /// <summary>Takes the whole sheets out of <paramref name="amount"/> and returns how many there were.</summary>
        public static int TakeSheets(ref float amount)
        {
            // A few halves add up to a hair under a sheet.
            int sheets = (int)Math.Floor(amount + 0.0001f);
            amount = Math.Max(0f, amount - sheets);
            return sheets;
        }
    }

    /// <summary>
    /// What an item is made of, on its own prefab (/tg/ <c>custom_materials</c>, <c>mats_per_unit</c> for one of a stack), for the
    /// four materials we have sheets of: gold, silver, titanium, plastic and the rest are left out. An item without this, like
    /// food and clothes, has none of them, and a recycler just destroys it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class ItemMaterials : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("In sheets; for one of a stack.")]
        private MaterialAmounts _amounts;

        public MaterialAmounts Amounts => _amounts;
    }
}
