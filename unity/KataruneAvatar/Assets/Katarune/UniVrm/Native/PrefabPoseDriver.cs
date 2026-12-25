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

        public bool CameraPostProcessing { get; set; }
        internal Vrm10RuntimeControlRig Rig { get; private set; }
        private Binding[] _bindings;
        private AccessoryPose _accessories;
        internal int ActiveAccessoryBones => _accessories?.ActiveBones ?? 0;
        private PrefabProps _props;
        private PrefabFace _face;
        internal PackageMotionInstance Motion { private get; set; }
        private Transform _hips, _head;
        private OriginalGaze _gaze;
        private AvatarPoseFrame _frame;
        private bool _original;
        private Renderer[] _toon;
        private Quaternion _headBind, _look, _neck;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private bool _hasLastTransform;
        private Renderer[] _renderers;
        internal bool SupportsKaze => _renderers is { Length: > 0 };
        private MaterialPropertyBlock _properties;
        private float _outline;
        internal bool KazeBaseline { get; set; }
        private static readonly int Baseline = Shader.PropertyToID("_KazeBaseline");
        private static readonly int Face = Shader.PropertyToID("_FaceDirection");
        private static readonly int Outline = Shader.PropertyToID("_OutlineWidth");

        internal void Initialize(Humanoid human, bool outline, AvatarCapabilityDeclaration declaration = null)
        {
            _properties = new MaterialPropertyBlock();
            _props = GetComponent<PrefabProps>();
            _hips = human.Hips;
            _head = human.Head;
            _headBind = Quaternion.Inverse(_head.rotation);
            _original = GetComponent<OriginalAvatarBinding>();
            if (_original)
                _gaze = new OriginalGaze(transform, _head, human.GetBoneTransform(HumanBodyBones.Neck),
                    GetComponent<KataruneCharacter>());
            else
            {
                Rig = new Vrm10RuntimeControlRig(human, transform);
                _bindings = Rig.Bones.Values.Select(b => new Binding(b)).ToArray();
            }
            _toon = GetComponentsInChildren<Renderer>(true).Where(r =>
                r.sharedMaterials.Any(m => m && m.shader.name.StartsWith("miHoYo/", System.StringComparison.Ordinal))).ToArray();
            // _OutlineWidth has different units in MToon. Only the sample shader
            // accepts these overrides, and a renderer block affects every slot.
            _renderers = GetComponentsInChildren<Renderer>(true).Where(renderer =>
            {
                var slots = renderer.sharedMaterials;
                return slots.Length > 0 && slots.All(m => m && m.shader && m.shader.name == "URPGenshinToon");
            }).ToArray();
            if (TryGetComponent<PrefabAccessoryMotion>(out var accessories))
                _accessories = new AccessoryPose(human, accessories.standby);
            if (!GetComponent<Vrm10Instance>())
            {
                var config = GetComponent<KataruneCharacter>();
                if (!config && declaration?.expressions.Length > 0) config = gameObject.AddComponent<KataruneCharacter>();
                if (config) _face = new PrefabFace(config, declaration);
            }
            ResetPose();
            ApplySoftOutline(outline);
        }

        public void ApplySoftOutline(bool enabled) => _outline = enabled ? .35f : .24f;
        public bool SupportsAffect(AvatarAffectPreset preset) => _face?.SupportsAffect(preset) ?? false;
        public bool TryGetGazeGeometry(out AvatarGazeGeometry geometry)
        {
            geometry = new AvatarGazeGeometry(_gaze?.Origin ?? _head.position, transform.rotation);
            return true;
        }

        public void Apply(AvatarPoseFrame frame)
        {
            if (_original) _frame = frame;
            else
            {
                _look = Quaternion.Euler(frame.HeadEuler);
                _neck = Quaternion.Euler(frame.NeckEuler);
            }
            _face?.Apply(frame, Motion?.AnimationTracks, Motion?.DanceActive == true);
        }
        public void ResetPose()
        {
            _look = _neck = Quaternion.identity;
            _gaze?.Restore();
            _frame = null;
            _face?.Reset();
        }

        // AvatarMotionController samples in LateUpdate. Remove the previous
        // offset first, including on paused frames with no new bone samples.
        private void Update() => _gaze?.Restore();

        private void LateUpdate()
        {
            if (_original)
            {
                if (_frame != null) _gaze.Apply(_frame, Motion?.AnimationTracks, Motion?.DanceActive == true);
            }
            else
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
            }
            var delta = Time.deltaTime;
            _accessories?.Apply(Motion, delta);
            var position = transform.position;
            var rotation = transform.rotation;
            if (_hasLastTransform && (delta > .2f || (position - _lastPosition).sqrMagnitude > .64f ||
                Quaternion.Angle(rotation, _lastRotation) > 100f))
                PrefabClothBridge.ResetCloth(gameObject);
            _lastPosition = position;
            _lastRotation = rotation;
            _hasLastTransform = true;
            if (_props) _props.Sample(Motion?.BodyActionKey, Motion?.BodyActionSeconds ?? 0f);
            if (_toon.Length != 0)
            {
                var faceRotation = _head.rotation * _headBind;
                _properties.SetVector(Face, faceRotation * Vector3.forward);
                _properties.SetVector("_HeadRight", faceRotation * Vector3.right);
                // Native materials output linear light. Only the shared resolve may compress it.
                _properties.SetFloat("_KataruneStudyHDR", _original || CameraPostProcessing ? 1f : 0f);
                foreach (var renderer in _toon) renderer.SetPropertyBlock(_properties);
            }
            if (!SupportsKaze) return;
            _properties.SetVector(Face, _head.rotation * _headBind * Vector3.forward);
            _properties.SetFloat("_KataruneStudyHDR", CameraPostProcessing ? 1f : 0f);
            _properties.SetFloat(Baseline, KazeBaseline ? 1f : 0f);
            _properties.SetFloat(Outline, KazeBaseline ? 1.6f : _outline);
            foreach (var renderer in _renderers) renderer.SetPropertyBlock(_properties);
        }

        private void OnDisable()
        {
            if (_props) _props.Sample(null, 0f);
            _hasLastTransform = false;
            _accessories?.Reset();
            PrefabClothBridge.ResetCloth(gameObject);
            ResetPose();
        }
        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            ResetPose();
            _gaze = null;
            _face = null;
            _hasLastTransform = false;
            _accessories?.Reset();
            _accessories = null;
            PrefabClothBridge.ResetCloth(gameObject);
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
