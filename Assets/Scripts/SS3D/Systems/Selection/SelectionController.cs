using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using SS3D.Core.Behaviours;
using UnityEngine.UI;
using UnityEngine.Experimental.Rendering;
using System;

namespace SS3D.Systems.Selection
{
    /// <summary>
    /// The Selection System allows specific items to be selected or identified
    /// when the cursor hovers over them. It uses a shader based mesh selection
    /// methodology. The Selection System itself only identifies the object under
    /// the cursor; however, other Systems (e.g. Examine, Interaction) may make
    /// use of the results.
    /// </summary>
    public class SelectionController
    {
        public event SelectableChangedHandler OnSelectableChanged;

        public delegate void SelectableChangedHandler();

        private Dictionary<Color32, Selectable> _selectables;
        private uint _nextColour;
        private Selectable _current;

        public SelectionController()
        {
            GenerateSelectableDictionary();
        }

        /// <summary>
        /// This method is called by individual selectables. It allocates the selectable
        /// a unique color for rendering by the Selection Camera.
        /// </summary>
        /// <param name="selectable"></param>
        /// <returns>The color that the Selectable will be rendered in.</returns>
        public Color32 RegisterSelectable(Selectable selectable)
        {
            Color32 col = UIntToColor(_nextColour);
            _selectables.Add(col, selectable);
            _nextColour++;
            return col;
        }

        /// <summary>
        /// Called by a selectable as it is destroyed: forgets its colour, so the dictionary doesn't keep every selectable
        /// the round has ever made (each gibbed body left 30-odd). Its colour is not handed out again.
        /// </summary>
        public void UnregisterSelectable(Color32 colour, Selectable selectable)
        {
            if (_selectables.TryGetValue(colour, out Selectable registered) && ReferenceEquals(registered, selectable))
            {
                _selectables.Remove(colour);
            }

            if (ReferenceEquals(_current, selectable))
            {
                _current = null;
            }
        }

        /// <summary>
        /// This method is called by the Selection Camera every frame, and simply
        /// provides the selection color immediately under the cursor.
        /// </summary>
        /// <param name="color"></param>
        public void UpdateColourFromCamera(Color32 color, Camera camera = null)
        {
            Selectable previous = _current;
            _selectables.TryGetValue(color, out _current);
            _current = PlatingPick.Resolve(_current, camera);
            if (previous != _current)
            {
                OnSelectableChanged?.Invoke();
            }
        }

        /// <summary>
        /// Returns the selectable directly under the cursor from the color pick, without
        /// walking ancestors. Use this for interactions that target the deepest pick.
        /// </summary>
        public Selectable GetCurrentSelectable() => _current;

        /// <summary>
        /// Returns whether a selectable is currently under the cursor.
        /// </summary>
        public bool TryGetCurrentSelectable(out Selectable selectable)
        {
            selectable = _current;
            return selectable != null;
        }

        /// <summary>
        /// Called by systems that use the Selection System to get the selectable object
        /// in their desired type. Walks ancestors when the direct pick does not have T
        /// (e.g. IExaminable on a parent while a child selectable is hovered).
        /// </summary>
        /// <typeparam name="T">The component type sought by the external system (e.g. IExaminable for Examine System)</typeparam>
        /// <returns>A component of type T attached to the currently hovered selectable or their nearest ancestor.</returns>
        public T GetCurrentSelectable<T>()
        {
            // Return null if no selectables are under cursor.
            if (_current == null) return default(T);

            // See if the desired selectable type is on the currently hovered gameobject.
            GameObject go = _current.gameObject;
            T returnValue = go.GetComponent<T>();

            // If not, search ancestors until we find the type, or there are no more ancestors.
            while (returnValue == null && go?.transform?.parent != null)
            {
                go = go.transform.parent.gameObject;
                returnValue = go.GetComponent<T>();
            }

            // Return the relevant object (or null)
            return returnValue;
        }

        /// <summary>
        /// This simply casts an integer index into a colour. It supports integers
        /// up to 16,777,216 (256 to the power of three), but will potentially have
        /// misreads after that amount.
        /// </summary>
        /// <param name="index">The unsigned integer to cast.</param>
        /// <returns>A unique Color32 used by the Selection Shader to render the Selectable.</returns>
        /// <exception cref="Exception">Exception raised when too many Selectables have been registered.</exception>
        private Color32 UIntToColor(uint index)
        {
            byte[] intBytes = BitConverter.GetBytes(index);
            Color32 col = new Color32(intBytes[0], intBytes[1], intBytes[2], 255);
            if (intBytes[3] > 0)
            {
                throw new Exception($"Selection System has registered too many selectables. Misreads may occur!");
            }
            return col;
        }

        /// <summary>
        /// Initializes the selectables dictionary which matches colours to selectables.
        /// Also associates the colour black with no selectable.
        /// </summary>
        private void GenerateSelectableDictionary()
        {
            _selectables = new Dictionary<Color32, Selectable>();
            _nextColour = 0;
            RegisterSelectable(null);
        }

    }
}