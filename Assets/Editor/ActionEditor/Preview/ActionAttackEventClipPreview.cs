using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GameEditor.Utility;
using TrackEditor;
using UnityEditor;
using UnityEngine;

namespace GameFramework.Action
{
    [TrackEditor.CustomPreview(typeof(ActionAttackEventClip))]
    public class ActionAttackEventClipPreview : PreviewBase<ActionAttackEventClip>
    {
        private static readonly Color PreviewColor = new Color(1f, 0.45f, 0.15f);

        private Collider previewCollider;
        private bool attemptedCreation;

        public override void SetTarget(DirectableAsset target)
        {
            ClearPreview();
            base.SetTarget(target);
        }

        public override void Update(float time, float previousTime)
        {
            if (Application.isPlaying || Context.Time < clip.StartTime || Context.Time >= clip.EndTime)
            {
                ClearPreview();
                return;
            }

            if (!attemptedCreation)
            {
                attemptedCreation = true;
                CreatePreview(Context.Target);
            }

            if (previewCollider != null)
            {
                SceneView.RepaintAll();
            }
        }

        public override void Exit() => ClearPreview();

        public override void Reverse() => ClearPreview();

        private void CreatePreview(GameObject target)
        {
            var attackId = clip.GetParameter(0);
            if (!AttackPreviewConfig.TryGet(attackId, out var config))
            {
                Debug.LogWarning($"攻击参数.xlsx 中找不到有效的攻击 ID：{attackId}", target);
                return;
            }

            var mount = target != null ? FindMount(target.transform, config.Mount) : null;
            if (mount == null)
            {
                Debug.LogWarning($"攻击 ID {attackId} 的挂点「{config.Mount}」不存在。", target);
                return;
            }

            var hitbox = new GameObject($"Attack Preview {attackId}") { hideFlags = HideFlags.HideAndDontSave };
            hitbox.transform.SetParent(mount, false);
            hitbox.transform.localPosition = config.Offset;
            if (config.IsCapsule)
            {
                var capsule = hitbox.AddComponent<CapsuleCollider>();
                capsule.direction = 0;
                capsule.radius = config.Radius;
                capsule.height = Mathf.Max(config.Height, config.Radius * 2f);
                previewCollider = capsule;
            }
            else
            {
                var sphere = hitbox.AddComponent<SphereCollider>();
                sphere.radius = config.Radius;
                previewCollider = sphere;
            }

            previewCollider.isTrigger = true;
            SceneView.duringSceneGui += DrawPreview;
        }

        private static Transform FindMount(Transform root, string mountName) =>
            string.IsNullOrEmpty(mountName)
                ? root
                : root.Find(mountName) ?? root.GetComponentsInChildren<Transform>(true).FirstOrDefault(child => child.name == mountName);

        private void ClearPreview()
        {
            attemptedCreation = false;
            SceneView.duringSceneGui -= DrawPreview;
            var collider = previewCollider;
            previewCollider = null;
            if (collider != null)
            {
                UnityEngine.Object.DestroyImmediate(collider.gameObject);
                SceneView.RepaintAll();
            }
        }

        private void DrawPreview(SceneView sceneView)
        {
            if (previewCollider == null || UnityEngine.Event.current.type != EventType.Repaint)
            {
                return;
            }

            var shape = previewCollider.transform;
            var scale = shape.lossyScale;
            var center = shape.position;
            using (new Handles.DrawingScope(PreviewColor, Matrix4x4.identity))
            {
                if (previewCollider is CapsuleCollider capsule)
                {
                    var radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                    var halfLine = Mathf.Max(0, capsule.height * Mathf.Abs(scale.x) * 0.5f - radius);
                    var axis = shape.right;
                    var start = center - axis * halfLine;
                    var end = center + axis * halfLine;
                    Handles.DrawWireDisc(start, axis, radius);
                    Handles.DrawWireDisc(end, axis, radius);
                    DrawCapsuleSection(start, end, axis, shape.up, radius);
                    DrawCapsuleSection(start, end, axis, shape.forward, radius);
                }
                else if (previewCollider is SphereCollider sphere)
                {
                    var radius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                    Handles.DrawWireDisc(center, shape.right, radius);
                    Handles.DrawWireDisc(center, shape.up, radius);
                    Handles.DrawWireDisc(center, shape.forward, radius);
                }
            }
        }

        private static void DrawCapsuleSection(Vector3 start, Vector3 end, Vector3 axis, Vector3 side, float radius)
        {
            var normal = Vector3.Cross(side, axis);
            var edge = side * radius;
            Handles.DrawWireArc(end, normal, side, 180f, radius);
            Handles.DrawWireArc(start, -normal, side, 180f, radius);
            Handles.DrawLine(start + edge, end + edge);
            Handles.DrawLine(start - edge, end - edge);
        }

        private readonly struct AttackPreviewConfig
        {
            private const int CapsuleType = 1;
            private const int SphereType = 2;
            private const float CentimetersToMeters = 0.01f;
            private static Dictionary<int, AttackPreviewConfig> configs = new Dictionary<int, AttackPreviewConfig>();
            private static DateTime lastWriteTime;
            private static string cachedSheetName;

            internal readonly bool IsCapsule;
            internal readonly string Mount;
            internal readonly float Radius;
            internal readonly float Height;
            internal readonly Vector3 Offset;

            private AttackPreviewConfig(bool isCapsule, string mount, float radius, float height, Vector3 offset)
            {
                IsCapsule = isCapsule;
                Mount = mount;
                Radius = radius;
                Height = height;
                Offset = offset;
            }

            internal static bool TryGet(int id, out AttackPreviewConfig config)
            {
                string sheetName = "AtkParm";
                var path = Path.Combine(Application.dataPath, "RawData", "Config", "攻击参数.xlsx");
                var writeTime = File.GetLastWriteTimeUtc(path);
                if (writeTime != lastWriteTime || !string.Equals(sheetName, cachedSheetName, StringComparison.OrdinalIgnoreCase))
                {
                    configs = ReadConfigs(path, sheetName);
                    lastWriteTime = writeTime;
                    cachedSheetName = sheetName;
                }

                return configs.TryGetValue(id, out config);
            }

            private static Dictionary<int, AttackPreviewConfig> ReadConfigs(string path, string sheetName)
            {
                var result = new Dictionary<int, AttackPreviewConfig>();
                var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var isHeader = true;
                foreach (var row in XlsxDataReader.ReadRows(path, sheetName))
                {
                    if (isHeader)
                    {
                        for (var index = 0; index < row.Length; index++)
                        {
                            columns[row[index].Trim()] = index;
                        }
                        isHeader = false;
                        continue;
                    }

                    string Value(string field) =>
                        columns.TryGetValue(field, out var column) && column < row.Length ? row[column].Trim() : string.Empty;

                    var height = 0f;
                    if (
                        !int.TryParse(Value("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                        || !int.TryParse(Value("hitType"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type)
                        || !TryReadNumber(Value("radius"), out var radius)
                        || !TryReadOffset(Value("posOffset"), out var offset)
                        || !TryReadNumber(Value("height"), out height)
                    )
                    {
                        continue;
                    }

                    result[id] = new AttackPreviewConfig(type == CapsuleType, Value("poly"), radius, height, offset);
                }
                return result;
            }

            private static bool TryReadNumber(string value, out float number) =>
                float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && !float.IsNaN(number)
                && !float.IsInfinity(number);

            private static bool TryReadOffset(string value, out Vector3 offset)
            {
                offset = Vector3.zero;
                if (string.IsNullOrEmpty(value))
                {
                    return true;
                }

                var parts = value.Trim('[', ']').Split(new[] { ',' });
                if (
                    parts.Length != 3
                    || !TryReadNumber(parts[0], out var offsetX)
                    || !TryReadNumber(parts[1], out var offsetY)
                    || !TryReadNumber(parts[2], out var offsetZ)
                )
                {
                    return false;
                }

                offset = new Vector3(offsetX, offsetY, offsetZ) * CentimetersToMeters;
                return true;
            }
        }
    }
}
