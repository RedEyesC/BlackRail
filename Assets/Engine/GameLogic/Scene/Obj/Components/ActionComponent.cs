using System;
using GameFramework.Action;
using GameFramework.Asset;
using GameFramework.Interface;
using UnityEngine;

namespace GameLogic
{
    internal enum RoleActionId
    {
        None,
        LightAttack,
    }

    internal sealed class ActionComponent : ObjComponent
    {
        private const string LightAttackBundle = ActionTimelineData.BundleRoot + "/1000";
        private const string LightAttackAsset = "1000_1000";
        private const float RequestBufferSeconds = 0.2f;
        private const float MoveCancelNormalizedTime = 0.85f;
        private const string RunStopClip = "Run_End";

        private readonly float moveSpeed;
        private DisplayComponent display;
        private Vector3 worldMoveInput;
        private AssetRequest lightAttackRequest;
        private RoleActionTimeline timeline;
        private bool timelineReady;
        private float requestTimeRemaining;
        private bool disposed;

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
        public float sharpTurnAngle = 120f;
        public float moveAlignmentAngle = 50f;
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

        private readonly struct MoveIntent
        {
            public readonly Vector3 Direction;
            public readonly float Amount;
            public readonly bool WantsRun;

            public bool HasInput => Direction != Vector3.zero;

            public MoveIntent(Vector3 direction, float amount, bool wantsRun)
            {
                Direction = direction;
                Amount = amount;
                WantsRun = wantsRun;
            }
        }

        private AnimPlayableComponent.LinearMixerState _locomotionState;
        private AnimPlayableComponent.LinearMixerTransition _locomotionTransition;
        private AnimPlayableComponent.State _runStopState;

        private Vector3 velocity;
        private Vector3 facingForward = Vector3.forward;
        private float facingYaw;
        private float locomotionValue;
        private bool hadMoveRequest;

        public RoleActionId CurrentAction { get; private set; }
        public bool IsReadyForInput => _locomotionTransition != null;
        public Vector3 PlanarVelocity { get; private set; }
        // A nonzero planar direction lets the character face a target while moving independently.
        public Vector3 FacingDirectionOverride { get; set; }
        public string CurrentStateName => !hadMoveRequest && PlanarVelocity.magnitude <= locomotionExitSpeed ? "Idle" : "Locomotion";
        public event Action<ActionTimelineData.Event, bool> ActionEvent;

        public ActionComponent(float moveSpeed)
        {
            this.moveSpeed = Mathf.Max(0f, moveSpeed);
        }

        protected override void OnInitialize()
        {
            display = Owner.GetComponent<DisplayComponent>();
            display.ModelChanged += OnModelChanged;
        }

        public void SetMoveInput(Vector3 input)
        {
            worldMoveInput = input;
        }

        public void RequestAction(RoleActionId action)
        {
            if (IsReadyForInput && action == RoleActionId.LightAttack)
            {
                requestTimeRemaining = RequestBufferSeconds;
            }
        }

        public override void Update(float nowTime, float deltaTime)
        {
            var currentTransition = _locomotionTransition;
            if (currentTransition == null || deltaTime <= 0f)
            {
                return;
            }

            LoadTimeline();
            MoveIntent moveIntent = GetMoveIntent(worldMoveInput);
            if (CurrentAction != RoleActionId.None)
            {
                UpdateAction(deltaTime, moveIntent.HasInput);
            }

            if (_locomotionTransition != currentTransition)
            {
                return;
            }

            UpdatePendingAction(deltaTime);
            if (_locomotionTransition == currentTransition)
            {
                bool playing = CurrentAction != RoleActionId.None;
                UpdateLocomotion(deltaTime, moveIntent, !playing, playing);
            }
        }

        public override void Dispose()
        {
            disposed = true;
            display.ModelChanged -= OnModelChanged;
            try
            {
                ResetModel();
            }
            finally
            {
                ActionEvent = null;
            }
        }

        private void OnModelChanged()
        {
            if (disposed)
            {
                return;
            }

            ResetModel();
            if (disposed || !display.IsModelLoaded)
            {
                return;
            }

            InitializeMovement();
            lightAttackRequest = AssetManager.LoadAssetAsync(LightAttackBundle, LightAttackAsset);
        }

        private void ResetModel()
        {
            ResetMovement();
            worldMoveInput = Vector3.zero;
            timelineReady = false;
            requestTimeRemaining = 0f;
            CurrentAction = RoleActionId.None;
            RoleActionTimeline previousTimeline = timeline;
            timeline = null;
            ReleaseLightAttackRequest();
            previousTimeline?.Dispose();
        }

        private void LoadTimeline()
        {
            if (lightAttackRequest != null && lightAttackRequest.isDone)
            {
                try
                {
                    if (lightAttackRequest.result != Request.Result.Success || !(lightAttackRequest.asset is TextAsset json))
                    {
                        throw new InvalidOperationException(lightAttackRequest.error ?? "Action JSON is missing.");
                    }

                    timeline = new RoleActionTimeline(display, ActionTimelineJson.Read(json.text), DispatchActionEvent);
                }
                catch (Exception exception)
                {
                    Debug.LogError($"Unable to load action '{LightAttackBundle}/{LightAttackAsset}': {exception.Message}");
                }
                finally
                {
                    ReleaseLightAttackRequest();
                }
            }

            if (!timelineReady && timeline != null && timeline.IsLoaded)
            {
                string failedAnimation = timeline.FailedAnimation;
                if (failedAnimation != null)
                {
                    Debug.LogError($"Unable to load action animation '{failedAnimation}'.");
                    timeline.Dispose();
                    timeline = null;
                }
                else
                {
                    timelineReady = true;
                }
            }
        }

        private void ReleaseLightAttackRequest()
        {
            if (lightAttackRequest != null)
            {
                AssetManager.UnLoadAssetAsync(lightAttackRequest);
                lightAttackRequest = null;
            }
        }

        private void UpdateAction(float deltaTime, bool hasMoveRequest)
        {
            RoleActionTimeline currentTimeline = timeline;
            if (currentTimeline.AnimationInterrupted)
            {
                StopAction();
                return;
            }

            float end = hasMoveRequest ? currentTimeline.Length * MoveCancelNormalizedTime : currentTimeline.Length;
            if (currentTimeline.Time < end)
            {
                currentTimeline.AdvanceTo(Mathf.Min(currentTimeline.Time + deltaTime, end));
            }

            if (timeline == currentTimeline && currentTimeline.Time >= end)
            {
                StopAction();
            }
        }

        private void UpdatePendingAction(float deltaTime)
        {
            if (requestTimeRemaining <= 0f)
            {
                return;
            }

            if (CurrentAction == RoleActionId.None && timelineReady)
            {
                requestTimeRemaining = 0f;
                CurrentAction = RoleActionId.LightAttack;
                timeline.Start();
                return;
            }

            requestTimeRemaining -= deltaTime;
        }

        private void StopAction()
        {
            CurrentAction = RoleActionId.None;
            timeline?.Stop();
        }

        private void DispatchActionEvent(ActionTimelineData.Event clip, bool entering) => ActionEvent?.Invoke(clip, entering);

        private void InitializeMovement()
        {
            SetFacingForward(display.Root.forward);
            _locomotionTransition = CreateLocomotionTransition();
            display.RequestAnimation(_locomotionTransition);
            display.RequestAnimation(RunStopClip);
            UpdateLocomotionAnimation(0f);
        }

        private void ResetMovement()
        {
            _locomotionTransition = null;
            _locomotionState = null;
            _runStopState = null;
            velocity = Vector3.zero;
            PlanarVelocity = Vector3.zero;
            FacingDirectionOverride = Vector3.zero;
            facingForward = Vector3.forward;
            facingYaw = 0f;
            locomotionValue = 0f;
            hadMoveRequest = false;
        }

        private MoveIntent GetMoveIntent(Vector3 worldMoveInput)
        {
            worldMoveInput.y = 0f;
            float magnitude = worldMoveInput.magnitude;
            if (magnitude <= inputDeadZone || magnitude <= 0f)
            {
                return default;
            }

            float inputAmount = Mathf.Clamp01(magnitude);
            float normalizedInput = Mathf.InverseLerp(inputDeadZone, 1f, inputAmount);
            float amount = Mathf.Pow(normalizedInput, Mathf.Max(0.01f, inputResponsePower));
            return new MoveIntent(worldMoveInput / magnitude, amount, inputAmount >= runInputThreshold);
        }

        private void SetFacingForward(Vector3 forward)
        {
            Vector3 planarForward = NormalizePlanar(forward);
            if (planarForward != Vector3.zero)
            {
                facingForward = planarForward;
                facingYaw = DirectionToYaw(facingForward);
            }
        }

        private void UpdateLocomotion(float deltaTime, MoveIntent intent, bool allowLocomotion, bool lockMovement)
        {
            float previousPlanarSpeed = PlanarVelocity.magnitude;
            UpdateMovement(deltaTime, intent, lockMovement);

            float planarSpeed = PlanarVelocity.magnitude;
            float targetValue = planarSpeed > locomotionExitSpeed ? GetLocomotionValueFromSpeed(planarSpeed) : 0f;
            DampLocomotionValue(deltaTime, targetValue);

            UpdateRunStop(intent.HasInput, allowLocomotion, previousPlanarSpeed);
            hadMoveRequest = allowLocomotion && intent.HasInput;
            if (allowLocomotion && _runStopState == null)
            {
                UpdateLocomotionAnimation(planarSpeed);
            }
        }

        private void UpdateRunStop(bool hasMoveRequest, bool allowLocomotion, float previousPlanarSpeed)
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
                && previousPlanarSpeed > walkForwardSpeed * GetMoveSpeedScale()
                && display.TryPlayAnimation(RunStopClip, 0.10f, out AnimPlayableComponent.State state)
                    == AnimationPlayResult.Played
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

        private void UpdateLocomotionAnimation(float planarSpeed)
        {
            bool hasValidState = _locomotionState != null && _locomotionState.IsValid;
            if (!hasValidState || !_locomotionState.IsCurrent)
            {
                _locomotionTransition.DefaultParameter = locomotionValue;
                _locomotionTransition.FadeDuration = hasValidState ? 0.12f : 0f;
                AnimationPlayResult result = display.TryPlayAnimation(_locomotionTransition, out AnimPlayableComponent.State state);
                if (result != AnimationPlayResult.Played || state is not AnimPlayableComponent.LinearMixerState mixer)
                {
                    return;
                }

                _locomotionState = mixer;
            }

            _locomotionState.Parameter = locomotionValue;
            _locomotionState.PlaybackSpeed = CalculateAnimationPlaybackSpeed(_locomotionState, planarSpeed);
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

        private float GetLocomotionValueFromSpeed(float speed)
        {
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
        private float CalculateAnimationPlaybackSpeed(AnimPlayableComponent.State state, float planarSpeed)
        {
            if (!syncAnimationPlaybackSpeed || locomotionValue <= animationSpeedEpsilon)
            {
                return 1f;
            }

            float animatedPlanarSpeed = GetStateAnimatedPlanarSpeed(state);

            if (animatedPlanarSpeed <= animationSpeedEpsilon)
            {
                return 1f;
            }

            float minSpeed = Mathf.Min(minAnimationPlaybackSpeed, maxAnimationPlaybackSpeed);
            float maxSpeed = Mathf.Max(minAnimationPlaybackSpeed, maxAnimationPlaybackSpeed);
            return Mathf.Clamp(planarSpeed / animatedPlanarSpeed, minSpeed, maxSpeed);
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
        private float GetTargetMoveSpeed(MoveIntent intent, bool faceMovement)
        {
            float speedScale = GetMoveSpeedScale();
            float forwardSpeed = intent.WantsRun ? runForwardSpeed : walkForwardSpeed;
            if (faceMovement)
            {
                float startAngle = Mathf.Clamp(moveAlignmentAngle, 1f, 90f) * Mathf.Deg2Rad;
                float alignment = Vector3.Dot(facingForward, intent.Direction);
                float turnSpeedScale = Mathf.InverseLerp(Mathf.Cos(startAngle), Mathf.Cos(startAngle * 0.5f), alignment);
                return forwardSpeed * speedScale * intent.Amount * turnSpeedScale;
            }

            float sideSpeed = intent.WantsRun ? runSideSpeed : walkSideSpeed;
            Vector3 right = Vector3.Cross(Vector3.up, facingForward);
            float sideAmount = Mathf.Abs(Vector3.Dot(intent.Direction, right));
            float forwardAmount = Mathf.Abs(Vector3.Dot(intent.Direction, facingForward));
            return Mathf.Lerp(forwardSpeed, sideSpeed, sideAmount / (sideAmount + forwardAmount)) * speedScale * intent.Amount;
        }

        private float GetMoveSpeedScale()
        {
            if (moveSpeed <= 0f || runForwardSpeed <= 0f)
            {
                return 1f;
            }

            return moveSpeed / runForwardSpeed;
        }

        // Code-driven movement.
        private void UpdateMovement(float deltaTime, MoveIntent intent, bool lockMovement)
        {
            if (lockMovement)
            {
                velocity = Vector3.zero;
            }
            else
            {
                Vector3 facingTarget = NormalizePlanar(FacingDirectionOverride);
                bool faceMovement = rotateToMoveDirection && facingTarget == Vector3.zero;
                bool brakeForTurn = faceMovement && ShouldBrakeForTurn(intent);
                if (faceMovement && !brakeForTurn)
                {
                    facingTarget = intent.Direction;
                }

                UpdateFacing(facingTarget, deltaTime);
                UpdatePlanarVelocity(intent, faceMovement, brakeForTurn, deltaTime);
            }

            ApplyPlanarMovement(deltaTime);
        }

        private bool ShouldBrakeForTurn(MoveIntent intent)
        {
            if (!intent.HasInput || velocity.sqrMagnitude <= locomotionExitSpeed * locomotionExitSpeed)
            {
                return false;
            }

            float alignment = Vector3.Dot(velocity.normalized, intent.Direction);
            return alignment <= Mathf.Cos(Mathf.Clamp(sharpTurnAngle, 90f, 180f) * Mathf.Deg2Rad);
        }

        private void UpdatePlanarVelocity(MoveIntent intent, bool faceMovement, bool brakeForTurn, float deltaTime)
        {
            if (!intent.HasInput || brakeForTurn)
            {
                float brakeMultiplier = brakeForTurn ? Mathf.Max(1f, directionChangeAccelerationMultiplier) : 1f;
                velocity = Vector3.MoveTowards(velocity, Vector3.zero, brakingDeceleration * brakeMultiplier * deltaTime);
                return;
            }

            float targetSpeed = GetTargetMoveSpeed(intent, faceMovement);
            float rate = targetSpeed * targetSpeed >= velocity.sqrMagnitude ? acceleration : brakingDeceleration;
            velocity = Vector3.MoveTowards(velocity, intent.Direction * targetSpeed, rate * deltaTime);
        }

        private void UpdateFacing(Vector3 direction, float deltaTime)
        {
            if (direction == Vector3.zero)
            {
                return;
            }

            float targetYaw = DirectionToYaw(direction);
            facingYaw = Mathf.MoveTowardsAngle(facingYaw, targetYaw, rotationSpeed * deltaTime);
            facingForward = YawToDirection(facingYaw);
            display.Root.SetLookDir(facingForward.x, 0f, facingForward.z);
        }

        private void ApplyPlanarMovement(float deltaTime)
        {
            Transform root = display.Root;
            Vector3 beforePosition = root.position;
            Vector3 position = beforePosition + velocity * deltaTime;
            position.y = GetHeightByRayCast(position.x, position.z);
            root.position = position;
            Vector3 planarDelta = root.position - beforePosition;
            planarDelta.y = 0f;
            PlanarVelocity = planarDelta / deltaTime;
        }

        // World helpers.
        private static float GetHeightByRayCast(float x, float z)
        {
            int layerMask = 1 << LayerMask.NameToLayer("Default");

            Ray ray = new Ray(new Vector3(x, 1000f, z), Vector3.down);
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
    }
}
