using System.Collections.Generic;
using GameFramework.Interface;
using UnityEngine;

namespace GameLogic
{
    internal enum RoleActionId
    {
        None,
        LightAttack,
    }

    internal sealed class RoleActionController
    {
        private const float RequestBufferSeconds = 0.2f;

        private readonly struct ActionDefinition
        {
            public readonly string ClipName;
            public readonly float FadeDuration;
            public readonly float MoveCancelNormalizedTime;
            public readonly bool LockMovement;

            public ActionDefinition(string clipName, float fadeDuration, float moveCancelNormalizedTime, bool lockMovement)
            {
                ClipName = clipName;
                FadeDuration = fadeDuration;
                MoveCancelNormalizedTime = moveCancelNormalizedTime;
                LockMovement = lockMovement;
            }
        }

        private static readonly Dictionary<RoleActionId, ActionDefinition> Actions = new()
        {
            { RoleActionId.LightAttack, new ActionDefinition("Branch_01", 0.12f, 0.85f, true) },
        };

        private readonly ModelObj model;
        private readonly MovementController movement;
        private AnimPlayableComponent.State animation;
        private RoleActionId pendingAction;
        private float requestTimeRemaining;

        public RoleActionId CurrentAction { get; private set; }

        public RoleActionController(ModelObj model, MovementController movement)
        {
            this.model = model;
            this.movement = movement;

            foreach (ActionDefinition action in Actions.Values)
            {
                model.RequestAnimation(action.ClipName);
            }
        }

        public void RequestAction(RoleActionId action)
        {
            if (Actions.ContainsKey(action))
            {
                pendingAction = action;
                requestTimeRemaining = RequestBufferSeconds;
            }
        }

        public void Update(float deltaTime, Vector3 worldMoveInput)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            MovementController.MoveIntent moveIntent = movement.GetMoveIntent(worldMoveInput);
            if (CurrentAction != RoleActionId.None && ShouldReturnToLocomotion(moveIntent.HasInput))
            {
                CurrentAction = RoleActionId.None;
                animation = null;
            }

            UpdatePendingAction(deltaTime);
            bool allowLocomotion = CurrentAction == RoleActionId.None;
            bool lockMovement = !allowLocomotion && Actions[CurrentAction].LockMovement;
            movement.Update(deltaTime, moveIntent, allowLocomotion, lockMovement);
        }

        private bool ShouldReturnToLocomotion(bool hasMoveRequest)
        {
            if (!animation.IsCurrent)
            {
                return true;
            }

            float progress = animation.NormalizedTime;
            return progress >= 1f || (hasMoveRequest && progress >= Actions[CurrentAction].MoveCancelNormalizedTime);
        }

        private void UpdatePendingAction(float deltaTime)
        {
            if (pendingAction == RoleActionId.None)
            {
                return;
            }

            if (CurrentAction == RoleActionId.None && TryStartAction(pendingAction) != AnimationPlayResult.NotReady)
            {
                pendingAction = RoleActionId.None;
                return;
            }

            requestTimeRemaining -= deltaTime;
            if (requestTimeRemaining <= 0f)
            {
                pendingAction = RoleActionId.None;
            }
        }

        private AnimationPlayResult TryStartAction(RoleActionId id)
        {
            ActionDefinition action = Actions[id];
            AnimationPlayResult result = model.TryPlayAnimation(
                action.ClipName,
                action.FadeDuration,
                out AnimPlayableComponent.State state
            );
            if (result == AnimationPlayResult.Played)
            {
                CurrentAction = id;
                animation = state;
            }

            return result;
        }
    }
}
