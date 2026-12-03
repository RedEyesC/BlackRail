using LitJson;

namespace GameFramework.Action
{
    public sealed class ActionTimelineData
    {
        public const string BundleRoot = "Action";
        public const int Version = 1;
        public const string AnimationClipType = "animation";

        public float duration;
        public Animation[] animations;
        public Event[] events;

        public struct Animation
        {
            public string resource;
            public float start;
            public float end;
            public float speed;
            public float offset;
        }

        public readonly struct Event
        {
            public float Start { get; }
            public float End { get; }
            public string Type { get; }
            public JsonData Parameters { get; }
            public bool IsRange => End > Start;

            public Event(float start, float end, string type, JsonData parameters = null)
            {
                Start = start;
                End = end;
                Type = type;
                Parameters = parameters;
            }
        }
    }
}
