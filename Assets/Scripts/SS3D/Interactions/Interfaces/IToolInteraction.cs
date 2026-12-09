namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// Work on the target with the held tool or material: pry, weld, screw a hatch, cut or wrench a device's wires, a
    /// construction step. The game cursor shows the wrench where a plain click with the held item would do it, and
    /// twists it when the click is sent. A delayed verb keeps <see cref="IInteraction"/> in its own list as well, so its
    /// <see cref="IInteraction.Priority"/> reaches interface dispatch.
    /// </summary>
    public interface IToolInteraction : IInteraction
    {
    }
}
