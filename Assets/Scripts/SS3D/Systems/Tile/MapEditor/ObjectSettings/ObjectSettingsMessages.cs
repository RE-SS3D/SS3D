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

        /// <summary>What the object's storages hold (<see cref="ObjectContents"/>); empty when it has none.</summary>
        public ObjectContentsRow[] Contents;

        /// <summary>A one-off message about the last contents edit ("That doesn't fit"); shown as a toast.</summary>
        public string Notice;
    }

    /// <summary>What an <see cref="ObjectContentsEdit"/> does.</summary>
    public enum ObjectContentsAction : byte
    {
        /// <summary>Deletes the item at the path, with what it holds.</summary>
        Remove = 0,

        /// <summary>Sets the stack at the path to <see cref="ObjectContentsEdit.Amount"/>.</summary>
        SetCount = 1,

        /// <summary>Puts <see cref="ObjectContentsEdit.Amount"/> new <see cref="ObjectContentsEdit.AssetName"/> into the storage at the path.</summary>
        Add = 2,

        /// <summary>Deletes everything in the storage at the path but what its preset packed.</summary>
        Empty = 3,

        /// <summary>Switches the preset of the storage at the path: on with an <see cref="ObjectContentsEdit.Amount"/> of 1, off with 0.</summary>
        SetPreset = 4,
    }

    /// <summary>Client → server: change what a placed object's storage holds, then answer with its settings again.</summary>
    [Serializable]
    public struct ObjectContentsEdit : IBroadcast
    {
        public int ObjectId;

        /// <summary>A storage or an item in one, as <see cref="ObjectContentsRow.Path"/> names it.</summary>
        public string Path;

        public byte Action;
        public int Amount;

        /// <summary>The item asset to add (<see cref="ObjectContentsAction.Add"/> only).</summary>
        public string AssetName;
    }

    /// <summary>One row of the Contents section: a storage, or an item in one (nested ones deeper).</summary>
    [Serializable]
    public struct ObjectContentsRow
    {
        /// <summary>
        /// Where it is: storage keys and item slots from the object down, "container", "container@0,1",
        /// "container@0,1/container:Pocket" (<see cref="ObjectContents.TryResolve"/>).
        /// </summary>
        public string Path;

        public string Label;

        /// <summary>True for a storage row, false for an item.</summary>
        public bool IsStorage;

        /// <summary>0 for the object's own storages, 1 for what they hold, and so on.</summary>
        public int Depth;

        /// <summary>An item's stack size; a storage's items.</summary>
        public int Count;

        /// <summary>An item's largest stack (1: doesn't stack); a storage's slots.</summary>
        public int Max;

        /// <summary>A storage's <see cref="SS3D.Systems.Inventory.Containers.ContainerContentsSetup.PresetUse"/>: unsaid when its type has no preset.</summary>
        public byte Preset;

        /// <summary>How many of an item's <see cref="Count"/> the preset packed: those can't be taken out here, only by switching it off.</summary>
        public int PresetCount;

        /// <summary>Where an Add aimed at this row goes: a storage's own path, an item's first storage, or empty.</summary>
        public string AddPath;

        /// <summary>An item's asset, as the palette names it (more of the same, its icon); empty for a storage.</summary>
        public string AssetName;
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
