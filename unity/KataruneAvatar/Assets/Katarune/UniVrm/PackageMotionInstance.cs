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
    internal interface IAvatarPackageModelLoader
    {
        Task<AvatarLoadCandidate> LoadPackageAsync(AvatarCharacterPackage package, AvatarPresentationSettings presentation, CancellationToken cancellationToken);
    }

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
        private readonly GameObject _root;
        private readonly Animation _animation;
        private readonly AnimationState _state;
        private readonly InitRotationPoseProvider _pose;
        private readonly VrmaPoseProvider _normalizedPose;
        private readonly OriginalVrmaTarget _original;
        private readonly UnityEngine.Avatar _avatar;
        private readonly Dictionary<ExpressionKey, Transform> _expressions;
        private readonly Transform _lookAt;
        private readonly (Transform Left, Transform Right) _legacyEyes;
        private readonly (Quaternion Left, Quaternion Right) _legacyEyeRest;
        public float Duration => _state.length;
        private VrmaSource(GameObject root, Animation animation, AnimationState state, InitRotationPoseProvider pose,
            UnityEngine.Avatar avatar, Dictionary<ExpressionKey, Transform> expressions, Transform lookAt,
            (Transform Left, Transform Right) legacyEyes, VrmaPoseProvider normalizedPose, OriginalVrmaTarget original)
        {
            _original = original;
            _root = root; _animation = animation; _state = state; _pose = pose; _avatar = avatar;
            _expressions = expressions; _lookAt = lookAt; _normalizedPose = normalizedPose;
            _legacyEyes = legacyEyes;
            if (legacyEyes.Left != null)
                _legacyEyeRest = (legacyEyes.Left.localRotation, legacyEyes.Right.localRotation);
        }

        public static async Task<VrmaSource> LoadAsync(string path, CancellationToken token, OriginalVrmaTarget original = null)
        {
            token.ThrowIfCancellationRequested();
            var bytes = await Task.Run(() => File.ReadAllBytes(path), token);
            using var data = new GlbLowLevelParser(path, bytes).Parse();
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
                return new VrmaSource(source.Root, animation, state, pose, avatar,
                    expressionNodes.ToDictionary(pair => pair.Key, pair => importer.Nodes[pair.Value], ExpressionKey.Comparer),
                    extension.LookAt?.Node is int gaze ? importer.Nodes[gaze] : null,
                    legacyEyes.HasValue ? (importer.Nodes[legacyEyes.Value.Left], importer.Nodes[legacyEyes.Value.Right]) : default,
                    normalizedPose, original);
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
        public void Sample(float time, Vrm10RuntimeControlRig target, AvatarVrmAnimationTracks tracks = null)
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
            if (_original != null)
            {
                Vrm10Retarget.Retarget((_normalizedPose, _pose), (_original, _original));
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
        public void Dispose() { Destroy(_avatar); Destroy(_root); }
    }

    internal sealed class PackageMotionInstance : IAvatarMotionInstance, IAvatarMotionCatalog, IAvatarActionControl, IAvatarDanceRuntime
    {
        private sealed class Clips
        {
            public IPackageMotionSource Enter, Main, Exit;
            public bool Additive;
            public Quaternion[] Reference;
        }
        private sealed class LayerBlend
        {
            public Quaternion[] From, Cache;
            public Vector3[] Positions, FromPositions;
            public float Time, Seconds;
            public bool Additive;
            public string ActionId, InstanceId;
            public PackageActionPhase Phase;
        }
        private readonly Vrm10RuntimeControlRig _target;
        private readonly OriginalAvatarBinding _original;
        private readonly OriginalVrmaTarget _vrmaTarget;
        private readonly Dictionary<HumanBodyBones, Transform> _authoredBones = new();
        private readonly Dictionary<HumanBodyBones, Vector3> _rest = new();
        private readonly Dictionary<string, IPackageMotionSource> _files = new(StringComparer.Ordinal);
        private NativePackageMotionSampler _nativeSampler;
        private readonly Dictionary<string, IPackageMotionSource> _movementClips = new();
        private IPackageMotionSource _transition;
        private string _previousGait;
        private float _transitionTime;
        private float? _landingPhase;
        internal bool UsesOriginalAvatar => _original;
        internal float TransitionTime => _transitionTime;
        internal bool EnteringTransition => _transition != null &&
            _transitionTime + .000001f < Mathf.Min(_transitionBlendIn, _transition.Duration * .5f);
        private bool _holdFall;
        private float _transitionBlendIn, _transitionBlendOut;
        private float MovementBlend(string from, string to) => _timing != null ? MotionDefaults.Current.BlendSeconds(from, to) : 0f;
        private AirPose _airFrom;
        internal readonly struct AirPose
        {
            internal readonly string Key;
            internal readonly IPackageMotionSource Source;
            internal readonly float Time;
            internal readonly bool Mirror, Loop;
            internal AirPose(string key, IPackageMotionSource source, float time, bool mirror, bool loop)
                => (Key, Source, Time, Mirror, Loop) = (key, source, time, mirror, loop);
        }

        // Jump has no authored apex exit. Reserve only the final overlap for a long fall.
        internal bool JumpStillPlaying(string jump, float dt)
        {
            if (Ground != null && MovementTransition is "jump" or "jump-walk" or "jump-run" or "jump-sprint" && _transition != null)
            {
                var left = _transition.Duration - _transitionTime;
                return left > dt && left > MovementBlend(MovementTransition, "fall-loop");
            }
            if (jump == null || jump != _controller.CurrentActionId) return false;
            var remaining = _clips[jump].Main.Duration - _controller.Time;
            // Present runs before Tick. Resolve even a zero-frame cut before the one-shot expires.
            return remaining > dt && remaining > MovementBlend(BodyActionKey, "fall-loop");
        }

        internal AirPose CaptureAirPose(string jump)
        {
            if (MovementTransition is "jump" or "jump-walk" or "jump-run" or "jump-sprint")
                return new AirPose(MovementTransition, EnteringTransition ? null : _transition, _transitionTime, _mirrorTransition, false);
            if (MovementTransition is "land-low" or "land-high")
                return new AirPose(MovementTransition, EnteringTransition ? null : _transition, _transitionTime, false, false);
            // An interrupted overlap is already in the body cache.
            if (MovementTransition == "fall-loop")
                return new AirPose("fall-loop", _transitionTime >= _transitionBlendIn && !_holdFall ? _transition : null,
                    _transitionTime, false, true);
            return jump != null && _controller.CurrentActionId == jump
                ? new AirPose(BodyActionKey, BodyBlend >= 1f ? Selected(BodyActionKey, _clips[jump].Main) : null, _controller.Time, _mirrorBody, false) : default;
        }
        internal string MovementTransition { get; private set; }
        private float _transitionMarker, _exitMarker;
        internal event Action<string, bool> MovementMarker;
        internal float TransitionDuration => _transition?.Duration ?? 0f;

        private void AddLocalMovementClip(string key, string name)
        {
            if (_nativeSampler == null || _movementClips.ContainsKey(key)) return;
            var clip = Resources.Load<AnimationClip>("MovementTest/" + name);
            if (clip != null && clip.humanMotion && clip.length > 0f)
                _movementClips.Add(key, _nativeSampler.Create(clip));
        }

        // The two layers use the same selector, including all children of Cline.
        internal enum MirrorParameter
        {
            Walk, Run, Sprint, SprintBS, WalkToRun, RunToWalk, SprintToRun,
            WalkToIdle, RunToIdle, SprintToIdle, Jump, JumpForWalk, JumpForRun, JumpForSprint, FallToGroundRun, FallToGroundSprint
        }
        private readonly bool[] _parameters = new bool[Enum.GetValues(typeof(MirrorParameter)).Length];
        internal bool Parameter(MirrorParameter parameter) => _parameters[(int)parameter];
        internal static MirrorParameter? Selector(string key) => key switch
        {
            "walk" or "walk-rise" or "walk-descent" or "walk-uphill" or "walk-downhill" => MirrorParameter.Walk,
            "run" or "run-rise" or "run-descent" or "run-uphill" or "run-downhill" => MirrorParameter.Run,
            "sprint" => MirrorParameter.Sprint,
            "sprint-start" => MirrorParameter.SprintBS,
            "run-start" => MirrorParameter.WalkToRun,
            "run-to-walk" => MirrorParameter.RunToWalk,
            "sprint-to-run" => MirrorParameter.SprintToRun,
            "walk-stop-left" or "walk-stop-right" => MirrorParameter.WalkToIdle,
            "run-stop-left" or "run-stop-right" => MirrorParameter.RunToIdle,
            "sprint-stop-left" or "sprint-stop-right" => MirrorParameter.SprintToIdle,
            "jump" => MirrorParameter.Jump,
            "land-run" => MirrorParameter.FallToGroundRun,
            "land-sprint" => MirrorParameter.FallToGroundSprint,
            "jump-walk" => MirrorParameter.JumpForWalk,
            "jump-run" => MirrorParameter.JumpForRun,
            "jump-sprint" => MirrorParameter.JumpForSprint,
            _ => null
        };
        private void Assign(string key, bool mirrored)
        {
            if (mirrored && _locomotion != null && NativePackageMotionSampler.AuthoredMirror(ResolveMotion(key)) == null)
                mirrored = false;
            if (_locomotion != null && Selector(key) is MirrorParameter parameter)
                _parameters[(int)parameter] = mirrored;
        }
        internal bool Mirrored(string key) => Selector(key) is MirrorParameter parameter && Parameter(parameter);
        private IPackageMotionSource Selected(string key, IPackageMotionSource source) =>
            Mirrored(key) ? NativePackageMotionSampler.AuthoredMirror(source)
                ?? throw new InvalidDataException("缺少配套镜像 " + key) : source;

        private bool _mirrorBody, _mirrorTransition;
        internal bool UsesAuthoredMirror { get; private set; }
        internal bool LeftFootBehind => FootLead < 0f;

        internal float? FootLead
        {
            get
            {
                var left = ControlBone(HumanBodyBones.LeftFoot);
                var right = ControlBone(HumanBodyBones.RightFoot);
                var hips = ControlBone(HumanBodyBones.Hips);
                if (!left || !right || !hips || !hips.parent) return null;
                return Vector3.Dot(left.position - right.position, hips.parent.forward);
            }
        }

        private readonly OriginalMotionSettings _timing;
        internal OriginalMotionSettings.AirSettings Air => _timing?.air;
        internal GroundAnimator Ground { get; private set; }
        private bool GroundActive => Ground?.Active == true;
        private bool _stage = true;

        internal void SetSceneType(AvatarSceneType sceneType)
        {
            var stage = sceneType == AvatarSceneType.Stage;
            if (_stage == stage) return;
            _stage = stage;
            _timedBlend = false;
            _outgoing = null;
            _previousGait = null;
            _locomotion?.Reset();
            if (!_stage) InterruptAutomatic();
        }

        internal PrefabLocomotion.Form BodyForm { get; private set; }

        private void PrepareLocomotion(string bodyType)
        {
            if (!Enum.TryParse<PrefabLocomotion.Form>(bodyType, true, out var form) ||
                !string.Equals(form.ToString(), bodyType, StringComparison.OrdinalIgnoreCase) ||
                (_original && _original.bodyType != bodyType))
                throw new InvalidDataException("人物包与骨架体型不一致，请重新打包。");
            BodyForm = form;
            if (_original) ValidateOriginalBinding();
            var replaced = _original && Array.Exists(_original.pairs, p => p.action == "run" && p.replacement);
            Ground = new GroundAnimator(form, replaced, _original ? _original.sprintStart : null, ResolveMotion);
            _locomotion = new LocomotionController(ResolveMotion, AddLocomotionSample);
        }

        private void ValidateOriginalBinding()
        {
            if (_original.runStart == null || _original.sprintStart == null)
                throw new InvalidDataException("人物包缺少起步曲线。");
            _original.runStart.Validate();
            _original.sprintStart.Validate();
            foreach (var (key, _) in LocomotionController.States)
            {
                var source = ResolveMotion(key);
                if (source == null && key == "fall-loop") continue;
                if (source == null) throw new InvalidDataException("缺少动作 " + key);
                if (Selector(key) == null) continue;
                var pair = Array.Find(_original.pairs, p => p.action == key);
                var mirror = NativePackageMotionSampler.AuthoredMirror(source);
                // Some replacement clips ship only a single take. The Animator
                // still requires every auxiliary slot actually referenced by its graph.
                if (mirror == null && pair.replacement && !Array.Exists(_original.pairs, p => p.action == key + "+Mirror")) continue;
                if (mirror == null)
                    throw new InvalidDataException("缺少或不匹配的镜像 " + key);
            }
        }

        private LocomotionController _locomotion;
        internal (float body, float auxiliary) MovementWeights(int port) => _nativeSampler.PortWeights(port);
        internal string AnimatorMovement => Ground?.Key ?? _locomotion?.Key;
        internal float AnimatorTargetWeight => _locomotion.TargetWeight;
        private IPackageMotionSource ResolveMotion(string key)
        {
            if (key == "idle") return _idle;
            if (_movementClips.TryGetValue(key, out var source)) return source;
            var action = _actions.FirstOrDefault(a => a.Key == key);
            return action.Id != null && _clips.TryGetValue(action.Id, out var pair) ? pair.Main : null;
        }

        internal float LandingResumePhase(string landingClip) => landingClip switch
        {
            "land-run" => _timing?.air?.landingPhase?.run ?? 0f,
            "land-sprint" => _timing?.air?.landingPhase?.sprint ?? 0f,
            _ => 0f
        };

        internal void FollowGround()
        {
            var key = Ground.Key;
            var transition = key is "idle" or "walk" or "run" or "sprint" ? null : key;
            if (transition != MovementTransition || transition != null && Ground.Mirror != _mirrorTransition)
                PlayMovementTransition(transition, Ground.Mirror);
            _landingPhase = null;
            _transitionTime = Ground.Seconds;
            Assign(key, Ground.Mirror);
        }

        internal void LeaveGround()
        {
            if (!GroundActive) return;
            Ground.Reset();
        }

        internal bool? JumpMirror(string gait, float phase) => _timing?.air.leftJump.Mirror(gait, phase);
        private IPackageMotionSource _outgoing;
        private float _outgoingTime, _sampledBodyTime;
        private bool _outgoingOneShot;
        private bool _timedBlend;
        // Evaluate the outgoing clip throughout the overlap, including its auxiliary tracks.
        private bool MixTimed(IPackageMotionSource next, float seconds)
        {
            if (!_timedBlend || _outgoing == null || _nativeSampler == null) return false;
            var body = _layers[0];
            if (body.Time >= body.Seconds) { _outgoing = null; return false; }
            var t = Mathf.SmoothStep(0f, 1f, body.Time / body.Seconds);
            var time = _outgoingTime + body.Time;
            if (_outgoingOneShot) time = Mathf.Min(time, _outgoing.Duration);
            else time %= _outgoing.Duration;
            NativePackageMotionSampler.SampleFace(_outgoing, AnimationTracks, time, 1f - t);
            NativePackageMotionSampler.SampleFace(next, AnimationTracks, seconds, t);
            _nativeSampler.BeginMix();
            AddBodyInput(_outgoing, time, 1 - t);
            if (_mirrorBody && t > 0f) return _nativeSampler.EvaluateMix(_target, next, seconds, t);
            if (!_mirrorBody) AddBodyInput(next, seconds, t);
            return _nativeSampler.EvaluateMix(_target, null, 0, 0);
        }

        internal void StartJump(string id, bool mirror, string from = null)
        {
            from ??= MovementTransition ?? BodyActionKey;
            RequestAction(id);
            if (_controller.CurrentActionId != id) return;
            Assign(BodyActionKey, mirror);
            _mirrorBody = !_original && mirror;
            if (_nativeSampler == null) return;
            _layers[0].Seconds = MovementBlend(from, BodyActionKey);
            _outgoing = null;
        }

        internal void StartFalling(string jumpAction)
        {
            if (_locomotion != null && !_locomotion.Contains("fall-loop")) return;
            var air = _locomotion == null ? CaptureAirPose(jumpAction) : default;
            PlayMovementTransition("fall-loop", air: air);
            _outgoing = null;
            if (_transition != null || _nativeSampler == null) return;
            // Only non-original avatars may omit the authored loop. Sample the descending end of the corresponding
            // jump once and hold it. Never repeat the takeoff or a ground stride.
            if (jumpAction != null && _clips.TryGetValue(jumpAction, out var jump))
            {
                _transition = Selected(BodyActionKey, jump.Main);
                _mirrorTransition = _mirrorBody;
            }
            else if (!_movementClips.TryGetValue("jump", out _transition)) return;
            _holdFall = true;
            MovementTransition = "fall-loop";
        }

        internal void PlayMovementTransition(string key, bool mirror = false, AirPose air = default)
        {
            var from = air.Key ?? MovementTransition ?? AnimatorMovement ?? BodyActionKey;
            _holdFall = false;
            // Shared right stops contain only the body. Prefer the character's
            // paired mirror so skirt, hair and ribbons follow the same clock.
            var clipKey = key;
            if (_locomotion != null && key is ("walk-stop-right" or "run-stop-right" or "sprint-stop-right"))
            {
                var left = key.Replace("-right", "-left");
                clipKey = left;
                mirror = !mirror;
            }
            if (clipKey == key && key != null && (!_original || key == "turn-right") && !_movementClips.ContainsKey(key) &&
                (key is "turn-right" or "walk-stop-right" or "run-stop-right" or "sprint-stop-right"))
            {
                clipKey = key = key.Substring(0, key.Length - "right".Length) + "left";
                mirror = true;
            }
            Assign(key, mirror);
            if (_locomotion != null && Selector(key) != null) mirror = Mirrored(key);
            _mirrorTransition = mirror;
            _transitionTime = 0f;
            _transition = _nativeSampler != null && clipKey != null
                ? (_movementClips.TryGetValue(clipKey, out var source) ? source : (_original ? ResolveMotion(clipKey) : null))
                : null;
            if (_locomotion != null && key != null && _transition == null && key is not ("fall-loop" or "roll"))
                throw new InvalidDataException("缺少角色移动片段 " + key);
            UsesAuthoredMirror = mirror && NativePackageMotionSampler.AuthoredMirror(_transition) != null;
            if (UsesAuthoredMirror) _transition = NativePackageMotionSampler.AuthoredMirror(_transition);
            MovementTransition = _transition == null ? null : key;
            if (_transition != null)
            {
                _transitionBlendIn = MovementBlend(from, key);
                _transitionBlendOut = MovementBlend(key, BodyActionKey);
            }
            if (_locomotion != null && key is ("run-start" or "land-run" or "land-sprint"))
                Assign(key == "land-sprint" ? "sprint" : "run", Mirrored(key));
            _airFrom = _transition == null || _locomotion != null ? default : air;
            if (_airFrom.Key != null)
            {
                _outgoing = null;
                _layers[0].Seconds = _airFrom.Source == null ? _transitionBlendIn : 0f;
            }
            _landingPhase = null;
            if (_locomotion != null && _transition != null && Gait != null &&
                (Gait.action == "run" && key == "land-run" || Gait.action == "sprint" && key == "land-sprint"))
                _landingPhase = key == "land-run" ? _timing.air.landingPhase.run : _timing.air.landingPhase.sprint;
            // A scheduled gait-to-idle crossfade must not consume the opening of a stop clip.
            if (MovementTransition is "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                _outgoing = null;
            if (_original)
            {
                var rule = _timing.EventsFor(key);
                var duration = _transition != null ? _transition.Duration : 0f;
                // Cap long replacement clips (e.g. trailing run loops) to the 30 Hz reference window.
                _transitionMarker = rule != null
                    ? Mathf.Min((float)rule.transition / rule.frames, duration > 0f ? rule.transition / (30f * duration) : 1f)
                    : float.PositiveInfinity;
                _exitMarker = rule?.release is int release
                    ? Mathf.Min((float)release / rule.frames, duration > 0f ? release / (30f * duration) : 1f)
                    : float.PositiveInfinity;
                return;
            }
            // Normalized marker positions from the reference clips. Never dispatch arbitrary
            // AnimationEvent function names from imported assets.
            _transitionMarker = key switch
            {
                "sprint-start" when _transition != null => Mathf.Min(.6f, .62f / _transition.Duration),
                "dash" => .65f,
                "roll" => 32f / 35f, "land-high" => 11f / 12f,
                "land-low" or "land-run" or "land-sprint" => 1f,
                "walk-stop-left" or "walk-stop-right" => .5f,
                "run-stop-left" or "run-stop-right" => 30f / 49f,
                "sprint-stop-left" or "sprint-stop-right" => 20f / 27f,
                _ => float.PositiveInfinity
            };
            // A short anticipation precedes propulsion. Let the remaining stride blend into the loop.
            _exitMarker = key switch
            {
                "sprint-start" or "dash" when _transition != null =>
                    Mathf.Min(.2f, .18f / _transition.Duration),
                _ => float.PositiveInfinity
            };
        }

        // These are the same inputs that drive the body mixer. A null source
        // represents the independent character idle, never a shared action.
        internal readonly List<(AvatarSourceTracks tracks, float time, float weight)> AccessorySamples = new(6);
        internal float AccessoryBlend { get; private set; }
        internal int AccessoryChange { get; private set; }

        private void AddAccessory(IPackageMotionSource source, float seconds, float weight)
        {
            if (weight <= 0 || DanceActive) return;
            if (source == _idle && _controller.CurrentActionId == null)
            {
                if (_accessoryPeriod > 0f) AccessorySamples.Add((null, (float)(_idleTime % _accessoryPeriod), weight));
            }
            else if (NativePackageMotionSampler.TracksFor(source) is { } tracks)
                AccessorySamples.Add((tracks, seconds, weight));
        }

        private void AddBodyInput(IPackageMotionSource source, float seconds, float weight)
        {
            _nativeSampler.AddInput(source, seconds, weight);
            AddAccessory(source, seconds, weight);
        }

        private float _incline;
        internal float GroundGrade { get; set; }

        internal float InclineWeight { get; private set; }
        internal bool HasInclinePose => InclineWeight > 0f;

        // Both sides of a gait change sample the same contact phase and grade.
        private float AddGait(IPackageMotionSource source, string gait, float time, float weight, float flatBlend)
        {
            if (weight <= 0f) return 0f;
            var up = _incline > 0f;
            if (gait is not ("walk" or "run") || Mathf.Abs(_incline) < .001f ||
                !_movementClips.TryGetValue(gait + (up ? "-uphill" : "-downhill"), out var steep))
            {
                AddBodyInput(source, time, weight * flatBlend);
                return 0f;
            }
            var degrees = Mathf.Abs(_incline) * 60f;
            var pivot = !up && gait == "run" ? 50f : 5f;
            var phase = time / source.Duration;
            var hasMiddle = _movementClips.TryGetValue(gait + (up ? "-rise" : "-descent"), out var middle);
            if (NativePackageMotionSampler.IsMirror(source))
            {
                steep = NativePackageMotionSampler.AuthoredMirror(steep) ?? steep;
                if (hasMiddle) middle = NativePackageMotionSampler.AuthoredMirror(middle) ?? middle;
            }
            var steepWeight = weight * Mathf.InverseLerp(hasMiddle ? pivot : 0f, 60f, degrees);
            var flatWeight = weight * (1f - Mathf.Clamp01(degrees / (hasMiddle ? pivot : 60f)));
            AddBodyInput(source, time, flatWeight * flatBlend);
            if (hasMiddle) AddBodyInput(middle, phase * middle.Duration, weight - flatWeight - steepWeight);
            AddBodyInput(steep, phase * steep.Duration, steepWeight);
            return weight - flatWeight;
        }

        private void DispatchMovementMarkers(float duration)
        {
            if (_transitionTime >= duration * _exitMarker)
            {
                _exitMarker = float.PositiveInfinity;
                MovementMarker?.Invoke(MovementTransition, false);
            }
            if (_transitionTime >= duration * _transitionMarker)
            {
                _transitionMarker = float.PositiveInfinity;
                MovementMarker?.Invoke(MovementTransition, true);
            }
        }

        private IPackageMotionSource _pivot;
        private float _pivotTime, _pivotWeight;
        private bool _pivotMirrored;
        internal string PivotClip { get; private set; }

        internal void SetPivot(float angle, float phase, float elapsed)
        {
            _pivot = null;
            _pivotMirrored = false;
            PivotClip = null;
            if (Mathf.Abs(angle) < 40f) return;
            var key = angle < 0f ? "turn-left" : "turn-right";
            if (!_movementClips.TryGetValue(key, out _pivot))
            {
                if (key != "turn-right" || !_movementClips.TryGetValue("turn-left", out var left)) return;
                var authored = NativePackageMotionSampler.AuthoredMirror(left);
                _pivot = authored ?? left;
                _pivotMirrored = authored == null;
            }
            PivotClip = key;
            // Play at authored speed with a crisp plateau envelope so start-turns and sharp turns read clearly.
            _pivotTime = Mathf.Min(_pivot.Duration, elapsed);
            var enter = Mathf.Clamp01(phase / .15f);
            var exit = Mathf.Clamp01((1f - phase) / .35f);
            var strength = Mathf.Lerp(.75f, 1f, Mathf.InverseLerp(40f, 110f, Mathf.Abs(angle)));
            _pivotWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(enter, exit)) * strength;
        }

        private float _turnWeight;

        private void SampleGround(float dt)
        {
            _sampledBodyTime = Ground.Seconds;
            if (_transition != null) DispatchMovementMarkers(_transition.Duration);
            _locomotion.Evaluate(Ground.Key, Ground.Mirror, Ground.Seconds, dt, false);
            _turnWeight = _pivot != null && Ground.Key is ("idle" or "walk" or "run" or "run-start" or
                "walk-stop-left" or "run-stop-left") ? _pivotWeight : 0f;
            MixLocomotion(Ground.Key, dt);
        }

        private void SampleLocomotion(float dt)
        {
            var sample = BodyActionKey == null ? (float)(_idleTime % _idlePeriod) : _controller.Time;
            if (_transition != null)
            {
                if (MovementTransition == "sprint-start") _transitionTime = sample;
                else
                    _transitionTime += dt;
                var duration = _transition.Duration;
                DispatchMovementMarkers(duration);
                var remaining = duration - _transitionTime;
                if (_landingPhase != null && _transitionTime >= duration * .5f && Gait != null)
                {
                    var reflected = _mirrorTransition != Mirrored(Gait.action);
                    sample = Mathf.Repeat((_landingPhase.Value + (reflected ? .5f : 0f)) * GaitDuration - remaining, GaitDuration);
                    _controller.Lane(PackageActionLayer.Body).MatchLoopPhase(sample / GaitDuration);
                    _landingPhase = null;
                }
                var handoffLead = MovementTransition is "run-start" or "land-run" or "land-sprint" && _transitionBlendOut > 0f
                    ? Mathf.Min(_transitionBlendOut, duration * .45f) : 0f;
                if (remaining <= handoffLead + .000001f &&
                    MovementTransition is not ("fall-loop" or "sprint-start" or "jump" or "jump-walk" or "jump-run" or "jump-sprint"))
                    PlayMovementTransition(null);
            }
            _sampledBodyTime = sample;
            var key = MovementTransition ?? BodyActionKey ?? "idle";
            var seconds = _transition == null ? sample : MovementTransition == "fall-loop"
                ? Mathf.Repeat(_transitionTime, _transition.Duration) : Mathf.Min(_transitionTime, _transition.Duration);
            _locomotion.Evaluate(key, Mirrored(key), seconds, dt, false);
            _turnWeight = _pivot != null && (Gait != null || _controller.CurrentActionId == null) &&
                MovementTransition is (null or "run-start" or "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                ? _pivotWeight : 0f;
            MixLocomotion(key, dt);
        }

        // VRMA replacements sample on the control rig, outside the native AnimationMixerPlayable.
        // Apply the same interrupted-transition weights to both kinds of source.
        private readonly List<(VrmaSource clip, float time, float weight)> _vrmaInputs = new(4);
        private float _nativeWeight;

        private void MixLocomotion(string key, float dt)
        {
            _vrmaInputs.Clear();
            _nativeWeight = 0f;
            _nativeSampler.BeginMix();
            _locomotion.Sample();
            if (_turnWeight > 0f && !_pivotMirrored) AddBodyInput(_pivot, _pivotTime, _turnWeight);
            var mirroredPivot = _turnWeight > 0f && _pivotMirrored ? _pivot : null;
            var sampled = _nativeSampler.EvaluateMix(_target, mirroredPivot, _pivotTime, _turnWeight, dt, key);
            if (!sampled && _vrmaInputs.Count == 0)
                throw new InvalidDataException("Animator 未输出有效的角色动作 " + key);
            var total = sampled ? _nativeWeight + _turnWeight : 0f;
            foreach (var (clip, time, weight) in _vrmaInputs)
            {
                if (total > 0f)
                    for (var i = 0; i < _bones.Count; i++)
                    {
                        _fromRotations[i] = _bones[i].localRotation;
                        _fromPositions[i] = _bones[i].localPosition;
                    }
                clip.Sample(time, _target, AnimationTracks);
                if (total > 0f)
                {
                    var t = weight / (total + weight);
                    for (var i = 0; i < _bones.Count; i++)
                    {
                        var bone = _bones[i];
                        bone.SetLocalPositionAndRotation(Vector3.Lerp(_fromPositions[i], bone.localPosition, t),
                            Quaternion.Slerp(_fromRotations[i], bone.localRotation, t));
                    }
                }
                total += weight;
            }
        }

        private void AddLocomotionSample(string key, IPackageMotionSource source, float time, float weight)
        {
            weight *= 1f - _turnWeight;
            if (weight <= 0f) return;
            if (source is VrmaSource vrma)
            {
                _vrmaInputs.Add((vrma, time, weight));
                return;
            }
            _nativeWeight += weight;
            NativePackageMotionSampler.SampleFace(source, AnimationTracks, time, weight);
            InclineWeight += AddGait(source, key, time, weight, 1f);
        }

        private bool MixIndependentMotion(IPackageMotionSource source, float time, float dt)
        {
            if (DanceActive) return false;
            float transitionWeight = 0f, sampleTime = 0f;
            if (_transition != null)
            {
                var mainClip = ReferenceEquals(source, _transition);
                if (mainClip) _transitionTime = time;
                else _transitionTime += dt;
                var duration = _transition.Duration;
                var loop = MovementTransition == "fall-loop";
                DispatchMovementMarkers(duration);
                // SprintBS owns the body lane. Never mix the same playable into itself.
                if (mainClip || _nativeSampler == null) return false;
                var remaining = loop ? duration : duration - _transitionTime;
                if (remaining <= 0f) PlayMovementTransition(null);
                else
                {
                    var air = loop || MovementTransition is "land-low" or "land-high" or "land-run" or "land-sprint" or "roll";
                    var fade = _timing == null && !air ? .1f : _transitionBlendOut;
                    fade = Mathf.Min(fade, duration * (air || _timing != null ? .5f : .25f));
                    var enter = loop ? _transitionBlendIn : Mathf.Min(_transitionBlendIn, duration * .5f);
                    if (!air && _timing == null) enter = fade;
                    var inWeight = enter <= 0f ? 1f : _transitionTime / enter;
                    var outWeight = loop || fade <= 0f ? 1f : remaining / fade;
                    transitionWeight = Mathf.SmoothStep(0f, 1f, Mathf.Min(inWeight, outWeight));
                    sampleTime = _holdFall ? duration : _transitionTime % duration;
                }
            }
            var change = _previousGait != null && BodyBlend < 1f;
            var pivot = _pivot != null && (Gait != null || _controller.CurrentActionId == null) &&
                MovementTransition is (null or "run-start" or "walk-stop-left" or "walk-stop-right" or "run-stop-left" or "run-stop-right")
                ? _pivotWeight : 0f;
            if (_nativeSampler == null || (pivot <= 0f && _transition == null && !change &&
                (Gait?.action is not ("walk" or "run") || Mathf.Abs(_incline) < .001f))) return false;

            _nativeSampler.BeginMix();
            // Keep the takeoff side even when the body lane has already changed to idle or a gait.
            if (_airFrom.Source is { } from && transitionWeight < 1f &&
                (MovementTransition == "fall-loop" || _transitionTime < _transition.Duration * .5f))
            {
                var elapsed = _airFrom.Time + _transitionTime;
                var t = _airFrom.Loop ? elapsed % from.Duration : Mathf.Min(elapsed, from.Duration);
                if (!_airFrom.Mirror) AddBodyInput(from, t, 1f - transitionWeight);
                AddBodyInput(_transition, sampleTime, transitionWeight);
                return _nativeSampler.EvaluateMix(_target, _airFrom.Mirror ? from : null, t, 1f - transitionWeight);
            }
            // A level-ground gait transition replaces the flat part of the tree.
            // Keep the terrain contribution even during a full-length RunBS.
            var gaitTransition = MovementTransition is "run-start" or "run-to-walk" or "sprint-to-run";
            var baseWeight = (gaitTransition ? 1f : 1f - transitionWeight) * (1f - pivot);
            var flatBlend = gaitTransition ? 1f - transitionWeight : 1f;
            var previousWeight = change ? baseWeight * (1f - BodyBlend) : 0f;
            var incline = AddGait(source, Gait?.action, time, baseWeight - previousWeight, flatBlend);
            if (change)
            {
                var previous = _clips[_previousGait].Main;
                var previousTime = GaitPhase * previous.Duration;
                incline += AddGait(previous, _profile.Gait(_previousGait).action,
                    previousTime, previousWeight, flatBlend);
            }
            if (gaitTransition) transitionWeight *= Mathf.Clamp01(1f - incline);
            var mirror = _mirrorTransition && !UsesAuthoredMirror && transitionWeight > 0f;
            if (pivot > 0f)
            {
                AddBodyInput(_pivot, _pivotTime, pivot);
                transitionWeight *= 1f - pivot;
            }
            if (!mirror) AddBodyInput(_transition, sampleTime, transitionWeight);
            if (!_nativeSampler.EvaluateMix(_target, mirror ? _transition : null, sampleTime, transitionWeight))
                return false;
            InclineWeight = incline;
            return true;
        }
        private readonly Dictionary<string, Clips> _clips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, AvatarPackagePlayback> _dances = new(StringComparer.Ordinal);
        private readonly List<AvatarActionInfo> _actions = new();
        private readonly List<string> _variations = new();
        private string _entrance;
        private bool _speaking;
        private readonly List<Transform> _bones = new();
        private readonly List<HumanBodyBones> _boneIds = new();
        private readonly List<Quaternion> _fromRotations = new();
        private readonly List<Vector3> _fromPositions = new();
        private readonly PackageActionController _controller = new();
        private readonly LayerBlend[] _layers = new LayerBlend[3];
        private IPackageMotionSource _idle;
        private AdaptiveIdlePlayback _generatedIdle;
        private double _idleTime;
        private float _idlePeriod, _accessoryPeriod, _untilVariation;

        internal void MatchStandbyPeriod(AvatarSourceTracks.Part standby)
        {
            _accessoryPeriod = standby.StandbyPeriod();
            if (_idle != null && _accessoryPeriod < standby.seconds &&
                (Mathf.Abs(_idle.Duration - standby.times[^1]) < .0001f ||
                 Mathf.Abs(_idle.Duration - standby.seconds) < .0001f))
                _idlePeriod = _accessoryPeriod;
        }
        private bool _disposed;
        private string _danceId;
        private float _danceTime, _danceBlendTime, _danceWeight, _danceEndWeight;
        private bool _danceEnding;
        private long _danceRevision;
        private Quaternion[] _danceBaseRotations;
        private Vector3[] _danceBasePositions;
        private AvatarBodyProfile _profile;
        internal bool FreeArms => !DanceActive && (_controller.ActiveCount == 0 || (Gait != null && _controller.ActiveCount == 1));
        internal string BodyActionKey { get; private set; }
        internal float BodyActionSeconds => GroundActive ? Ground.Seconds : _controller.Time;
        internal AvatarBodyProfile BodyProfile => _profile;
        internal AvatarPackageBody Body => _profile?.Body;
        internal AvatarPackageGrounding Grounding => _profile?.Grounding;
        internal bool MovingOnGround => Gait != null ||
            Ground?.Key is "walk" or "run" or "sprint" or "run-start" or "sprint-to-run" or "run-to-walk";
        internal bool CanMove => _profile?.CanMove == true;
        internal AvatarPackageWalk Gait => DanceActive ? null : _profile?.Gait(_controller.CurrentActionId);
        internal AvatarPackageStance Stance => DanceActive ? null : _profile?.Stance(_controller.CurrentActionId);
        internal float GaitDuration => Gait == null ? 0f : _clips[_controller.CurrentActionId].Main.Duration;
        internal float GaitPhase => Gait == null ? 0f : BodyActionSeconds / GaitDuration;
        internal float BodyBlend => AnimatorMovement != null ? _locomotion.Progress :
            _layers[0].Seconds > 0f ? Mathf.Clamp01(_layers[0].Time / _layers[0].Seconds) : 1f;

        internal Transform ControlBone(HumanBodyBones bone) => _original
            ? (_authoredBones.TryGetValue(bone, out var t) ? t : null) : _target.GetBoneTransform(bone);
        internal Vector3 RestOffset(HumanBodyBones parent, HumanBodyBones child) =>
            _original ? _rest[child] - _rest[parent] : _target.Bones[child].InitialTargetGlobalPosition - _target.Bones[parent].InitialTargetGlobalPosition;

        public bool DanceActive => _danceId != null;
        public string DanceError { get; private set; }
        internal AvatarVrmAnimationTracks AnimationTracks { get; } = new();
        public IReadOnlyList<AvatarActionInfo> AvailableActions => _actions;
        public bool HasAuthoredBodyPose => !_disposed;
        public float ProceduralBodyWeight => HasAuthoredBodyPose ? 0f : 1f;
        public float ProceduralArmWeight => HasAuthoredBodyPose ? 0f : 1f;
        private string _automaticAction;
        private bool Automatic => _automaticAction != null && _automaticAction == _controller.CurrentActionId;

        private void RequestAutomatic(string id)
        {
            _automaticAction = id;
            _controller.Request(id);
        }
        public string CurrentActionId => _danceId ?? (Automatic ? null : _controller.CurrentActionId);

        internal void BeginEntrance()
        {
            if (_stage && !_disposed && !_speaking && !DanceActive && _controller.ActiveCount == 0 && _entrance != null)
                RequestAutomatic(_entrance);
        }

        internal void InterruptAutomatic()
        {
            _untilVariation = UnityEngine.Random.Range(20f, 40f);
            if (Automatic) _controller.CancelAction(_controller.CurrentActionId);
        }

        internal void SetSpeaking(bool speaking)
        {
            _speaking = speaking;
            if (speaking) InterruptAutomatic();
        }
        public string CurrentInstanceId => _controller.CurrentInstanceId;
        public AvatarPresetAction? CurrentAction => null;
        public ulong ActionSequence => _controller.ActionSequence;
        public AvatarActionCapabilities Actions => AvatarActionCapabilities.None;
        public long PerformanceRevision => _controller.Revision + _danceRevision;
        public int ActivePerformanceCount => _controller.ActiveCount + (DanceActive ? 1 : 0);
        public int QueuedPerformanceCount => _controller.QueuedCount;
        public string PerformanceDiagnostics => _controller.Diagnostics + (_danceId == null ? "" : $"; dance[action={_danceId}; time={_danceTime.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)}; exiting={_danceEnding}]");
        public event Action Changed;
        private PackageMotionInstance(Vrm10RuntimeControlRig target, OriginalAvatarBinding original, OriginalMotionSettings timing)
        {
            _target = target;
            _original = original;
            _timing = timing;
            if (original)
            {
                _vrmaTarget = new OriginalVrmaTarget(original);
                foreach (var (t, id) in original.GetComponent<UniHumanoid.Humanoid>().BoneMap)
                {
                    if (!t) continue;
                    _authoredBones[id] = t;
                    _rest[id] = t.position;
                }
            }
            else if (target == null) throw new ArgumentNullException(nameof(target));
            for (var bone = 0; bone < (int)HumanBodyBones.LastBone; bone++)
            { var transform = ControlBone((HumanBodyBones)bone); if (transform != null) { _bones.Add(transform); _boneIds.Add((HumanBodyBones)bone); } }
            // Blend authored secondary bones with the same weight as the body.
            if (original)
                foreach (var path in original.paths)
                {
                    _bones.Add(original.skeleton.Find(path));
                    _boneIds.Add(HumanBodyBones.LastBone);
                }
            foreach (var bone in _bones) { _fromRotations.Add(bone.localRotation); _fromPositions.Add(bone.localPosition); }
            _danceBaseRotations = new Quaternion[_bones.Count]; _danceBasePositions = new Vector3[_bones.Count];
            for (var i = 0; i < _layers.Length; i++) _layers[i] = new LayerBlend { From = _fromRotations.ToArray(), Cache = _fromRotations.ToArray(), Positions = _fromPositions.ToArray(), FromPositions = _fromPositions.ToArray() };
            _controller.LayerChanged += OnLayerChanged;
            _untilVariation = UnityEngine.Random.Range(20f, 40f);
        }
        private void OnLayerChanged(PackageActionLayer layer)
        {
            var state = _layers[(int)layer]; var lane = _controller.Lane(layer);
            var previousKey = BodyActionKey;
            var interrupted = MovementTransition;
            var previousId = state.ActionId;
            var previousOneShot = previousId != null && state.Phase == PackageActionPhase.OneShot;
            var continuous = state.InstanceId == lane.CurrentInstanceId && (state.Phase == lane.Phase
                || (state.Phase == PackageActionPhase.Enter && lane.Phase == PackageActionPhase.Loop));
            if (layer == PackageActionLayer.Body && !continuous)
            {
                AccessoryChange++;
                BodyActionKey = lane.CurrentActionId == null ? null : _actions.FirstOrDefault(a => a.Id == lane.CurrentActionId).Key;
                if (BodyActionKey is "walk" or "run") Assign(BodyActionKey, false);
                _mirrorBody = false;
                // A jump may finish before contact. Preserve the airborne pose
                // until the motor reports landing or another action takes over.
                if (MovementTransition != "fall-loop" || lane.CurrentActionId != null)
                    PlayMovementTransition(null);
                _previousGait = !_stage && _profile?.Gait(state.ActionId) != null && Gait != null &&
                    state.Phase == PackageActionPhase.Loop && lane.Phase == PackageActionPhase.Loop
                    ? state.ActionId : null;
            }
            state.ActionId = lane.CurrentActionId; state.Phase = lane.Phase;
            state.InstanceId = lane.CurrentInstanceId;
            // Authored enter/loop clips already meet at the boundary. Preserve
            // their motion instead of starting another frozen-pose fade.
            if (continuous) { Changed?.Invoke(); return; }
            if (lane.CurrentActionId != null)
            {
                var additive = _clips[lane.CurrentActionId].Additive;
                if (additive != state.Additive)
                    for (var i = 0; i < _bones.Count; i++) state.Cache[i] = additive ? Quaternion.identity : _bones[i].localRotation;
                state.Additive = additive; state.Seconds = lane.BlendSeconds;
            }
            // Stage takes the last displayed pose, including an interrupted blend.
            // World keeps the authored transition graph and per-pair timing.
            if (_stage || (_package?.programActionIds != null &&
                ((previousId != null && !_package.programActionIds.Contains(previousId)) ||
                 (state.ActionId != null && !_package.programActionIds.Contains(state.ActionId)))))
            {
                state.Seconds = StageMotion.BlendSeconds;
                if (layer == PackageActionLayer.Body) { _timedBlend = false; _outgoing = null; }
            }
            else if (layer == PackageActionLayer.Body && _original)
            {
                var from = interrupted ?? previousKey;
                state.Seconds = MotionDefaults.Current.BlendSeconds(from, BodyActionKey);
                // Package-only performances (sitting, showcases) remain on the action lane.
                _timedBlend = !(_locomotion.Contains(from) && _locomotion.Contains(BodyActionKey)) &&
                    MotionDefaults.Current.TryBlend(from, BodyActionKey, out _) && state.Seconds > 0f;
                _outgoing = _timedBlend ? previousId == null ? _idle : _clips[previousId].Main : null;
                _outgoingOneShot = previousOneShot;
                _outgoingTime = _sampledBodyTime;
            }
            Array.Copy(state.Cache, state.From, state.Cache.Length); state.Time = 0f;
            Array.Copy(state.Positions, state.FromPositions, state.Positions.Length);
            _untilVariation = UnityEngine.Random.Range(20f, 40f); Changed?.Invoke();
        }
        public static Task<PackageMotionInstance> PrepareAsync(Vrm10Instance model, AvatarCharacterPackage package, byte[] modelBytes, CancellationToken token)
            => PrepareRigAsync(model.Runtime.ControlRig, package, token, model, modelBytes);

        private static async Task AddActionAsync(PackageMotionInstance instance, AvatarCharacterPackage package,
            AvatarPackageAction action, CancellationToken token, bool live = false)
        {
            var rig = instance._target;
            async Task<IPackageMotionSource> Read(string path)
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("动作片段缺少资源。");
                if (instance._files.TryGetValue(path, out var shared)) return shared;
                var native = await Task.Run(() => {
                    using var file = File.OpenRead(path);
                    if (file.Length < 8 || file.Length > 128 * 1024 * 1024) throw new InvalidDataException("动画文件大小无效。");
                    using var reader = new BinaryReader(file);
                    var header = reader.ReadBytes(8);
                    if (System.Text.Encoding.ASCII.GetString(header) == "UnityFS\0") return true;
                    if (BitConverter.ToUInt32(header, 0) == 0x46546c67) return false;
                    throw new InvalidDataException("动作需要 VRMA 或原生 .bundle；请先用 Unity 将 .anim 打包。");
                }, token);
                IPackageMotionSource source;
                if (native)
                {
                    // The sampler reconstructs the saved rest pose, independent of
                    // earlier additive-reference samples during package preparation.
                    token.ThrowIfCancellationRequested();
                    if (instance._disposed) throw new ObjectDisposedException(nameof(PackageMotionInstance));
                    instance._nativeSampler ??= new NativePackageMotionSampler(rig, instance._original);
                    var lease = await NativeMotionClipLease.LoadAsync(path, token);
                    try { source = instance._nativeSampler.Create(lease, path == action.playback.motion ? action.key : null); }
                    catch { lease.Dispose(); throw; }
                }
                else
                {
                    source = await VrmaSource.LoadAsync(path, token, instance._vrmaTarget);
                }
                if (instance._disposed) { source.Dispose(); throw new ObjectDisposedException(nameof(PackageMotionInstance)); }
                instance._files.Add(path, source); return source;
            }
            // Finish asynchronous reads before sampling the live rig.
            if (action == null || !AvatarActionIds.IsValid(action.id) || instance._clips.ContainsKey(action.id)
                || !Guid.TryParse(action.id, out _))
                throw new InvalidDataException("动作 ID 无效或重复。");
            var playback = action.playback ?? throw new InvalidDataException("动作缺少播放定义。");
            if (playback.kind != "oneShot" && playback.kind != "loop" && playback.kind != "performance") throw new InvalidDataException("动作播放类型无效。");
            var loop = playback.kind == "loop";
            var dance = playback.kind == "performance";
            var layer = playback.layer switch { null or "" or "body" => PackageActionLayer.Body, "upperBody" => PackageActionLayer.UpperBody, "head" => PackageActionLayer.Head, _ => throw new InvalidDataException("动作通道无效。") };
            var blending = string.IsNullOrEmpty(playback.blending) ? (layer == PackageActionLayer.Head ? "additive" : "override") : playback.blending;
            if ((blending != "override" && blending != "additive") || (layer == PackageActionLayer.Body && blending == "additive") || (!string.IsNullOrEmpty(playback.reference) && blending != "additive"))
                throw new InvalidDataException("动作混合定义无效。");
            if (!loop && (!string.IsNullOrEmpty(playback.enter) || !string.IsNullOrEmpty(playback.exit)))
                throw new InvalidDataException("一次性动作不能包含循环片段。");
            if (dance && (layer != PackageActionLayer.Body || blending != "override" || !string.IsNullOrEmpty(playback.reference)))
                throw new InvalidDataException("舞蹈使用全身覆盖播放。");
            if (!dance && (!string.IsNullOrEmpty(playback.audio) || !string.IsNullOrEmpty(playback.subtitles) || playback.HasCamera))
                throw new InvalidDataException("伴奏、字幕和镜头仅用于舞蹈。");
            var clips = new Clips { Main = await Read(playback.motion), Additive = blending == "additive" };
            if (dance)
            {
                if (playback.HasCamera && playback.camera.kind != "track" && playback.camera.kind != "presets") throw new InvalidDataException("镜头配置类型无效。");
                if (playback.camera?.kind == "presets" && (!string.IsNullOrEmpty(playback.camera.file) || (playback.camera.keys?.Length ?? 0) == 0)) throw new InvalidDataException("预设镜头配置无效。");
                if (playback.camera?.kind == "track")
                {
                    if ((playback.camera.keys?.Length ?? 0) > 0) throw new InvalidDataException("镜头轨道与预设镜头不能同时配置。");
                    var track = await Task.Run(() => AvatarDanceCameraTrack.Read(playback.camera.file, playback.camera), token);
                    track.ValidateDuration(clips.Main.Duration);
                }
                if ((playback.camera?.keys?.Length ?? 0) > 64) throw new InvalidDataException("舞蹈镜头提示过多。");
                var previous = -1f;
                foreach (var cue in playback.camera?.keys ?? Array.Empty<AvatarDanceCameraCue>())
                {
                    if (cue == null || !float.IsFinite(cue.at) || cue.at < 0 || cue.at <= previous || cue.at > clips.Main.Duration
                        || !AvatarCameraViews.IsSupported(cue.view))
                        throw new InvalidDataException("舞蹈镜头提示无效。");
                    previous = cue.at;
                }
                if (!string.IsNullOrEmpty(playback.audio))
                {
                    AudioClip audio = null;
                    try
                    {
                        audio = await AvatarAudioClipLoader.LoadAsync(playback.audio, token);
                        if (audio.length > 3600f) throw new InvalidDataException("舞蹈伴奏不能超过一小时。");
                        if (audio.length + .05f < clips.Main.Duration) throw new InvalidDataException("舞蹈伴奏短于动作。");
                    }
                    finally { AvatarAudioClipLoader.Release(audio); }
                }
                if (!string.IsNullOrEmpty(playback.subtitles))
                {
                    var subtitles = await Task.Run(() => AvatarDanceSubtitles.Read(playback.subtitles), token);
                    subtitles.ValidateDuration(clips.Main.Duration);
                }
            }
            if (loop && !string.IsNullOrEmpty(playback.enter)) clips.Enter = await Read(playback.enter);
            if (loop && !string.IsNullOrEmpty(playback.exit)) clips.Exit = await Read(playback.exit);
            var reference = !clips.Additive ? null : string.IsNullOrEmpty(playback.reference)
                ? clips.Enter ?? clips.Main : await Read(playback.reference);
            token.ThrowIfCancellationRequested();
            if (instance._disposed) throw new ObjectDisposedException(nameof(PackageMotionInstance));
            var pose = live ? instance._bones.Select(b => (b.localPosition, b.localRotation)).ToArray() : null;
            try
            {
                if (live)
                    foreach (var source in new[] { clips.Main, clips.Enter, clips.Exit, reference }.Where(s => s != null).Distinct())
                    {
                        source.Sample(0f, rig);
                        source.Sample(source.Duration * .5f, rig);
                    }
                if (reference != null)
                {
                    reference.Sample(0f, rig);
                    clips.Reference = instance._bones.Select(b => b.localRotation).ToArray();
                }
            }
            finally
            {
                if (pose != null)
                    for (var i = 0; i < pose.Length; i++)
                        instance._bones[i].SetLocalPositionAndRotation(pose[i].localPosition, pose[i].localRotation);
            }
            if (dance) instance._dances.Add(action.id, playback);
            instance._clips.Add(action.id, clips);
            if (!action.key.StartsWith("shared-" + action.id, StringComparison.Ordinal) && layer == PackageActionLayer.Body && !clips.Additive &&
                (playback.kind == "oneShot" || (loop && (action.key is "fall-loop" or "walk-rise" or "walk-descent" or "run-rise" or "run-descent" or
                    "walk-uphill" or "walk-downhill" or "run-uphill" or "run-downhill"))))
            {
                instance._movementClips.Add(action.key, clips.Main);
            }
            // A one-shot can begin its authored exit while its remaining
            // samples continue to play on the outgoing side of the mix.
            var scheduled = playback.kind == "oneShot" && instance._original
                ? clips.Main.Duration * MotionDefaults.Current.ExitFraction(action.key) : clips.Main.Duration;
            instance._controller.Add(new PackageActionDefinition(action.id, loop, scheduled,
                clips.Enter?.Duration ?? 0f, clips.Exit?.Duration ?? 0f, playback.blendSeconds, layer));
            instance._actions.Add(new AvatarActionInfo(action.id, action.name, loop ? 0f : scheduled,
                action.description, playback.kind, action.key, package.bindings?.FirstOrDefault(b => b.actionId == action.id)?.role, layer == PackageActionLayer.Head ? "head" : layer == PackageActionLayer.UpperBody ? "upperBody" : "body", package.idle?.@base == action.id));
        }

        private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);
        private readonly List<AvatarPackageAction> _retiring = new();
        private AvatarCharacterPackage _package;
        private bool _loadingAction;

        private void SetEnabled(string id, bool enabled)
        {
            if (enabled) _disabled.Remove(id);
            else
            {
                _disabled.Add(id);
                _controller.Retire(id);
            }
            if (_package.entrance == id) _entrance = enabled ? id : null;
            if (_package.idle?.variations?.Contains(id) == true)
            {
                _variations.Remove(id);
                if (enabled) _variations.Add(id);
            }
        }

        internal async Task UpdateActionAsync(AvatarCharacterPackage package, AvatarActionChange change, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_disposed || change == null || package != _package || package.id != change.packageId ||
                !Guid.TryParse(change.actionId, out _) || package.programActionIds?.Contains(change.actionId) == true)
                throw new InvalidDataException("动作与当前形象不匹配。");
            var id = change.actionId;
            var actions = package.actions;
            var grants = package.aiWhitelist.actions;
            var existing = actions.FirstOrDefault(a => a.id == id);
            var action = change.shared && change.enabled ? change.action : existing;
            if (action == null || action.id != id || !AvatarCapabilityDeclaration.ValidKey(action.key) ||
                (change.shared && !(action.key == "shared-" + id || action.key.StartsWith("shared-" + id + "-", StringComparison.Ordinal))))
                throw new InvalidDataException("动作标识无效。");
            if (change.enabled == grants.Contains(action.key)) throw new InvalidDataException("动作状态已经改变。");
            if (change.enabled && grants.Length >= 256) throw new InvalidDataException("已达动作数量上限。");
            if (change.shared && change.enabled)
            {
                if (existing != null || actions.Length >= 288 || actions.Any(a => a.key == action.key))
                    throw new InvalidDataException("共享动作重复或超过数量上限。");
                var retiring = _retiring.Find(a => a.id == id);
                if (retiring != null) _retiring.Remove(retiring);
                else
                {
                    _loadingAction = true;
                    try { await AddActionAsync(this, package, action, token, live: true); }
                    catch { if (!_disposed) ReleaseUnusedSources(actions.Concat(_retiring)); throw; }
                    finally { _loadingAction = false; }
                }
                package.actions = actions.Append(action).ToArray();
            }
            else if (change.shared)
            {
                package.actions = actions.Where(a => a.id != id).ToArray();
                _retiring.Add(action);
            }
            package.aiWhitelist.actions = change.enabled ? grants.Append(action.key).ToArray()
                : grants.Where(key => key != action.key).ToArray();
            SetEnabled(id, change.enabled);
            CollectRetiredActions();
            Changed?.Invoke();
        }

        // The host observes the loaded catalog to release files only after playback.
        private void CollectRetiredActions()
        {
            if (_loadingAction || _retiring.Count == 0) return;
            var removed = false;
            for (var i = _retiring.Count - 1; i >= 0; i--)
            {
                var id = _retiring[i].id;
                if (_danceId == id || _controller.InstanceFor(id) != null || _outgoing == _clips[id].Main) continue;
                _controller.Remove(id);
                _actions.RemoveAll(a => a.Id == id);
                _dances.Remove(id);
                _clips.Remove(id);
                _disabled.Remove(id);
                _retiring.RemoveAt(i);
                removed = true;
            }
            if (removed) ReleaseUnusedSources(_package.actions.Concat(_retiring));
        }

        private void ReleaseUnusedSources(IEnumerable<AvatarPackageAction> actions)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in actions)
            {
                var p = action.playback;
                used.Add(p.motion); used.Add(p.enter); used.Add(p.exit); used.Add(p.reference);
            }
            foreach (var path in _files.Keys.Where(path => !used.Contains(path)).ToArray())
            {
                _files[path].Dispose();
                _files.Remove(path);
            }
        }

        internal static async Task<PackageMotionInstance> PrepareRigAsync(Vrm10RuntimeControlRig rig,
            AvatarCharacterPackage package, CancellationToken token, Vrm10Instance model = null, byte[] modelBytes = null, OriginalAvatarBinding original = null)
        {
            if (package == null || package.formatVersion != 3 || string.IsNullOrWhiteSpace(package.id)) throw new InvalidDataException("角色包描述无效。");
            if (!original && !string.IsNullOrEmpty(package.originalMotionJson))
                throw new InvalidDataException("原生动作配置需要对应的原始骨架。");
            var timing = original ? OriginalMotionSettings.Parse(package.originalMotionJson)
                : string.IsNullOrEmpty(package.bodyType) ? null
                : OriginalMotionSettings.Parse(Resources.Load<TextAsset>("OriginalMotion")?.text);
            var instance = new PackageMotionInstance(rig, original, timing) { _package = package };
            try
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var action in package.actions ?? Array.Empty<AvatarPackageAction>())
                {
                    if (action == null || string.IsNullOrEmpty(action.key) || !keys.Add(action.key)) throw new InvalidDataException("动作标识无效或重复。");
                    await AddActionAsync(instance, package, action, token);
                }
                AvatarPackageAction IdleAction(string id, string kind)
                {
                    var action = package.actions?.FirstOrDefault(a => a.id == id);
                    if (action?.playback?.kind != kind || (action.playback.layer != null && action.playback.layer != "" && action.playback.layer != "body") || (action.playback.blending != null && action.playback.blending != "" && action.playback.blending != "override")) throw new InvalidDataException("待机动作引用或播放类型无效。");
                    return action;
                }
                if (!string.IsNullOrEmpty(package.idle?.@base))
                {
                    var idle = IdleAction(package.idle.@base, "loop");
                    if (!string.IsNullOrEmpty(idle.playback.enter) || !string.IsNullOrEmpty(idle.playback.exit)) throw new InvalidDataException("基础待机只包含循环主体。");
                    instance._idle = instance._clips[idle.id].Main;
                    instance._idlePeriod = instance._idle.Duration;
                }
                foreach (var id in package.idle?.variations ?? Array.Empty<string>())
                {
                    var variation = IdleAction(id, "oneShot");
                    if (instance._variations.Contains(variation.id)) throw new InvalidDataException("待机变化重复。");
                    instance._variations.Add(variation.id);
                }
                if (!string.IsNullOrEmpty(package.entrance))
                {
                    var entrance = IdleAction(package.entrance, "oneShot");
                    if (instance._variations.Contains(entrance.id)) throw new InvalidDataException("入场动作不能重复用作待机变化。");
                    instance._entrance = entrance.id;
                }
                if (package.programActionIds != null)
                {
                    var enabled = new HashSet<string>(package.aiWhitelist.actions);
                    var controls = new HashSet<string>(package.programActionIds);
                    foreach (var action in package.actions)
                        if (!controls.Contains(action.id) && !enabled.Contains(action.key)) instance.SetEnabled(action.id, false);
                }
                instance._profile = new AvatarBodyProfile(package);
                if (model != null)
                {
                    instance.AddLocalMovementClip("dash", "Dash");
                    instance.AddLocalMovementClip("roll", "Roll");
                }
                if (timing != null)
                {
                    instance._nativeSampler ??= new NativePackageMotionSampler(rig, original);
                    instance.PrepareLocomotion(package.bodyType);
                }
                var roles = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in package.bindings ?? Array.Empty<AvatarActionBinding>())
                    if (binding == null || string.IsNullOrWhiteSpace(binding.role) || !roles.Add(binding.role) || !instance._clips.ContainsKey(binding.actionId) || instance._dances.ContainsKey(binding.actionId)) throw new InvalidDataException("用途绑定无效。");
                foreach (var source in instance._files.Values)
                { token.ThrowIfCancellationRequested(); source.Sample(0f, instance._target); source.Sample(source.Duration * .5f, instance._target); }
                if (instance._idle != null) instance._idle.Sample(0f, instance._target);
                else
                {
                    if (original) throw new InvalidDataException("原始 Avatar 缺少基础待机。");
                    FixedIdlePose.Default.Apply(instance._target);
                    if (model != null)
                    {
                        var baked = await AdaptiveIdleBaker.PrepareAsync(model, modelBytes, token);
                        instance._generatedIdle = model.gameObject.AddComponent<AdaptiveIdlePlayback>();
                        instance._generatedIdle.Configure(baked); instance._generatedIdle.Tick(0f, true);
                    }
                }
                foreach (var state in instance._layers)
                    for (var i = 0; i < instance._bones.Count; i++) { state.From[i] = state.Cache[i] = instance._bones[i].localRotation; state.Positions[i] = state.FromPositions[i] = instance._bones[i].localPosition; }
                return instance;
            }
            catch { instance.Dispose(); throw; }
        }
        public AvatarActionRequestResult RequestAction(AvatarPresetAction action) => RequestAction(AvatarActionIds.FromPreset(action));
        public AvatarActionRequestResult RequestAction(string actionId)
        {
            if (_disposed || _disabled.Contains(actionId) || !_actions.Any(action => action.Id == actionId))
                return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "当前角色包没有该动作。");
            if (DanceActive) return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "舞蹈正在播放。");
            if (_dances.ContainsKey(actionId)) return new AvatarActionRequestResult(AvatarActionRequestOutcome.Unavailable, "舞蹈需要独立播放入口。");
            if (_controller.CurrentActionId != actionId) InterruptAutomatic();
            _automaticAction = null;
            // Match foot contacts across clips of different lengths. Authored
            // entry and exit phases still run on their own clocks.
            var carryPhase = !_stage && Gait != null && _profile.Gait(actionId) != null &&
                _controller.Phase == PackageActionPhase.Loop && actionId != _controller.CurrentActionId;
            var phase = carryPhase ? GaitPhase : 0f;
            _controller.Request(actionId, waitForExit: !_stage);
            if (carryPhase && _controller.CurrentActionId == actionId)
                _controller.Lane(PackageActionLayer.Body).MatchLoopPhase(phase);
            return new AvatarActionRequestResult(AvatarActionRequestOutcome.Started);
        }
        public bool FinishAction(string actionId, bool completeCycle = false) => !_disposed && _controller.Finish(actionId, completeCycle);
        public string GetActionInstanceId(string actionId) => _controller.InstanceFor(actionId);
        public bool CancelAction(string actionId) => !_disposed && _controller.CancelAction(actionId);
        public PerformanceInstanceState? GetActionState(string instanceId) => _controller.GetState(instanceId);
        public void CancelAction() { EndDance(true); _controller.Cancel(); }
        public void CancelAllBehaviors() => CancelAction();
        public BehaviorRequestResult RequestBehavior(BehaviorIntent intent, PerformanceRequestPolicy policy)
        {
            var result = RequestAction(intent.BehaviorId);
            return new BehaviorRequestResult(result.Outcome == AvatarActionRequestOutcome.Started ? BehaviorRequestOutcome.Started : BehaviorRequestOutcome.Unavailable,
                GetActionInstanceId(intent.BehaviorId), result.Error);
        }
        public PerformanceTransitionOutcome ApplyPerformanceCommand(string instanceId, PerformanceCommand command)
        {
            if (GetActionState(instanceId)?.IsTerminal() == true) return PerformanceTransitionOutcome.AlreadyTerminal;
            var actionId = _controller.ActionFor(instanceId);
            if (actionId == null) return PerformanceTransitionOutcome.Rejected;
            if (command.Kind == PerformanceCommandKind.CancelImmediate) return CancelAction(actionId) ? PerformanceTransitionOutcome.Applied : PerformanceTransitionOutcome.Rejected;
            if (command.Kind == PerformanceCommandKind.ExitAtSafePoint) return FinishAction(actionId) ? PerformanceTransitionOutcome.Applied : PerformanceTransitionOutcome.Unsupported;
            return PerformanceTransitionOutcome.Unsupported;
        }
        public void Tick(float deltaTime)
        {
            if (_disposed) return;
            AnimationTracks.Clear();
            AccessorySamples.Clear();
            deltaTime = Mathf.Max(0f, deltaTime); _idleTime += deltaTime;
            // The ground clock already advanced with the capsule.
            float? bodyDelta = GroundActive ? 0f : null;
            if (!DanceActive) _controller.Tick(deltaTime, bodyDelta);
            CollectRetiredActions();
            if (_stage && !_speaking && !DanceActive && !GroundActive && MovementTransition == null && _controller.ActiveCount == 0 && _variations.Count > 0 && (_untilVariation -= deltaTime) <= 0f)
                RequestAutomatic(_variations[UnityEngine.Random.Range(0, _variations.Count)]);
            var target = !MovingOnGround ? 0f : Mathf.Atan(GroundGrade) * Mathf.Rad2Deg / 60f;
            _incline = Mathf.MoveTowards(_incline, Mathf.Clamp(target, -1f, 1f), deltaTime * 4f);
            InclineWeight = 0f;
            var mixedGaits = false;
            if (!_stage && _locomotion != null && !DanceActive &&
                (GroundActive || _locomotion.Contains(MovementTransition ?? BodyActionKey)) &&
                !(_timedBlend && _outgoing != null && BodyActionKey == null))
            {
                if (GroundActive) SampleGround(deltaTime);
                else SampleLocomotion(deltaTime);
                mixedGaits = true;
            }
            else if (_controller.CurrentActionId != null)
            {
                var clips = _clips[_controller.CurrentActionId];
                var source = _controller.Phase == PackageActionPhase.Enter ? clips.Enter : _controller.Phase == PackageActionPhase.Exit ? clips.Exit : clips.Main;
                if (_original) source = Selected(BodyActionKey, source);
                // Fade out the entry offset by the authored handoff. Phase must
                // never change the duration or distance of a physical burst.
                var sample = _controller.Time;
                _sampledBodyTime = sample;
                _locomotion?.Reset();
                if (MixTimed(source, sample)) mixedGaits = true;
                else if (!MixIndependentMotion(source, sample, deltaTime))
                {
                    AccessorySamples.Clear();
                    if (!_mirrorBody) AddAccessory(source, sample, 1f);
                    if (!_mirrorBody || _nativeSampler == null || !_nativeSampler.SampleMirrored(source, sample, _target))
                        source.Sample(sample, _target, AnimationTracks);
                }
                // A live gait crossfade already includes its outgoing pose.
                else mixedGaits = _previousGait != null;
            }
            else if (_idle != null)
            {
                _locomotion?.Reset();
                var time = (float)(_idleTime % _idlePeriod);
                _sampledBodyTime = time;
                if (MixTimed(_idle, time)) mixedGaits = true;
                else if (!MixIndependentMotion(_idle, time, deltaTime))
                {
                    AccessorySamples.Clear();
                    AddAccessory(_idle, time, 1f);
                    _idle.Sample(time, _target, AnimationTracks);
                }
            }
            else FixedIdlePose.Default.Apply(_target);
            _generatedIdle?.Tick(deltaTime, !DanceActive && _controller.ActiveCount == 0);
            var body = _layers[0]; body.Time = Mathf.Min(body.Seconds, body.Time + deltaTime);
            var weight = !mixedGaits && _airFrom.Source == null && body.Seconds > 0f ? body.Time / body.Seconds : 1f;
            AccessoryBlend = weight;
            for (var i = 0; i < _bones.Count; i++)
            { var bone = _bones[i]; bone.localRotation = body.Cache[i] = Quaternion.Slerp(body.From[i], bone.localRotation, weight); bone.localPosition = Vector3.Lerp(body.FromPositions[i], bone.localPosition, weight); body.Positions[i] = bone.localPosition; }
            ApplyLayer(PackageActionLayer.UpperBody, deltaTime);
            ApplyLayer(PackageActionLayer.Head, deltaTime);
            ApplyDance(deltaTime);
        }
        public AvatarPackagePlayback GetDancePlayback(string actionId) => !_disposed && !_disabled.Contains(actionId) && _dances.TryGetValue(actionId, out var playback) ? playback : null;
        public void BeginDance(string actionId)
        {
            if (_disposed || DanceActive || _disabled.Contains(actionId) || !_dances.ContainsKey(actionId)) throw new InvalidOperationException("舞蹈不可用或已有舞蹈在播放。");
            InterruptAutomatic();
            _danceId = actionId; _danceTime = _danceBlendTime = _danceWeight = 0f; _danceEnding = false; DanceError = null;
            _danceRevision++; Changed?.Invoke();
        }
        public void SampleDance(string actionId, float seconds)
        {
            if (_danceId != actionId || _danceEnding || !float.IsFinite(seconds) || seconds < 0f) throw new InvalidOperationException("舞蹈播放游标无效。");
            _danceTime = Mathf.Min(seconds, _clips[actionId].Main.Duration);
        }
        public void EndDance(bool immediate = false)
        {
            if (_danceId == null) return;
            if (immediate) { _danceId = null; _danceEnding = false; _danceWeight = 0; AnimationTracks.Clear(); _danceRevision++; Changed?.Invoke(); }
            else if (!_danceEnding) { _danceEnding = true; _danceEndWeight = _danceWeight; _danceBlendTime = 0f; }
        }
        private void ApplyDance(float deltaTime)
        {
            if (_danceId == null || DanceError != null) return;
            var blend = StageMotion.BlendSeconds;
            _danceBlendTime += deltaTime;
            var t = blend > 0 ? Mathf.Clamp01(_danceBlendTime / blend) : 1f;
            _danceWeight = _danceEnding ? _danceEndWeight * (1f - t) : t;
            if (_danceEnding && t >= 1f) { EndDance(true); return; }
            for (var i = 0; i < _bones.Count; i++) { _danceBaseRotations[i] = _bones[i].localRotation; _danceBasePositions[i] = _bones[i].localPosition; }
            // A dance owns facial/gaze input too; its missing tracks mean neutral, never an idle overlay.
            AnimationTracks.Clear();
            try { _clips[_danceId].Main.Sample(_danceTime, _target, AnimationTracks); }
            catch (Exception error)
            {
                for (var i = 0; i < _bones.Count; i++) { _bones[i].localRotation = _danceBaseRotations[i]; _bones[i].localPosition = _danceBasePositions[i]; }
                DanceError = "舞蹈动作采样失败：" + error.Message;
                return;
            }
            for (var i = 0; i < _bones.Count; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_danceBaseRotations[i], _bones[i].localRotation, _danceWeight);
                _bones[i].localPosition = Vector3.Lerp(_danceBasePositions[i], _bones[i].localPosition, _danceWeight);
            }
        }
        internal static bool ContainsBone(PackageActionLayer layer, HumanBodyBones bone)
        {
            if (layer == PackageActionLayer.Body) return true;
            if (bone == HumanBodyBones.LastBone) return false;
            if (layer == PackageActionLayer.Head) return bone == HumanBodyBones.Neck || bone == HumanBodyBones.Head;
            return bone != HumanBodyBones.Hips && bone != HumanBodyBones.LeftUpperLeg && bone != HumanBodyBones.RightUpperLeg
                && bone != HumanBodyBones.LeftLowerLeg && bone != HumanBodyBones.RightLowerLeg && bone != HumanBodyBones.LeftFoot && bone != HumanBodyBones.RightFoot
                && bone != HumanBodyBones.LeftToes && bone != HumanBodyBones.RightToes && bone != HumanBodyBones.LeftEye && bone != HumanBodyBones.RightEye && bone != HumanBodyBones.Jaw;
        }
        private void ApplyLayer(PackageActionLayer layer, float deltaTime)
        {
            var lane = _controller.Lane(layer); var state = _layers[(int)layer];
            state.Time = Mathf.Min(state.Seconds, state.Time + deltaTime);
            var weight = state.Seconds > 0f ? state.Time / state.Seconds : 1f;
            for (var i = 0; i < _bones.Count; i++) { _fromRotations[i] = _bones[i].localRotation; _fromPositions[i] = _bones[i].localPosition; }
            Clips clips = null;
            if (lane.CurrentActionId != null)
            {
                clips = _clips[lane.CurrentActionId];
                var source = lane.Phase == PackageActionPhase.Enter ? clips.Enter : lane.Phase == PackageActionPhase.Exit ? clips.Exit : clips.Main;
                source.Sample(lane.Time, _target, AnimationTracks);
            }
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i]; var basis = _fromRotations[i];
                if (!ContainsBone(layer, _boneIds[i])) bone.localRotation = basis;
                else
                {
                    var contribution = clips == null ? (state.Additive ? Quaternion.identity : basis)
                        : state.Additive ? Quaternion.Inverse(clips.Reference[i]) * bone.localRotation : bone.localRotation;
                    state.Cache[i] = Quaternion.Slerp(state.From[i], contribution, weight);
                    bone.localRotation = state.Additive ? basis * state.Cache[i] : state.Cache[i];
                }
                bone.localPosition = _fromPositions[i];
            }
        }
        public void Dispose()
        {
            if (_disposed) return; EndDance(true); _disposed = true; _controller.Cancel(); _controller.LayerChanged -= OnLayerChanged;
            foreach (var source in _files.Values) source.Dispose(); _files.Clear(); _clips.Clear(); _variations.Clear();
            Ground?.Dispose();
            _locomotion?.Dispose();
            _nativeSampler?.Dispose();
            if (_generatedIdle != null) UnityEngine.Object.Destroy(_generatedIdle);
        }
    }
}
