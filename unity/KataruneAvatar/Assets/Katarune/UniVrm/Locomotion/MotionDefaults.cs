using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // One snapshot for all loaded characters. Poll only on the Unity main thread.
    internal sealed class MotionDefaults
    {
        internal const string Resource = "OriginalMotionDefaults";
        internal static string ConfigPath(string root) => Path.Combine(root, "Config", Resource + ".json");
        private static Loader _loader;
        internal static MotionDefaults Current
        {
            get
            {
                _loader ??= new Loader(ConfigPath(Path.GetDirectoryName(Application.dataPath)),
                    Resources.Load<TextAsset>(Resource).text);
                return _loader.Read(Time.realtimeSinceStartupAsDouble);
            }
        }

        internal sealed class Loader
        {
            private readonly string _path;
            private MotionDefaults _current;
            private double _nextCheck;
            private string _lastText;
            private bool _warned;

            internal Loader(string path, string builtin)
            {
                _path = path;
                _current = new MotionDefaults(builtin);
            }

            internal MotionDefaults Read(double now)
            {
                if (now < _nextCheck) return _current;
                _nextCheck = now + 0.5;
                try
                {
                    var file = new FileInfo(_path);
                    if (!file.Exists) return _current;
                    if (file.Length > 65536) throw new InvalidDataException();
                    var text = File.ReadAllText(_path);
                    if (text != _lastText)
                    {
                        var next = new MotionDefaults(text);
                        _current = next;
                        _lastText = text;
                        Debug.Log("OriginalMotionDefaults reloaded");
                    }
                    _warned = false;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                    or InvalidDataException or OverflowException or FormatException or InvalidCastException)
                {
                    if (!_warned) Debug.LogWarning("OriginalMotionDefaults.json 无效或不可读，继续使用上一次有效配置。");
                    _warned = true;
                }
                return _current;
            }
        }

        internal readonly bool MovementEnabled;
        internal readonly float MovementSeconds;
        internal readonly float SmoothingSeconds;
        private readonly Dictionary<(string, string), float> _pairs = new();
        private readonly Dictionary<string, float> _exits = new(StringComparer.Ordinal);

        internal MotionDefaults(string text)
        {
            var json = JObject.Parse(text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (json.Count != 6 || json["enableMovementBlend"]?.Type != JTokenType.Boolean ||
                json["enableAuxiliarySmoothing"]?.Type != JTokenType.Boolean ||
                json["fps"]?.Type != JTokenType.Integer || (int)json["fps"] != 60 ||
                json["blends"] is not JArray pairs || pairs.Count > 128)
                throw new InvalidDataException();

            MovementEnabled = (bool)json["enableMovementBlend"];
            MovementSeconds = ReadDuration(json["movementBlendFrames"], 60);
            var smoothing = ReadDuration(json["auxiliarySmoothingMs"], 1000);
            SmoothingSeconds = (bool)json["enableAuxiliarySmoothing"] ? smoothing : 0f;
            foreach (var pair in pairs)
            {
                if (pair is not JObject obj || obj["from"]?.Type != JTokenType.String ||
                    obj["to"]?.Type != JTokenType.String || obj.Count != (obj["exitNormalized"] == null ? 3 : 4))
                    throw new InvalidDataException();
                var from = (string)obj["from"];
                var to = (string)obj["to"];
                if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) ||
                    !_pairs.TryAdd((from, to), ReadDuration(obj["frames"], 60)))
                    throw new InvalidDataException();
                if (obj["exitNormalized"] is JToken value)
                {
                    if (to != "idle" || value.Type is not (JTokenType.Float or JTokenType.Integer))
                        throw new InvalidDataException();
                    var exit = (float)value;
                    if (!float.IsFinite(exit) || exit <= 0 || exit > 1) throw new InvalidDataException();
                    _exits.Add(from, exit);
                }
            }
        }

        private static float ReadDuration(JToken token, int unitsPerSecond)
        {
            if (token?.Type != JTokenType.Integer) throw new InvalidDataException();
            var units = (int)token;
            if (units < 0 || units > unitsPerSecond * 5) throw new InvalidDataException();
            return (float)units / unitsPerSecond;
        }

        internal bool TryBlend(string from, string to, out float seconds)
        {
            from ??= "idle";
            to ??= "idle";
            var movement = LocomotionController.IsMovement(from) && LocomotionController.IsMovement(to);
            if (movement && !MovementEnabled)
            {
                seconds = 0f;
                return true;
            }
            if (_pairs.TryGetValue((from, to), out seconds)) return true;
            seconds = movement ? MovementSeconds : 0f;
            return movement && seconds != LocomotionController.DefaultBlendSeconds;
        }

        internal float BlendSeconds(string from, string to)
        {
            TryBlend(from, to, out var seconds);
            return seconds;
        }

        internal float ExitFraction(string key) => _exits.TryGetValue(key, out var exit) ? exit : 1f;
    }
}
