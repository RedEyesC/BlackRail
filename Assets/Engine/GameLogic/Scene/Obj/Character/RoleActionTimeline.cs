using System;
using System.Collections.Generic;
using System.Linq;
using GameFramework.Action;
using GameFramework.Asset;
using GameFramework.Interface;
using UnityEngine;

namespace GameLogic
{
    internal sealed class RoleActionTimeline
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

        public RoleActionTimeline(DisplayComponent display, ActionTimelineData timeline, Action<ActionTimelineData.Event, bool> dispatchEvent)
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
                animationRequests.Add(resource, AssetManager.LoadAssetAsync(resource.Substring(0, separator), resource.Substring(separator + 1)));
            }
        }

        public bool IsLoaded => animationRequests.Values.All(request => request.isDone);

        public string FailedAnimation => animationRequests.FirstOrDefault(entry => entry.Value.isDone
            && (entry.Value.result != Request.Result.Success || !(entry.Value.asset is AnimationClip))).Key;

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
            animationState.Time = clip.isLooping && clip.length > 0f
                ? Mathf.Repeat(sampleTime, clip.length)
                : Mathf.Clamp(sampleTime, 0f, clip.length);
        }
    }
}
