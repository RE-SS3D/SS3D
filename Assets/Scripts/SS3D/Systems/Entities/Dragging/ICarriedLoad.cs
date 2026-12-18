using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>Something a body carries in both hands (a tabletop machine, <c>CarriedMachine</c>), as the hands see it (<see cref="CarryHands"/>).</summary>
    public interface ICarriedLoad
    {
        /// <summary>The verb that puts it down, offered by an empty hand on whatever is clicked.</summary>
        IPutDownLoadInteraction PutDown { get; }

        /// <summary>Owner: put it down in front of the body, or wherever there is room.</summary>
        void RequestPutDown();

        /// <summary>Server: the hands give way and it falls.</summary>
        void ServerLetGo();
    }

    /// <summary>Putting down what both hands carry: the one thing full hands can do.</summary>
    public interface IPutDownLoadInteraction : IPlaceInteraction
    {
    }
}
