using UniJSON;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniGLTF;
using UniGLTF.Utils;
using UniGLTF.Extensions.VRMC_vrm_animation;
using UniVRM10;
using UnityEngine;
using UniHumanoid;

namespace Katarune.Avatar
{
    internal sealed class AvatarVrmAnimationTracks
    {
        internal readonly Dictionary<ExpressionKey, float> Expressions = new(ExpressionKey.Comparer);
        internal readonly Dictionary<string, float> Shapes = new(StringComparer.Ordinal);
        internal bool AuthoredGaze;
        internal Vector2? LookAt;
        internal void Clear() { Expressions.Clear(); Shapes.Clear(); AuthoredGaze = false; LookAt = null; }
    }

    // Only VRMA needs a T-pose. The prefab can be saved in an animated pose,
    // so prefer the authored Avatar calibration captured by the package builder.
    internal sealed class OriginalVrmaTarget : INormalizedPoseApplicable, ITPoseProvider
    {
        private readonly Transform _root;
        private readonly Dictionary<HumanBodyBones, (Transform bone, EuclideanTransform rest, Quaternion basis)> _bones = new();

        internal OriginalVrmaTarget(OriginalAvatarBinding original)
        {
            _root = original.transform;
            var reference = original.vrmaPose?.ToDictionary(b => b.id);
            var human = original.GetComponent<UniHumanoid.Humanoid>();
            foreach (var (bone, id) in reference is { Count: > 0 } ? OriginalAvatarBinding.VrmaBones(human) : human.BoneMap)
            {
                if (!bone || id is HumanBodyBones.LeftEye or HumanBodyBones.RightEye or HumanBodyBones.Jaw) continue;
                if (reference != null && reference.TryGetValue(id, out var pose))
                {
                    _bones[id] = (bone, new EuclideanTransform(pose.rootRotation, pose.rootPosition),
                        pose.localRotation * Quaternion.Inverse(pose.rootRotation));
                    continue;
                }
                // Legacy packages only provided their prefab pose.
                var rotation = Quaternion.Inverse(_root.rotation) * bone.rotation;
                var rest = new EuclideanTransform(rotation, _root.InverseTransformPoint(bone.position));
                _bones[id] = (bone, rest, bone.localRotation * Quaternion.Inverse(rotation));
            }
        }

        public EuclideanTransform? GetWorldTransform(HumanBodyBones id) =>
            _bones.TryGetValue(id, out var entry) ? entry.rest : null;

        public void SetNormalizedLocalRotation(HumanBodyBones id, Quaternion rotation)
        {
            var entry = _bones[id];
            if (!float.IsFinite(Quaternion.Dot(rotation, rotation)))
                throw new InvalidDataException("共享动画产生无效旋转。");
            entry.bone.localRotation = entry.basis * rotation * entry.rest.Rotation;
        }

        public void SetRawHipsPosition(Vector3 position)
        {
            if (!float.IsFinite(position.sqrMagnitude)) throw new InvalidDataException("共享动画产生无效位置。");
            _bones[HumanBodyBones.Hips].bone.position = _root.TransformPoint(position);
        }
    }

    // VRMA is sampled on its hidden source rig, then applied to the selected model.
    internal sealed class VrmaSource : IPackageMotionSource
    {
        // SampleAnimation evaluates an absolute time on the main thread. Only the
        // hidden source rig is shared. The destination and playback clock stay local.
        private sealed class Rig : IDisposable
        {
            internal int References;
            private readonly GameObject _root;
            private readonly Animation _animation;
            private readonly AnimationState _state;
            private readonly InitRotationPoseProvider _pose;
            private readonly VrmaPoseProvider _normalizedPose;
            private readonly UnityEngine.Avatar _avatar;
            private readonly Dictionary<ExpressionKey, Transform> _expressions;
            private readonly Transform _lookAt;
            private readonly (Transform Left, Transform Right) _legacyEyes;
            private readonly (Quaternion Left, Quaternion Right) _legacyEyeRest;
            public float Duration => _state.length;
            internal Rig(GameObject root, Animation animation, AnimationState state, InitRotationPoseProvider pose,
                UnityEngine.Avatar avatar, Dictionary<ExpressionKey, Transform> expressions, Transform lookAt,
                (Transform Left, Transform Right) legacyEyes, VrmaPoseProvider normalizedPose)
            {
                _root = root; _animation = animation; _state = state; _pose = pose; _avatar = avatar;
                _expressions = expressions; _lookAt = lookAt; _normalizedPose = normalizedPose;
                _legacyEyes = legacyEyes;
                if (legacyEyes.Left != null)
                    _legacyEyeRest = (legacyEyes.Left.localRotation, legacyEyes.Right.localRotation);
            }

            public void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks, OriginalVrmaTarget original)
            {
                // Sampling a clip directly also works for expression-only rigs without renderers/Animator.
                _animation.clip.SampleAnimation(_root, Mathf.Clamp(time, 0f, Duration));
                if (tracks != null)
                {
                    foreach (var pair in _expressions)
                    {
                        // The native importer reverses glTF X once. The expression weight is the original glTF X.
                        var value = -pair.Value.localPosition.x;
                        if (!float.IsFinite(value)) throw new InvalidDataException("VRMA 表情采样产生无效数值。");
                        tracks.Expressions[pair.Key] = Mathf.Clamp01(value);
                    }
                    if (_lookAt != null) tracks.LookAt = GazeAngles(_lookAt.localRotation);
                    else if (_legacyEyes.Left != null)
                        tracks.LookAt = LegacyEyeGaze(_legacyEyes.Left.localRotation, _legacyEyeRest.Left,
                            _legacyEyes.Right.localRotation, _legacyEyeRest.Right);
                }
                if (_pose == null) return;
                if (original != null)
                {
                    Vrm10Retarget.Retarget((_normalizedPose, _pose), (original, original));
                    return;
                }
                Vrm10Retarget.Retarget((_normalizedPose, _pose), (target, target));
                var hips = target.GetBoneTransform(HumanBodyBones.Hips);
                if (hips == null || !float.IsFinite(hips.position.x) || !float.IsFinite(hips.position.y) || !float.IsFinite(hips.position.z)) throw new InvalidDataException("动画重定向产生无效姿态。");
                for (var bone = 0; bone < (int)HumanBodyBones.LastBone; bone++) {
                    var transform = target.GetBoneTransform((HumanBodyBones)bone);
                    if (transform == null) continue;
                    var rotation = transform.localRotation;
                    if (!float.IsFinite(rotation.x) || !float.IsFinite(rotation.y) || !float.IsFinite(rotation.z) || !float.IsFinite(rotation.w)) throw new InvalidDataException("动画重定向产生无效旋转。");
                }
            }
            public void Dispose() { Destroy(_avatar); Destroy(_root); }
        }

        private static readonly Dictionary<string, Rig> Rigs = new(StringComparer.OrdinalIgnoreCase);
        private readonly OriginalVrmaTarget _original;
        private readonly string _path;
        private Rig _rig;
        public float Duration => _rig.Duration;
        internal static bool IsResident(string path) => Rigs.ContainsKey(path);

        private VrmaSource(string path, Rig rig, OriginalVrmaTarget original)
        {
            _path = path;
            _original = original;
            _rig = rig;
            rig.References++;
        }

        public void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null)
            => _rig.Sample(time, target, tracks, _original);

        public void Dispose()
        {
            if (_rig == null) return;
            var rig = _rig;
            _rig = null;
            if (--rig.References != 0) return;
            Rigs.Remove(_path);
            rig.Dispose();
        }

        public static async Task<VrmaSource> LoadAsync(string path, CancellationToken token, OriginalVrmaTarget original = null)
        {
            token.ThrowIfCancellationRequested();
            if (Rigs.TryGetValue(path, out var rig)) return new VrmaSource(path, rig, original);
            using var data = await Task.Run(() => new GlbLowLevelParser(path, File.ReadAllBytes(path)).Parse(), token);
            token.ThrowIfCancellationRequested();
            ValidateSelfContained(data);
            VRMC_vrm_animation extension = null;
            if (data.GLTF.extensions is glTFExtensionImport extensions)
                foreach (var entry in extensions.ObjectItems())
                    if (entry.Key.GetString() == VRMC_vrm_animation.ExtensionName)
                        extension = UniGLTF.Extensions.VRMC_vrm_animation.GltfDeserializer.Deserialize(entry.Value);
            var expressionNodes = ValidateTracks(data, extension, out var legacyEyes);
            if (extension.Humanoid != null) MakeSourceNodeNamesUnique(data.GLTF);
            // 0.131's VRMA importer removes expression nodes and all but the first scene root,
            // and does not import LookAt. Keep the complete glTF curves in its native importer;
            // humanoid normalization/retargeting below still use the same official implementation.
            using var importer = new UniGLTF.ImporterContext(data, materialGenerator: new UrpVrm10MaterialDescriptorGenerator(),
                settings: new ImporterContextSettings(invertAxis: Axes.X));
            var source = await importer.LoadAsync(new RuntimeOnlyAwaitCaller());
            UnityEngine.Avatar avatar = null;
            try
            {
                token.ThrowIfCancellationRequested();
                InitRotationPoseProvider pose = null;
                VrmaPoseProvider normalizedPose = null;
                if (extension.Humanoid != null)
                {
                    var map = new List<(Transform, HumanBodyBones)>();
                    foreach (HumanBodyBones bone in Enum.GetValues(typeof(HumanBodyBones)))
                    {
                        if (bone is HumanBodyBones.LastBone or HumanBodyBones.LeftEye or HumanBodyBones.RightEye) continue;
                        var name = bone.ToString().Replace("ThumbProximal", "ThumbMetacarpal").Replace("ThumbIntermediate", "ThumbProximal");
                        var field = typeof(HumanBones).GetField(name);
                        if (field?.GetValue(extension.Humanoid.HumanBones) is UniGLTF.Extensions.VRMC_vrm_animation.HumanBone human && human.Node.HasValue)
                            map.Add((importer.Nodes[human.Node.Value], bone));
                    }
                    avatar = HumanoidLoader.BuildHumanAvatarFromMap(source.Root.transform, map);
                    if (avatar == null || !avatar.isHuman || !avatar.isValid) throw new InvalidDataException("VRMA 没有有效的 Humanoid 骨骼。");
                    var animator = source.Root.AddComponent<Animator>(); animator.avatar = avatar; animator.enabled = false;
                    var humanoid = source.Root.AddComponent<UniHumanoid.Humanoid>();
                    if (!humanoid.AssignBonesFromAnimator()) throw new InvalidDataException("VRMA 人体骨骼映射无效。");
                    pose = new InitRotationPoseProvider(source.Root.transform, humanoid);
                    normalizedPose = new VrmaPoseProvider(source.Root.transform, map, pose);
                }
                var animation = source.Root.GetComponent<Animation>();
                if (animation?.clip == null || animation.clip.length <= 0f || animation.clip.length > 3600f || !float.IsFinite(animation.clip.length))
                    throw new InvalidDataException("VRMA 没有有效的动画或正时长。");
                animation.enabled = false; animation.playAutomatically = false;
                animation.cullingType = AnimationCullingType.AlwaysAnimate;
                animation.clip.wrapMode = WrapMode.ClampForever;
                foreach (AnimationState candidate in animation) candidate.enabled = false;
                var state = animation[animation.clip.name]; state.enabled = true; state.weight = 1f; state.speed = 0f; state.wrapMode = WrapMode.ClampForever;
                foreach (var renderer in source.Root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                source.Root.hideFlags = HideFlags.HideAndDontSave;
                // Another preparation may have completed while UniGLTF was importing.
                if (Rigs.TryGetValue(path, out rig))
                {
                    Destroy(avatar);
                    Destroy(source.Root);
                    return new VrmaSource(path, rig, original);
                }
                rig = new Rig(source.Root, animation, state, pose, avatar,
                    expressionNodes.ToDictionary(pair => pair.Key, pair => importer.Nodes[pair.Value], ExpressionKey.Comparer),
                    extension.LookAt?.Node is int gaze ? importer.Nodes[gaze] : null,
                    legacyEyes.HasValue ? (importer.Nodes[legacyEyes.Value.Left], importer.Nodes[legacyEyes.Value.Right]) : default,
                    normalizedPose);
                Rigs.Add(path, rig);
                return new VrmaSource(path, rig, original);
            }
            catch { Destroy(avatar); Destroy(source.Root); throw; }
        }
        private static void MakeSourceNodeNamesUnique(glTF gltf)
        {
            // VRMA maps by node index, but Unity's Humanoid avatar builder resolves bones by name.
            // Rename before the glTF importer constructs the hierarchy and animation paths.
            var reserved = gltf.nodes.Select(node => node.name).ToHashSet(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < gltf.nodes.Count; index++)
            {
                var node = gltf.nodes[index];
                if (!string.IsNullOrEmpty(node.name) && used.Add(node.name)) continue;
                var name = $"KataruneNode{index}";
                while (!reserved.Add(name)) name += "_";
                node.name = name;
            }
        }
        private static Dictionary<ExpressionKey, int> ValidateTracks(GltfData data, VRMC_vrm_animation extension,
            out (int Left, int Right)? legacyEyes)
        {
            // Older VRMA exporters omitted the version field while using the same humanoid track layout.
            if (extension == null || (extension.SpecVersion != null && extension.SpecVersion != "1.0"))
                throw new InvalidDataException("动画必须是 VRMA 1.0。");
            var gltf = data.GLTF;
            if (gltf.nodes == null || gltf.nodes.Count == 0 || gltf.scene < 0 || gltf.scene >= gltf.scenes.Count)
                throw new InvalidDataException("VRMA 节点或场景无效。");
            var reachable = new HashSet<int>();
            var pending = new Stack<int>(gltf.rootnodes ?? Array.Empty<int>());
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (node < 0 || node >= gltf.nodes.Count || !reachable.Add(node)) throw new InvalidDataException("VRMA 节点层级无效。");
                var value = gltf.nodes[node];
                if ((value.translation != null && (value.translation.Length != 3 || value.translation.Any(v => !float.IsFinite(v))))
                    || (value.rotation != null && (value.rotation.Length != 4 || value.rotation.Any(v => !float.IsFinite(v))))
                    || (value.scale != null && (value.scale.Length != 3 || value.scale.Any(v => !float.IsFinite(v))))
                    || (value.matrix != null && (value.matrix.Length != 16 || value.matrix.Any(v => !float.IsFinite(v)))))
                    throw new InvalidDataException("VRMA 节点变换无效。");
                foreach (var child in gltf.nodes[node].children ?? Array.Empty<int>()) pending.Push(child);
            }
            var assigned = new HashSet<int>(); var humanNodes = new HashSet<int>();
            int Node(int? value)
            {
                if (!value.HasValue || !reachable.Contains(value.Value) || !assigned.Add(value.Value))
                    throw new InvalidDataException("VRMA 轨道节点无效或重复。");
                return value.Value;
            }
            if (extension.Humanoid != null)
            {
                if (extension.Humanoid.HumanBones?.Hips?.Node == null) throw new InvalidDataException("VRMA 人体缺少 Hips。");
                foreach (var field in typeof(HumanBones).GetFields())
                    if (field.GetValue(extension.Humanoid.HumanBones) is UniGLTF.Extensions.VRMC_vrm_animation.HumanBone bone)
                        humanNodes.Add(Node(bone.Node));
            }
            var expressions = new Dictionary<ExpressionKey, int>(ExpressionKey.Comparer);
            if (extension.Expressions?.Preset != null)
                foreach (var field in typeof(Preset).GetFields())
                    if (field.GetValue(extension.Expressions.Preset) is UniGLTF.Extensions.VRMC_vrm_animation.Expression expression)
                    {
                        if (!Enum.TryParse<ExpressionPreset>(field.Name, true, out var preset) || preset == ExpressionPreset.custom)
                            throw new InvalidDataException("VRMA 预设表情无效。");
                        expressions.Add(ExpressionKey.CreateFromPreset(preset), Node(expression.Node));
                    }
            foreach (var pair in extension.Expressions?.Custom ?? new Dictionary<string, UniGLTF.Extensions.VRMC_vrm_animation.Expression>())
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || Enum.GetNames(typeof(ExpressionPreset)).Any(name => name != "custom" && name == pair.Key))
                    throw new InvalidDataException("VRMA 自定义表情名称无效。");
                expressions.Add(ExpressionKey.CreateCustom(pair.Key), Node(pair.Value?.Node));
            }
            var expressionSet = new HashSet<int>(expressions.Values);
            int? lookAt = extension.LookAt?.Node is int gaze ? Node(gaze) : null;
            if (extension.LookAt?.OffsetFromHeadBone is float[] offset && (offset.Length != 3 || offset.Any(value => !float.IsFinite(value))))
                throw new InvalidDataException("VRMA 视线原点无效。");
            if (gltf.animations == null || gltf.animations.Count != 1 || gltf.animations[0].channels.Count == 0)
                throw new InvalidDataException("每个 VRMA 必须包含一段非空动画。");
            var animation = gltf.animations[0]; var targets = new HashSet<(int, string)>();
            var contributingNodes = new HashSet<int>(humanNodes);
            var parents = new Dictionary<int, int>();
            foreach (var parent in reachable)
                foreach (var child in gltf.nodes[parent].children ?? Array.Empty<int>()) parents.Add(child, parent);
            foreach (var bone in humanNodes)
                for (var node = bone; parents.TryGetValue(node, out var parent) && contributingNodes.Add(parent); node = parent) { }
            legacyEyes = FindLegacyEyes(gltf, extension);
            var hasPlayableTrack = false;
            foreach (var channel in animation.channels)
            {
                var target = channel.target;
                if (target == null || !reachable.Contains(target.node) || !targets.Add((target.node, target.path)))
                    throw new InvalidDataException("动画包含不符合 VRMA 规范的轨道。");
                var isRotation = target.path == "rotation";
                var isTranslation = target.path == "translation";
                var isMappedTrack = (isRotation && (contributingNodes.Contains(target.node) || target.node == lookAt
                        || target.node == legacyEyes?.Left || target.node == legacyEyes?.Right))
                    || (isTranslation && (expressionSet.Contains(target.node) || target.node == extension.Humanoid?.HumanBones?.Hips?.Node));
                // Extra source-rig rotations can contribute through parent transforms. Leaf rotations
                // with no target are harmless and must not be the only animation in the file.
                if (!isMappedTrack && !(isRotation && humanNodes.Count > 0 && !assigned.Contains(target.node)))
                    throw new InvalidDataException("动画包含不符合 VRMA 规范的轨道。");
                hasPlayableTrack |= isMappedTrack;
                if (channel.sampler < 0 || channel.sampler >= animation.samplers.Count) throw new InvalidDataException("VRMA 动画采样器无效。");
                var sampler = animation.samplers[channel.sampler];
                if (sampler.input < 0 || sampler.input >= gltf.accessors.Count || sampler.output < 0 || sampler.output >= gltf.accessors.Count)
                    throw new InvalidDataException("VRMA 动画数据引用无效。");
                var input = gltf.accessors[sampler.input]; var output = gltf.accessors[sampler.output];
                var cubic = sampler.interpolation == "CUBICSPLINE";
                if ((sampler.interpolation != null && sampler.interpolation != "" && sampler.interpolation != "LINEAR" && sampler.interpolation != "STEP" && !cubic)
                    || input.type != "SCALAR" || input.componentType != glComponentType.FLOAT || input.count <= 0
                    || output.componentType != glComponentType.FLOAT || output.type != (target.path == "rotation" ? "VEC4" : "VEC3")
                    || (long)output.count != (long)input.count * (cubic ? 3 : 1))
                    throw new InvalidDataException("VRMA 动画采样数据无效。");
                var times = data.GetArrayFromAccessor<float>(sampler.input).ToArray();
                var previous = -1f;
                foreach (var time in times)
                { if (!float.IsFinite(time) || time < 0 || time <= previous || time > 3600f) throw new InvalidDataException("VRMA 动画时间无效。"); previous = time; }
                var values = data.FlatternFloatArrayFromAccessor(sampler.output).ToArray();
                if (values.Any(value => !float.IsFinite(value))) throw new InvalidDataException("VRMA 动画包含无效数值。");
                if (target.path == "rotation")
                    for (var key = 0; key < input.count; key++)
                    {
                        var keyOffset = cubic ? key * 12 + 4 : key * 4;
                        var norm = 0f; for (var component = 0; component < 4; component++) norm += values[keyOffset + component] * values[keyOffset + component];
                        if (!float.IsFinite(norm) || Mathf.Abs(norm - 1f) > .01f) throw new InvalidDataException("VRMA 动画旋转须为单位四元数。");
                    }
            }
            if (!hasPlayableTrack) throw new InvalidDataException("VRMA 没有有效的动画或正时长。");
            return expressions;
        }
        private static (int Left, int Right)? FindLegacyEyes(glTF gltf, VRMC_vrm_animation extension)
        {
            if (extension.LookAt?.Node != null || extension.Humanoid?.HumanBones?.Head?.Node is not int head)
                return null;
            // Older VRoid rigs exported these eye joints directly. Only recognize the named pair
            // immediately below the mapped head, and only when both have rotation tracks.
            var children = gltf.nodes[head].children ?? Array.Empty<int>();
            var left = Array.FindAll(children, node => gltf.nodes[node].name == "J_Adj_L_FaceEye");
            var right = Array.FindAll(children, node => gltf.nodes[node].name == "J_Adj_R_FaceEye");
            if (left.Length != 1 || right.Length != 1) return null;
            var rotationNodes = gltf.animations[0].channels.Where(channel => channel.target?.path == "rotation")
                .Select(channel => channel.target.node).ToHashSet();
            return rotationNodes.Contains(left[0]) && rotationNodes.Contains(right[0]) ? (left[0], right[0]) : null;
        }
        internal static void ValidateSelfContained(GltfData data)
        {
            foreach (var buffer in data.GLTF.buffers)
                if (!string.IsNullOrEmpty(buffer.uri) && !buffer.uri.StartsWith("data:", StringComparison.Ordinal)) throw new InvalidDataException("资源引用了外部 buffer。");
            if (data.GLTF.images != null)
                foreach (var image in data.GLTF.images)
                    if (!string.IsNullOrEmpty(image.uri) && !image.uri.StartsWith("data:", StringComparison.Ordinal)) throw new InvalidDataException("资源引用了外部图像。");
        }
        internal static Vector2 GazeAngles(Quaternion rotation)
        {
            if (!float.IsFinite(rotation.x) || !float.IsFinite(rotation.y) || !float.IsFinite(rotation.z) || !float.IsFinite(rotation.w)
                || Quaternion.Dot(rotation, rotation) < .000001f) throw new InvalidDataException("VRMA 视线旋转无效。");
            // Unity's Euler decomposition is extrinsic ZXY, as required by VRMA. Pitch is up-positive in UniVRM.
            var angles = rotation.normalized.eulerAngles;
            return new Vector2(Mathf.DeltaAngle(0f, angles.y), -Mathf.DeltaAngle(0f, angles.x));
        }
        internal static Vector2 LegacyEyeGaze(Quaternion left, Quaternion leftRest, Quaternion right, Quaternion rightRest)
        {
            var a = GazeAngles(left * Quaternion.Inverse(leftRest));
            var b = GazeAngles(right * Quaternion.Inverse(rightRest));
            return new Vector2(Mathf.DeltaAngle(0f, Mathf.LerpAngle(a.x, b.x, .5f)),
                Mathf.DeltaAngle(0f, Mathf.LerpAngle(a.y, b.y, .5f)));
        }
        private static void Destroy(UnityEngine.Object value)
        { if (value == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value); }
    }
}
