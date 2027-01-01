namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's modes: the animation tests, and the workbench's (<see cref="ViewerWorkbench"/>).</summary>
    public enum ViewerMode
    {
        /// <summary>Movement, stances, actions, floor states and the combat grips.</summary>
        Animation,
        /// <summary>Item holds: the body stands in its base pose holding one item at a time, in both hands (<see cref="ViewerHoldSetup"/>).</summary>
        ItemHolds,
        /// <summary>Objects: the body's pose on a seat (<see cref="ViewerSeatEdit"/>).</summary>
        Objects,
        /// <summary>Actions: the bare hands' actions (punch, shove) on a timeline (<see cref="ViewerActionStage"/>).</summary>
        Actions,
        /// <summary>Floor: how an item lies when it is put down (<see cref="ViewerFloorEdit"/>).</summary>
        Floor,
    }

    /// <summary>Which hands the Item holds mode shows holding the item.</summary>
    public enum ViewerHands
    {
        Both,
        Right,
        Left,
    }

    /// <summary>What a status line says, for its colour.</summary>
    public enum ViewerStatusKind
    {
        Info,
        Ok,
        Error,
    }

    /// <summary>What the workbench's camera looks at.</summary>
    public enum ViewerFocus
    {
        /// <summary>The point being edited: where the gizmo sits.</summary>
        Point,
        /// <summary>The item in the hand (the middle of it, or of both copies when both hands hold it), else between the hands.</summary>
        Item,
        /// <summary>The whole character: the camera pulls back to the body.</summary>
        Character,
    }
}
