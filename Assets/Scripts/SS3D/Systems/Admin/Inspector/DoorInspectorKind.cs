using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// An airlock (Phase 6): its position, bolts (an admin's, whatever the wires say), welds, emergency access and close
    /// delay; its power and the APC that feeds it, and the wiring's lamps, read only; the access it asks for, as tags an admin
    /// can add and remove, and whether it needs any one or all of them. An admin's access replaces the room's for this door,
    /// this round (<see cref="AirLockAccessGate.ServerSetRequiredAccess"/>).
    /// </summary>
    public sealed class DoorInspectorKind : IInspectorKind
    {
        public const string PositionKey = "door.position";
        public const string BoltedKey = "door.bolted";
        public const string WeldedKey = "door.welded";
        public const string EmergencyKey = "door.emergency";
        public const string DelayKey = "door.delay";
        public const string AccessKeyPrefix = "door.access.";
        public const string AddAccessKey = "door.access.add";
        public const string NeedsKey = "door.needs";
        public const string RoomAccessKey = "door.roomaccess";

        private static readonly string[] Positions = { "Closed", "Open" };
        private static readonly string[] Needs = { "Any one", "All" };

        public int Order => 300;

        public bool Matches(InspectSubject subject) => subject.Root != null && subject.Root.GetComponent<AirLockOpener>() != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            AirLockOpener door = subject.Root.GetComponent<AirLockOpener>();
            MachineWiring wiring = subject.Root.GetComponent<MachineWiring>();
            AirLockAccessGate gate = subject.Root.GetComponent<AirLockAccessGate>();
            string area = AreaOf(door, out _);
            builder.Header(GenericInspectorKind.DisplayName(subject.Root),
                string.Join(" · ", GenericInspectorKind.PrefabId(subject.Root), area ?? "No area"), "door", "access");
            builder.SetStatus(StatusOf(door, out string tone), tone, tone == "warn" ? "lock" : null);

            DoorSection(builder, door, wiring, gate);
            PowerSection(builder, door, wiring);
            if (gate != null)
            {
                AccessSection(builder, door, gate);
            }

            GenericInspectorKind.ObjectSection(subject, builder);
        }

        private static string StatusOf(AirLockOpener door, out string tone)
        {
            if (door.IsWelded || door.IsBolted)
            {
                tone = "warn";
                return door.IsWelded ? "Welded" : "Bolted";
            }

            tone = door.IsOpen ? "ok" : "info";
            return door.IsOpen ? "Open" : "Closed";
        }

        private static void DoorSection(InspectBuilder builder, AirLockOpener door, MachineWiring wiring, AirLockAccessGate gate)
        {
            InspectSectionBuilder section = builder.Section("Door", "door", "access");
            section.Choice(PositionKey, "Position", Positions, door.IsOpen ? 1 : 0, open => SetPosition(door, open == 1));
            if (wiring != null)
            {
                section.Toggle(BoltedKey, "Bolted", wiring.Bolted, bolted => Require(wiring.ServerSetBolted(bolted), "The bolts are already there"));
            }
            else
            {
                section.Text("Bolted", "No bolts: it has no wiring");
            }

            section.Toggle(WeldedKey, "Welded", door.IsWelded, welded => Require(door.ServerSetWelded(welded), "Only a shut door can be welded"));
            if (gate != null)
            {
                section.Toggle(EmergencyKey, "Emergency access", gate.EmergencyAccess, gate.ServerSetEmergencyAccess);
            }

            section.Number(DelayKey, "Closes after", door.AutoCloseDelay, 0.5f, 60f, "s", door.SetAutoCloseDelay);
        }

        /// <summary>Open holds it open (no close timer) until an admin or a hand shuts it; bolts and welds hold it either way.</summary>
        private static void SetPosition(AirLockOpener door, bool open)
        {
            if (door.IsBolted || door.IsWelded)
            {
                throw new InspectRefusedException(door.IsWelded ? "It is welded shut" : "It is bolted: raise the bolts first");
            }

            if (open)
            {
                Require(door.ServerDebugHoldOpen(), "It has no power to open");
            }
            else
            {
                door.ServerCloseFromInteraction();
            }
        }

        private static void PowerSection(InspectBuilder builder, AirLockOpener door, MachineWiring wiring)
        {
            InspectSectionBuilder section = builder.Section("Power and lights", "bolt", "power");
            section.Text("Powered", door.IsPowered ? "Yes" : "No");
            FishNet.Object.NetworkObject apcObject = ApcOf(door);
            if (apcObject != null)
            {
                section.Link("Fed by", GenericInspectorKind.DisplayName(apcObject.gameObject), InspectTarget.ForObject(apcObject.ObjectId)).WithIcon("bolt");
            }
            else
            {
                section.Text("Fed by", "No APC");
            }

            if (wiring == null)
            {
                return;
            }

            section.Text("Wiring", wiring.StateLine());
            WireLampTone[] lamps = wiring.Lamps();
            IReadOnlyList<string> labels = WireSets.LampLabels(wiring.Kind);
            for (int i = 0; i < lamps.Length && i < labels.Count; i++)
            {
                section.Text(labels[i], LampWords(lamps[i]));
            }
        }

        private static FishNet.Object.NetworkObject ApcOf(AirLockOpener door)
        {
            IElectricDevice device = door.GetComponent<IElectricDevice>();
            if (device == null || !SubSystems.TryGet(out AreaSubSystem areas) || !areas.TryGetEffectiveApcForDevice(device, out IApcChannelSource apc))
            {
                return null;
            }

            Component fed = apc as Component;
            return fed != null ? fed.GetComponentInParent<FishNet.Object.NetworkObject>() : null;
        }

        private static string LampWords(WireLampTone tone) => tone switch
        {
            WireLampTone.Ok => "Lit",
            WireLampTone.Warn => "Lit, amber",
            WireLampTone.Danger => "Lit, red",
            _ => "Dark",
        };

        /// <summary>The access as tags (× removes one), Add access, Needs, and where the access comes from.</summary>
        private static void AccessSection(InspectBuilder builder, AirLockOpener door, AirLockAccessGate gate)
        {
            InspectSectionBuilder section = builder.Section("Access", "card", "access");
            AccessMask required = gate.ResolveRequiredAccess();
            foreach (AccessLevelEntry entry in AccessLevelCatalog.AllEditableLevels)
            {
                if (required.HasAll(new AccessMask(entry.Level)))
                {
                    AccessLevel level = entry.Level;
                    section.Tag(string.Concat(AccessKeyPrefix, level.ToString()), entry.DisplayName, "info",
                        () => SetAccess(gate, required.Without(level), gate.NeedsAll, string.Concat("Removed ", entry.DisplayName))).WithIcon("card");
                }
            }

            if (required.IsNone)
            {
                section.Text("Asks for", gate.EmergencyAccess ? "Nothing: emergency access" : "Nothing: anyone opens it");
            }

            section.Search(AddAccessKey, "Add access", 1, (id, _) =>
            {
                AccessLevelEntry entry = ResolveLevel(id);
                if (required.HasAll(new AccessMask(entry.Level)))
                {
                    throw new InspectRefusedException(string.Concat("It asks for ", entry.DisplayName, " already"));
                }

                return SetAccess(gate, required.With(entry.Level), gate.NeedsAll, string.Concat("Added ", entry.DisplayName));
            }, InspectCatalogs.Access);

            section.Choice(NeedsKey, "Needs", Needs, gate.NeedsAll ? 1 : 0,
                all => gate.ServerSetRequiredAccess(gate.ResolveRequiredAccess(), all == 1));

            string room = AreaOf(door, out AreaRecord record);
            section.Text("Set by", gate.HasAccessOverride ? "An admin, for this door" : string.Concat("The room", room != null ? string.Concat(" (", room, ")") : string.Empty));
            if (gate.HasAccessOverride)
            {
                section.UndoableAction(RoomAccessKey, "Use the room's access", () =>
                {
                    Restore before = Restore.Of(gate);
                    gate.ServerClearRequiredAccess();
                    return new InspectDone("Back to the room's access", before.Apply);
                }).WithIcon("refresh");
            }
            else if (record == null)
            {
                section.Text("Room", "None: the door's own default");
            }
        }

        /// <summary>The levels <paramref name="access"/> holds, as read-only tags (a container's lock).</summary>
        public static void AccessTags(InspectSectionBuilder section, AccessMask access)
        {
            foreach (AccessLevelEntry entry in AccessLevelCatalog.AllEditableLevels)
            {
                if (access.HasAll(new AccessMask(entry.Level)))
                {
                    section.Tag(null, entry.DisplayName, "info", null).WithIcon("card");
                }
            }
        }

        /// <summary>Sets an admin's access on the door; the undo puts back what it asked for before.</summary>
        private static InspectDone SetAccess(AirLockAccessGate gate, AccessMask required, bool needsAll, string words)
        {
            Restore before = Restore.Of(gate);
            gate.ServerSetRequiredAccess(required, needsAll);
            return new InspectDone(words, before.Apply);
        }

        /// <summary>The access level a search picked, by its <see cref="AccessLevel"/> name; refuses one that isn't listed.</summary>
        public static AccessLevelEntry ResolveLevel(string id)
        {
            // By name only: Enum.TryParse also reads numbers and comma lists.
            if (!string.IsNullOrEmpty(id) && char.IsLetter(id[0]) && Enum.TryParse(id, false, out AccessLevel level))
            {
                foreach (AccessLevelEntry entry in AccessLevelCatalog.AllEditableLevels)
                {
                    if (entry.Level == level)
                    {
                        return entry;
                    }
                }
            }

            throw new InspectRefusedException(string.Concat("No access level \"", id, "\""));
        }

        private static string AreaOf(AirLockOpener door, out AreaRecord record)
        {
            record = null;
            if (!SubSystems.TryGet(out AreaSubSystem areas) || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return null;
            }

            return areas.TryGetAreaForTile(tiles.QueryService.WorldToTile(door.transform.position), out record) ? record.DisplayName : null;
        }

        private static void Require(bool done, string otherwise)
        {
            if (!done)
            {
                throw new InspectRefusedException(otherwise);
            }
        }

        /// <summary>What a door's access was, to put back.</summary>
        private readonly struct Restore
        {
            private readonly AirLockAccessGate _gate;
            private readonly bool _had;
            private readonly AccessMask _access;
            private readonly bool _needsAll;

            private Restore(AirLockAccessGate gate, bool had, AccessMask access, bool needsAll)
            {
                _gate = gate;
                _had = had;
                _access = access;
                _needsAll = needsAll;
            }

            public static Restore Of(AirLockAccessGate gate) => new(gate, gate.HasAccessOverride, gate.ResolveRequiredAccess(), gate.NeedsAll);

            public string Apply()
            {
                if (_gate == null)
                {
                    throw new InspectRefusedException("The door is gone");
                }

                if (_had)
                {
                    _gate.ServerSetRequiredAccess(_access, _needsAll);
                }
                else
                {
                    _gate.ServerClearRequiredAccess();
                }

                return "the access it asked for before";
            }
        }
    }
}
