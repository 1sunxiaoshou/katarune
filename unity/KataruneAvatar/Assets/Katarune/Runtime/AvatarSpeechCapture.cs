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
        private Animator _animator;
        private AvatarMotionController _motions;
        private double _frameInterval, _nextFrame;
        private bool _closeup;
        private bool _captureCamera;
        private AvatarControlConnection _connection;
        private AvatarSceneRig _rig;
        private AvatarDancePlayer _dance;
        private SkinnedMeshRenderer[] _morphMeshes = Array.Empty<SkinnedMeshRenderer>();
        [Serializable] private sealed class MorphWeight { public string mesh, name; public float weight; }
        [Serializable] private sealed class Frame {
            public string file, playbackId, subtitle; public double time; public float position, duration;
            public float aa, ih, ou, ee, oh;
            public float happy, relaxed, sad, angry, surprised;
            public string actionId, modelPath; public Quaternion headRotation;
            public Quaternion hipsRotation, legRotation, armRotation;
            public Quaternion leftForearmRotation, rightForearmRotation, rightHandRotation;
            public Vector3 hipsPosition;
            public string performance;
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
            _captureCamera = Environment.GetEnvironmentVariable("KATARUNE_CAPTURE_CAMERA") == "1";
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
            if (_head == null) foreach (var animator in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                if (animator.isHuman) { _head = animator.GetBoneTransform(HumanBodyBones.Head); break; }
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
                var time = AudioSettings.dspTime;
                if (time < _nextFrame) continue;
                _nextFrame = time + _frameInterval;
                var pose = _runtime.CurrentPose;
                if (_head == null) foreach (var animator in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                    if (animator.isHuman && animator.GetComponentsInChildren<Renderer>().Any(r => r.enabled)) {
                        _animator = animator; _head = animator.GetBoneTransform(HumanBodyBones.Head);
                        _morphMeshes = animator.GetComponentsInChildren<SkinnedMeshRenderer>().Where(mesh => mesh.sharedMesh != null && mesh.sharedMesh.blendShapeCount > 0).ToArray();
                        break;
                    }
                var frame = new Frame { file = $"frame-{index++:D5}.jpg", time = time,
                    playbackId = _player.PlaybackId, position = _player.PositionSeconds, duration = _player.DurationSeconds,
                    aa = pose.Aa, ih = pose.Ih, ou = pose.Ou, ee = pose.Ee, oh = pose.Oh,
                    happy = pose.Happy, relaxed = pose.Relaxed, sad = pose.Sad, angry = pose.Angry, surprised = pose.Surprised,
                    actionId = _runtime.Snapshot.Motion.CurrentActionId ?? "", modelPath = _runtime.Snapshot.Model?.Path ?? "",
                    headRotation = _head != null ? _head.localRotation : Quaternion.identity,
                    hipsRotation = BoneRotation(HumanBodyBones.Hips), legRotation = BoneRotation(HumanBodyBones.LeftUpperLeg), armRotation = BoneRotation(HumanBodyBones.RightUpperArm),
                    leftForearmRotation = BoneRotation(HumanBodyBones.LeftLowerArm), rightForearmRotation = BoneRotation(HumanBodyBones.RightLowerArm), rightHandRotation = BoneRotation(HumanBodyBones.RightHand),
                    hipsPosition = _animator != null ? _animator.GetBoneTransform(HumanBodyBones.Hips).localPosition : Vector3.zero,
                    performance = _motions != null ? _motions.PerformanceDiagnostics : _runtime.Snapshot.Motion.PerformanceDiagnostics };
                _connection ??= FindFirstObjectByType<AvatarControlConnection>();
                _rig ??= FindFirstObjectByType<AvatarSceneRig>();
                _dance ??= FindFirstObjectByType<AvatarDancePlayer>();
                frame.dancing = _dance != null && _dance.Active;
                frame.dancePosition = _dance != null ? _dance.PositionSeconds : 0f;
                frame.danceDuration = _dance != null ? _dance.DurationSeconds : 0f;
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
                var texture = _captureCamera ? RenderCamera(Camera.main) : ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_directory, frame.file), texture.EncodeToJPG(85));
                Destroy(texture);
                _frames.WriteLine(JsonUtility.ToJson(frame));
            }
        }

        // Hidden Windows Players can have a black swap chain. This opt-in path
        // samples the model camera only, without the desktop compositor or UI.
        private static Texture2D RenderCamera(Camera camera)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return texture;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }
        private Quaternion BoneRotation(HumanBodyBones bone) => _animator != null && _animator.GetBoneTransform(bone) != null ? _animator.GetBoneTransform(bone).localRotation : Quaternion.identity;

        private void OnDestroy()
        {
            _recording = false;
            if (_pcm == null) return;
            FlushAudio(); _pcm.Dispose(); _frames.Dispose(); _blocks.Dispose();
        }
    }
}
