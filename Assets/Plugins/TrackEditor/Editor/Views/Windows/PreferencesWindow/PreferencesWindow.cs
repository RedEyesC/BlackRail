using UnityEditor;
using UnityEngine;

namespace TrackEditor
{
    public static class PreferencesWindow
    {
        private static readonly (string Label, float Seconds, int FrameRate)[] TimeStepOptions =
        {
            ("0.1 秒", 0.1f, 0),
            ("0.01 秒", 0.01f, 0),
            ("0.001 秒", 0.001f, 0),
            ("30 帧", 0f, 30),
            ("60 帧", 0f, 60),
        };
        public static void Show(Rect rect)
        {
            var menu = new GenericMenu();
            foreach (var step in TimeStepOptions)
            {
                var selected = step.FrameRate > 0
                    ? Prefs.DisplayFrames && Prefs.frameRate == step.FrameRate
                    : !Prefs.DisplayFrames && TimelineTime.AreEqual(Prefs.snapInterval, step.Seconds);
                menu.AddItem(new GUIContent(step.Label), selected, () => SelectTimeStep(step.Seconds, step.FrameRate));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(
                new GUIContent(Lan.PreferencesMagnetSnapping, Lan.PreferencesMagnetSnappingTips),
                Prefs.magnetSnapping,
                () => Prefs.magnetSnapping = !Prefs.magnetSnapping
            );
            menu.AddItem(
                new GUIContent(Lan.PreferencesScrollWheelZooms, Lan.PreferencesScrollWheelZoomsTips),
                Prefs.scrollWheelZooms,
                () => Prefs.scrollWheelZooms = !Prefs.scrollWheelZooms
            );
            menu.DropDown(rect);
        }

        private static void SelectTimeStep(float seconds, int frameRate)
        {
            if (frameRate > 0)
            {
                Prefs.frameRate = frameRate;
                Prefs.timeStepMode = Prefs.TimeStepMode.Frames;
            }
            else
            {
                Prefs.snapInterval = seconds;
                Prefs.timeStepMode = Prefs.TimeStepMode.Seconds;
            }
        }
    }
}
