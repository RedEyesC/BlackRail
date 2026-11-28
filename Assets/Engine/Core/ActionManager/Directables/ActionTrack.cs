using GameEditor.ActionEditor;
using TrackEditor;
using UnityEngine;

namespace GameFramework.Action
{
    [Name("事件轨道")]
    [ShowIcon(typeof(UnityEngine.EventSystems.EventSystem))]
    [Color(0.95f, 0.62f, 0.25f)]
    [Attachable(typeof(ActionGroup))]
    [System.Serializable]
    public class ActionEventTrack : Track { }

    [Name("动画轨道")]
    [ShowIcon(typeof(UnityEngine.AnimationClip))]
    [Color(0.48f, 0.71f, 0.84f)]
    [Attachable(typeof(ActionGroup))]
    [System.Serializable]
    public class ActionAnimationTrack : Track { }
}
