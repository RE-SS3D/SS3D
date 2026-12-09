using SS3D.Systems.Area;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Room form edit (name, department, ambience, lighting, access) as one undo step. Server-local: it never
    /// travels as a DTO, and it targets the room record itself rather than a recyclable area id.
    /// </summary>
    internal sealed class EditAreaPropertiesCommand : IMapEditorCommand
    {
        private readonly AreaSubSystem _areas;
        private readonly AreaRecord _room;
        private readonly string _beforeName, _beforeDepartment, _beforeAmbience, _beforeLighting;
        private readonly string _afterName, _afterDepartment, _afterAmbience, _afterLighting;
        private readonly ulong _beforeAccess, _afterAccess;

        public EditAreaPropertiesCommand(AreaSubSystem areas, AreaRecord room,
            string name, string department, string ambience, string lighting, ulong access)
        {
            _areas = areas;
            _room = room;
            _beforeName = room.DisplayName;
            _beforeDepartment = room.ParentTag;
            _beforeAmbience = room.AmbienceProfileId;
            _beforeLighting = room.LightProfileId;
            _beforeAccess = room.DefaultRequiredAccess.Value;
            _afterName = name;
            _afterDepartment = department;
            _afterAmbience = ambience;
            _afterLighting = lighting;
            _afterAccess = access;
        }

        public MapEditorCommandDto ToDto() => throw new System.NotSupportedException("Room edits are server-local commands.");
        public void Apply(MapEditorCommandContext ctx) => Set(_afterName, _afterDepartment, _afterAmbience, _afterLighting, _afterAccess);
        public void Revert(MapEditorCommandContext ctx) => Set(_beforeName, _beforeDepartment, _beforeAmbience, _beforeLighting, _beforeAccess);

        private void Set(string name, string department, string ambience, string lighting, ulong access)
        {
            if (!_areas.TryGetArea(_room.Id, out AreaRecord current) || !ReferenceEquals(current, _room))
                return;
            _areas.RenameArea(current.Id, name);
            _areas.SetParentTag(current.Id, department);
            _areas.SetAreaAmbienceProfileId(current.Id, ambience);
            _areas.SetAreaLightProfileId(current.Id, lighting);
            _areas.SetDefaultRequiredAccess(current.Id, new AccessMask(access));
        }
    }
}
