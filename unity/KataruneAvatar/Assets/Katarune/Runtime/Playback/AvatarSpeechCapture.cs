using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Katarune.Avatar
{
    // Opt-in local acceptance capture. Records only this AudioSource and this Player's frames.
    public sealed class AvatarSpeechCapture : MonoBehaviour
    {
        private readonly ConcurrentQueue<(double time, int channels, float[] samples)> _audio = new();
        private string _directory;
        private StreamWriter _frames;
        private StreamWriter _blocks;
        private BinaryWriter _pcm;
        private IAvatarRuntimeFacade _runtime;
        private AvatarSpeechPlayer _player;
        private volatile bool _recording;
        private long _sampleOffset;
        private Transform _head;
        private Transform _leftEye, _rightEye, _skirt;
        private bool _poseOnly;
        private Animator _animator;
        private OriginalAvatarBinding _original;
        private AvatarMotionController _motions;
        private bool _fixedVideo;
        private double _frameInterval, _nextFrame;
        private bool _closeup;
        private bool _captureCamera;
        private AvatarControlConnection _connection;
        private AvatarSceneRig _rig;
        private AvatarDancePlayer _dance;
        private SkinnedMeshRenderer[] _morphMeshes = Array.Empty<SkinnedMeshRenderer>();
        [Serializable] private sealed class MorphWeight { public string mesh, name; public float weight; }
        [Serializable] private sealed class Frame {
            public string file, playbackId, subtitle; public double time, realtime; public float position, duration;
            public float aa, ih, ou, ee, oh;
            public float happy, relaxed, sad, angry, surprised;
            public string[] auxiliaryActions;
            public bool cameraHdr;
            public string actionId, worldMovementKey, modelPath; public Quaternion headRotation;
            public Quaternion hipsRotation, legRotation, armRotation;
            public float gazeYaw, gazePitch, blink, lightIntensity, ambient;
            public bool tracking;
            public string expression;
            public Vector3 headEuler, neckEuler, lightDirection;
            public Quaternion headWorld, neckRotation, leftEyeRotation, rightEyeRotation, skirtRotation;
            public Vector3 leftEyePosition, rightEyePosition, skirtPosition;
            public Vector3 leftUpperDir, leftLowerDir, rightUpperDir, rightLowerDir;
            public Quaternion leftForearmRotation, rightForearmRotation, rightHandRotation;
            public Vector3 hipsPosition;
            public string performance;
            public string[] visibleProps;
            public bool dancing, immersive;
            public float dancePosition, danceDuration;
            public string cameraView;
            public string subtitleKind;
            public Color subtitleColor;
            public Vector3 cameraPosition;
            public Quaternion cameraRotation;
            public float cameraFieldOfView;
            public bool cameraOrthographic;
            public float cameraOrthographicSize;
            public MorphWeight[] morphs;
        }
        [Serializable] private sealed class Block { public double time; public int channels, samples; public long offset; }

        public void Configure(string directory, IAvatarRuntimeFacade runtime, AvatarSpeechPlayer player)
        {
            _directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(_directory);
            _runtime = runtime; _player = player;
            _motions = FindFirstObjectByType<AvatarMotionController>();
            if (int.TryParse(Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_FPS"), out var fps) && fps >= 1 && fps <= 60) _frameInterval = 1d / fps;
            _closeup = Environment.GetEnvironmentVariable("KATARUNE_SPEECH_CLOSEUP") == "1";
            _poseOnly = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_POSE_ONLY") == "1";
            _captureCamera = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_CAMERA") == "1";
            _fixedVideo = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_1440P60") == "1";
            if (_fixedVideo) Time.captureFramerate = 60;
            _frames = new StreamWriter(Path.Combine(_directory, "frames.jsonl")) { AutoFlush = true };
            _blocks = new StreamWriter(Path.Combine(_directory, "audio.jsonl")) { AutoFlush = true };
            _pcm = new BinaryWriter(File.Create(Path.Combine(_directory, "audio.f32")));
            File.WriteAllText(Path.Combine(_directory, "sample-rate.txt"), AudioSettings.outputSampleRate.ToString());
            _recording = true;
            StartCoroutine(Capture());
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (_recording && _audio.Count < 256)
                _audio.Enqueue((AudioSettings.dspTime, channels, (float[])data.Clone()));
        }

        private void FlushAudio()
        {
            while (_audio.TryDequeue(out var block)) {
                _blocks.WriteLine(JsonUtility.ToJson(new Block { time = block.time, channels = block.channels,
                    samples = block.samples.Length, offset = _sampleOffset }));
                foreach (var sample in block.samples) _pcm.Write(sample);
                _sampleOffset += block.samples.Length;
            }
            _pcm.Flush();
        }

        private void LateUpdate()
        {
            if (!_closeup || _runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready) return;
            ResolveModel();
            var camera = Camera.main;
            if (_head == null || camera == null) return;
            var target = _head.position + Vector3.up * .02f;
            camera.transform.position = target + new Vector3(0, .015f, .75f);
            camera.transform.LookAt(target);
            camera.lensShift = Vector2.zero;
            camera.fieldOfView = 35;
        }

        private IEnumerator Capture()
        {
            var index = 0;
            while (_recording) {
                yield return new WaitForEndOfFrame();
                FlushAudio();
                if (_runtime.Snapshot.RuntimeState != AvatarRuntimeState.Ready) continue;
                var time = _fixedVideo ? index / 60d : AudioSettings.dspTime;
                if (!_fixedVideo && time < _nextFrame) continue;
                _nextFrame = time + _frameInterval;
                var pose = _runtime.CurrentPose;
                ResolveModel();
                var frame = new Frame { file = $"frame-{index++:D5}.jpg", time = time, realtime = Time.realtimeSinceStartupAsDouble,
                    playbackId = _player.PlaybackId, position = _player.PositionSeconds, duration = _player.DurationSeconds,
                    aa = pose.Aa, ih = pose.Ih, ou = pose.Ou, ee = pose.Ee, oh = pose.Oh,
                    happy = pose.Happy, relaxed = pose.Relaxed, sad = pose.Sad, angry = pose.Angry, surprised = pose.Surprised,
                    actionId = _runtime.Snapshot.Motion.CurrentActionId ?? "", modelPath = _runtime.Snapshot.Model?.Path ?? "",
                    headRotation = _head != null ? _head.localRotation : Quaternion.identity,
                    gazeYaw = pose.GazeYaw, gazePitch = pose.GazePitch, tracking = pose.TrackingActive,
                    blink = pose.Blink, expression = pose.Expression, headEuler = pose.HeadEuler, neckEuler = pose.NeckEuler,
                    lightIntensity = RenderSettings.sun ? RenderSettings.sun.intensity : 0f,
                    lightDirection = RenderSettings.sun ? -RenderSettings.sun.transform.forward : Vector3.zero,
                    ambient = RenderSettings.ambientLight.grayscale,
                    headWorld = _head ? _head.rotation : Quaternion.identity, neckRotation = BoneRotation(HumanBodyBones.Neck),
                    leftEyePosition = _head && _leftEye ? _head.InverseTransformPoint(_leftEye.position) : Vector3.zero,
                    rightEyePosition = _head && _rightEye ? _head.InverseTransformPoint(_rightEye.position) : Vector3.zero,
                    leftEyeRotation = _head && _leftEye ? Quaternion.Inverse(_head.rotation) * _leftEye.rotation : Quaternion.identity,
                    rightEyeRotation = _head && _rightEye ? Quaternion.Inverse(_head.rotation) * _rightEye.rotation : Quaternion.identity,
                    skirtRotation = _skirt ? _skirt.localRotation : Quaternion.identity,
                    skirtPosition = _skirt ? _original.transform.InverseTransformPoint(_skirt.position) : Vector3.zero,
                    leftUpperDir = Direction(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm),
                    leftLowerDir = Direction(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                    rightUpperDir = Direction(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm),
                    rightLowerDir = Direction(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                    hipsRotation = BoneRotation(HumanBodyBones.Hips), legRotation = BoneRotation(HumanBodyBones.LeftUpperLeg), armRotation = BoneRotation(HumanBodyBones.RightUpperArm),
                    leftForearmRotation = BoneRotation(HumanBodyBones.LeftLowerArm), rightForearmRotation = BoneRotation(HumanBodyBones.RightLowerArm), rightHandRotation = BoneRotation(HumanBodyBones.RightHand),
                    hipsPosition = Bone(HumanBodyBones.Hips)?.localPosition ?? Vector3.zero,
                    performance = _motions != null ? _motions.PerformanceDiagnostics : _runtime.Snapshot.Motion.PerformanceDiagnostics };
                var props = FindFirstObjectByType<PrefabProps>();
                frame.visibleProps = props ? props.items.Where(p => p.model.activeInHierarchy).Select(p => p.model.name).ToArray()
                    : Array.Empty<string>();
                _connection ??= FindFirstObjectByType<AvatarControlConnection>();
                _rig ??= FindFirstObjectByType<AvatarSceneRig>();
                frame.worldMovementKey = _rig ? _rig.WorldMovementKey : null;
                _dance ??= FindFirstObjectByType<AvatarDancePlayer>();
                frame.dancing = _dance != null && _dance.Active;
                frame.dancePosition = _dance != null ? _dance.PositionSeconds : 0f;
                frame.danceDuration = _dance != null ? _dance.DurationSeconds : 0f;
                frame.cameraHdr = _rig && _rig.PostProcessingActive && _rig.GetComponent<Camera>().allowHDR;
                if (_original && index == 1) frame.auxiliaryActions = _original.pairs.Select(pair => pair.action).ToArray();
                frame.immersive = _rig != null && _rig.Immersive;
                frame.cameraView = _rig != null ? _rig.EffectiveCameraView : "";
                if (Camera.main != null) { frame.cameraPosition = Camera.main.transform.position; frame.cameraRotation = Camera.main.transform.rotation;
                    frame.cameraFieldOfView = Camera.main.fieldOfView; frame.cameraOrthographic = Camera.main.orthographic; frame.cameraOrthographicSize = Camera.main.orthographicSize; }
                frame.subtitle = _connection != null ? _connection.CurrentSubtitle : "";
                frame.subtitleKind = _connection != null && _connection.ShowingDanceSubtitle ? "music" : "dialogue";
                frame.subtitleColor = _connection != null ? _connection.CurrentSubtitleColor : Color.white;
                // These are final mesh weights after the VRM runtime, rather than procedural intent.
                frame.morphs = _morphMeshes.Where(mesh => mesh != null).SelectMany(mesh =>
                    Enumerable.Range(0, mesh.sharedMesh.blendShapeCount).Select(index => new MorphWeight {
                        mesh = mesh.name, name = mesh.sharedMesh.GetBlendShapeName(index), weight = mesh.GetBlendShapeWeight(index) / 100f
                    })).ToArray();
                if (_poseOnly) { frame.file = ""; _frames.WriteLine(JsonUtility.ToJson(frame)); continue; }
                var texture = _fixedVideo ? RenderCamera(Camera.main, 2560, 1440)
                    : _captureCamera ? RenderCamera(Camera.main) : ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_directory, frame.file), texture.EncodeToJPG(_fixedVideo ? 96 : 85));
                Destroy(texture);
                _frames.WriteLine(JsonUtility.ToJson(frame));
            }
        }

        // Hidden Windows Players can have a black swap chain. This opt-in path
        // samples the model camera only, without the desktop compositor or UI.
        internal static Texture2D RenderCamera(Camera camera, int width = 0, int height = 0, bool alpha = false,
            Texture2D reuse = null)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width > 0 ? width : Screen.width, height > 0 ? height : Screen.height, 24,
                camera.allowHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default, camera.allowMSAA ? 4 : 1);
            RenderTexture resolved = null;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                if (camera.allowHDR || target.antiAliasing > 1)
                {
                    resolved = RenderTexture.GetTemporary(target.width, target.height, 0,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    Graphics.Blit(target, resolved);
                }
                RenderTexture.active = resolved ? resolved : target;
                var texture = reuse ? reuse : new Texture2D(target.width, target.height,
                    alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return texture;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                if (resolved) RenderTexture.ReleaseTemporary(resolved);
                RenderTexture.ReleaseTemporary(target);
            }
        }
        private void ResolveModel()
        {
            if (_head && _head.gameObject.activeInHierarchy) return;
            _original = FindFirstObjectByType<OriginalAvatarBinding>();
            _animator = _original ? null : FindObjectsByType<Animator>(FindObjectsSortMode.None)
                .FirstOrDefault(a => a.isHuman && a.GetComponentsInChildren<Renderer>().Any(r => r.enabled));
            _head = Bone(HumanBodyBones.Head);
            var bones = _original ? _original.skeleton.GetComponentsInChildren<Transform>(true) : Array.Empty<Transform>();
            _leftEye = Array.Find(bones, t => t.name == "+EyeBone L A02");
            _rightEye = Array.Find(bones, t => t.name == "+EyeBone R A02");
            _skirt = Array.Find(bones, t => t.name == "Bone_SkirtA01_M");
            Component model = _original ? (Component)_original : _animator;
            _morphMeshes = model ? model.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Where(m => m.sharedMesh && m.sharedMesh.blendShapeCount > 0).ToArray() : Array.Empty<SkinnedMeshRenderer>();
        }

        private Vector3 Direction(HumanBodyBones from, HumanBodyBones to)
        {
            var a = Bone(from); var b = Bone(to);
            var root = _original ? _original.transform : _animator ? _animator.transform : null;
            return root && a && b ? root.InverseTransformDirection((b.position - a.position).normalized) : Vector3.zero;
        }

        private Transform Bone(HumanBodyBones bone) => _original ? _original.GetBone(bone) :
            _animator ? _animator.GetBoneTransform(bone) : null;
        private Quaternion BoneRotation(HumanBodyBones bone) => Bone(bone)?.localRotation ?? Quaternion.identity;

        private void OnDestroy()
        {
            if (_fixedVideo) Time.captureFramerate = 0;
            _recording = false;
            if (_pcm == null) return;
            FlushAudio(); _pcm.Dispose(); _frames.Dispose(); _blocks.Dispose();
        }
    }
}
