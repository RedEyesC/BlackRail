using UnityEngine;
using UnityEngine.Animations;

namespace GameFramework.Interface
{
    public partial class AnimPlayableComponent
    {
        private struct StrideWarpJob : IAnimationJob
        {
            public float Scale;
            public Vector3 Origin;
            public Vector3 Forward;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                if (!stream.isHumanStream || Mathf.Approximately(Scale, 1f))
                {
                    return;
                }

                AnimationHumanStream human = stream.AsHuman();
                WarpFoot(human, AvatarIKGoal.LeftFoot);
                WarpFoot(human, AvatarIKGoal.RightFoot);
                human.SolveIK();
            }

            private void WarpFoot(AnimationHumanStream human, AvatarIKGoal foot)
            {
                Vector3 position = human.GetGoalPositionFromPose(foot);
                float forwardOffset = Vector3.Dot(position - Origin, Forward);
                human.SetGoalPosition(foot, position + Forward * (forwardOffset * (Scale - 1f)));
                human.SetGoalWeightPosition(foot, 1f);
                human.SetGoalRotation(foot, human.GetGoalRotationFromPose(foot));
                human.SetGoalWeightRotation(foot, 1f);
            }
        }
    }
}
