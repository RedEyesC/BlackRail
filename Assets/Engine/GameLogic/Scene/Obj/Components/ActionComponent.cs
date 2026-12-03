using System;
using System.Collections.Generic;
using System.Linq;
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

        private DisplayComponent display;
        private MovementComponent movement;
        private int modelVersion;
        private AssetRequest lightAttackRequest;
        private RoleActionTimeline timeline;
        private bool timelineReady;
        private float requestTimeRemaining;
        private bool disposed;

        public RoleActionId CurrentAction { get; private set; }
        public event Action<ActionTimelineData.Event, bool> ActionEvent;

        protected override void OnInitialize()
        {
            display = Owner.GetComponent<DisplayComponent>();
            movement = Owner.GetComponent<MovementComponent>();
            display.ModelChanged += OnModelChanged;
        }

        public void RequestAction(RoleActionId action)
        {
            if (!disposed && display.IsModelLoaded && action == RoleActionId.LightAttack)
            {
                requestTimeRemaining = RequestBufferSeconds;
            }
        }

        public override void Update(float nowTime, float deltaTime)
        {
            if (disposed || !display.IsModelLoaded || deltaTime <= 0f)
            {
                return;
            }

            int currentModelVersion = modelVersion;
            LoadTimeline();
            if (CurrentAction != RoleActionId.None)
            {
                UpdateAction(deltaTime, movement != null && movement.HasMoveInput);
            }

            if (modelVersion == currentModelVersion)
            {
                UpdatePendingAction(deltaTime);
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

            lightAttackRequest = AssetManager.LoadAssetAsync(LightAttackBundle, LightAttackAsset);
        }

        private void ResetModel()
        {
            modelVersion++;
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

        private sealed class RoleActionTimeline
        {
            private const float AnimationFadeSeconds = 0.12f;

            private readonly DisplayComponent display;
            private readonly Action<ActionTimelineData.Event, bool> dispatchEvent;
            private readonly ActionTimelineData.Animation[] animations;
            private readonly Dictionary<string, AssetRequest> animationRequests = new Dictionary<string, AssetRequest>();
            private readonly (float time, int index, bool entering)[] eventMarkers;
            private readonly ActionTimelineData.Event[] events;
            private readonly List<int> activeEvents = new List<int>();
            private int sampledClip = -1;
            private AnimPlayableComponent.State animationState;
            private int nextEvent;

            public float Length { get; }
            public float Time { get; private set; }
            public bool AnimationInterrupted => animationState != null && !animationState.IsCurrent;

            public RoleActionTimeline(
                DisplayComponent display,
                ActionTimelineData timeline,
                Action<ActionTimelineData.Event, bool> dispatchEvent
            )
            {
                this.display = display;
                this.dispatchEvent = dispatchEvent;
                Length = timeline.duration;
                animations = timeline.animations.OrderBy(clip => clip.start).ToArray();
                events = timeline.events;
                var markers = new List<(float time, int index, bool entering)>();
                for (int i = 0; i < events.Length; i++)
                {
                    ActionTimelineData.Event clip = events[i];
                    markers.Add((clip.Start, i, true));
                    if (clip.IsRange)
                    {
                        markers.Add((Mathf.Min(clip.End, Length), i, false));
                    }
                }

                eventMarkers = markers.OrderBy(marker => marker.time).ToArray();
                foreach (string resource in animations.Select(clip => clip.resource).Distinct())
                {
                    int separator = resource.LastIndexOf('/');
                    animationRequests.Add(
                        resource,
                        AssetManager.LoadAssetAsync(resource.Substring(0, separator), resource.Substring(separator + 1))
                    );
                }
            }

            public bool IsLoaded => animationRequests.Values.All(request => request.isDone);

            public string FailedAnimation =>
                animationRequests
                    .FirstOrDefault(entry =>
                        entry.Value.isDone && (entry.Value.result != Request.Result.Success || !(entry.Value.asset is AnimationClip))
                    )
                    .Key;

            public void Start()
            {
                nextEvent = 0;
                AdvanceTo(0f);
            }

            public void AdvanceTo(float time)
            {
                Time = time;
                SampleAnimation();
                while (nextEvent < eventMarkers.Length && eventMarkers[nextEvent].time <= Time)
                {
                    var (_, index, entering) = eventMarkers[nextEvent++];
                    ActionTimelineData.Event clip = events[index];
                    if (entering && clip.IsRange)
                    {
                        activeEvents.Add(index);
                    }
                    else if (!entering)
                    {
                        activeEvents.Remove(index);
                    }

                    dispatchEvent(clip, entering);
                }
            }

            public void Stop()
            {
                nextEvent = eventMarkers.Length;
                sampledClip = -1;
                animationState = null;
                while (activeEvents.Count > 0)
                {
                    ActionTimelineData.Event clip = events[activeEvents[0]];
                    activeEvents.RemoveAt(0);
                    dispatchEvent(clip, false);
                }
            }

            public void Dispose()
            {
                try
                {
                    Stop();
                }
                finally
                {
                    foreach (AssetRequest request in animationRequests.Values)
                    {
                        AssetManager.UnLoadAssetAsync(request);
                    }

                    animationRequests.Clear();
                }
            }

            private void SampleAnimation()
            {
                int lastEnded = -1;
                float lastEndTime = 0f;
                for (int i = animations.Length - 1; i >= 0; i--)
                {
                    ActionTimelineData.Animation candidate = animations[i];
                    if (candidate.start > Time)
                    {
                        continue;
                    }

                    float endTime = candidate.end;
                    if (Time < endTime)
                    {
                        SampleAnimation(i);
                        return;
                    }

                    if (endTime > lastEndTime)
                    {
                        lastEnded = i;
                        lastEndTime = endTime;
                    }
                }

                if (lastEnded >= 0)
                {
                    SampleAnimation(lastEnded);
                }
            }

            private void SampleAnimation(int index)
            {
                ActionTimelineData.Animation timing = animations[index];
                var clip = (AnimationClip)animationRequests[timing.resource].asset;
                if (sampledClip != index)
                {
                    animationState = display.PlayActionAnimation(clip, AnimationFadeSeconds);
                    if (animationState == null)
                    {
                        return;
                    }

                    sampledClip = index;
                    animationState.PlaybackSpeed = 0f;
                }

                float localTime = Mathf.Min(Time, timing.end) - timing.start;
                float sampleTime = timing.offset + localTime * timing.speed;
                animationState.Time =
                    clip.isLooping && clip.length > 0f ? Mathf.Repeat(sampleTime, clip.length) : Mathf.Clamp(sampleTime, 0f, clip.length);
            }
        }
    }
}
