using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    // Ground clip clock and half-stride phase gate table owned by the single movement FSM.
    // The FSM queries TryExit() before committing a cycle exit so physics and animation
    // always transition on the exact same tick, using the half-stride window as input buffer.
    internal sealed class GroundAnimator : IDisposable
    {
        private readonly struct Handoff
        {
            internal readonly float Exit, Offset;
            internal Handoff(float exit, float offset) { Exit = exit; Offset = offset; }
        }

        private readonly struct ExitGate
        {
            internal readonly float Normal, Mirror, Offset, MaxWait;
            internal ExitGate(float normal, float mirror, float offset, float maxWait)
            {
                Normal = normal;
                Mirror = mirror;
                Offset = offset;
                MaxWait = maxWait;
            }
        }

        private readonly OriginalAvatarBinding _binding;
        private readonly Dictionary<string, float> _durations = new(StringComparer.Ordinal);
        private readonly Handoff _sprintStart, _runStart, _sprintToRun, _runToWalk;
        private readonly Dictionary<(string from, string to), ExitGate> _gates = new();
        private string _waitingFrom;
        private float _waitElapsed;

        internal string Profile { get; }
        internal string Key { get; private set; }
        internal bool Mirror { get; private set; }
        internal float Seconds { get; private set; }
        internal float Phase { get; private set; }
        internal float? StartRate { get; private set; }
        internal bool BurstComplete { get; private set; }
        internal bool Active => Key != null;

        internal GroundAnimator(string bodyType, NativePackageMotionSampler sampler,
            OriginalAvatarBinding binding, Func<string, IPackageMotionSource> resolve)
        {
            _binding = binding;
            var replaced = Array.Exists(binding.pairs, p => p.action == "run" && p.replacement);
            var profile = bodyType + (replaced ? "Replacement" : "");
            var asset = Array.Find(Resources.LoadAll<RuntimeAnimatorController>("Ground"),
                c => string.Equals(c.name, profile, StringComparison.OrdinalIgnoreCase));
            if (!asset) throw new InvalidDataException("Missing ground controller for bodyType " + profile);
            Profile = asset.name;

            foreach (var key in new[] { "idle", "walk", "run", "sprint", "run-start", "sprint-start",
                "run-to-walk", "sprint-to-run", "walk-stop-left", "run-stop-left", "sprint-stop-left" })
            {
                var source = resolve(key);
                if (source == null || source.Duration <= 0f)
                    throw new InvalidDataException("缺少地面动作 " + key);
                _durations[key] = source.Duration;
            }

            (_sprintStart, _runStart, _sprintToRun, _runToWalk) = Profile switch
            {
                "GirlReplacement" => (
                    new Handoff(69f / 77f, 56.30882f / 130f),
                    new Handoff(143f / 151f, 133.72309f / 140f),
                    new Handoff(174f / 211f, 110.340006f / 140f),
                    new Handoff(193f / 201f, 146.784552f / 150f)),
                "Loli" => (
                    new Handoff(.8300f, .5360f),
                    new Handoff(.8694f, .6700f),
                    new Handoff(.7415f, .6800f),
                    new Handoff(.7688f, .5500f)),
                "Lady" => (
                    new Handoff(.7555f, .4729f),
                    new Handoff(.8947f, .7710f),
                    new Handoff(.7958f, .5710f),
                    new Handoff(.7177f, .5150f)),
                _ => (
                    new Handoff(.7808f, .2500f),
                    new Handoff(.8750f, .4750f),
                    new Handoff(.6667f, .3750f),
                    new Handoff(.8036f, .2700f))
            };

            if (Profile == "GirlReplacement")
            {
                _gates[("walk", "walk-stop-left")] = new ExitGate(149.213119f / 150f, 79.474576f / 150f, 0f, .28f);
                _gates[("walk", "run-start")] = new ExitGate(79.474576f / 150f, 2.084745f / 150f, 0f, .22f);
                _gates[("walk", "sprint-start")] = new ExitGate(79.474576f / 150f, 2.084745f / 150f, 0f, .16f);
                _gates[("run", "run-stop-left")] = new ExitGate(68.655739f / 140f, 0.14f / 140f, 0f, .28f);
                _gates[("run", "run-to-walk")] = new ExitGate(0.14f / 140f, 68.655739f / 140f, 0.189f / 201f, .25f);
                _gates[("run", "sprint-start")] = new ExitGate(110.340006f / 140f, 43.140002f / 140f, 0f, .16f);
                _gates[("sprint", "sprint-stop-left")] = new ExitGate(79.039106f / 130f, 13.407821f / 130f, 0f, .25f);
                _gates[("sprint", "sprint-to-run")] = new ExitGate(13.407821f / 130f, 79.039106f / 130f, 15.083798f / 211f, .25f);
            }
            else
            {
                _gates[("walk", "walk-stop-left")] = new ExitGate(.9988f, .4988f, .0200f, .32f);
                _gates[("walk", "run-start")] = new ExitGate(.0500f, .5500f, .1250f, .25f);
                _gates[("walk", "sprint-start")] = new ExitGate(.5147f, .0195f, 0f, .16f);
                _gates[("run", "run-stop-left")] = new ExitGate(.2400f, .7400f, 0f, .34f);
                _gates[("run", "run-to-walk")] = new ExitGate(.4578f, .9627f, .1895f, .34f);
                _gates[("run", "sprint-start")] = new ExitGate(.9627f, .4578f, .1233f, .16f);
                _gates[("sprint", "sprint-stop-left")] = new ExitGate(.9640f, .4590f, 0f, .24f);
                _gates[("sprint", "sprint-to-run")] = new ExitGate(.4590f, .9640f, .2762f, .24f);
            }
        }

        internal void Reset()
        {
            Key = null;
            Mirror = false;
            Seconds = 0f;
            Phase = 0f;
            StartRate = null;
            BurstComplete = false;
            ClearWait();
        }

        internal void ClearWait()
        {
            _waitingFrom = null;
            _waitElapsed = 0f;
        }

        private bool PickMirror(bool fallbackRight)
        {
            if (Key is "walk" or "run" or "sprint")
            {
                var phase = Mathf.Repeat(Seconds / _durations[Key], 1f);
                return (phase >= .5f) ^ Mirror;
            }
            return fallbackRight;
        }

        private float CurrentCyclePhase()
        {
            if (Key is "walk" or "run" or "sprint")
                return Mathf.Repeat(Seconds / _durations[Key] + (Mirror ? .5f : 0f), 1f);
            return 0f;
        }

        private static bool Crossed(float prev, float next, float target)
        {
            if (prev <= next) return target >= prev && target <= next;
            return target >= prev || target <= next;
        }

        private static float Distance(float phase, float target) =>
            Mathf.Abs(Mathf.Repeat(phase - target + .5f, 1f) - .5f);

        // Called by the unified FSM before committing a cycle exit.
        // Returns false while buffering input until the next authored half-stride exit point.
        internal bool TryExit(string targetClip, float dt, bool fallbackRight, out bool mirror, out float entryOffset)
        {
            if (!Active || !_gates.TryGetValue((Key, targetClip), out var gate))
            {
                ClearWait();
                mirror = PickMirror(fallbackRight);
                entryOffset = 0f;
                return true;
            }
            if (_waitingFrom != Key)
            {
                _waitingFrom = Key;
                _waitElapsed = 0f;
            }
            else _waitElapsed += dt;

            var dur = _durations[Key];
            var p0 = Mathf.Repeat(Seconds / dur + (Mirror ? .5f : 0f), 1f);
            var p1 = Mathf.Repeat((Seconds + dt) / dur + (Mirror ? .5f : 0f), 1f);
            if (Crossed(p0, p1, gate.Normal))
            {
                ClearWait();
                mirror = false;
                entryOffset = gate.Offset;
                return true;
            }
            if (Crossed(p0, p1, gate.Mirror))
            {
                ClearWait();
                mirror = true;
                entryOffset = gate.Offset;
                return true;
            }
            if (_waitElapsed >= gate.MaxWait)
            {
                ClearWait();
                mirror = Distance(p1, gate.Mirror) < Distance(p1, gate.Normal);
                entryOffset = gate.Offset;
                return true;
            }
            mirror = false;
            entryOffset = 0f;
            return false;
        }

        private void Enter(string key, bool mirror, float phase = 0f)
        {
            Key = key;
            Mirror = key is "idle" ? false : mirror;
            var dur = _durations[key];
            Seconds = key is ("idle" or "walk" or "run" or "sprint")
                ? Mathf.Repeat(phase, 1f) * dur
                : Mathf.Clamp01(phase) * dur;
            Phase = dur > 0f ? Seconds / dur : 0f;
            ClearWait();
        }

        internal void Step(string request, bool? forcedMirror, float? forcedOffset, float dt,
            string resume, float resumePhase, bool right)
        {
            BurstComplete = false;
            if (!Active)
            {
                var initial = resume is "walk" or "run" or "sprint" ? resume : "idle";
                Enter(initial, false, initial == "idle" ? 0f : resumePhase);
            }

            var mirror = forcedMirror ?? PickMirror(right);
            var offset = forcedOffset ?? 0f;
            var switched = false;

            switch (request)
            {
                case "sprint-start":
                    if (Key != "sprint-start")
                    {
                        Enter("sprint-start", mirror, offset);
                        switched = true;
                    }
                    break;
                case "sprint":
                    if (Key != "sprint")
                    {
                        var phase = Key == "sprint-start"
                            ? Mathf.Repeat(_sprintStart.Offset + (Mirror ? .5f : 0f), 1f)
                            : CurrentCyclePhase();
                        Enter("sprint", false, phase);
                        switched = true;
                    }
                    break;
                case "run":
                    if (Key is not ("run" or "run-start" or "sprint-to-run"))
                    {
                        if (Key is "sprint" or "sprint-start")
                            Enter("sprint-to-run", mirror, offset);
                        else if (Key == "run-to-walk")
                            Enter("run", false, 0f);
                        else
                            Enter("run-start", mirror, offset);
                        switched = true;
                    }
                    break;
                case "walk":
                    if (Key is not ("walk" or "run-to-walk"))
                    {
                        if (Key is "run" or "sprint" or "sprint-to-run")
                            Enter("run-to-walk", mirror, offset);
                        else
                            Enter("walk", false, CurrentCyclePhase());
                        switched = true;
                    }
                    break;
                case "walk-stop":
                case "run-stop":
                case "sprint-stop":
                {
                    var stopKey = request + "-left";
                    if (Key != stopKey && Key != "idle")
                    {
                        Enter(stopKey, mirror, offset);
                        switched = true;
                    }
                    break;
                }
                default: // "idle"
                    if (Key is "walk-stop-left" or "run-stop-left" or "sprint-stop-left")
                    {
                        if (Seconds >= Mathf.Max(0f, _durations[Key] - 8f / 60f))
                        {
                            Enter("idle", false);
                            switched = true;
                        }
                    }
                    else if (Key != "idle")
                    {
                        Enter("idle", false);
                        switched = true;
                    }
                    break;
            }

            var previous = Seconds;
            var dur = _durations[Key];
            if (Key is "idle" or "walk" or "run" or "sprint")
            {
                Seconds = Mathf.Repeat(Seconds + dt, dur);
                Phase = Seconds / dur;
            }
            else
            {
                Seconds = Mathf.Min(Seconds + dt, dur);
                Phase = dur > 0f ? Seconds / dur : 1f;

                if (Key == "sprint-start" && Phase >= _sprintStart.Exit)
                    BurstComplete = true;
                else if (Key == "run-start" && request == "run" && Phase >= _runStart.Exit)
                    Enter("run", false, Mathf.Repeat(_runStart.Offset + (Mirror ? .5f : 0f), 1f));
                else if (Key == "sprint-to-run" && request == "run" && Phase >= _sprintToRun.Exit)
                    Enter("run", false, Mathf.Repeat(_sprintToRun.Offset + (Mirror ? .5f : 0f), 1f));
                else if (Key == "run-to-walk" && request == "walk" && Phase >= _runToWalk.Exit)
                    Enter("walk", false, Mathf.Repeat(_runToWalk.Offset + (Mirror ? .5f : 0f), 1f));
                else if (Key is ("walk-stop-left" or "run-stop-left" or "sprint-stop-left") && Seconds >= Mathf.Max(0f, dur - 8f / 60f))
                    Enter("idle", false);
            }

            StartRate = Key == "sprint-start" && !switched && dt > 0f && Seconds > previous
                ? Mathf.Max(0f, _binding.sprintStart.Distance(previous, Seconds, 1f) / dt)
                : null;
        }

        public void Dispose() { }
    }
}
