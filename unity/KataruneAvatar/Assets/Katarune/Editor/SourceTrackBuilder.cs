using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Katarune.Avatar.Editor
{
    internal static class SourceTrackBuilder
    {
        internal static bool Keep(bool dedicated)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "--tracks");
            if (index < 0) return dedicated;
            return args.ElementAtOrDefault(index + 1) switch {
                "all" => true, "body" => false, "auto" => dedicated,
                _ => throw new ArgumentException("--tracks 请选择 auto、all 或 body。")
            };
        }

        internal static AvatarSourceTracks Save(string path, float cycleOffset, params AnimationClip[] clips)
        {
            var parts = clips.Select(clip =>
            {
                if (!clip || clip.legacy || clip.events.Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                    throw new InvalidDataException("原始动画不允许事件、对象引用或旧版片段。");
                var part = new AvatarSourceTracks.Part {
                    name = clip.name, seconds = clip.length, bodySeconds = clip.length,
                    curves = AnimationUtility.GetCurveBindings(clip).Select(b => new AvatarSourceTracks.Curve {
                        path = b.path, component = b.type.FullName, property = b.propertyName,
                        keys = AnimationUtility.GetEditorCurve(clip, b), samples = Array.Empty<float>()
                    }).ToArray()
                };
                part.times = part.curves.OrderByDescending(c => c.keys.length).First().keys.keys.Select(k => k.time).ToArray();
                foreach (var curve in part.curves) PackFlatKeys(curve, part.times);
                return part;
            }).ToArray();
            var asset = AssetDatabase.LoadAssetAtPath<AvatarSourceTracks>(path);
            if (!asset) asset = ScriptableObject.CreateInstance<AvatarSourceTracks>();
            asset.parts = parts;
            asset.cycleOffset = cycleOffset;
            asset.Validate(0f);
            if (!AssetDatabase.Contains(asset)) AssetDatabase.CreateAsset(asset, path);
            else EditorUtility.SetDirty(asset);
            return asset;
        }

        // Keep every binding. Only factor out data shared exactly by dense
        // exports. Sparse, weighted, looping or nonzero-tangent curves stay native.
        private static void PackFlatKeys(AvatarSourceTracks.Curve curve, float[] times)
        {
            var native = curve.keys;
            if (native.length != times.Length || native.length < 2 ||
                native.preWrapMode is WrapMode.Loop or WrapMode.PingPong ||
                native.postWrapMode is WrapMode.Loop or WrapMode.PingPong) return;
            var keys = native.keys;
            var constant = true;
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                if (key.time != times[i] || key.inTangent != 0f || key.outTangent != 0f ||
                    key.weightedMode != WeightedMode.None || !float.IsFinite(key.value)) return;
                constant &= key.value == keys[0].value;
            }
            curve.samples = constant ? new[] { keys[0].value } : keys.Select(k => k.value).ToArray();
            native.keys = Array.Empty<Keyframe>();
        }

        internal static AssetBundleBuild Bundle(string name, string library, AvatarSourceTracks source)
        {
            return new AssetBundleBuild {
                assetBundleName = name,
                assetNames = source ? new[] { library, AssetDatabase.GetAssetPath(source) } : new[] { library },
                addressableNames = source ? new[] { AvatarMotionPacks.LibraryAssetName, AvatarSourceTracks.Address }
                    : new[] { AvatarMotionPacks.LibraryAssetName }
            };
        }
    }
}
