using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LitJson;

namespace GameFramework.Action
{
    public static class ActionTimelineJson
    {
        public static ActionTimelineData Read(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new FormatException("Action JSON is empty.");
            }

            var reader = new JsonReader(json) { AllowComments = false, AllowSingleQuotedStrings = false };
            JsonData document = JsonMapper.ToObject(reader);
            if (reader.Read())
            {
                throw new FormatException("Action JSON must contain a single document.");
            }

            JsonData version = Field(document, "version");
            if (version == null || !version.IsInt || (int)version != ActionTimelineData.Version)
            {
                throw new FormatException($"Expected action JSON version {ActionTimelineData.Version}.");
            }

            float duration = ReadNumber(document, "duration");
            JsonData clips = Field(document, "clips");
            if (!IsFinite(duration) || duration <= 0f || clips == null || !clips.IsArray)
            {
                throw new FormatException("Action requires a positive duration and a clips array.");
            }

            var animations = new List<ActionTimelineData.Animation>();
            var events = new List<ActionTimelineData.Event>();
            for (int i = 0; i < clips.Count; i++)
            {
                try
                {
                    JsonData clip = clips[i];
                    string type = ReadString(clip, "type");
                    float start = ReadNumber(clip, "start");
                    float end = ReadNumber(clip, "end");
                    JsonData data = Field(clip, "data");
                    ValidateClip(type, start, end, duration, data);
                    if (type == ActionTimelineData.AnimationClipType)
                    {
                        var animation = new ActionTimelineData.Animation
                        {
                            start = start,
                            end = end,
                            resource = ReadString(data, "resource"),
                            speed = ReadNumber(data, "speed"),
                            offset = ReadNumber(data, "offset"),
                        };
                        ValidateAnimation(animation, duration);
                        animations.Add(animation);
                    }
                    else
                    {
                        events.Add(new ActionTimelineData.Event(start, end, type, data));
                    }
                }
                catch (FormatException exception)
                {
                    throw new FormatException($"clips[{i}]. {exception.Message}", exception);
                }
            }

            return new ActionTimelineData { duration = duration, animations = animations.ToArray(), events = events.ToArray() };
        }

        public static string Write(ActionTimelineData timeline)
        {
            if (!IsFinite(timeline.duration) || timeline.duration <= 0f || timeline.animations == null || timeline.events == null)
            {
                throw new FormatException("Action requires a positive duration and clip collections.");
            }

            var entries = new List<(float start, JsonData clip)>();
            foreach (ActionTimelineData.Animation clip in timeline.animations)
            {
                const string type = ActionTimelineData.AnimationClipType;
                ValidateClip(type, clip.start, clip.end, timeline.duration, null);
                ValidateAnimation(clip, timeline.duration);
                JsonData data = Object(("resource", clip.resource), ("speed", JsonNumber(clip.speed)), ("offset", JsonNumber(clip.offset)));
                entries.Add((clip.start, WriteClip(type, clip.start, clip.end, data)));
            }

            foreach (ActionTimelineData.Event clip in timeline.events)
            {
                ValidateClip(clip.Type, clip.Start, clip.End, timeline.duration, clip.Parameters);
                if (clip.Type == ActionTimelineData.AnimationClipType)
                {
                    throw new FormatException($"'{clip.Type}' is reserved for animation clips.");
                }

                entries.Add((clip.Start, WriteClip(clip.Type, clip.Start, clip.End, clip.Parameters)));
            }

            var clips = new JsonData();
            clips.SetJsonType(JsonType.Array);
            foreach (var entry in entries.OrderBy(entry => entry.start))
            {
                clips.Add(entry.clip);
            }

            JsonData document = Object(("version", ActionTimelineData.Version), ("duration", JsonNumber(timeline.duration)), ("clips", clips));
            var writer = new JsonWriter { PrettyPrint = true };
            document.ToJson(writer);
            return writer.ToString().TrimStart() + "\n";
        }

        private static JsonData WriteClip(string type, float start, float end, JsonData data) =>
            Object(("type", type), ("start", JsonNumber(start)), ("end", JsonNumber(end)), ("data", data));

        private static void ValidateClip(string type, float start, float end, float timelineDuration, JsonData data)
        {
            if (string.IsNullOrWhiteSpace(type) || !(start >= 0f && start <= timelineDuration)
                || !IsFinite(end) || end < start || (data != null && !data.IsObject))
            {
                throw new FormatException($"Invalid clip '{type}' at {start}s.");
            }
        }

        private static void ValidateAnimation(ActionTimelineData.Animation clip, float timelineDuration)
        {
            if (!IsAnimationResource(clip.resource) || clip.end <= clip.start || clip.start >= timelineDuration
                || !IsFinite(clip.speed) || clip.speed <= 0f || !IsFinite(clip.offset))
            {
                throw new FormatException($"Invalid action animation '{clip.resource}' at {clip.start}s.");
            }
        }

        private static JsonData Object(params (string key, JsonData value)[] fields)
        {
            var obj = new JsonData();
            obj.SetJsonType(JsonType.Object);
            foreach (var (key, value) in fields)
            {
                if (value != null)
                {
                    obj[key] = value;
                }
            }

            return obj;
        }

        private static JsonData Field(JsonData obj, string key) => obj != null && obj.IsObject && obj.Keys.Contains(key) ? obj[key] : null;

        private static string ReadString(JsonData obj, string key)
        {
            JsonData value = Field(obj, key);
            return value != null && value.IsString ? (string)value : throw new FormatException($"Expected string '{key}'.");
        }

        private static float ReadNumber(JsonData obj, string key)
        {
            JsonData value = Field(obj, key);
            if (value != null)
            {
                if (value.IsDouble) return (float)(double)value;
                if (value.IsInt) return (int)value;
                if (value.IsLong) return (long)value;
            }

            throw new FormatException($"Expected number '{key}'.");
        }

        // Match the authored float's round-trip precision when LitJson writes it as a double.
        private static JsonData JsonNumber(float value) => double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        private static bool IsAnimationResource(string path) => path != null && path.StartsWith("Anim/", StringComparison.Ordinal)
            && !path.Contains('\\') && path.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != "..");

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
