using UnityEngine;

namespace GameLogic
{
    internal sealed class Role : Obj
    {
        protected override void Init()
        {
            AddComponent(new ControlComponent());
            AddComponent(new ActionComponent());
            AddComponent(new MovementComponent(4f));
            AddComponent(new CameraFollowComponent(15f, 35f, new Vector3(25f, 0f, 0f), new Vector3(0f, 0.5f, 0f)));
            AddComponent(new DisplayComponent(BodyType.Role));
        }
    }
}
