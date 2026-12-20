using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    // These are the same graphs used by the preview scenes. The state tag identifies
    // the package action, independent of the editor's node names and layout.
    internal sealed class GroundAnimator : IDisposable
    {
        private readonly AnimatorOverrideController _clips;
        private readonly AnimatorControllerPlayable _controller;
        private PlayableGraph _graph;
        private readonly Dictionary<int, (string key, bool mirror)> _tags = new();
        private readonly List<AnimatorClipInfo> _weights = new();
        private static readonly int Walk = Animator.StringToHash("Walk");
        private static readonly int Run = Animator.StringToHash("Run");
        private static readonly int Sprint = Animator.StringToHash("Sprint");
        private readonly OriginalAvatarBinding _binding;
        internal string Profile { get; }
        internal float Phase { get; private set; }
        internal float? StartRate { get; private set; }

        internal string Key { get; private set; }
        internal bool Mirror { get; private set; }
        internal float Seconds { get; private set; }
        internal bool Active => Key != null;
        internal float Progress => _controller.IsInTransition(0)
            ? Mathf.Clamp01(_controller.GetAnimatorTransitionInfo(0).normalizedTime) : 1f;

        internal GroundAnimator(string bodyType, NativePackageMotionSampler sampler,
            OriginalAvatarBinding binding, Func<string, IPackageMotionSource> resolve)
        {
            _binding = binding;
            // Replacement motion sets retain the package's base body type.
            var replaced = Array.Exists(binding.pairs, p => p.action == "run" && p.replacement);
            var profile = bodyType + (replaced ? "Replacement" : "");
            var asset = Array.Find(Resources.LoadAll<RuntimeAnimatorController>("Ground"),
                c => string.Equals(c.name, profile, StringComparison.OrdinalIgnoreCase));
            if (!asset) throw new InvalidDataException("Missing ground controller for bodyType " + profile);
            Profile = asset.name;
            _clips = new AnimatorOverrideController(asset);
            try
            {
                var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(_clips.overridesCount);
                foreach (var slot in asset.animationClips)
                {
                    var key = slot.name;
                    AnimationClip motion;
                    if (key.StartsWith("aux/", StringComparison.Ordinal))
                    {
                        var tag = key.Substring(4);
                        var index = Array.FindIndex(binding.pairs, p => p.action == tag);
                        motion = index < 0 ? null : binding.pairs[index].auxiliary;
                        var mirror = tag.EndsWith("+Mirror", StringComparison.Ordinal);
                        if (motion) _tags.Add(Animator.StringToHash(tag), (mirror ? tag[..^7] : tag, mirror));
                    }
                    else motion = NativePackageMotionSampler.BodyClip(resolve(key));
                    if (!motion) throw new InvalidDataException("缺少地面动作 " + key);
                    overrides.Add(new(slot, motion));
                }
                _clips.ApplyOverrides(overrides);
                _graph = PlayableGraph.Create("Ground " + asset.name);
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                _controller = AnimatorControllerPlayable.Create(_graph, _clips);
                AnimationPlayableOutput.Create(_graph, "Ground", sampler.CreateGroundRig()).SetSourcePlayable(_controller);
                _graph.Play();
            }
            catch { Dispose(); throw; }
        }

        internal void Reset()
        {
            Key = null;
        }

        // Ordinary changes use the authored graph. Only cancel one-way clips when
        // their destination no longer matches the request. A tap owns SprintBS.
        private void Interrupt(string request, bool right)
        {
            string state = (Key, request) switch
            {
                ("run-start" or "sprint-to-run", "idle") => right ? "RunStopR" : "RunStopL",
                ("run-to-walk", "idle") => right ? "WalkStopR" : "WalkStopL",
                ("run-start", "walk") => "WalkCycle",
                ("run-to-walk", "run") => "RunCycle",
                ("run-start" or "run-to-walk" or "sprint-to-run", "sprint") => right ? "SprintBS M" : "SprintBS",
                _ => null
            };
            if (state == null) return;
            var target = request == "sprint" ? "sprint-start" : request;
            _controller.CrossFadeInFixedTime(Animator.StringToHash("Base Layer." + state),
                MotionDefaults.Current.BlendSeconds(Key, target), 0, 0f);
        }

        internal void Step(string request, float dt, string resume, float phase, bool right)
        {
            if (!Active)
            {
                var state = resume switch { "walk" => "WalkCycle", "run" => "RunCycle", "sprint" => "SprintCycle", _ => "Standby" };
                _controller.SetBool(Walk, false);
                _controller.SetBool(Run, false);
                _controller.SetBool(Sprint, false);
                _controller.Play(Animator.StringToHash("Base Layer." + state), 0, phase);
                _graph.Evaluate(0);
            }
            _controller.SetBool(Walk, request == "walk");
            _controller.SetBool(Run, request == "run");
            _controller.SetBool(Sprint, request == "sprint");
            Interrupt(request, right);
            _graph.Evaluate(dt);
            var next = _controller.IsInTransition(0);
            var stateInfo = next ? _controller.GetNextAnimatorStateInfo(0) : _controller.GetCurrentAnimatorStateInfo(0);
            if (!_tags.TryGetValue(stateInfo.tagHash, out var tag))
                throw new InvalidDataException("未声明地面动作标签 " + stateInfo.tagHash);
            var seconds = TimeOf(stateInfo);
            Phase = stateInfo.normalizedTime;
            // Both endpoints use the actual destination clock, including its entry offset.
            var previous = Key == tag.key && Mirror == tag.mirror ? Seconds : Mathf.Max(0f, seconds - dt);
            // Keep the incoming speed while waiting for a phase-gated start.
            StartRate = (request, tag.key) switch
            {
                ("sprint", "sprint-start") when dt > 0f => _binding.sprintStart.Distance(previous, seconds, 1f) / dt,
                ("run", "run-start") when dt > 0f => _binding.runStart.Distance(previous, seconds, 1f) / dt,
                ("sprint", not "sprint") or ("run", "walk") => 0f,
                _ => null
            };
            Key = tag.key;
            Mirror = tag.mirror;
            Seconds = seconds;
        }

        private static float TimeOf(AnimatorStateInfo state) =>
            (state.loop ? Mathf.Repeat(state.normalizedTime, 1f) : Mathf.Clamp01(state.normalizedTime)) * state.length;

        // Auxiliary face channels, terrain and turning use the Animator's sampled
        // clocks and weights. The paired body and auxiliary poses are already mixed.
        internal float Weight(int layer, bool next)
        {
            if (next && !_controller.IsInTransition(0)) return 0f;
            if (next) _controller.GetNextAnimatorClipInfo(layer, _weights);
            else _controller.GetCurrentAnimatorClipInfo(layer, _weights);
            float total = 0f;
            foreach (var info in _weights) total += info.weight;
            return total;
        }

        internal void Visit(Action<string, bool, float, float> visit)
        {
            Read(false, visit);
            if (_controller.IsInTransition(0)) Read(true, visit);
        }

        private void Read(bool next, Action<string, bool, float, float> visit)
        {
            if (next) _controller.GetNextAnimatorClipInfo(0, _weights);
            else _controller.GetCurrentAnimatorClipInfo(0, _weights);
            var state = next ? _controller.GetNextAnimatorStateInfo(0) : _controller.GetCurrentAnimatorStateInfo(0);
            if (!_tags.TryGetValue(state.tagHash, out var tag)) return;
            foreach (var info in _weights)
                if (info.weight > 0f) visit(tag.key, tag.mirror, TimeOf(state), info.weight);
        }

        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_clips) UnityEngine.Object.Destroy(_clips);
        }
    }
}
