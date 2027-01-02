using System;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What a hand labeler's window shows.</summary>
    public struct HandLabelerInterfaceSnapshot
    {
        public string InterfaceId;

        public string Text;

        public byte LabelsLeft;

        /// <summary>Client only, never sent: gives the text typed to the labeler the window is open for.</summary>
        public Action<string> SendText;
    }
}
