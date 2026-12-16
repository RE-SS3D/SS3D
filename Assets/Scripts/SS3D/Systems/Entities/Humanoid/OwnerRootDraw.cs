namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Runs <see cref="HumanoidLivingController.DrawOwnerRoot"/> at the start of PreLateUpdate each frame (after the tick in Update, before every
    /// LateUpdate, so <c>CameraFollow</c> and the procedural body read the drawn root) until the controller is destroyed.
    /// A UniTask player-loop item, not Coimbra's <c>PreLateUpdateEvent</c>: Coimbra starts its player-loop events from
    /// <c>Actor.Start</c>, which it compiles only with UNITY_ASSERTIONS, so in a release build they never fire (SS3D0008).
    /// </summary>
    internal sealed class OwnerRootDraw : Cysharp.Threading.Tasks.IPlayerLoopItem
    {
        private readonly HumanoidLivingController _controller;

        public OwnerRootDraw(HumanoidLivingController controller) => _controller = controller;

        public bool MoveNext()
        {
            if (_controller == null)
            {
                return false;
            }

            try
            {
                _controller.DrawOwnerRoot();
            }
            catch (System.Exception exception)
            {
                // UniTask drops an item that throws: log it and keep drawing.
                UnityEngine.Debug.LogException(exception, _controller);
            }

            return true;
        }
    }
}
