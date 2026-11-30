using GameFramework.Interface;
using UnityEngine;

namespace GameLogic
{
    internal sealed partial class MovementController
    {
        private const string RunStopClip = "Run_End";
        private static Vector3 tempVec3 = new Vector3();

        // Input.
        public float inputDeadZone = 0.05f;
        public float inputResponsePower = 1.6f;
        public float runInputThreshold = 0.65f;

        // Direction-dependent movement speed.
        public float walkForwardSpeed = 1.75f;
        public float walkSideSpeed = 1.5f;
        public float runForwardSpeed = 4f;
        public float runSideSpeed = 3f;

        // Code-driven movement.
        public float acceleration = 28f;
        public float brakingDeceleration = 34f;
        public float directionChangeAccelerationMultiplier = 2f;
        public float rotationSpeed = 1080f;
        public bool rotateToMoveDirection = true;

        // Locomotion.
        public float locomotionExitSpeed = 0.12f;
        public float locomotionDampTime = 0.12f;

        // Animation speed matching.
        public bool syncAnimationPlaybackSpeed = true;
        public float animationVelocityScale = 1f;
        public float minAnimationPlaybackSpeed = 0.25f;
        public float maxAnimationPlaybackSpeed = 1.6f;
        public float animationSpeedEpsilon = 0.05f;

        // Animation names.
        public string locomotion = "Locomotion";
        public string walk = "Walk";
        public string run = "Run";
        public string idle = "Idle";

        private AnimPlayableComponent.LinearMixerState _locomotionState;
        private readonly AnimPlayableComponent.LinearMixerTransition _locomotionTransition;
        private AnimPlayableComponent.State _runStopState;

        private readonly Obj owner;
        private readonly ModelObj model;

        private Vector3 velocity;
        private Vector3 previousPosition;
        private Vector3 desiredMoveDirection;
        private Vector3 facingForward = Vector3.forward;
        private float desiredYaw;
        private float facingYaw;
        private float rawMoveInputAmount;
        private float moveInputAmount;
        private float locomotionValue;
        private float moveSpeed;
        private float measuredPlanarSpeed;
        private float targetMoveSpeed;
        private bool hasPreviousPosition;
        private bool hadMoveRequest;

        public MovementController(Obj owner, ModelObj model)
        {
            this.owner = owner;
            this.model = model;
            _locomotionTransition = CreateLocomotionTransition();
            model.RequestAnimation(_locomotionTransition);
            model.RequestAnimation(RunStopClip);
            PlayLocomotion(0f);
        }

        public string CurrentStateName => ShouldReturnToIdle() ? "Idle" : "Locomotion";

        private bool HasMoveInput => rawMoveInputAmount > inputDeadZone && desiredMoveDirection != Vector3.zero;
        private bool WantsRun => rawMoveInputAmount >= runInputThreshold;

        // Public control API.
        private void SetMoveInput(Vector3 worldMoveDirection, float inputAmount)
        {
            rawMoveInputAmount = Mathf.Clamp01(inputAmount);
            desiredMoveDirection = rawMoveInputAmount > inputDeadZone ? NormalizePlanar(worldMoveDirection) : Vector3.zero;
            moveInputAmount = HasMoveInput ? GetEffectiveInputAmount(rawMoveInputAmount) : 0f;
        }

        public void SetFacingForward(Vector3 forward)
        {
            Vector3 planarForward = NormalizePlanar(forward);
            if (planarForward != Vector3.zero)
            {
                facingForward = planarForward;
                facingYaw = DirectionToYaw(facingForward);
            }
        }

        public void SetMoveSpeed(float speed)
        {
            moveSpeed = Mathf.Max(0f, speed);
        }

        public void Update(
            float deltaTime,
            Vector3 moveDirection,
            float moveAmount,
            bool hasMoveRequest,
            bool allowLocomotion,
            bool lockMovement
        )
        {
            UpdateRunStop(hasMoveRequest, allowLocomotion);
            hadMoveRequest = hasMoveRequest;
            bool playMixer = allowLocomotion && _runStopState == null;
            SetMoveInput(moveDirection, playMixer ? moveAmount : 0f);
            UpdateDesiredYaw();
            UpdateCodeDrivenMovement(deltaTime, lockMovement);
            DampLocomotionValue(deltaTime, GetTargetLocomotionValue());
            if (playMixer)
            {
                EnsureLocomotionPlaying(locomotionValue);
                UpdateLocomotionParameter(locomotionValue);
                UpdateAnimationPlaybackSpeed();
            }
        }

        private void UpdateRunStop(bool hasMoveRequest, bool allowLocomotion)
        {
            if (!allowLocomotion)
            {
                _runStopState = null;
                return;
            }

            if (_runStopState != null)
            {
                if (hasMoveRequest || !_runStopState.IsCurrent || _runStopState.NormalizedTime >= 1f)
                {
                    _runStopState = null;
                }

                return;
            }

            if (
                hadMoveRequest
                && !hasMoveRequest
                && GetCurrentPlanarSpeed() > walkForwardSpeed * GetMoveSpeedScale()
                && model.TryPlayAnimation(RunStopClip, 0.10f, out AnimPlayableComponent.State state) == AnimationPlayResult.Played
            )
            {
                _runStopState = state;
            }
        }

        // Locomotion mixer.
        private void DampLocomotionValue(float deltaTime, float targetValue)
        {
            float lerp = locomotionDampTime <= 0f ? 1f : 1f - Mathf.Exp(-deltaTime / locomotionDampTime);
            locomotionValue = Mathf.Lerp(locomotionValue, targetValue, lerp);
        }

        private void PlayLocomotion(float parameter)
        {
            locomotionValue = parameter;
            EnsureLocomotionPlaying(parameter);
            UpdateLocomotionParameter(parameter);
        }

        private void EnsureLocomotionPlaying(float parameter)
        {
            if (_locomotionState != null && _locomotionState.IsValid && _locomotionState.IsCurrent)
            {
                UpdateLocomotionPlaybackSpeed();
                return;
            }

            _locomotionTransition.DefaultParameter = parameter;
            _locomotionTransition.FadeDuration = _locomotionState != null && _locomotionState.IsValid ? 0.12f : 0f;
            AnimationPlayResult result = model.TryPlayAnimation(_locomotionTransition, out AnimPlayableComponent.State state);
            if (result == AnimationPlayResult.Played)
            {
                _locomotionState = state as AnimPlayableComponent.LinearMixerState;
            }

            UpdateLocomotionPlaybackSpeed();
        }

        private void UpdateLocomotionParameter(float parameter)
        {
            if (_locomotionState == null || !_locomotionState.IsValid)
            {
                EnsureLocomotionPlaying(parameter);
                return;
            }

            _locomotionState.Parameter = parameter;
        }

        private AnimPlayableComponent.LinearMixerTransition CreateLocomotionTransition()
        {
            AnimPlayableComponent.LinearMixerChild[] locomotionChildren = new AnimPlayableComponent.LinearMixerChild[3];
            locomotionChildren[0] = new AnimPlayableComponent.LinearMixerChild(idle, 0f);
            locomotionChildren[1] = new AnimPlayableComponent.LinearMixerChild(walk, 1f);
            locomotionChildren[2] = new AnimPlayableComponent.LinearMixerChild(run, 2f);

            AnimPlayableComponent.LinearMixerTransition transition = new AnimPlayableComponent.LinearMixerTransition(
                locomotionChildren,
                locomotionValue,
                false,
                locomotion
            );

            return transition;
        }

        private float GetTargetLocomotionValue()
        {
            if (HasMoveInput)
            {
                return WantsRun ? 2f : 1f;
            }

            return GetLocomotionValueFromSpeed(GetCurrentPlanarSpeed());
        }

        private bool ShouldReturnToIdle()
        {
            return !HasMoveInput && GetCurrentPlanarSpeed() <= locomotionExitSpeed;
        }

        private float GetLocomotionValueFromSpeed(float speed)
        {
            if (speed <= 0f)
            {
                return 0f;
            }

            float speedScale = GetMoveSpeedScale();
            float walkSpeed = Mathf.Max(0.0001f, walkForwardSpeed * speedScale);
            float runSpeed = Mathf.Max(walkSpeed + 0.0001f, runForwardSpeed * speedScale);
            if (speed <= walkSpeed)
            {
                return Mathf.InverseLerp(0f, walkSpeed, speed);
            }

            return Mathf.Lerp(1f, 2f, Mathf.InverseLerp(walkSpeed, runSpeed, speed));
        }

        // Playback speed matching.
        private void UpdateAnimationPlaybackSpeed()
        {
            if (!syncAnimationPlaybackSpeed)
            {
                if (_locomotionState != null && _locomotionState.IsValid)
                {
                    _locomotionState.PlaybackSpeed = 1f;
                }

                return;
            }

            if (_locomotionState == null || !_locomotionState.IsValid || !_locomotionState.IsCurrent)
            {
                return;
            }

            ApplyAnimationPlaybackSpeed(_locomotionState);
        }

        private void UpdateLocomotionPlaybackSpeed()
        {
            if (_locomotionState == null || !_locomotionState.IsValid)
            {
                return;
            }

            ApplyAnimationPlaybackSpeed(_locomotionState);
        }

        private void ApplyAnimationPlaybackSpeed(AnimPlayableComponent.State state)
        {
            if (state == null || !state.IsValid)
            {
                return;
            }

            state.PlaybackSpeed = CalculateAnimationPlaybackSpeed(state);
        }

        private float CalculateAnimationPlaybackSpeed(AnimPlayableComponent.State state)
        {
            if (!syncAnimationPlaybackSpeed || state == null)
            {
                return 1f;
            }

            float animatedPlanarSpeed = GetStateAnimatedPlanarSpeed(state);

            float currentPlanarSpeed = GetCurrentPlanarSpeed();
            float targetSpeed = currentPlanarSpeed > animationSpeedEpsilon ? currentPlanarSpeed : targetMoveSpeed;
            if (targetSpeed <= animationSpeedEpsilon || animatedPlanarSpeed <= animationSpeedEpsilon)
            {
                return 1f;
            }

            float minSpeed = Mathf.Min(minAnimationPlaybackSpeed, maxAnimationPlaybackSpeed);
            float maxSpeed = Mathf.Max(minAnimationPlaybackSpeed, maxAnimationPlaybackSpeed);
            return Mathf.Clamp(targetSpeed / animatedPlanarSpeed, minSpeed, maxSpeed);
        }

        private float GetStateAnimatedPlanarSpeed(AnimPlayableComponent.State state)
        {
            float sampledSpeed = state.AveragePlanarSpeed * Mathf.Max(0f, animationVelocityScale);
            if (sampledSpeed > animationSpeedEpsilon)
            {
                return sampledSpeed;
            }

            return GetFallbackAnimatedPlanarSpeed();
        }

        private float GetFallbackAnimatedPlanarSpeed()
        {
            if (locomotionValue <= 0f)
            {
                return 0f;
            }

            if (locomotionValue <= 1f)
            {
                return Mathf.Lerp(0f, walkForwardSpeed, locomotionValue);
            }

            return Mathf.Lerp(walkForwardSpeed, runForwardSpeed, Mathf.Clamp01(locomotionValue - 1f));
        }

        // Movement targets and speed calculation.
        private float GetTargetMoveSpeed()
        {
            if (!HasMoveInput)
            {
                return 0f;
            }

            return GetDirectionalMoveSpeed(desiredMoveDirection) * moveInputAmount;
        }

        private float GetDirectionalMoveSpeed(Vector3 worldDirection)
        {
            Vector3 forward = NormalizePlanar(facingForward);
            if (forward == Vector3.zero || worldDirection == Vector3.zero)
            {
                return GetForwardSpeed();
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float sideAmount = Mathf.Abs(Vector3.Dot(worldDirection, right));
            float forwardAmount = Mathf.Abs(Vector3.Dot(worldDirection, forward));
            float totalAmount = sideAmount + forwardAmount;
            if (totalAmount <= 0.0001f)
            {
                return GetForwardSpeed();
            }

            return (sideAmount * GetSideSpeed() + forwardAmount * GetForwardSpeed()) / totalAmount;
        }

        private float GetForwardSpeed()
        {
            float speedScale = GetMoveSpeedScale();
            return (WantsRun ? runForwardSpeed : walkForwardSpeed) * speedScale;
        }

        private float GetSideSpeed()
        {
            float speedScale = GetMoveSpeedScale();
            return (WantsRun ? runSideSpeed : walkSideSpeed) * speedScale;
        }

        private float GetMoveSpeedScale()
        {
            if (moveSpeed <= 0f || runForwardSpeed <= 0f)
            {
                return 1f;
            }

            return moveSpeed / runForwardSpeed;
        }

        private float GetCurrentPlanarSpeed()
        {
            Vector3 planarVelocity = velocity;
            planarVelocity.y = 0f;
            return Mathf.Max(measuredPlanarSpeed, planarVelocity.magnitude);
        }

        // Code-driven movement.
        private void UpdateCodeDrivenMovement(float deltaTime, bool lockMovement)
        {
            if (deltaTime <= 0f || owner == null || owner.root == null)
            {
                return;
            }

            if (lockMovement)
            {
                velocity = Vector3.zero;
                targetMoveSpeed = 0f;
            }
            else
            {
                UpdatePlanarVelocity(deltaTime);
                RotateToDesiredMoveDirection(deltaTime);
            }

            ApplyPlanarMovement(deltaTime);
        }

        private void UpdatePlanarVelocity(float deltaTime)
        {
            targetMoveSpeed = GetTargetMoveSpeed();
            Vector3 targetVelocity = desiredMoveDirection * targetMoveSpeed;

            float currentAcceleration = GetVelocityAcceleration(targetVelocity);
            velocity = Vector3.MoveTowards(velocity, targetVelocity, currentAcceleration * deltaTime);

            velocity.y = 0f;
        }

        private float GetVelocityAcceleration(Vector3 targetVelocity)
        {
            Vector3 planarVelocity = velocity;
            planarVelocity.y = 0f;
            targetVelocity.y = 0f;

            if (!HasMoveInput || targetVelocity.sqrMagnitude <= 0.0001f)
            {
                return brakingDeceleration;
            }

            if (planarVelocity.sqrMagnitude <= 0.0001f)
            {
                return acceleration;
            }

            float directionDot = Vector3.Dot(planarVelocity.normalized, targetVelocity.normalized);
            if (directionDot < 0.35f)
            {
                return acceleration * Mathf.Max(1f, directionChangeAccelerationMultiplier);
            }

            return targetVelocity.sqrMagnitude >= planarVelocity.sqrMagnitude ? acceleration : brakingDeceleration;
        }

        private void RotateToDesiredMoveDirection(float deltaTime)
        {
            if (!rotateToMoveDirection || desiredMoveDirection == Vector3.zero)
            {
                return;
            }

            float targetYaw = desiredYaw;
            targetYaw = facingYaw + Mathf.DeltaAngle(facingYaw, targetYaw);

            float yawDelta = Mathf.DeltaAngle(facingYaw, targetYaw);
            float yawStep = Mathf.Clamp(yawDelta, -rotationSpeed * deltaTime, rotationSpeed * deltaTime);

            facingYaw = NormalizeYaw(facingYaw + yawStep);
            facingForward = YawToDirection(facingYaw);
            owner.SetDir(facingForward.x, facingForward.z);
        }

        private void ApplyPlanarMovement(float deltaTime)
        {
            Vector3 position = owner.root.position;
            Vector3 beforePosition = position;
            Vector3 delta = velocity * deltaTime;
            if (delta.sqrMagnitude > 0.000001f)
            {
                position += delta;
            }

            position.y = GetHeightByRayCast(position.x, position.z);
            owner.SetPosition(position.x, position.y, position.z);
            UpdateMeasuredPlanarSpeed(beforePosition, position, deltaTime);
        }

        private void UpdateMeasuredPlanarSpeed(Vector3 beforePosition, Vector3 position, float deltaTime)
        {
            Vector3 planarDelta = hasPreviousPosition ? position - previousPosition : position - beforePosition;
            planarDelta.y = 0f;
            measuredPlanarSpeed = deltaTime > 0f ? planarDelta.magnitude / deltaTime : 0f;
            previousPosition = position;
            hasPreviousPosition = true;
        }

        // Movement directions derived from input.
        private void UpdateDesiredYaw()
        {
            if (desiredMoveDirection != Vector3.zero)
            {
                desiredYaw = DirectionToYaw(desiredMoveDirection);
            }
        }

        // World helpers.
        public static float GetHeightByRayCast(float x, float z)
        {
            int layerMask = 1 << LayerMask.NameToLayer("Default");

            tempVec3.Set(x, 1000, z);
            Ray ray = new Ray(tempVec3, Vector3.down);
            if (Physics.Raycast(ray, out RaycastHit hit, 1500f, layerMask))
            {
                return hit.point.y;
            }
            return -9999f;
        }

        private static Vector3 NormalizePlanar(Vector3 vector)
        {
            vector.y = 0f;
            return vector.sqrMagnitude > 0.0001f ? vector.normalized : Vector3.zero;
        }

        private static float DirectionToYaw(Vector3 direction)
        {
            return Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }

        private static Vector3 YawToDirection(float yaw)
        {
            float radians = yaw * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        }

        private static float NormalizeYaw(float yaw)
        {
            return Mathf.DeltaAngle(0f, yaw);
        }

        private float GetEffectiveInputAmount(float inputAmount)
        {
            if (inputAmount <= inputDeadZone)
            {
                return 0f;
            }

            float normalizedInput = Mathf.InverseLerp(inputDeadZone, 1f, inputAmount);
            return Mathf.Pow(normalizedInput, Mathf.Max(0.01f, inputResponsePower));
        }

    }
}
