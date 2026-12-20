using System;
using System.Linq;
using UniVRM10;
using UnityEngine;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;

namespace Katarune.Avatar
{
    // Resolve names once on the cloned instance. Several expressions can share a
    // shape, but the renderer receives only one write per shape per frame.
    internal sealed class PrefabFace
    {
        internal static ExpressionKey Key(Channel channel) =>
            ExpressionKey.CreateFromPreset((ExpressionPreset)Enum.Parse(typeof(ExpressionPreset), channel.ToString(), true));

        private static float Input(Channel channel, ExpressionKey key, AvatarPoseFrame frame, Vector2 eyes,
            AvatarVrmAnimationTracks tracks, bool dance)
        {
            if (tracks != null && tracks.Expressions.TryGetValue(key, out var authored)) return Mathf.Clamp01(authored);
            if (dance && channel < Channel.LookLeft) return 0f;
            return Mathf.Clamp01(channel switch
            {
                Channel.Happy => frame.Happy,
                Channel.Relaxed => frame.Relaxed,
                Channel.Sad => frame.Sad,
                Channel.Angry => frame.Angry,
                Channel.Surprised => frame.Surprised,
                Channel.Blink => frame.Blink,
                Channel.Aa => frame.Aa,
                Channel.Ih => frame.Ih,
                Channel.Ou => frame.Ou,
                Channel.Ee => frame.Ee,
                Channel.Oh => frame.Oh,
                Channel.LookLeft => -eyes.x,
                Channel.LookRight => eyes.x,
                Channel.LookUp => eyes.y,
                Channel.LookDown => -eyes.y,
                _ => 0f
            });
        }

        // Each original face mesh stores complete poses. Sample all its curves,
        // even those that are not selectable or bound to automatic channels.
        private sealed class AbsolutePose
        {
            private readonly SkinnedMeshRenderer _mesh;
            private readonly int _default;
            private readonly string[] _names;
            private readonly float[] _rest, _sample, _automatic;
            private readonly (Channel channel, ExpressionKey key, (int index, float weight)[] targets)[] _channels;

            internal AbsolutePose(KataruneCharacter.ShapeTarget neutral, KataruneCharacter.Binding[] bindings)
            {
                _mesh = neutral.renderer;
                var mesh = _mesh.sharedMesh;
                _default = mesh.GetBlendShapeIndex(neutral.shape);
                _names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
                _rest = Enumerable.Range(0, _names.Length).Select(_mesh.GetBlendShapeWeight).ToArray();
                _sample = new float[_names.Length];
                _automatic = new float[_names.Length];
                _channels = bindings.Where(b => b.renderer == neutral.renderer).GroupBy(b => b.channel)
                    .Select(g => (g.Key, Key(g.Key), g.Select(b => (mesh.GetBlendShapeIndex(b.shape), b.weight)).ToArray()))
                    .ToArray();
            }

            internal void Apply(AvatarPoseFrame frame, Vector2 eyes, AvatarVrmAnimationTracks tracks, bool dance, int selected)
            {
                var animated = false;
                if (tracks != null && tracks.Shapes.Count != 0)
                    for (var i = 0; i < _names.Length; i++)
                    {
                        _sample[i] = tracks.Shapes.TryGetValue(_names[i], out var value) ? Mathf.Clamp01(value) * 100f : _rest[i];
                        // Decoded neutral keys contain up to 0.00025 percentage
                        // points of compression noise. Do not claim the region for it.
                        if (Mathf.Abs(_sample[i] - _rest[i]) > .001f) animated = true;
                    }
                if (!animated)
                {
                    Array.Copy(_rest, _sample, _sample.Length);
                    if (selected >= 0)
                    {
                        _sample[_default] = 0f;
                        _sample[selected] = 100f;
                    }
                }

                // A blink drives both eyelids, so budget it once. Preserve the
                // clip's own eyelid performance; speech can still open the mouth.
                Array.Clear(_automatic, 0, _automatic.Length);
                var sum = 0f;
                foreach (var c in _channels)
                {
                    if (animated && c.channel == Channel.Blink) continue;
                    var amount = Input(c.channel, c.key, frame, eyes, tracks, dance);
                    sum += amount;
                    foreach (var t in c.targets) _automatic[t.index] += amount * t.weight;
                }
                var scale = 1f / Mathf.Max(1f, sum);
                var remaining = Mathf.Max(0f, 1f - sum);
                for (var i = 0; i < _names.Length; i++)
                    _mesh.SetBlendShapeWeight(i, _sample[i] * remaining + _automatic[i] * scale);
            }

            internal void Reset()
            {
                if (!_mesh || !_mesh.sharedMesh) return;
                for (var i = 0; i < _rest.Length; i++) _mesh.SetBlendShapeWeight(i, _rest[i]);
            }
        }

        private readonly struct Target
        {
            private readonly SkinnedMeshRenderer _renderer;
            private readonly int _index;
            private readonly float _rest;
            private readonly (Channel channel, ExpressionKey key, float delta)[] _inputs;

            internal Target(IGrouping<(SkinnedMeshRenderer renderer, string shape), KataruneCharacter.Binding> group)
            {
                _renderer = group.Key.renderer;
                _index = _renderer.sharedMesh.GetBlendShapeIndex(group.Key.shape);
                _rest = _renderer.GetBlendShapeWeight(_index);
                var rest = _rest;
                _inputs = group.Select(b => (b.channel, Key(b.channel), b.weight - rest)).ToArray();
            }

            internal void Apply(AvatarPoseFrame frame, Vector2 eyes, AvatarVrmAnimationTracks tracks, bool dance)
            {
                var delta = 0f;
                foreach (var input in _inputs)
                {
                    var change = Input(input.channel, input.key, frame, eyes, tracks, dance) * input.delta;
                    if (Mathf.Abs(change) > Mathf.Abs(delta)) delta = change;
                }
                _renderer.SetBlendShapeWeight(_index, _rest + delta);
            }

            internal void Reset()
            {
                if (_renderer && _renderer.sharedMesh) _renderer.SetBlendShapeWeight(_index, _rest);
            }
        }

        private readonly Target[] _targets;
        private readonly AbsolutePose[] _absolute;
        private readonly (string key, SkinnedMeshRenderer mesh, int index, float rest, AbsolutePose pose)[] _expressions;
        private readonly Vector2 _range;
        private readonly AvatarCapabilitySet _capabilities;

        internal PrefabFace(KataruneCharacter config, AvatarCapabilityDeclaration declaration = null)
        {
            _range = config.eyeRange;
            var bindings = config.bindings.Where(b => declaration == null || b.channel >= Channel.Blink).ToArray();
            var poses = config.absolutePoseDefaults.ToDictionary(p => p.renderer, p => new AbsolutePose(p, bindings));
            _absolute = poses.Values.ToArray();
            AbsolutePose Pose(SkinnedMeshRenderer renderer) => poses.TryGetValue(renderer, out var p) ? p : null;
            _targets = bindings.Where(b => !poses.ContainsKey(b.renderer)).GroupBy(b => (b.renderer, b.shape))
                .Select(g => new Target(g)).ToArray();
            declaration?.Validate();
            var sources = declaration?.expressions.Length > 0 ? config.ExpressionSources() : null;
            _expressions = declaration != null ? declaration.expressions.Select(e =>
            {
                if (!sources.Remove(e.source, out var mesh))
                    throw new System.IO.InvalidDataException($"表情 {e.key} 的形态键 {e.source} 缺失、重名、已占用或初始权重为 100%。");
                var index = mesh.sharedMesh.GetBlendShapeIndex(e.source);
                return (e.key, mesh, index, mesh.GetBlendShapeWeight(index), Pose(mesh));
            }).ToArray() : Array.Empty<(string, SkinnedMeshRenderer, int, float, AbsolutePose)>();
            var affects = AvatarAffectCapabilities.None;
            foreach (var b in bindings)
                affects |= b.channel switch
                {
                    Channel.Happy => AvatarAffectCapabilities.Happy,
                    Channel.Relaxed => AvatarAffectCapabilities.Relaxed,
                    Channel.Sad => AvatarAffectCapabilities.Sad,
                    Channel.Angry => AvatarAffectCapabilities.Angry,
                    Channel.Surprised => AvatarAffectCapabilities.Surprised,
                    _ => AvatarAffectCapabilities.None
                };
            _capabilities = new AvatarCapabilitySet(affects);
        }

        internal bool SupportsAffect(AvatarAffectPreset preset) => _capabilities.SupportsAffect(preset);

        internal void Apply(AvatarPoseFrame frame, AvatarVrmAnimationTracks tracks, bool dance)
        {
            var eyes = (tracks?.LookAt ?? (dance ? Vector2.zero :
                new Vector2(AvatarCoordinateSpace.ViewportYawToAvatarYaw(frame.GazeYaw), frame.GazePitch))) / _range;
            AbsolutePose selected = null;
            var index = -1;
            foreach (var e in _expressions)
            {
                var active = !dance && e.key == frame.Expression;
                if (e.pose == null) e.mesh.SetBlendShapeWeight(e.index, active ? 100f : e.rest);
                else if (active) { selected = e.pose; index = e.index; }
            }
            foreach (var pose in _absolute) pose.Apply(frame, eyes, tracks, dance, selected == pose ? index : -1);
            foreach (var target in _targets) target.Apply(frame, eyes, tracks, dance);
        }

        internal void Reset()
        {
            foreach (var pose in _absolute) pose.Reset();
            foreach (var target in _targets) target.Reset();
            foreach (var e in _expressions)
                if (e.pose == null && e.mesh && e.mesh.sharedMesh) e.mesh.SetBlendShapeWeight(e.index, e.rest);
        }
    }
}
