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
                    var value = dance && input.channel < Channel.LookLeft ? 0f : input.channel switch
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
                    };
                    if (tracks != null && tracks.Expressions.TryGetValue(input.key, out var authored)) value = authored;
                    var change = Mathf.Clamp01(value) * input.delta;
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
        private readonly (string key, SkinnedMeshRenderer mesh, int index, float rest)[] _expressions;
        private readonly Vector2 _range;
        private readonly AvatarCapabilitySet _capabilities;

        internal PrefabFace(KataruneCharacter config)
        {
            _range = config.eyeRange;
            var bindings = config.bindings.Where(b => !config.useCapabilities || b.channel >= Channel.Blink).ToArray();
            _targets = bindings.GroupBy(b => (b.renderer, b.shape)).Select(g => new Target(g)).ToArray();
            _expressions = config.useCapabilities ? config.expressions.Select(row =>
            {
                var mesh = row.renderer;
                var index = mesh.sharedMesh.GetBlendShapeIndex(row.expression.source);
                return (row.expression.key, mesh, index, mesh.GetBlendShapeWeight(index));
            }).ToArray() : Array.Empty<(string, SkinnedMeshRenderer, int, float)>();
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
            var eyes = tracks?.LookAt ?? (dance ? Vector2.zero :
                new Vector2(AvatarCoordinateSpace.ViewportYawToAvatarYaw(frame.GazeYaw), frame.GazePitch));
            foreach (var target in _targets) target.Apply(frame, eyes / _range, tracks, dance);
            foreach (var e in _expressions)
                e.mesh.SetBlendShapeWeight(e.index, !dance && e.key == frame.Expression ? 100f : e.rest);
        }

        internal void Reset()
        {
            foreach (var target in _targets) target.Reset();
            foreach (var e in _expressions)
                if (e.mesh && e.mesh.sharedMesh) e.mesh.SetBlendShapeWeight(e.index, e.rest);
        }
    }
}
