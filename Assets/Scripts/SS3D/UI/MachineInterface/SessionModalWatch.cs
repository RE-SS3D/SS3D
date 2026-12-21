using System;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Whether the session's machine UI or map editor is open, for UI that outlives the session and hides under them (the
    /// Main HUD and the storage panels; tech-debt P7.2 later folds both into one visibility arbiter). Each session brings
    /// new subsystems: <see cref="Follow"/> picks them up once they register, and <see cref="Forget"/> lets go of the old
    /// ones when the session ends. A destroyed subsystem reads as null but still holds the handlers, so both check the
    /// reference, not Unity's null.
    /// </summary>
    public sealed class SessionModalWatch
    {
        private readonly Action _changed;
        private readonly Action<string> _openDenied;
        private MachineInterfaceSubSystem _machineUi;
        private MapEditorSubSystem _mapEditor;

        /// <param name="changed">Either opened or closed, or a newly followed one reported its state.</param>
        /// <param name="openDenied">The map editor refused to open, with the reason to show.</param>
        public SessionModalWatch(Action changed, Action<string> openDenied = null)
        {
            _changed = changed;
            _openDenied = openDenied;
        }

        public bool MachineUiOpen { get; private set; }

        public bool MapEditorOpen { get; private set; }

        public bool AnyOpen => MachineUiOpen || MapEditorOpen;

        /// <summary>Follows the session's machine UI and map editor once they register; cheap to call every frame.</summary>
        public void Follow()
        {
            if (_machineUi == null)
            {
                DropMachineUi();
                if (SubSystems.TryGet(out MachineInterfaceSubSystem machineUi))
                {
                    _machineUi = machineUi;
                    _machineUi.InterfaceOpened += HandleMachineUiOpened;
                    _machineUi.InterfaceClosed += HandleMachineUiClosed;
                    MachineUiOpen = _machineUi.IsOpen;
                    _changed();
                }
            }

            if (_mapEditor == null)
            {
                DropMapEditor();
                if (SubSystems.TryGet(out MapEditorSubSystem mapEditor))
                {
                    _mapEditor = mapEditor;
                    _mapEditor.EditorOpened += HandleMapEditorOpened;
                    _mapEditor.EditorClosed += HandleMapEditorClosed;
                    if (_openDenied != null)
                    {
                        _mapEditor.OpenDenied += _openDenied;
                    }

                    MapEditorOpen = _mapEditor.IsActive;
                    _changed();
                }
            }
        }

        /// <summary>Lets go of both subsystems, destroyed or not; returns how many it still held.</summary>
        public int Forget()
        {
            int held = (ReferenceEquals(_machineUi, null) ? 0 : 1) + (ReferenceEquals(_mapEditor, null) ? 0 : 1);
            DropMachineUi();
            DropMapEditor();
            return held;
        }

        private void DropMachineUi()
        {
            MachineUiOpen = false;
            if (ReferenceEquals(_machineUi, null))
            {
                return;
            }

            _machineUi.InterfaceOpened -= HandleMachineUiOpened;
            _machineUi.InterfaceClosed -= HandleMachineUiClosed;
            _machineUi = null;
        }

        private void DropMapEditor()
        {
            MapEditorOpen = false;
            if (ReferenceEquals(_mapEditor, null))
            {
                return;
            }

            _mapEditor.EditorOpened -= HandleMapEditorOpened;
            _mapEditor.EditorClosed -= HandleMapEditorClosed;
            if (_openDenied != null)
            {
                _mapEditor.OpenDenied -= _openDenied;
            }

            _mapEditor = null;
        }

        private void HandleMachineUiOpened() => SetMachineUi(true);

        private void HandleMachineUiClosed() => SetMachineUi(false);

        private void HandleMapEditorOpened() => SetMapEditor(true);

        private void HandleMapEditorClosed() => SetMapEditor(false);

        private void SetMachineUi(bool open)
        {
            MachineUiOpen = open;
            _changed();
        }

        private void SetMapEditor(bool open)
        {
            MapEditorOpen = open;
            _changed();
        }
    }
}
