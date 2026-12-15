using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniGLTF.SpringBoneJobs.Blittables;
using UniVRM10;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed class UniVrmAvatarDriver : IAvatarDriver, IAvatarGazeGeometryProvider
    {
        private readonly Vrm10Instance _instance;
        private readonly Vrm10Runtime _runtime;
        private readonly Vrm10RuntimeControlRig _rig;
        private readonly HashSet<ExpressionKey> _supportedExpressions;
        private readonly Dictionary<string, ExpressionKey> _declared;
        private readonly Dictionary<string, ExpressionKey> _customExpressions;
        private readonly Dictionary<AvatarAffectPreset, CustomExpressionBinding[]> _affectFallbacks;
        private readonly Dictionary<ExpressionKey, float> _customAffectWeights = new Dictionary<ExpressionKey, float>(ExpressionKey.Comparer);
        private readonly Dictionary<HumanBodyBones, BoneBaseline> _bones = new Dictionary<HumanBodyBones, BoneBaseline>();
        private readonly HashSet<ExpressionKey> _animatedExpressions = new(ExpressionKey.Comparer);
        private PackageMotionInstance _motion;

        internal void AttachMotion(PackageMotionInstance motion) => _motion = motion;

        public UniVrmAvatarDriver(Vrm10Instance instance, Vrm10RuntimeControlRig prefabRig = null,
            AvatarCapabilityDeclaration declaration = null)
        {
            _instance = instance != null ? instance : throw new ArgumentNullException(nameof(instance));
            _runtime = instance.Runtime ?? throw new InvalidOperationException("The VRM runtime was not initialized.");
            _rig = _runtime.ControlRig ?? prefabRig
                ?? throw new InvalidOperationException("The VRM was loaded without a normalized control rig.");

            _supportedExpressions = ReadExpressions(instance, out _customExpressions);
            if (declaration != null) _declared = ResolveExpressions(declaration, _supportedExpressions);
            else _affectFallbacks = BuildAffectFallbacks(_customExpressions);
            var affectCapabilities = string.Join(",", Enum.GetValues(typeof(AvatarAffectPreset))
                .Cast<AvatarAffectPreset>()
                .Select(preset => $"{preset}:{(SupportsAffect(preset) ? "yes" : "no")}"));
            Debug.Log($"KATARUNE_AVATAR_EXPRESSION_CAPABILITIES effective={_supportedExpressions.Count} custom={_customExpressions.Count} affects={affectCapabilities}");
            CaptureBone(HumanBodyBones.Hips);
            CaptureBone(HumanBodyBones.Spine);
            CaptureBone(HumanBodyBones.Chest);
            CaptureBone(HumanBodyBones.UpperChest);
            CaptureBone(HumanBodyBones.Neck);
            CaptureBone(HumanBodyBones.Head);
            CaptureBone(HumanBodyBones.LeftUpperArm);
            CaptureBone(HumanBodyBones.RightUpperArm);
            CaptureBone(HumanBodyBones.LeftLowerArm);
            CaptureBone(HumanBodyBones.RightLowerArm);
            _instance.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.YawPitchValue;
        }

        public bool SupportsAffect(AvatarAffectPreset preset)
        {
            if (preset == AvatarAffectPreset.Neutral) return true;
            if (_declared != null) return false;
            return _supportedExpressions.Contains(GetAffectKey(preset))
                || (_affectFallbacks.TryGetValue(preset, out var bindings) && bindings.Length > 0);
        }

        public bool TryGetGazeGeometry(out AvatarGazeGeometry geometry)
        {
            var origin = _runtime.LookAt.LookAtOriginTransform;
            if (origin == null || _instance == null)
            {
                geometry = default;
                return false;
            }

            geometry = new AvatarGazeGeometry(origin.position, _instance.transform.rotation);
            return true;
        }

        public void Apply(AvatarPoseFrame frame)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            // Clear only keys previously owned by a clip, before current dialogue/affect baselines are applied.
            foreach (var key in _animatedExpressions) SetWeight(key, 0f);
            _animatedExpressions.Clear();
            _runtime.SpringBone.SetModelLevel(
                _instance.transform,
                new BlittableModelLevel(
                    stopSpringBoneWriteback: _instance.GetComponent<AdaptiveIdlePlayback>()?.IsBakedActive ?? false,
                    supportsScalingAtRuntime: true));
            if (_motion?.DanceActive == true)
            {
                // The dance is the sole pose/face/gaze author. Keep spring physics, suppress all
                // procedural breathing, pointer gaze, blinking, emotion and speech/manual visemes.
                foreach (var key in _supportedExpressions) SetWeight(key, 0f);
                _runtime.LookAt.SetYawPitchManually(0f, 0f);
                ApplyAnimationTracks();
                return;
            }
            if (!frame.HasAuthoredBodyPose) RestoreBones();
            var authoredGazeCompensation = Vector2.zero;
            if (frame.HasAuthoredBodyPose && _bones.TryGetValue(HumanBodyBones.Head, out var head))
            {
                var forward = Quaternion.Inverse(_instance.transform.rotation) * head.Transform.forward;
                authoredGazeCompensation = new Vector2(
                    Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg,
                    -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg);
            }
            var bodyWeight = Mathf.Clamp01(frame.ProceduralBodyWeight);
            ApplyPosition(HumanBodyBones.Hips, frame.HipsPositionOffset, bodyWeight, frame.HasAuthoredBodyPose);
            ApplyRotation(HumanBodyBones.Spine, frame.SpineEuler, bodyWeight, frame.HasAuthoredBodyPose);
            ApplyRotation(HumanBodyBones.Chest, frame.ChestEuler, bodyWeight, frame.HasAuthoredBodyPose);
            ApplyRotation(HumanBodyBones.UpperChest, frame.UpperChestEuler, bodyWeight, frame.HasAuthoredBodyPose);
            // Gaze is an independent additive layer after authored motion. Body fallback
            // weight must not disable head following when a package supplies its own pose.
            var yaw = AvatarCoordinateSpace.ViewportYawToAvatarYaw(frame.HeadGaze.x);
            var neckGaze = new Vector3(-frame.HeadGaze.y * .3f, yaw * .35f, 0f);
            var headGaze = new Vector3(-frame.HeadGaze.y * .7f, yaw * .65f, 0f);
            ApplyRotation(HumanBodyBones.Neck, (frame.NeckEuler - neckGaze) * bodyWeight + neckGaze, 1f, frame.HasAuthoredBodyPose);
            ApplyRotation(HumanBodyBones.Head, (frame.HeadEuler - headGaze) * bodyWeight + headGaze, 1f, frame.HasAuthoredBodyPose);
            var armWeight = Mathf.Clamp01(frame.ProceduralArmWeight);
            if (armWeight > 0f)
            {
                ApplyRotation(HumanBodyBones.LeftUpperArm, frame.LeftUpperArmEuler, armWeight, false);
                ApplyRotation(HumanBodyBones.RightUpperArm, frame.RightUpperArmEuler, armWeight, false);
                ApplyRotation(HumanBodyBones.LeftLowerArm, frame.LeftLowerArmEuler, armWeight, false);
                ApplyRotation(HumanBodyBones.RightLowerArm, frame.RightLowerArmEuler, armWeight, false);
            }

            _runtime.LookAt.SetYawPitchManually(
                AvatarCoordinateSpace.ViewportYawToAvatarYaw(
                    frame.GazeYaw + authoredGazeCompensation.x + frame.ProceduralGazeCompensation.x * bodyWeight),
                frame.GazePitch + authoredGazeCompensation.y + frame.ProceduralGazeCompensation.y * bodyWeight);
            SetBlink(frame.Blink);
            if (_declared == null) ApplyAffects(frame);
            else foreach (var entry in _declared)
                SetWeight(entry.Value, entry.Key == frame.Expression ? 1f : 0f);
            SetWeight(ExpressionKey.Aa, frame.Aa);
            SetWeight(ExpressionKey.Ih, frame.Ih);
            SetWeight(ExpressionKey.Ou, frame.Ou);
            SetWeight(ExpressionKey.Ee, frame.Ee);
            SetWeight(ExpressionKey.Oh, frame.Oh);
            ApplyAnimationTracks();
        }

        private void ApplyAnimationTracks()
        {
            var tracks = _motion?.AnimationTracks;
            if (tracks == null) return;
            foreach (var pair in tracks.Expressions)
            {
                SetWeight(pair.Key, pair.Value); // A valid custom expression absent on this model is safely ignored.
                _animatedExpressions.Add(pair.Key);
            }
            if (tracks.LookAt is Vector2 gaze) _runtime.LookAt.SetYawPitchManually(gaze.x, gaze.y);
        }

        public void ResetPose()
        {
            foreach (var key in _animatedExpressions) SetWeight(key, 0f);
            _animatedExpressions.Clear();
            RestoreBones();
            _runtime.SpringBone.SetModelLevel(
                _instance.transform,
                new BlittableModelLevel(supportsScalingAtRuntime: true));
            _runtime.LookAt.SetYawPitchManually(0f, 0f);
            SetWeight(ExpressionKey.Blink, 0f);
            SetWeight(ExpressionKey.Happy, 0f);
            SetWeight(ExpressionKey.Relaxed, 0f);
            SetWeight(ExpressionKey.Sad, 0f);
            SetWeight(ExpressionKey.Angry, 0f);
            SetWeight(ExpressionKey.Surprised, 0f);
            SetWeight(ExpressionKey.Aa, 0f);
            SetWeight(ExpressionKey.Ih, 0f);
            SetWeight(ExpressionKey.Ou, 0f);
            SetWeight(ExpressionKey.Ee, 0f);
            SetWeight(ExpressionKey.Oh, 0f);
            if (_declared != null) foreach (var key in _declared.Values) SetWeight(key, 0f);
            foreach (var key in _customAffectWeights.Keys.ToArray()) SetWeight(key, 0f);
            SetCustomWeight("eyeBlinkLeft", 0f);
            SetCustomWeight("eyeBlinkRight", 0f);
        }

        public void Dispose()
        {
            if (_instance != null) ResetPose();
        }

        private void CaptureBone(HumanBodyBones bone)
        {
            var transform = _rig.GetBoneTransform(bone);
            if (transform == null) return;
            _bones[bone] = new BoneBaseline(transform, transform.localPosition, transform.localRotation);
        }

        private void RestoreBones()
        {
            foreach (var baseline in _bones.Values)
            {
                if (baseline.Transform == null) continue;
                baseline.Transform.localPosition = baseline.LocalPosition;
                baseline.Transform.localRotation = baseline.LocalRotation;
            }
        }

        private void ApplyPosition(
            HumanBodyBones bone,
            Vector3 offset,
            float weight,
            bool useCurrentPose)
        {
            if (!_bones.TryGetValue(bone, out var baseline) || baseline.Transform == null) return;
            var position = useCurrentPose ? baseline.Transform.localPosition : baseline.LocalPosition;
            baseline.Transform.localPosition = position + offset * weight;
        }

        private void ApplyRotation(
            HumanBodyBones bone,
            Vector3 euler,
            float weight,
            bool useCurrentPose)
        {
            if (!_bones.TryGetValue(bone, out var baseline) || baseline.Transform == null) return;
            var rotation = useCurrentPose ? baseline.Transform.localRotation : baseline.LocalRotation;
            baseline.Transform.localRotation = rotation * Quaternion.Euler(euler * weight);
        }

        private void SetWeight(ExpressionKey key, float value)
        {
            if (!_supportedExpressions.Contains(key)) return;
            _runtime.Expression.SetWeight(key, Mathf.Clamp01(value));
        }

        private void SetBlink(float value)
        {
            if (_supportedExpressions.Contains(ExpressionKey.Blink))
            {
                SetWeight(ExpressionKey.Blink, value);
                return;
            }

            SetCustomWeight("eyeBlinkLeft", value);
            SetCustomWeight("eyeBlinkRight", value);
        }

        private void ApplyAffects(AvatarPoseFrame frame)
        {
            foreach (var key in _customAffectWeights.Keys.ToArray()) _customAffectWeights[key] = 0f;
            AccumulateAffect(AvatarAffectPreset.Happy, ExpressionKey.Happy, frame.Happy);
            AccumulateAffect(AvatarAffectPreset.Relaxed, ExpressionKey.Relaxed, frame.Relaxed);
            AccumulateAffect(AvatarAffectPreset.Sad, ExpressionKey.Sad, frame.Sad);
            AccumulateAffect(AvatarAffectPreset.Angry, ExpressionKey.Angry, frame.Angry);
            AccumulateAffect(AvatarAffectPreset.Surprised, ExpressionKey.Surprised, frame.Surprised);
            foreach (var (key, weight) in _customAffectWeights) SetWeight(key, weight);
        }

        private void AccumulateAffect(AvatarAffectPreset preset, ExpressionKey standardKey, float weight)
        {
            if (_supportedExpressions.Contains(standardKey))
            {
                SetWeight(standardKey, weight);
                return;
            }

            if (!_affectFallbacks.TryGetValue(preset, out var bindings)) return;
            foreach (var binding in bindings)
            {
                var weighted = Mathf.Clamp01(weight * binding.Multiplier);
                if (_customAffectWeights.TryGetValue(binding.Key, out var current))
                {
                    _customAffectWeights[binding.Key] = Mathf.Max(current, weighted);
                }
                else
                {
                    _customAffectWeights.Add(binding.Key, weighted);
                }
            }
        }

        internal static bool CanDeclare(ExpressionKey key) => !key.IsProcedual &&
            key.Preset != ExpressionPreset.neutral &&
            !string.Equals(key.Name, "eyeBlinkLeft", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(key.Name, "eyeBlinkRight", StringComparison.OrdinalIgnoreCase);

        internal static Dictionary<string, ExpressionKey> ResolveExpressions(AvatarCapabilityDeclaration declaration,
            HashSet<ExpressionKey> keys)
        {
            declaration.Validate();
            var available = keys.Where(CanDeclare).ToLookup(k => k.Name, StringComparer.Ordinal);
            var result = new Dictionary<string, ExpressionKey>(StringComparer.Ordinal);
            var used = new HashSet<ExpressionKey>(ExpressionKey.Comparer);
            foreach (var e in declaration.expressions)
            {
                var options = available[e.source];
                if (options.Count() != 1 || !used.Add(options.First()))
                    throw new InvalidDataException($"表情 {e.key} 的 VRM 绑定缺失或重复：{e.source}");
                result.Add(e.key, options.First());
            }
            return result;
        }

        // Also used by the Inspector. Reading the asset must not create a VRM runtime.
        internal static HashSet<ExpressionKey> ReadExpressions(Vrm10Instance instance, out Dictionary<string, ExpressionKey> custom)
        {
            var keys = new HashSet<ExpressionKey>(ExpressionKey.Comparer);
            foreach (var (_, clip) in instance.Vrm.Expression.Clips)
                if (HasBindings(clip)) keys.Add(instance.Vrm.Expression.CreateKey(clip));
            custom = keys.Where(key => key.Preset == ExpressionPreset.custom)
                .GroupBy(key => key.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            return keys;
        }

        internal static Dictionary<AvatarAffectPreset, CustomExpressionBinding[]> BuildAffectFallbacks(Dictionary<string, ExpressionKey> custom)
        {
            CustomExpressionBinding[] BuildBindings(params (string Name, float Multiplier)[] candidates)
            {
                var bindings = new List<CustomExpressionBinding>();
                foreach (var candidate in candidates)
                    if (custom.TryGetValue(candidate.Name, out var key))
                        bindings.Add(new CustomExpressionBinding(key, candidate.Multiplier));
                return bindings.ToArray();
            }

            return new Dictionary<AvatarAffectPreset, CustomExpressionBinding[]>
            {
                [AvatarAffectPreset.Happy] = BuildBindings(
                    ("mouthSmileLeft", 1f), ("mouthSmileRight", 1f),
                    ("cheekSquintLeft", 0.35f), ("cheekSquintRight", 0.35f)),
                [AvatarAffectPreset.Relaxed] = BuildBindings(
                    ("mouthSmileLeft", 0.25f), ("mouthSmileRight", 0.25f),
                    ("eyeSquintLeft", 0.25f), ("eyeSquintRight", 0.25f)),
                [AvatarAffectPreset.Sad] = BuildBindings(
                    ("mouthFrownLeft", 0.8f), ("mouthFrownRight", 0.8f),
                    ("browInnerUp", 0.45f)),
                [AvatarAffectPreset.Angry] = BuildBindings(
                    ("browDownLeft", 0.9f), ("browDownRight", 0.9f),
                    ("noseSneerLeft", 0.25f), ("noseSneerRight", 0.25f),
                    ("mouthPressLeft", 0.25f), ("mouthPressRight", 0.25f)),
                [AvatarAffectPreset.Surprised] = BuildBindings(
                    ("browInnerUp", 0.8f),
                    ("browOuterUpLeft", 0.65f), ("browOuterUpRight", 0.65f),
                    ("eyeWideLeft", 0.7f), ("eyeWideRight", 0.7f)),
            };
        }

        private void SetCustomWeight(string name, float value)
        {
            if (_customExpressions.TryGetValue(name, out var key)) SetWeight(key, value);
        }

        private static bool HasBindings(VRM10Expression expression)
        {
            return expression != null
                && ((expression.MorphTargetBindings?.Length ?? 0) > 0
                    || (expression.MaterialColorBindings?.Length ?? 0) > 0
                    || (expression.MaterialUVBindings?.Length ?? 0) > 0);
        }

        internal static ExpressionKey GetAffectKey(AvatarAffectPreset preset)
        {
            switch (preset)
            {
                case AvatarAffectPreset.Happy: return ExpressionKey.Happy;
                case AvatarAffectPreset.Relaxed: return ExpressionKey.Relaxed;
                case AvatarAffectPreset.Sad: return ExpressionKey.Sad;
                case AvatarAffectPreset.Angry: return ExpressionKey.Angry;
                case AvatarAffectPreset.Surprised: return ExpressionKey.Surprised;
                default: return ExpressionKey.Neutral;
            }
        }

        private readonly struct BoneBaseline
        {
            public BoneBaseline(Transform transform, Vector3 localPosition, Quaternion localRotation)
            {
                Transform = transform;
                LocalPosition = localPosition;
                LocalRotation = localRotation;
            }

            public Transform Transform { get; }
            public Vector3 LocalPosition { get; }
            public Quaternion LocalRotation { get; }
        }

        internal readonly struct CustomExpressionBinding
        {
            public CustomExpressionBinding(ExpressionKey key, float multiplier)
            {
                Key = key;
                Multiplier = multiplier;
            }

            public ExpressionKey Key { get; }
            public float Multiplier { get; }
        }
    }
}
