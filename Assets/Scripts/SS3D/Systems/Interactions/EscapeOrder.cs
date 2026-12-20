#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile.MapEditor;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Who takes Escape, top first. Each one closes or calls itself off, and the press stops there:
    /// <list type="number">
    /// <item>a text field, a dialog or the console (their input contexts mask everything else);</item>
    /// <item>the Escape menu, which closes itself;</item>
    /// <item>a machine panel;</item>
    /// <item>a drop under way (<see cref="DropAim.ClaimsEscape"/>), throw mode or an armed interaction;</item>
    /// <item>the map editor;</item>
    /// <item>the storage panels, the last one opened first;</item>
    /// <item>the Escape menu opening.</item>
    /// </list>
    /// The machine panel, the storage panels and the Escape menu each read Escape themselves, so each asks
    /// <see cref="IsTakenAbove(Taker)"/> before acting. A new owner of Escape goes into <see cref="State"/> and this order,
    /// once, instead of into each of their checks (they had started to drift, review 2026-12-14).
    /// </summary>
    public static class EscapeOrder
    {
        /// <summary>The owners that read Escape themselves and ask what is above them.</summary>
        public enum Taker
        {
            MachinePanel,
            StoragePanel,
            EscapeMenu,
        }

        /// <summary>What holds Escape at one moment (<see cref="Current"/>).</summary>
        public struct State
        {
            /// <summary>A text field has focus, or a dialog or the console is open.</summary>
            public bool TextOrDialog;

            /// <summary>The Escape menu is open.</summary>
            public bool EscapeMenuOpen;

            /// <summary>A machine panel is open.</summary>
            public bool MachinePanelOpen;

            /// <summary>A drop under way, throw mode or an armed interaction: each calls itself off on Escape.</summary>
            public bool Aiming;

            /// <summary>The map editor is open.</summary>
            public bool MapEditor;

            /// <summary>A storage panel is open (<see cref="EscapeOrder.StoragePanelOpen"/>).</summary>
            public bool StoragePanelOpen;
        }

        /// <summary>
        /// A storage panel was open at the end of the last frame. The panels are a UI assembly the menu doesn't reference, so
        /// they set this, and both sides read it on the next frame: the menu's Escape action fires before Update.
        /// </summary>
        public static bool StoragePanelOpen { get; set; }

        /// <summary>Something above <paramref name="taker"/> holds Escape now, so it leaves this press alone.</summary>
        public static bool IsTakenAbove(Taker taker) => IsTakenAbove(taker, Current());

        /// <summary>Something above <paramref name="taker"/> holds Escape in <paramref name="state"/>.</summary>
        public static bool IsTakenAbove(Taker taker, State state)
        {
            switch (taker)
            {
                case Taker.MachinePanel:
                    return state.TextOrDialog || state.EscapeMenuOpen;
                case Taker.StoragePanel:
                    return IsTakenAbove(Taker.MachinePanel, state) || state.MachinePanelOpen || state.Aiming || state.MapEditor;
                default:
                    // Text fields, dialogs and the console mask the menu's own action, and an open menu closes itself: the menu
                    // waits on what lies between, and on a storage panel only while that panel would take the press.
                    return state.MachinePanelOpen || state.Aiming || state.MapEditor
                        || (state.StoragePanelOpen && !IsTakenAbove(Taker.StoragePanel, state));
            }
        }

        /// <summary>What holds Escape now, read from the input contexts and the owners' own claims.</summary>
        public static State Current()
        {
            InputSubSystem input = SubSystems.GetOrNull<InputSubSystem>();
            ArmedInteractionSubSystem armed = SubSystems.GetOrNull<ArmedInteractionSubSystem>();
            MapEditorSubSystem mapEditor = SubSystems.GetOrNull<MapEditorSubSystem>();
            return new State
            {
                TextOrDialog = InputInterface.IsCapturingText || IsPushed(input, InputContext.Dialog)
                    || IsPushed(input, InputContext.Console) || IsPushed(input, InputContext.TextEntry),
                EscapeMenuOpen = IsPushed(input, InputContext.Menu),
                MachinePanelOpen = IsPushed(input, InputContext.MachineUI),
                Aiming = DropAim.ClaimsEscape || CombatInteractionNetwork.ThrowModeClaimsEscape || (armed != null && armed.IsArmed),
                MapEditor = IsPushed(input, InputContext.MapEditor) || (mapEditor != null && mapEditor.IsActive),
                StoragePanelOpen = StoragePanelOpen,
            };
        }

        private static bool IsPushed(InputSubSystem input, InputContext context) => input != null && input.IsContextPushed(context);
    }
}
