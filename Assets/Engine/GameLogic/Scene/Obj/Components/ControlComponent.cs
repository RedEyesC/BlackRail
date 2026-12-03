using GameFramework.Input;
using UnityEngine;

namespace GameLogic
{
    internal sealed class ControlComponent : ObjComponent
    {
        private ActionComponent actions;
        private MovementComponent movement;

        protected override void OnInitialize()
        {
            actions = Owner.GetComponent<ActionComponent>();
            movement = Owner.GetComponent<MovementComponent>();
        }

        public override void Update(float nowTime, float elapseSeconds)
        {
            if (movement == null || !movement.IsReadyForInput)
            {
                return;
            }

            Vector2 moveInput = new Vector2(
                InputManager.GetAxis("Action", "Horizontal"),
                InputManager.GetAxis("Action", "Vertical")
            );
            movement.SetMoveInput(GetCameraRelativeMoveInput(moveInput));
            if (InputManager.GetButtonDown("Action", "LightAttack"))
            {
                actions?.RequestAction(RoleActionId.LightAttack);
            }
        }

        private static Vector3 GetCameraRelativeMoveInput(Vector2 moveInput)
        {
            if (moveInput == Vector2.zero)
            {
                return Vector3.zero;
            }

            var cameraForwardValue = CameraCtrl.GetMainCameraForward();
            Vector3 cameraForward = new Vector3(cameraForwardValue.x, 0f, cameraForwardValue.z);
            if (cameraForward.sqrMagnitude <= 0.0001f)
            {
                cameraForward = Vector3.forward;
            }
            else
            {
                cameraForward.Normalize();
            }

            Vector3 cameraLeft = Vector3.Cross(cameraForward, Vector3.up).normalized;
            return cameraLeft * moveInput.x + cameraForward * moveInput.y;
        }
    }
}
