using TrackEditor;
using UnityEditor;

namespace GameFramework.Action
{
    [CustomInspectors(typeof(ActionAttackEventClip), true)]
    public sealed class ActionActtackEventClipInspector : ClipInspector<ActionAttackEventClip>
    {
        protected override bool ShowClipType => false;

        public override void OnInspectorGUI()
        {
            ShowCommonInspector(showBaseInspector: false);

            var attackId = action.GetParameter(0);
            var newAttackId = EditorGUILayout.DelayedIntField("攻击ID", attackId);
            if (newAttackId != attackId)
            {
                action.SetParameter(0, newAttackId);
            }
        }
    }
}
