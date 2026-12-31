using System.Collections.Generic;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Takes a carried object out of everybody's way: no colliders, and the cursor looks past it. Gives back only what it
    /// took, so a part that was off before stays off.
    /// </summary>
    public sealed class UntouchableParts
    {
        private readonly List<Collider> _colliders = new();
        private readonly List<Selectable> _selectables = new();

        public void Take(GameObject carried)
        {
            foreach (Collider each in carried.GetComponentsInChildren<Collider>(true))
            {
                if (each.enabled)
                {
                    each.enabled = false;
                    _colliders.Add(each);
                }
            }

            foreach (Selectable each in carried.GetComponentsInChildren<Selectable>(true))
            {
                if (each.enabled)
                {
                    each.enabled = false;
                    _selectables.Add(each);
                }
            }
        }

        public void GiveBack()
        {
            foreach (Collider each in _colliders)
            {
                if (each != null)
                {
                    each.enabled = true;
                }
            }

            foreach (Selectable each in _selectables)
            {
                if (each != null)
                {
                    each.enabled = true;
                }
            }

            _colliders.Clear();
            _selectables.Clear();
        }
    }
}
