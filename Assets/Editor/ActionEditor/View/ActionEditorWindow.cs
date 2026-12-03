using TrackEditor;
using UnityEditor;
using UnityEngine;

namespace GameEditor.ActionEditor
{
    public class ActionEditorWindow : TrackEditorWindow
    {
        public static bool OpenAsset(TextAsset source) => AssetStorage.TryOpen<ActionAsset, ActionEditorWindow>(source);

        public static bool OpenAsset(string path) => OpenAsset(AssetDatabase.LoadAssetAtPath<TextAsset>(path));

        public static TextAsset CreateAsset(string path) => AssetStorage.CreateAtPath<ActionAsset>(path);

        protected override System.Type AssetType => typeof(ActionAsset);

        protected override GameObject FindPreviewTarget() => GameObject.Find("Player");

        protected override void SaveCurrentAsset()
        {
            string path = ActionTimelineExporter.GetExportPath(AssetDatabase.GetAssetPath(assetSource));
            string json = path != null ? ActionTimelineExporter.Serialize((ActionAsset)asset) : null;
            base.SaveCurrentAsset();
            if (path != null)
            {
                ActionTimelineExporter.Save(path, json);
            }
        }

        protected override string CreateWindowTitle()
        {
            return "Action Editor";
        }
    }
}
