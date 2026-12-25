using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    internal struct TransitionLane
    {
        public int exit, entry, blend, delay;
        public bool smooth;

        // Frame -1 is the last pure A sample. B first contributes at frame 0.
        internal float Weight(int frame)
        {
            if (frame < delay) return 0;
            if (blend == 0) return 1;
            var t = Mathf.Clamp01((frame - delay + 1f) / blend);
            return smooth ? Mathf.SmoothStep(0, 1, t) : t;
        }
    }

    internal sealed class TransitionPreview : IDisposable
    {
        internal sealed class Clip
        {
            internal string key, file;
            internal bool loop, mirror;
            internal IPackageMotionSource source;
            internal int Period => Mathf.Max(1, Mathf.RoundToInt(source.Duration * 60));
            internal int Last => loop ? Period - 1 : Period;
            internal int At(int f) => loop ? (f % Period + Period) % Period : Mathf.Clamp(f, 0, Last);
        }

        internal readonly List<Clip> clips = new();
        internal readonly Transform[] bones;
        internal readonly string[] boneNames;
        internal readonly PreviewRenderUtility view;
        readonly Dictionary<string, AssetBundle> bundles = new(StringComparer.OrdinalIgnoreCase);
        readonly NativePackageMotionSampler sampler;
        readonly Transform[] auxiliary;
        readonly Pose[] locals;
        internal Clip A { get; private set; }
        internal Clip B { get; private set; }

        static string Resolve(string manifest, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("清单中缺少资源路径。");
            if (Path.IsPathRooted(path)) return path;
            var local = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest), path));
            return File.Exists(local) ? local : Path.GetFullPath(Path.Combine(Application.dataPath, "../../..", path));
        }

        AssetBundle Bundle(string path)
        {
            if (bundles.TryGetValue(path, out var bundle)) return bundle;
            if (!File.Exists(path)) throw new FileNotFoundException("找不到资源 " + Path.GetFileName(path));
            bundle = AssetBundle.LoadFromFile(path);
            if (!bundle) throw new InvalidDataException("加载失败。请先关闭占用同一角色资源的逐帧窗口。");
            bundles.Add(path, bundle);
            return bundle;
        }

        internal TransitionPreview(string manifest)
        {
            try
            {
                var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(manifest));
                if (package?.actions == null) throw new InvalidDataException("请选择原始角色运行清单。");
                var prefab = Bundle(Resolve(manifest, package.model)).LoadAsset<GameObject>(CharacterPrefab.Address);
                CharacterPrefab.Validate(prefab);
                view = new PreviewRenderUtility();
                var model = UnityEngine.Object.Instantiate(prefab);
                view.AddSingleGO(model);
                var rig = model.GetComponent<OriginalAvatarBinding>();
                if (!rig) throw new InvalidDataException("需要带主辅骨绑定的原始角色。");
                model.SetActive(true);
                sampler = new NativePackageMotionSampler(null, rig);
                auxiliary = rig.paths.Select(p => rig.skeleton.Find(p)).ToArray();
                locals = new Pose[auxiliary.Length];
                var main = new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot,
                    HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
                bones = main.Select(rig.GetBone).Concat(rig.skeleton.GetComponentsInChildren<Transform>(true))
                    .Where(t => t).Distinct().ToArray();
                var auxSet = new HashSet<Transform>(auxiliary);
                boneNames = bones.Select(t => (auxSet.Contains(t) ? "辅骨  " : "主骨  ") + t.name).ToArray();
                foreach (var action in package.actions)
                {
                    if (string.IsNullOrEmpty(action.playback?.motion)) continue;
                    foreach (var mirror in new[] { false, true })
                    {
                        var key = action.key + (mirror ? "+Mirror" : "");
                        if (!rig.pairs.Any(p => p.action == key && p.auxiliary)) continue;
                        clips.Add(new Clip { key = key, mirror = mirror, loop = action.playback.kind == "loop",
                            file = Resolve(manifest, action.playback.motion) });
                    }
                }
                if (clips.Count < 2) throw new InvalidDataException("清单中缺少可配对的主辅动作。");
                view.camera.orthographic = true;
                view.camera.clearFlags = CameraClearFlags.SolidColor;
                view.camera.backgroundColor = new Color(.32f, .39f, .47f);
                view.camera.nearClipPlane = .02f;
                view.camera.farClipPlane = 30;
                view.lights[0].intensity = 1.15f;
                view.lights[0].transform.rotation = Quaternion.Euler(40, 200, 0);
                view.lights[1].intensity = .5f;
                view.ambientColor = Color.gray;
            }
            catch { Dispose(); throw; }
        }

        Clip Load(int index)
        {
            var item = clips[index];
            if (item.source != null) return item;
            var pack = Bundle(item.file);
            var clip = AvatarMotionPacks.ValidatePackageClip(pack.LoadAsset<AvatarMotionLibrary>(AvatarMotionPacks.LibraryAssetName));
            if (item.mirror)
            {
                var mirror = pack.LoadAsset<AnimationClip>(AvatarMotionPacks.MirrorAssetName);
                if (!mirror) throw new InvalidDataException("缺少镜像主骨动画 " + item.key);
                AvatarMotionPacks.ValidateMirror(clip, mirror);
                clip = mirror;
            }
            item.source = sampler.Create(clip, item.key);
            return item;
        }

        internal void Select(int a, int b)
        {
            if (a == b) throw new InvalidDataException("请选择两个不同的动作。");
            var left = Load(a);
            var right = Load(b);
            A = left;
            B = right;
        }

        void Mix(TransitionLane lane, int frame)
        {
            var t = frame - lane.delay;
            var w = lane.Weight(frame);
            sampler.BeginMix();
            sampler.AddInput(A.source, A.At(lane.exit + t + 1) / 60f, 1 - w);
            sampler.AddInput(B.source, B.At(lane.entry + t) / 60f, w);
            sampler.EvaluateMix(null, null, 0, 0);
        }

        internal void Sample(TransitionLane body, TransitionLane aux, int frame, bool linked)
        {
            // The body pass rewrites the entire hierarchy. Preserve only the authored
            // auxiliary locals so they follow the new parent pose without world-space drift.
            if (!linked)
            {
                Mix(aux, frame);
                for (var i = 0; i < auxiliary.Length; i++)
                    locals[i] = new Pose(auxiliary[i].localPosition, auxiliary[i].localRotation);
            }
            Mix(body, frame);
            if (!linked)
                for (var i = 0; i < auxiliary.Length; i++)
                    auxiliary[i].SetLocalPositionAndRotation(locals[i].position, locals[i].rotation);
        }

        public void Dispose()
        {
            foreach (var clip in clips) clip.source?.Dispose();
            sampler?.Dispose();
            view?.Cleanup();
            foreach (var bundle in bundles.Values) if (bundle) bundle.Unload(true);
            bundles.Clear();
        }
    }
}
