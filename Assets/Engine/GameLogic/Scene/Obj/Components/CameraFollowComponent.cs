using UnityEngine;

namespace GameLogic
{
    internal sealed class CameraFollowComponent : ObjComponent
    {
        private readonly float distance;
        private readonly float fieldOfView;
        private readonly Vector3 rotation;
        private readonly Vector3 lookOffset;
        private DisplayComponent display;

        public CameraFollowComponent(float distance, float fieldOfView, Vector3 rotation, Vector3 lookOffset)
        {
            this.distance = distance;
            this.fieldOfView = fieldOfView;
            this.rotation = rotation;
            this.lookOffset = lookOffset;
        }

        protected override void OnInitialize()
        {
            display = Owner.GetComponent<DisplayComponent>();
        }

        public void StartFollowing()
        {
            if (display?.Root != null)
            {
                CameraCtrl.SetFollow(this, fieldOfView);
            }
        }

        public void StopFollowing()
        {
            CameraCtrl.ClearFollow(this);
        }

        internal void UpdateCamera(Camera camera)
        {
            Transform target = display?.Root;
            if (target == null)
            {
                return;
            }

            Vector3 targetPosition = target.position;
            Vector3 offset = Quaternion.Euler(rotation) * Vector3.forward * distance;
            camera.transform.position = targetPosition - offset;
            camera.transform.LookAt(targetPosition + lookOffset);
        }

        public override void Dispose()
        {
            StopFollowing();
        }
    }
}
