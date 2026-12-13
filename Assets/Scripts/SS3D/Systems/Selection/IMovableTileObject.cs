namespace SS3D.Systems.Selection
{
    /// <summary>
    /// A tile object that can leave its tile: furniture that is dragged or shoved (<c>Draggable</c>). Other tile objects stay
    /// put, so the pick index never looks for them anywhere but where they were placed; this one's selectables count as
    /// moving (<see cref="Selectable.CanMove"/>), so it stays pickable wherever it is taken.
    /// </summary>
    public interface IMovableTileObject
    {
    }
}
