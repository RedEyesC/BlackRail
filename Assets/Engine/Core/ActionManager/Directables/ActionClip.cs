using LitJson;
using TrackEditor;
using UnityEngine;

namespace GameFramework.Action
{
    public class ActionEventClip : Clip
    {
        [HideInInspector]
        public int EventType;

        [HideInInspector]
        public int EventParam0;

        [HideInInspector]
        public int EventParam1;

        [HideInInspector]
        public int EventParam2;

        public ActionEventClip()
        {
            Type = ClipType.Signal;
        }

        protected virtual string RuntimeEventType => $"event_{EventType}";

        public virtual ActionTimelineData.Event ExportEvent()
        {
            var data = new JsonData { ["param0"] = EventParam0, ["param1"] = EventParam1, ["param2"] = EventParam2 };
            return new ActionTimelineData.Event(StartTime, EndTime, RuntimeEventType, data);
        }

        public int GetParameter(int index)
        {
            switch (index)
            {
                case 0:
                    return EventParam0;
                case 1:
                    return EventParam1;
                case 2:
                    return EventParam2;
                default:
                    return EventParam0;
            }
        }

        public void SetParameter(int index, int value)
        {
            switch (index)
            {
                case 0:
                    EventParam0 = value;
                    break;
                case 1:
                    EventParam1 = value;
                    break;
                case 2:
                    EventParam2 = value;
                    break;
                default:
                    EventParam0 = value;
                    break;
            }
        }

        public override bool isValid => true;
    }

    [Name("攻击事件片段")]
    [System.Serializable]
    [Color(0.95f, 0.62f, 0.25f)]
    [Attachable(typeof(ActionEventTrack))]
    public class ActionAttackEventClip : ActionEventClip
    {
        public ActionAttackEventClip()
        {
            EventType = 1;
            Type = ClipType.Range;
        }

        protected override string RuntimeEventType => "attack";
    }

    [Name("动画片段")]
    [Color(0.48f, 0.71f, 0.84f)]
    [Attachable(typeof(ActionAnimationTrack))]
    [System.Serializable]
    public class ActionAnimationClip : Clip, ISubClipContainable
    {
        public override ClipType Type
        {
            get => ClipType.Range;
            set { }
        }

        [TimelineAssetReference(typeof(AnimationClip))]
        public TimelineAssetReference anim;

        [Range(0.1f, 10f)]
        public float playbackSpeed = 1;

        public float clipOffset;

        public float subClipLength;

        [System.NonSerialized]
        private float? resolvedSourceLength;

        public void SetResolvedSourceLength(float? length) => resolvedSourceLength = length;

        public virtual float SubClipOffset
        {
            get => clipOffset;
            set => clipOffset = value;
        }

        public virtual float SubClipLength
        {
            get => resolvedSourceLength ?? subClipLength;
            set => subClipLength = Mathf.Max(0, value);
        }

        public virtual float SubClipSpeed
        {
            get => playbackSpeed;
            set => playbackSpeed = Mathf.Max(0.0001f, value);
        }

        public override bool isValid => true;
    }
}
