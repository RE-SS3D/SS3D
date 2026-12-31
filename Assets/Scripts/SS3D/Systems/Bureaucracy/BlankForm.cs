using System;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy
{
    /// <summary>One blank a photocopier prints, as <c>Tools/convert_blank_forms.py</c> reads it out of /tg/'s <c>strings/blanks</c>.</summary>
    [Serializable]
    public sealed class BlankForm
    {
        [SerializeField]
        private string code = string.Empty;

        [SerializeField]
        private string category = string.Empty;

        [SerializeField]
        private string name = string.Empty;

        [SerializeField]
        private string colour = string.Empty;

        [SerializeField]
        private BlankFormBlock[] blocks = Array.Empty<BlankFormBlock>();

        /// <summary>Its number, "NT-SPL-PO".</summary>
        public string Code => code;

        /// <summary>The department whose list it is on.</summary>
        public string Category => category;

        public string Name => name;

        public BlankFormBlock[] Blocks => blocks;

        /// <summary>The colour of its bands; plain ink for a form without one.</summary>
        public Color32 Colour => ColorUtility.TryParseHtmlString(colour, out Color parsed) ? parsed : new Color32(34, 34, 40, 255);
    }

    /// <summary>One line or group of a form, top to bottom.</summary>
    [Serializable]
    public sealed class BlankFormBlock
    {
        [SerializeField]
        private string t = string.Empty;

        [SerializeField]
        private string s = string.Empty;

        [SerializeField]
        private int n;

        [SerializeField]
        private string e = string.Empty;

        [SerializeField]
        private string[] c = Array.Empty<string>();

        /// <summary>band, head, label, text, fine, field, rule or row.</summary>
        public string Kind => t;

        public string Text => s;

        /// <summary>A field's length in characters.</summary>
        public int Blanks => n;

        /// <summary>What stands after a field's line.</summary>
        public string After => e;

        /// <summary>A row's columns.</summary>
        public string[] Cells => c;
    }
}
