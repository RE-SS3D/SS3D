using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Systems.Computers;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// Makes a station computer a civilian bounty control terminal (cargo.md §7a): the Bounties app is on it and up when it is
    /// turned on. A mapper sets it, and puts a <see cref="BountyPad"/> within four tiles.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public sealed class BountyTerminal : NetworkActor, IEditableSetup, IExamineContentProvider
    {
        private readonly SyncVar<bool> _isTerminal = new();

        public bool IsTerminal => _isTerminal.Value;

        string IPersistentSetup.SetupKey => "computer.bounties";

        string IEditableSetup.SetupTitle => "Bounties";

        string IPersistentSetup.CaptureSetup() => IsTerminal ? JsonUtility.ToJson(Describe()) : null;

        void IPersistentSetup.RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            ServerSet(!string.IsNullOrEmpty(json) && JsonUtility.FromJson<TerminalSetup>(json).terminal);
        }

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup)
        {
            if (this.RefuseOnClient()) return;
            ServerSet(((TerminalSetup)setup).terminal);
        }

        /// <summary>Server: makes it a bounty terminal, or an ordinary computer again.</summary>
        public void ServerSet(bool terminal)
        {
            if (this.RefuseOnClient()) return;
            _isTerminal.Value = terminal;
            GetComponent<ComputerDevice>().ServerDedicate(BountiesApp.AppId, terminal);
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsTerminal)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.BountyTerminal, ExamineCargoKeys.BountyTerminalFallback)));
            }
        }

        private TerminalSetup Describe() => new() { terminal = IsTerminal };

        [System.Serializable]
        private sealed class TerminalSetup
        {
            [SetupField("Bounty terminal")]
            public bool terminal;
        }
    }
}
