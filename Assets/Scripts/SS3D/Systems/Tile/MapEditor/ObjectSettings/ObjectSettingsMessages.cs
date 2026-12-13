using System;
using FishNet.Broadcast;
using SS3D.Data.Persistence;

namespace SS3D.Systems.Tile.MapEditor.ObjectSettings
{
    /// <summary>Client → server: what can be set on this placed object? Answered with <see cref="ObjectSettingsReply"/>.</summary>
    [Serializable]
    public struct ObjectSettingsRequest : IBroadcast
    {
        public int ObjectId;
    }

    /// <summary>Client → server: set one field of one setup component, then answer with the object's fields again.</summary>
    [Serializable]
    public struct ObjectSettingsEdit : IBroadcast
    {
        public int ObjectId;
        public string Key;
        public string Field;

        /// <summary>Invariant text, as <see cref="SetupFieldInfo.Value"/>.</summary>
        public string Value;
    }

    /// <summary>Server → client: the object's editable fields, or why there are none.</summary>
    [Serializable]
    public struct ObjectSettingsReply : IBroadcast
    {
        public int ObjectId;
        public string Title;
        public ObjectSettingsField[] Fields;

        /// <summary>Set when the server refused (no editor open, not a placed object); the panel shows it.</summary>
        public string Refusal;
    }

    /// <summary>One field of <see cref="ObjectSettingsReply"/>: a <see cref="SetupFieldInfo"/> and the component it belongs to.</summary>
    [Serializable]
    public struct ObjectSettingsField
    {
        /// <summary>The component's <see cref="IPersistentSetup.SetupKey"/>.</summary>
        public string Key;

        /// <summary>The component's <see cref="IEditableSetup.SetupTitle"/>.</summary>
        public string Group;

        public string Field;
        public string Label;
        public byte Kind;
        public string Value;
        public float Min;
        public float Max;
        public float Step;
        public string Unit;
        public string[] Choices;
        public string[] ChoiceValues;
    }
}
