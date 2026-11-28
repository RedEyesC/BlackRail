using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GameEditor.Utility;
using TrackEditor;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace GameFramework.Action
{
    [TrackEditor.CustomPreview(typeof(ActionAttackEventClip))]
    public class ActionAttackEventClipPreview : PreviewBase<ActionAttackEventClip>
    {
        private const int CapsuleType = 1;
        private const int SphereType = 2;
        private static readonly Color PreviewColor = new Color(1f, 0.45f, 0.15f);

        private readonly CapsuleBoundsHandle capsuleHandle = new CapsuleBoundsHandle
        {
            heightAxis = CapsuleBoundsHandle.HeightAxis.X,
            handleColor = Color.clear,
        };
        private readonly SphereBoundsHandle sphereHandle = new SphereBoundsHandle { handleColor = Color.clear };

        private Collider previewCollider;
        private bool attemptedPreview;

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

            if (!attemptedPreview)
            {
                attemptedPreview = true;
                PreparePreview(Context.Target);
            }

            if (previewCollider != null)
            {
                SceneView.RepaintAll();
            }
        }

        public override void Exit() => ClearPreview();

        public override void Reverse() => ClearPreview();

        private void PreparePreview(GameObject target)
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

            if (config.HitType != CapsuleType && config.HitType != SphereType)
            {
                return;
            }

            var hitbox = new GameObject($"Attack Hitbox ({attackId})");
            hitbox.transform.SetParent(mount, false);
            hitbox.transform.localPosition = config.Offset;
            hitbox.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

            var radius = Mathf.Max(0f, config.Radius);
            if (config.HitType == CapsuleType)
            {
                var capsule = hitbox.AddComponent<CapsuleCollider>();
                capsule.direction = 0;
                capsule.radius = radius;
                capsule.height = Mathf.Max(config.Height, radius * 2f);
                previewCollider = capsule;
            }
            else
            {
                var sphere = hitbox.AddComponent<SphereCollider>();
                sphere.radius = radius;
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
            attemptedPreview = false;
            SceneView.duringSceneGui -= DrawPreview;
            if (previewCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(previewCollider.gameObject);
                SceneView.RepaintAll();
            }
            previewCollider = null;
        }

        private void DrawPreview(SceneView sceneView)
        {
            if (previewCollider == null)
            {
                return;
            }

            var hitbox = previewCollider.gameObject;
            var shape = hitbox.transform;
            var localCenter = previewCollider is CapsuleCollider capsuleCollider
                ? capsuleCollider.center
                : ((SphereCollider)previewCollider).center;
            var center = shape.TransformPoint(localCenter);
            var matrix = Matrix4x4.TRS(center, shape.rotation, Vector3.one);
            using (new Handles.DrawingScope(PreviewColor, matrix))
            {
                if (Selection.activeGameObject != hitbox)
                {
                    var size = HandleUtility.GetHandleSize(Vector3.zero) * 0.06f;
                    if (Handles.Button(Vector3.zero, Quaternion.identity, size, size * 1.5f, Handles.DotHandleCap))
                    {
                        Selection.activeGameObject = hitbox;
                    }
                }

                if (UnityEngine.Event.current.type != EventType.Repaint)
                {
                    return;
                }

                var scale = shape.lossyScale;
                switch (previewCollider)
                {
                    case CapsuleCollider capsule:
                        var axis = capsule.direction;
                        var radialScale = Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]), Mathf.Abs(scale[(axis + 2) % 3]));
                        capsuleHandle.heightAxis = (CapsuleBoundsHandle.HeightAxis)axis;
                        capsuleHandle.radius = capsule.radius * radialScale;
                        capsuleHandle.height = capsule.height * Mathf.Abs(scale[axis]);
                        capsuleHandle.DrawHandle();
                        break;
                    case SphereCollider sphere:
                        var sphereScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                        sphereHandle.radius = sphere.radius * sphereScale;
                        sphereHandle.DrawHandle();
                        break;
                }
            }
        }

        private readonly struct AttackPreviewConfig
        {
            private const float CentimetersToMeters = 0.01f;
            private static Dictionary<int, AttackPreviewConfig> configs = new Dictionary<int, AttackPreviewConfig>();
            private static DateTime lastWriteTime;
            private static string cachedSheetName;

            internal readonly int HitType;
            internal readonly string Mount;
            internal readonly float Radius;
            internal readonly float Height;
            internal readonly Vector3 Offset;

            private AttackPreviewConfig(int hitType, string mount, float radius, float height, Vector3 offset)
            {
                HitType = hitType;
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

                    if (
                        !int.TryParse(Value("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                        || !int.TryParse(Value("hitType"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var hitType)
                        || !int.TryParse(Value("radius"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var radius)
                        || !int.TryParse(Value("height"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)
                        || !TryReadOffset(Value("posOffset"), out var offset)
                    )
                    {
                        continue;
                    }

                    result[id] = new AttackPreviewConfig(
                        hitType, Value("poly"), radius * CentimetersToMeters, height * CentimetersToMeters, offset
                    );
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
