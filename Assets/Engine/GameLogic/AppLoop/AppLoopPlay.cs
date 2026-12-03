using GameFramework.Common;

namespace GameLogic
{
    internal class AppLoopPlay : StateBase
    {
        private CameraFollowComponent cameraFollow;

        public override string GetID()
        {
            return "Play";
        }

        public override void StateEnter(params object[] paramList)
        {
            cameraFollow = SceneCtrl.GetMainRole()?.GetComponent<CameraFollowComponent>();
            cameraFollow?.StartFollowing();
        }

        public override void StateQuit(params object[] paramList)
        {
            cameraFollow?.StopFollowing();
            cameraFollow = null;
        }
    }
}
