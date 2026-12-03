using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Action;
using TrackEditor;
using UnityEditor;
using UnityEngine;

namespace GameEditor.ActionEditor
{
    internal static class ActionTimelineExporter
    {
        private const string SourceRoot = "Assets/RawData/Action/";
        private const string ResourceRoot = "Assets/Resource/";

        internal static string GetExportPath(string sourcePath)
        {
            return sourcePath?.StartsWith(SourceRoot, StringComparison.Ordinal) == true
                ? ResourceRoot + ActionTimelineData.BundleRoot + "/" + sourcePath.Substring(SourceRoot.Length)
                : null;
        }

        internal static string Serialize(ActionAsset timeline)
        {
            timeline.Validate();
            var animations = new List<ActionTimelineData.Animation>();
            var events = new List<ActionTimelineData.Event>();
            foreach (DirectableAsset item in timeline.directables)
            {
                if (!item.IsActive || item.StartTime > timeline.Length)
                {
                    continue;
                }

                if (item is ActionAnimationClip animation && animation.Length > 0f && animation.StartTime < timeline.Length
                    && !string.IsNullOrEmpty(animation.anim.guid))
                {
                    animations.Add(new ActionTimelineData.Animation
                    {
                        resource = GetAnimationResource(animation.anim),
                        start = animation.StartTime,
                        end = animation.EndTime,
                        speed = animation.playbackSpeed,
                        offset = animation.clipOffset,
                    });
                }
                else if (item is ActionEventClip clip)
                {
                    events.Add(clip.ExportEvent());
                }
            }

            return ActionTimelineJson.Write(new ActionTimelineData
            {
                duration = timeline.Length,
                animations = animations.ToArray(),
                events = events.ToArray(),
            });
        }

        internal static void Save(string path, string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            bool exists = File.Exists(path);
            if (exists && File.ReadAllText(path) == json)
            {
                return;
            }

            string temporaryPath = Path.Combine(Path.GetDirectoryName(path), $".{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(temporaryPath, json);
                if (exists)
                {
                    File.Replace(temporaryPath, path, null);
                }
                else
                {
                    File.Move(temporaryPath, path);
                }
            }
            finally
            {
                File.Delete(temporaryPath);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        private static string GetAnimationResource(TimelineAssetReference reference)
        {
            var animation = AssetStorage.Resolve(reference, typeof(AnimationClip)) as AnimationClip;
            string path = AssetDatabase.GetAssetPath(animation);
            if (animation == null || !path.StartsWith(ResourceRoot + "Anim/", StringComparison.Ordinal)
                || !AssetDatabase.IsMainAsset(animation))
            {
                throw new InvalidOperationException($"Action animation '{path}' must be an AnimationClip asset under Assets/Resource/Anim.");
            }

            return path.Substring(ResourceRoot.Length, path.Length - ResourceRoot.Length - Path.GetExtension(path).Length);
        }
    }
}
