using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Katarune.Avatar
{
    // The controller is independent of bundle lifetimes. Its clips identify branches,
    // and the loaded package supplies the corresponding body and accessory playables.
    internal sealed class LocomotionController : IDisposable
    {
        internal const string Resource = "KataruneLocomotion";
        internal const string Request = "MovementState";
        internal const float DefaultBlendSeconds = 8f / 60f;
        internal static readonly (string key, string state)[] States =
        {
            ("idle", "Standby"), ("walk", "Walk"), ("run", "Run"), ("sprint", "Sprint"),
            ("sprint-start", "SprintBS"), ("run-start", "WalkToRun"),
            ("run-to-walk", "RunToWalk"), ("sprint-to-run", "SprintToRun"),
            ("walk-stop-left", "WalkToIdle"), ("run-stop-left", "RunToIdle"), ("sprint-stop-left", "SprintToIdle"),
            ("jump", "Jump"), ("jump-walk", "JumpForWalk"), ("jump-run", "JumpForRun"),
            ("jump-sprint", "JumpForSprint"), ("fall-loop", "DropDown"),
            ("land-low", "FallOnGroundLit"), ("land-high", "FallOnGround"),
            ("land-run", "FallToGroundRun"), ("land-sprint", "FallToGroundSprint"), ("roll", "FallToGroundRunHard")
        };

        internal static string Canonical(string key) => key switch
        {
            null => "idle", "walk-stop-right" => "walk-stop-left", "run-stop-right" => "run-stop-left",
            "sprint-stop-right" => "sprint-stop-left", _ => key
        };

        internal static bool IsMovement(string key)
        {
            key = Canonical(key);
            foreach (var state in States) if (state.key == key) return true;
            return false;
        }

        private readonly GameObject _host;
        private PlayableGraph _graph;
        private AnimatorControllerPlayable _controller;
        private readonly Dictionary<string, Branch> _branches = new(StringComparer.Ordinal);
        private readonly Dictionary<AnimationClip, (Branch branch, bool mirror)> _clips = new();
        private readonly List<AnimatorClipInfo> _weights = new(4);
        private static readonly int Selection = Animator.StringToHash(Request);
        private Branch _active;
        private readonly Action<string, IPackageMotionSource, float, float> _add;
        private sealed class Branch
        {
            internal int Index, Hash, Mirror;
            internal string Key;
            internal float Time;
            internal IPackageMotionSource Source, Reflected;
            internal void Advance(float delta)
            {
                Time = Key is "idle" or "walk" or "run" or "sprint" or "fall-loop"
                    ? Mathf.Repeat(Time + delta, Source.Duration) : Mathf.Min(Time + delta, Source.Duration);
            }
        }

        internal LocomotionController(Func<string, IPackageMotionSource> resolve,
            Action<string, IPackageMotionSource, float, float> add)
        {
            _add = add;
            var asset = Resources.Load<RuntimeAnimatorController>(Resource);
            if (!asset) throw new InvalidDataException("缺少角色移动控制器，请重新构建 Player。");
            _host = new GameObject(Resource) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var animator = _host.AddComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _graph = PlayableGraph.Create(Resource);
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                _controller = AnimatorControllerPlayable.Create(_graph, asset);
                AnimationPlayableOutput.Create(_graph, "State", animator).SetSourcePlayable(_controller);
                var clips = new Dictionary<string, AnimationClip>();
                foreach (var clip in asset.animationClips) clips[clip.name] = clip;
                for (int i = 0; i < States.Length; ++i)
                {
                    var (key, state) = States[i];
                    // Animator requests are serialized by slot, even when a library omits a clip.
                    var branch = new Branch { Key = key, Index = i + 1,
                        Hash = Animator.StringToHash("Base Layer." + state), Source = resolve(key) };
                    if (branch.Source == null && key is ("fall-loop" or "roll")) continue;
                    if (branch.Source == null || !_controller.HasState(0, branch.Hash))
                        throw new InvalidDataException("缺少移动状态或动作 " + key);
                    _branches.Add(key, branch);
                    _clips.Add(clips[key], (branch, false));
                    if (PackageMotionInstance.Selector(key) is not { } selector) continue;
                    branch.Reflected = NativePackageMotionSampler.AuthoredMirror(branch.Source);
                    if (branch.Reflected == null)
                    {
                        // The controller has two blend-tree slots. Both select the same
                        // unreflected source, including during interrupted transitions.
                        _clips.Add(clips[key + "+Mirror"], (branch, false));
                        continue;
                    }
                    branch.Mirror = Animator.StringToHash("@" + selector);
                    _clips.Add(clips[key + "+Mirror"], (branch, true));
                }
                _graph.Play();
                _graph.Evaluate(0f);
            }
            catch { Dispose(); throw; }
        }

        internal string Key => _active?.Key;
        internal float TargetWeight
        {
            get
            {
                float weight = 0;
                foreach (var clip in _visible)
                    if (clip.Branch == _active) weight += clip.Weight;
                return weight;
            }
        }
        internal bool Contains(string key) => _branches.ContainsKey(Canonical(key));
        internal float Progress => _controller.IsInTransition(0)
            ? Mathf.Clamp01(_controller.GetAnimatorTransitionInfo(0).normalizedTime) : 1f;

        // Unity stores an interrupted pose internally, but GetCurrentAnimatorClipInfo
        // cannot expose its ingredients to the separate body and accessory mixers.
        // Carry the last live weights across interruptions, keeping their clocks running.
        private struct ClipContribution
        {
            internal Branch Branch;
            internal IPackageMotionSource Source;
            internal float Weight;
        }
        private readonly List<ClipContribution> _visible = new(4);
        private readonly List<ClipContribution> _outgoing = new(3);

        internal void Reset()
        {
            _active = null;
            _visible.Clear();
            _outgoing.Clear();
        }

        private void CaptureOutgoing()
        {
            // Bound repeated reversals to three outgoing clips. Retain the largest
            // contributions and renormalize so rapid input never grows the mixer.
            _visible.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            var count = Math.Min(_visible.Count, 3);
            float total = 0f;
            for (int i = 0; i < count; ++i) total += _visible[i].Weight;
            for (int i = 0; i < count; ++i)
            {
                var clip = _visible[i];
                clip.Weight /= total;
                _outgoing.Add(clip);
            }
        }

        internal void Evaluate(string key, bool mirror, float time, float dt, bool firstSample)
        {
            var target = _branches[Canonical(key)];
            if (_active != target)
            {
                float seconds = 0f;
                var specified = _active == null || MotionDefaults.Current.TryBlend(_active.Key, key, out seconds);
                _outgoing.Clear();
                if (_active != null && _controller.IsInTransition(0))
                {
                    if (!specified || seconds > 0f) CaptureOutgoing();
                    // Rebase the selector only. The actual outgoing pose comes from
                    // the live clips above, even when reversing to the previous state.
                    _controller.SetInteger(Selection, 0);
                    _controller.Play(_active.Hash, 0, 0f);
                    _graph.Evaluate(0f);
                }
                if (specified)
                {
                    _controller.SetInteger(Selection, 0);
                    if (seconds == 0f) _controller.Play(target.Hash, 0, 0f);
                    else _controller.CrossFadeInFixedTime(target.Hash, seconds, 0, 0f);
                }
                else _controller.SetInteger(Selection, target.Index);
                _active = target;
                _graph.Evaluate(0f);
                // Pulse the request once. Leaving it set would repeatedly interrupt
                // the same Any State edge while its destination is still blending in.
                if (!specified) _controller.SetInteger(Selection, 0);
                if (firstSample) dt = 0f;
            }
            if (target.Reflected != null) _controller.SetFloat(target.Mirror, mirror ? 1f : 0f);
            target.Time = time;
            _graph.Evaluate(dt);
            if (!_controller.IsInTransition(0)) _outgoing.Clear();
            if (_outgoing.Count == 0)
            {
                if (!_controller.IsInTransition(0)) return;
                var previous = _controller.GetCurrentAnimatorStateInfo(0).fullPathHash;
                foreach (var item in _branches.Values)
                    if (item.Hash == previous && item != target) item.Advance(dt);
                return;
            }
            for (var i = 0; i < _outgoing.Count; ++i)
            {
                // Normal and mirrored clips of one state share its playback clock.
                var branch = _outgoing[i].Branch;
                if (branch == target) continue;
                var first = true;
                for (var j = 0; j < i; ++j)
                    if (_outgoing[j].Branch == branch) first = false;
                if (first) branch.Advance(dt);
            }
        }

        internal void Sample()
        {
            _visible.Clear();
            if (_outgoing.Count == 0)
            {
                _controller.GetCurrentAnimatorClipInfo(0, _weights);
                ReadClips();
            }
            else
            {
                var remaining = 1f - Progress;
                foreach (var clip in _outgoing)
                    Include(clip.Branch, clip.Source, clip.Weight * remaining);
            }
            if (_controller.IsInTransition(0))
            {
                _controller.GetNextAnimatorClipInfo(0, _weights);
                ReadClips();
            }
            foreach (var item in _visible)
                _add(item.Branch.Key, item.Source, item.Branch.Time, item.Weight);
        }

        private void ReadClips()
        {
            foreach (var info in _weights)
            {
                if (info.weight <= 0) continue;
                var (branch, mirror) = _clips[info.clip];
                Include(branch, mirror ? branch.Reflected : branch.Source, info.weight);
            }
        }

        private void Include(Branch branch, IPackageMotionSource source, float weight)
        {
            if (weight <= 0f) return;
            for (int i = 0; i < _visible.Count; ++i)
            {
                var item = _visible[i];
                if (item.Source != source) continue;
                item.Weight += weight;
                _visible[i] = item;
                return;
            }
            _visible.Add(new ClipContribution { Branch = branch, Source = source, Weight = weight });
        }

        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
            if (_host) UnityEngine.Object.Destroy(_host);
        }
    }
}
