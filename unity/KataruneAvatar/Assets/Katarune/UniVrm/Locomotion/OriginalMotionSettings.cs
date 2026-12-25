using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Katarune.Avatar
{
    // Package-owned jump and landing rules. Ground transitions live in Animator.
    internal sealed class OriginalMotionSettings
    {
        internal sealed class Window
        {
            [JsonRequired] public float first, end;
        }

        internal sealed class JumpWindows
        {
            [JsonRequired] public Window[] walk, run;

            internal bool? Mirror(string gait, float phase)
            {
                var windows = gait == "walk" ? walk : gait == "run" ? run : null;
                if (windows == null || windows.Length == 0 || !float.IsFinite(phase)) return null;
                phase = Mathf.Repeat(phase, 1f);
                foreach (var w in windows)
                    if (phase >= w.first && phase < w.end) return false;
                return true;
            }

            internal void Validate()
            {
                foreach (var windows in new[] { walk, run })
                {
                    var last = 0f;
                    if (windows.Length > 64) throw new InvalidDataException("起跳区间过多。");
                    foreach (var w in windows)
                    {
                        if (w == null || !(w.first >= last && w.first < w.end && w.end <= 1f))
                            throw new InvalidDataException("起跳区间无效或重叠。");
                        last = w.end;
                    }
                }
            }
        }

        internal sealed class LandingPhase
        {
            [JsonRequired] public float run, sprint;
        }

        internal sealed class JumpTimes
        {
            [JsonRequired] public float jump, walk, run, sprint;
            internal float For(string gait) => gait switch
            {
                "walk" => walk, "run" => run, "sprint" => sprint, _ => jump
            };
        }

        internal sealed class AirSettings : IJumpTiming
        {
            float IJumpTiming.WalkAfter => walkAfter;
            float IJumpTiming.RunAfter => runAfter;
            float IJumpTiming.JumpBufferSeconds => jumpBufferSeconds;
            float IJumpTiming.LaunchSeconds(string gait) => stopAnimatorMoveTime.For(gait);

            [JsonRequired] public float jumpBufferSeconds;
            [JsonRequired] public JumpTimes stopAnimatorMoveTime;
            [JsonRequired] public JumpWindows leftJump;
            [JsonRequired] public LandingPhase landingPhase;
            [JsonRequired] public float walkAfter, runAfter;

            internal void Validate()
            {
                leftJump.Validate();
                foreach (var phase in new[] { walkAfter, runAfter, landingPhase.run, landingPhase.sprint })
                    if (!(phase >= 0f && phase < 1f)) throw new InvalidDataException("起跳或落地相位无效。");
                if (!(jumpBufferSeconds > 0 && jumpBufferSeconds <= 1))
                    throw new InvalidDataException("跳跃请求时限无效。");
                foreach (var time in new[] { stopAnimatorMoveTime.jump, stopAnimatorMoveTime.walk,
                    stopAnimatorMoveTime.run, stopAnimatorMoveTime.sprint })
                    if (!(time > 0 && time <= 1)) throw new InvalidDataException("起跳时间参数无效。");
            }
        }

        // Reference frames are normalized against the matching reference clip, not the
        // runtime avatar's frame rate. No imported event names are executed.
        internal sealed class ClipEvents
        {
            [JsonRequired] public string clip;
            [JsonRequired] public int frames, transition;
            public int? release;
        }
        [JsonRequired] public ClipEvents[] events;
        private readonly Dictionary<string, ClipEvents> _events = new(StringComparer.Ordinal);
        internal ClipEvents EventsFor(string key) => _events.GetValueOrDefault(LocomotionClip.Canonical(key));

        [JsonRequired] public AirSettings air;
        internal static OriginalMotionSettings Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 65536)
                throw new InvalidDataException("人物包缺少有效的原生动作配置，请重新打包。");
            OriginalMotionSettings config;
            try
            {
                config = JsonConvert.DeserializeObject<OriginalMotionSettings>(json,
                    new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            }
            catch (JsonException ex) { throw new InvalidDataException("动作配置缺失或版本不匹配，请重新打包。", ex); }
            if (config == null) throw new InvalidDataException("原生动作配置无效。");
            config.air.Validate();
            var required = new HashSet<string> { "land-low", "land-high", "roll" };
            foreach (var rule in config.events)
            {
                if (rule == null || !required.Remove(rule.clip) || rule.frames is < 1 or > 2000 ||
                    rule.transition <= 0 || rule.transition > rule.frames ||
                    rule.release.HasValue != (rule.clip == "land-high") ||
                    rule.release is int release && (release < 0 || release >= rule.transition))
                    throw new InvalidDataException("无效的移动事件或解锁顺序。");
                config._events.Add(rule.clip, rule);
            }
            if (required.Count > 0) throw new InvalidDataException("移动事件不完整。");
            return config;
        }
    }
}
