using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// Makes a station computer a terminal for one app: the app is on it and up when it is turned on. A mapper sets it, and the
    /// map keeps it.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public abstract class AppTerminal : InteractionTargetNetworkBehaviour, IEditableSetup, IExamineContentProvider
    {
        private readonly SyncVar<bool> _isTerminal = new();

        public bool IsTerminal => _isTerminal.Value;

        string IPersistentSetup.SetupKey => SetupKey;

        string IEditableSetup.SetupTitle => SetupTitle;

        /// <summary>The app it is for.</summary>
        protected abstract string AppId { get; }

        /// <summary>Names it in saved maps, so it never changes.</summary>
        protected abstract string SetupKey { get; }

        protected abstract string SetupTitle { get; }

        /// <summary>What a look at it says while it is a terminal.</summary>
        protected abstract string ExamineLine { get; }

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

        /// <summary>Server: makes it a terminal, or an ordinary computer again.</summary>
        public void ServerSet(bool terminal)
        {
            if (this.RefuseOnClient()) return;
            _isTerminal.Value = terminal;
            GetComponent<ComputerDevice>().ServerDedicate(AppId, terminal);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Array.Empty<IInteraction>();

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsTerminal)
            {
                sections.Add(new ExamineSection(ExamineLine));
            }
        }

        private TerminalSetup Describe() => new() { terminal = IsTerminal };

        [Serializable]
        private sealed class TerminalSetup
        {
            [SetupField("Opens on this app")]
            public bool terminal;
        }
    }
}
