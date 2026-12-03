using SS3D.Systems.Tile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SS3D.Systems.Tile.UI
{
    /// <summary>
    /// uGUI slot displaying a tile or item asset icon and name.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0004:Don't use uGUI or TextMeshPro", Justification = "Existing uGUI/TMP surface, grandfathered: replace it with UI Toolkit, don't extend it (AGENTS.md).")]
    public class AssetSlot : MonoBehaviour
    {
        [SerializeField]
        protected Image Image;
        [SerializeField]
        protected TMP_Text AssetName;
        protected GenericObjectSo GenericObjectSo;

        public void Setup(GenericObjectSo genericObjectSo)
        {
            GenericObjectSo = genericObjectSo;
            Image.sprite = genericObjectSo.icon;
            AssetName.text = genericObjectSo.NameString;
        }
    }
}
