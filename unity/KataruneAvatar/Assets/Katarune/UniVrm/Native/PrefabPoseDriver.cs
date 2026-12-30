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
        public bool OriginalStudioActive { get; set; }
        internal Vrm10RuntimeControlRig Rig { get; private set; }
        private Binding[] _bindings;
        private AccessoryPose _accessories;
        internal int ActiveAccessoryBones => _accessories?.ActiveBones ?? 0;
        private PrefabProps _props;
        private PrefabMaterialTracks _materialTracks;
        private PrefabEffects _effects;
        private float _displayTime;
        private PrefabFace _face;
        internal PackageMotionInstance Motion { private get; set; }
        private Transform _hips, _head;
        private OriginalGaze _gaze;
        private AvatarPoseFrame _frame;
        private OriginalAvatarBinding _original;
        private Renderer[] _toon;
        internal bool NeedsCharacterMaterialID { get; private set; }
        private Renderer[] _distortionSources = System.Array.Empty<Renderer>();
        internal bool NeedsDistortionVectors
        {
            get
            {
                foreach (var renderer in _distortionSources)
                    if (renderer && renderer.enabled && renderer.gameObject.activeInHierarchy) return true;
                return false;
            }
        }
        private Quaternion _headBind, _look, _neck;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private bool _hasLastTransform;
        private Renderer[] _renderers;
        internal bool SupportsKaze => _renderers is { Length: > 0 };
        private MaterialPropertyBlock _properties;
        private MaterialPropertyBlock _composeBlock;
        private float _outline;
        internal bool KazeBaseline { get; set; }
        private static readonly int Baseline = Shader.PropertyToID("_KazeBaseline");
        private static readonly int Face = Shader.PropertyToID("_FaceDirection");
        private static readonly int Outline = Shader.PropertyToID("_OutlineWidth");

        // The source D3D constant buffer stores the four columns consecutively.
        // Character color, contour and particle passes all read this global.
        internal static readonly Matrix4x4 DitherMatrix = new(
            new Vector4(1, 9, 3, 11), new Vector4(13, 5, 15, 7),
            new Vector4(4, 12, 2, 10), new Vector4(16, 8, 14, 6));

        internal void Initialize(Humanoid human, bool outline, AvatarCapabilityDeclaration declaration = null)
        {
            _properties = new MaterialPropertyBlock();
            _composeBlock = new MaterialPropertyBlock();
            _props = GetComponent<PrefabProps>();
            _materialTracks = GetComponent<PrefabMaterialTracks>();
            _effects = GetComponent<PrefabEffects>();
            _hips = human.Hips;
            _head = human.Head;
            _headBind = Quaternion.Inverse(_head.rotation);
            _original = GetComponent<OriginalAvatarBinding>();
            if (_original)
            {
                Shader.SetGlobalMatrix("_DITHERMATRIX", DitherMatrix);
                _gaze = new OriginalGaze(transform, _head, human.GetBoneTransform(HumanBodyBones.Neck),
                    GetComponent<KataruneCharacter>());
            }
            else
            {
                Rig = new Vrm10RuntimeControlRig(human, transform);
                _bindings = Rig.Bones.Values.Select(b => new Binding(b)).ToArray();
            }
            _toon = GetComponentsInChildren<Renderer>(true).Where(r =>
                r.sharedMaterials.Any(m => m && m.shader.name.StartsWith("miHoYo/", System.StringComparison.Ordinal))).ToArray();
            NeedsCharacterMaterialID = _toon.Any(r => r.sharedMaterials.Any(m =>
                m && m.GetTag("CharacterMaterialID", false) == "Required"));
            _distortionSources = _toon.Where(r => r.sharedMaterials.Any(m =>
                m && m.GetTag("DistortionVectors", false) == "Required")).ToArray();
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
            var actionKey = Motion?.BodyActionKey;
            var actionSeconds = Motion?.BodyActionSeconds ?? 0f;
            if (_original && _original.speedLayers != null)
                foreach (var layer in _original.speedLayers)
                    layer.Sample(actionKey, actionSeconds, Motion?.ActionSequence ?? 0UL, delta);
            if (_props) _props.Sample(actionKey, actionSeconds);
            if (_effects) _effects.Sample(actionKey, actionSeconds, Motion?.ActionSequence ?? 0UL, delta);
            if (_effects) _effects.SampleDisplay(actionKey, actionSeconds, _displayTime);
            if (_materialTracks) _materialTracks.BeginFrame(actionKey, actionSeconds, _displayTime);
            _displayTime += delta;
            if (_toon.Length != 0)
            {
                var faceRotation = _head.rotation * _headBind;
                // Original skinned face shaders use the Head root's Y axis and negated Z axis.
                var faceForward = _original ? _head.up : faceRotation * Vector3.forward;
                var headRight = _original ? -_head.forward : faceRotation * Vector3.right;
                // Native materials output linear light. Only the shared resolve may compress it.
                var studyHdr = _original || CameraPostProcessing ? 1f : 0f;
                var headPosition = _head.position;
                var headX = _original ? _head.right : faceRotation * Vector3.down;
                void WriteToonBase(MaterialPropertyBlock b)
                {
                    b.SetVector(Face, faceForward);
                    b.SetVector("_HeadRight", headRight);
                    b.SetVector("_CharacterHeadCenterWorldPosition", headPosition);
                    b.SetVector("_CharacterHeadCenterXDirWS", headX);
                    b.SetVector("_CharacterFaceWorldDirection", faceForward);
                    b.SetFloat("_KataruneStudyHDR", studyHdr);
                    b.SetFloat("_KataruneSceneUI", _original && OriginalStudioActive ? 1f : 0f);
                }
                _properties.Clear();
                WriteToonBase(_properties);
                if (_materialTracks)
                {
                    foreach (var renderer in _toon)
                    {
                        if (!_materialTracks.TryApplyComposed(renderer, WriteToonBase, _composeBlock))
                            renderer.SetPropertyBlock(_properties);
                    }
                }
                else
                {
                    foreach (var renderer in _toon) renderer.SetPropertyBlock(_properties);
                }
            }
            if (SupportsKaze)
            {
                var faceForward = _head.rotation * _headBind * Vector3.forward;
                var kazeHdr = CameraPostProcessing ? 1f : 0f;
                var kazeBase = KazeBaseline ? 1f : 0f;
                var kazeOutline = KazeBaseline ? 1.6f : _outline;
                _properties.Clear();
                _properties.SetVector(Face, faceForward);
                _properties.SetFloat("_KataruneStudyHDR", kazeHdr);
                _properties.SetFloat(Baseline, kazeBase);
                _properties.SetFloat(Outline, kazeOutline);
                if (_materialTracks)
                {
                    void WriteKazeBase(MaterialPropertyBlock b)
                    {
                        b.SetVector(Face, faceForward);
                        b.SetFloat("_KataruneStudyHDR", kazeHdr);
                        b.SetFloat(Baseline, kazeBase);
                        b.SetFloat(Outline, kazeOutline);
                    }
                    foreach (var renderer in _renderers)
                    {
                        if (!_materialTracks.TryApplyComposed(renderer, WriteKazeBase, _composeBlock))
                            renderer.SetPropertyBlock(_properties);
                    }
                }
                else
                {
                    foreach (var renderer in _renderers) renderer.SetPropertyBlock(_properties);
                }
            }
            if (_materialTracks) _materialTracks.FinishFrame();
        }

        private void OnDisable()
        {
            _displayTime = 0f;
            if (_props) _props.Sample(null, 0f);
            if (_effects) _effects.AbortAll();
            if (_materialTracks) _materialTracks.ResetAll();
            _hasLastTransform = false;
            _accessories?.Reset();
            PrefabClothBridge.ResetCloth(gameObject);
            ResetPose();
        }
        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            ResetPose();
            if (_effects) _effects.AbortAll();
            if (_materialTracks) _materialTracks.ResetAll();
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
