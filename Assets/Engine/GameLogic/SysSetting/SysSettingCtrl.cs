using GameFramework.Input;

namespace GameLogic
{
    internal class SysSettingCtrl : BaseModule
    {
        public SysSettingCtrl() { }

        public static void InitSysSetting()
        {
            //初始化键位操作
            const float initialMoveMagnitude = 0.1f;
            InputManager.CreateDigitalAxis(
                "Action", "Horizontal", UnityEngine.KeyCode.A, UnityEngine.KeyCode.D, 3f, 3f, snap: true,
                initialMagnitude: initialMoveMagnitude, releaseImmediately: true
            );
            InputManager.CreateDigitalAxis(
                "Action", "Vertical", UnityEngine.KeyCode.W, UnityEngine.KeyCode.S, 3f, 3f, snap: true,
                initialMagnitude: initialMoveMagnitude, releaseImmediately: true
            );
            InputManager.CreateButton("Action", "LightAttack", UnityEngine.KeyCode.J);

            InputManager.SetPlayerScheme("Action");
        }
    }
}
