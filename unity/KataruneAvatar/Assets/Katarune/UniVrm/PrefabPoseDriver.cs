using System.Linq;
using UniHumanoid;
using UniVRM10;
using UnityEngine;

namespace Katarune.Avatar
{
    // Apply the evaluated pose after AvatarRoomMotor has finished the two leg constraints.
    [DefaultExecutionOrder(10900)]
    internal sealed class PrefabPoseDriver : MonoBehaviour, IAvatarDriver, IAvatarGazeGeometryProvider, IAvatarVisualInstance
    {
        private readonly struct Binding
        {
            private readonly Transform _source, _target;
            private readonly Quaternion _basis, _inverse;
            internal Binding(Vrm10ControlBone bone)
            {
                _source = bone.ControlBone;
                _target = bone.ControlTarget;
                _basis = _target.rotation;
                _inverse = _target.localRotation * Quaternion.Inverse(_basis);
            }
            internal void Apply() => _target.localRotation = _inverse * _source.localRotation * _basis;
        }

        internal Vrm10RuntimeControlRig Rig { get; private set; }
        private Binding[] _bindings;
        private PrefabSprings _springs;
        private PrefabFace _face;
        internal PackageMotionInstance Motion { private get; set; }
        private Transform _hips, _head;
        private Quaternion _headBind, _look, _neck;
        private Renderer[] _renderers;
        internal bool SupportsKaze => _renderers is { Length: > 0 };
        private MaterialPropertyBlock _properties;
        private float _outline;
        internal bool KazeBaseline { get; set; }
        private static readonly int Baseline = Shader.PropertyToID("_KazeBaseline");
        private static readonly int Face = Shader.PropertyToID("_FaceDirection");
        private static readonly int Outline = Shader.PropertyToID("_OutlineWidth");

        internal void Initialize(Humanoid human, bool outline)
        {
            _properties = new MaterialPropertyBlock();
            _hips = human.Hips;
            _head = human.Head;
            _headBind = Quaternion.Inverse(_head.rotation);
            Rig = new Vrm10RuntimeControlRig(human, transform);
            _bindings = Rig.Bones.Values.Select(b => new Binding(b)).ToArray();
            // _OutlineWidth has different units in MToon. Only the sample shader
            // accepts these overrides, and a renderer block affects every slot.
            _renderers = GetComponentsInChildren<Renderer>(true).Where(renderer =>
            {
                var slots = renderer.sharedMaterials;
                return slots.Length > 0 && slots.All(m => m && m.shader && m.shader.name == "URPGenshinToon");
            }).ToArray();
            if (TryGetComponent<PrefabSpringProfile>(out var profile))
                _springs = new PrefabSprings(profile);
            if (TryGetComponent<KataruneCharacter>(out var config) && !GetComponent<Vrm10Instance>() &&
                (config.bindings.Length > 0 || config.useCapabilities))
                _face = new PrefabFace(config);
            ResetPose();
            ApplySoftOutline(outline);
        }

        public void ApplySoftOutline(bool enabled) => _outline = enabled ? .35f : .24f;
        public bool SupportsAffect(AvatarAffectPreset preset) => _face?.SupportsAffect(preset) ?? false;
        public bool TryGetGazeGeometry(out AvatarGazeGeometry geometry)
        {
            geometry = new AvatarGazeGeometry(_head.position,transform.rotation);
            return true;
        }

        public void Apply(AvatarPoseFrame frame)
        {
            _look = Quaternion.Euler(frame.HeadEuler);
            _neck = Quaternion.Euler(frame.NeckEuler);
            _face?.Apply(frame, Motion?.AnimationTracks, Motion?.DanceActive == true);
        }
        public void ResetPose()
        {
            _look = _neck = Quaternion.identity;
            _face?.Reset();
        }

        private void LateUpdate()
        {
            if (Rig == null) return;
            _hips.position = Rig.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = Rig.GetBoneTransform(HumanBodyBones.Head);
            var neck = Rig.GetBoneTransform(HumanBodyBones.Neck);
            var initialHead = head.localRotation;
            var initialNeck = neck ? neck.localRotation : Quaternion.identity;
            head.localRotation *= _look;
            if (neck) neck.localRotation *= _neck;
            foreach (var binding in _bindings) binding.Apply();
            head.localRotation = initialHead;
            if (neck) neck.localRotation = initialNeck;
            _springs?.Step(Time.deltaTime, Motion?.Gait != null, Motion?.Body?.standingRootY ?? 0f);
            if (!SupportsKaze) return;
            _properties.SetVector(Face, _head.rotation * _headBind * Vector3.forward);
            _properties.SetFloat(Baseline, KazeBaseline ? 1f : 0f);
            _properties.SetFloat(Outline, KazeBaseline ? 1.6f : _outline);
            foreach (var renderer in _renderers) renderer.SetPropertyBlock(_properties);
        }

        private void OnDisable()
        {
            _springs?.Reset();
            _face?.Reset();
        }
        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            _face?.Reset();
            _face = null;
            _springs?.Dispose();
            _springs = null;
            Motion = null;
            // UniVRM 0.131.0 Dispose tries to destroy a Transform directly. The
            // owning prefab destroys its entire tree, including the control rig.
            // Only the transient Avatar lives outside that tree.
            if (Rig != null && Rig.ControlRigAnimator)
            {
                var avatar = Rig.ControlRigAnimator.avatar;
                Rig.ControlRigAnimator.avatar = null;
                if (avatar) Destroy(avatar);
            }
            Rig = null;
        }
    }
}
