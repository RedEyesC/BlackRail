using GameFramework.Input;
using UnityEngine;

namespace GameLogic
{
    internal class Role : Obj
    {
        private float _moveSpeed = 4f;

        private RoleActionController _actionController;

        public RoleActionId CurrentAction => _actionController?.CurrentAction ?? RoleActionId.None;

        public Role()
            : base(BodyType.Role) { }

        public override void Init(BodyType bodyType)
        {
            base.Init(bodyType);

            SetModelChangeCallback(
                (model) =>
                {
                    var movement = new MovementController(this, model);
                    movement.SetMoveSpeed(_moveSpeed);
                    _actionController = new RoleActionController(model, movement);
                }
            );
        }

        public override void Update(float nowTime, float elapseSeconds)
        {
            if (_drawObj == null)
            {
                return;
            }

            if (_actionController != null)
            {
                Vector2 moveInput = new Vector2(
                    InputManager.GetAxis("Action", "Horizontal"),
                    InputManager.GetAxis("Action", "Vertical")
                );
                if (InputManager.GetButtonDown("Action", "LightAttack"))
                {
                    RequestAction(RoleActionId.LightAttack);
                }

                _actionController.Update(elapseSeconds, GetCameraRelativeMoveInput(moveInput));
            }

            base.Update(nowTime, elapseSeconds);
        }

        public void RequestAction(RoleActionId action)
        {
            _actionController?.RequestAction(action);
        }

        public override void Destroy()
        {
            _actionController = null;
            base.Destroy();
        }

        private static Vector3 GetCameraRelativeMoveInput(Vector2 moveInput)
        {
            if (moveInput == Vector2.zero)
            {
                return Vector3.zero;
            }

            var cameraForwardValue = CameraCtrl.GetMainCameraForward();
            Vector3 cameraForward = new Vector3(cameraForwardValue.x, cameraForwardValue.y, cameraForwardValue.z);
            cameraForward.y = 0f;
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
