using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        // The local sample has an imported prefab and paired original clips.
        // Each output uses an isolated directory, never the installed body library.
        public static void BuildMarionette()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_SOURCE");
            var output = Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_OUTPUT");
            if (string.IsNullOrEmpty(source) || !source.StartsWith("Assets/", StringComparison.Ordinal) ||
                !AssetDatabase.IsValidFolder(source) || !Path.IsPathFullyQualified(output))
                throw new ArgumentException("Specify an imported asset folder and an absolute output folder.");
            AvatarBuilder.PreserveRuntimeShaders();
            Directory.CreateDirectory(output);
            var guid = AssetDatabase.CreateFolder("Assets", "AvatarBuild_" + Guid.NewGuid().ToString("N"));
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(scratch)) throw new IOException("Cannot create avatar staging directory.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source + "/Character.prefab");
            var root = Object.Instantiate(prefab);
            try
            {
                root.name = "marionette";
                var materials = NativeToonStudy.CreateMaterials(scratch);
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                RestoreDetailUV(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Body"),
                    Environment.GetEnvironmentVariable("KATARUNE_TOON_SOURCE"), scratch);
                var animator = root.GetComponentsInChildren<Animator>(true).Single();
                animator.Rebind();
                var human = root.AddComponent<Humanoid>();
                var bones = new List<(HumanBodyBones, Transform)>();
                for (var i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    var bone = animator.GetBoneTransform((HumanBodyBones)i);
                    if (bone) bones.Add(((HumanBodyBones)i, bone));
                }
                human.AssignBones(bones);
                var original = root.AddComponent<OriginalAvatarBinding>();
                original.skeleton = animator.transform;
                original.avatar = animator.avatar;
                Object.DestroyImmediate(animator);
                OriginalVrmaCalibration.Populate(original, human);
                NativeCharacterBuilder.BindMarionetteFace(root.AddComponent<KataruneCharacter>());
                var paths = new SortedSet<string>(StringComparer.Ordinal);
                var pairs = new List<OriginalAvatarBinding.Pair>();
                var bundles = new List<AssetBundleBuild>();
                // The original five body clips also seed the local shared library.
                // All other body motions are already supplied by its catalog.
                foreach (var (key, suffix, _) in NativeCharacterBuilder.BodyMotionSlots())
                {
                    var seed = key is "idle" or "walk" or "run" or "sprint-start" or "sprint";
                    var mirrored = key is "walk" or "run" or "jump" or "land-run" or "land-sprint" or "jump-walk" or "jump-run" or "jump-sprint"
                        or "walk-rise" or "walk-descent" or "walk-uphill" or "walk-downhill"
                        or "run-rise" or "run-descent" or "run-uphill" or "run-downhill"
                        or "run-start" or "run-to-walk" or "walk-stop-left" or "run-stop-left"
                        or "sprint-start" or "sprint" or "sprint-to-run" or "sprint-stop-left";
                    var auxPath = $"{source}/Ani_Avatar_Girl_Claymore_MarionetteNew_{suffix}.anim";
                    if (!seed && !mirrored && !File.Exists(auxPath)) continue;
                    AnimationClip Clip(string path)
                    {
                        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                        if (!clip || clip.events.Length != 0 || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                            throw new InvalidDataException("缺少或不支持动画 " + suffix);
                        return clip;
                    }
                    // Keep original quaternion signs, names and trailing samples.
                    var aux = Clip(auxPath);
                    var rotations = AnimationUtility.GetCurveBindings(aux)
                        .Where(c => c.type == typeof(Transform) && c.propertyName == "m_LocalRotation.x")
                        .Select(c => c.path).ToArray();
                    if (rotations.Length == 0 || (paths.Count > 0 && !paths.SetEquals(rotations)))
                        throw new InvalidDataException("辅骨绑定不一致 " + suffix);
                    paths.UnionWith(rotations);
                    // Use the authored playback window. The export may include
                    // an extra sample beyond stopTime even on one-shot clips.
                    var period = AnimationUtility.GetAnimationClipSettings(aux).stopTime;
                    pairs.Add(new OriginalAvatarBinding.Pair { action = key, auxiliary = aux, period = period });
                    if (!seed && !mirrored) continue;
                    var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                    library.Configure(null, new[] { new AvatarActionDefinition(key, key, Clip($"{source}/Ani_Avatar_Girl_{suffix}.anim")) }, true);
                    library.StampPack(key);
                    AvatarMotionPacks.ValidatePackageClip(library);
                    var file = $"{scratch}/{key}.asset";
                    AssetDatabase.CreateAsset(library, file);
                    var bundle = SourceTrackBuilder.Bundle("girl/" + key + ".bundle", file, null);
                    if (mirrored)
                    {
                        var mirrorPath = $"{source}/Ani_Avatar_Girl_{suffix}+Mirror.anim";
                        var bodyMirror = Clip(mirrorPath);
                        AvatarMotionPacks.ValidateMirror(library.Definitions[0].Clip, bodyMirror);
                        var auxMirror = Clip(auxPath.Replace(".anim", "+Mirror.anim"));
                        var mirrorPaths = AnimationUtility.GetCurveBindings(auxMirror)
                            .Where(c => c.type == typeof(Transform) && c.propertyName == "m_LocalRotation.x")
                            .Select(c => c.path);
                        if (!paths.SetEquals(mirrorPaths) || Mathf.Abs(auxMirror.length - aux.length) > .001f)
                            throw new InvalidDataException("镜像辅骨绑定或片长不一致 " + suffix);
                        pairs.Add(new OriginalAvatarBinding.Pair { action = key + "+Mirror", auxiliary = auxMirror, period = period });
                        bundle.assetNames = new[] { file, mirrorPath };
                        bundle.addressableNames = new[] { AvatarMotionPacks.LibraryAssetName, AvatarMotionPacks.MirrorAssetName };
                    }
                    bundles.Add(bundle);
                }
                var copies = new List<(string source, string name)>();
                AddSignatures(original, source, scratch, guid, paths, pairs, bundles, copies);
                NativeCharacterBuilder.BuildMarionetteProps(root, source, scratch);
                original.paths = paths.ToArray();
                original.bodyType = "girl";
                AnimationClip Movement(string key)
                {
                    var suffix = NativeCharacterBuilder.BodyMotionSlots().Single(item => item.key == key).suffix;
                    return AssetDatabase.LoadAssetAtPath<AnimationClip>($"{source}/Ani_Avatar_Girl_{suffix}.anim");
                }
                original.runStart = ReadStartMotion(Movement("run-start"), Movement("run"));
                original.sprintStart = ReadStartMotion(Movement("sprint-start"), Movement("sprint"));
                original.pairs = pairs.ToArray();
                root.SetActive(false);
                CharacterPrefab.Validate(root);
                var path = scratch + "/Character.prefab";
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException("无法保存原始角色");
                // A new release can coexist with the active model until rebind commits.
                var modelBundle = $"marionette-{guid}.prefab.bundle";
                bundles.Add(new AssetBundleBuild {
                    assetBundleName = modelBundle, assetNames = new[] { path },
                    addressableNames = new[] { CharacterPrefab.Address }
                });
                AssetDatabase.SaveAssets();
                if (!BuildPipeline.BuildAssetBundles(output, bundles.ToArray(),
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                    BuildTarget.StandaloneWindows64)) throw new IOException("无法构建原始资源包");
                copies.Add((modelBundle, "marionette.prefab.bundle"));
                foreach (var (built, name) in copies)
                    File.Copy(Path.Combine(output, built), Path.Combine(output, name), true);
                CharacterPrefabBuilder.WriteModelInfo(output, "marionette.prefab.bundle", root);
                Debug.Log($"ORIGINAL_READY bones={bones.Count} paths={paths.Count} pairs={pairs.Count}");
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (AssetDatabase.AssetPathToGUID(scratch) == guid) AssetDatabase.DeleteAsset(scratch);
            }
        }

        internal static void RestoreDetailUV(SkinnedMeshRenderer renderer, string source, string scratch)
        {
            var name = renderer.name;
            if (name is not ("Body" or "Face_Eye")) throw new InvalidDataException("Unexpected UV target");
            var mesh = Object.Instantiate(renderer.sharedMesh);
            var uv = mesh.uv;
            var detail = new Vector2[mesh.vertexCount];
            var uv1Path = Path.Combine(source, name + ".uv1");
            var uv3Path = Path.Combine(source, name + ".uv3");
            var mapPath = Path.Combine(source, name + ".uvmap.bin");

            if (File.Exists(uv1Path) && File.Exists(uv3Path) &&
                new FileInfo(uv1Path).Length == 8L * mesh.vertexCount &&
                new FileInfo(uv3Path).Length == 8L * mesh.vertexCount)
            {
                var half = mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord0)
                    == UnityEngine.Rendering.VertexAttributeFormat.Float16;
                using var primary = new BinaryReader(File.OpenRead(uv1Path));
                using var third = new BinaryReader(File.OpenRead(uv3Path));
                if (uv.Length != mesh.vertexCount) throw new InvalidDataException(name + " UV count");
                float ReadUV()
                {
                    var f = primary.ReadSingle();
                    return half ? Mathf.HalfToFloat(Mathf.FloatToHalf(f)) : f;
                }
                for (var i = 0; i < detail.Length; i++)
                {
                    if (!uv[i].Equals(new Vector2(ReadUV(), ReadUV()))) throw new InvalidDataException(name + " UV order at " + i);
                    detail[i] = new Vector2(third.ReadSingle(), third.ReadSingle());
                    if (!float.IsFinite(detail[i].sqrMagnitude)) throw new InvalidDataException(name + " UV data");
                }
            }
            else if (File.Exists(mapPath))
            {
                RestoreDetailUVFromMap(name, mesh, mapPath, detail);
            }
            else
            {
                throw new InvalidDataException(name + " UV count mismatch and missing " + name + ".uvmap.bin");
            }

            mesh.uv3 = detail;
            AssetDatabase.CreateAsset(mesh, scratch + "/" + name + ".asset");
            renderer.sharedMesh = mesh;
        }

        private static void RestoreDetailUVFromMap(string name, Mesh mesh, string mapPath, Vector2[] detail)
        {
            using var br = new BinaryReader(File.OpenRead(mapPath));
            if (br.ReadInt32() != 0x5556334D || br.ReadInt32() != 1)
                throw new InvalidDataException(name + " invalid uvmap header");
            int origCount = br.ReadInt32();
            bool hasUv1 = br.ReadInt32() != 0;
            bool hasColor = br.ReadInt32() != 0;

            var origPos = new Vector3[origCount];
            var origUv0 = new Vector2[origCount];
            var origUv1 = new Vector2[origCount];
            var origUv2 = new Vector2[origCount];
            var origColor = new Color[origCount];
            for (int i = 0; i < origCount; i++)
            {
                origPos[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                origUv0[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                origUv1[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                origUv2[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                origColor[i] = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            }

            int subCount = br.ReadInt32();
            var origSubTris = new int[subCount][];
            for (int s = 0; s < subCount; s++)
            {
                int cnt = br.ReadInt32();
                var tris = new int[cnt];
                for (int k = 0; k < cnt; k++) tris[k] = br.ReadInt32();
                origSubTris[s] = tris;
            }

            var uv0 = mesh.uv;
            var uv1 = mesh.uv2;
            var colors = mesh.colors;
            bool useUv1 = hasUv1 && uv1 != null && uv1.Length == mesh.vertexCount;
            bool useColor = hasColor && colors != null && colors.Length == mesh.vertexCount;

            // Fast & exact path: match per-submesh triangles directly (immune to FBX scale/axis transforms).
            var assigned = new bool[mesh.vertexCount];
            float maxUvErr = 0f;
            bool triOrderMatched = subCount == mesh.subMeshCount;
            if (triOrderMatched)
            {
                for (int s = 0; s < subCount && triOrderMatched; s++)
                {
                    var impTris = mesh.GetTriangles(s);
                    var srcTris = origSubTris[s];
                    if (impTris.Length != srcTris.Length) { triOrderMatched = false; break; }
                    for (int k = 0; k < impTris.Length; k += 3)
                    {
                        // FBX export may reverse winding (0,2,1) vs (0,1,2); test both permutations.
                        bool MatchTri(int a0, int a1, int a2, out float err)
                        {
                            float e0 = (uv0[impTris[k + 0]] - origUv0[srcTris[k + a0]]).magnitude;
                            float e1 = (uv0[impTris[k + 1]] - origUv0[srcTris[k + a1]]).magnitude;
                            float e2 = (uv0[impTris[k + 2]] - origUv0[srcTris[k + a2]]).magnitude;
                            err = Mathf.Max(e0, Mathf.Max(e1, e2));
                            return err <= 0.005f;
                        }

                        int[] perm = null;
                        if (MatchTri(0, 1, 2, out float err)) perm = new[] { 0, 1, 2 };
                        else if (MatchTri(0, 2, 1, out err)) perm = new[] { 0, 2, 1 };
                        else if (MatchTri(1, 0, 2, out err)) perm = new[] { 1, 0, 2 };
                        else if (MatchTri(2, 1, 0, out err)) perm = new[] { 2, 1, 0 };
                        else if (MatchTri(1, 2, 0, out err)) perm = new[] { 1, 2, 0 };
                        else if (MatchTri(2, 0, 1, out err)) perm = new[] { 2, 0, 1 };

                        if (perm == null) { triOrderMatched = false; break; }
                        if (err > maxUvErr) maxUvErr = err;
                        for (int c = 0; c < 3; c++)
                        {
                            int impV = impTris[k + c];
                            int srcV = srcTris[k + perm[c]];
                            var mapped = origUv2[srcV];
                            if (!float.IsFinite(mapped.sqrMagnitude))
                                throw new InvalidDataException(name + " UV3 data non-finite");
                            detail[impV] = mapped;
                            assigned[impV] = true;
                        }
                    }
                }
            }

            if (triOrderMatched && assigned.All(a => a))
            {
                Debug.Log($"ORIGINAL_UV3_MAPPED {name} (submesh-tri): orig={origCount} -> imported={mesh.vertexCount}, maxUvErr={maxUvErr:F6}");
                return;
            }

            // Fallback: UV0 spatial hash + UV1 + vertex color matching (immune to FBX scale/axis transforms).
            const float cell = 0.005f;
            static (int, int) UvCell(Vector2 u) => (Mathf.FloorToInt(u.x / cell), Mathf.FloorToInt(u.y / cell));
            var grid = new Dictionary<(int, int), List<int>>(origCount);
            for (int i = 0; i < origCount; i++)
            {
                var key = UvCell(origUv0[i]);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>(4);
                list.Add(i);
            }

            maxUvErr = 0f;
            for (int i = 0; i < mesh.vertexCount; i++)
            {
                if (triOrderMatched && assigned[i]) continue;
                var vu0 = uv0[i];
                var vu1 = useUv1 ? uv1[i] : Vector2.zero;
                var vc = useColor ? colors[i] : Color.white;
                var c = UvCell(vu0);

                int bestIdx = -1;
                float bestScore = float.MaxValue;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (!grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var bucket)) continue;
                    foreach (var idx in bucket)
                    {
                        float du0 = (origUv0[idx] - vu0).sqrMagnitude;
                        if (du0 > 1e-4f) continue;
                        float du1 = useUv1 ? (origUv1[idx] - vu1).sqrMagnitude : 0f;
                        float dc = useColor ? (new Vector4(origColor[idx].r - vc.r, origColor[idx].g - vc.g, origColor[idx].b - vc.b, origColor[idx].a - vc.a)).sqrMagnitude : 0f;
                        float score = du0 * 100f + du1 * 10f + dc;
                        if (score < bestScore) { bestScore = score; bestIdx = idx; }
                    }
                }
                if (bestIdx < 0)
                    throw new InvalidDataException($"{name} UV3 map failed to match vertex {i} at uv0={vu0}");
                float uvErr = (origUv0[bestIdx] - vu0).magnitude;
                if (uvErr > maxUvErr) maxUvErr = uvErr;
                var mapped = origUv2[bestIdx];
                if (!float.IsFinite(mapped.sqrMagnitude))
                    throw new InvalidDataException(name + " UV3 data non-finite");
                detail[i] = mapped;
            }
            Debug.Log($"ORIGINAL_UV3_MAPPED {name} (uv-hash): orig={origCount} -> imported={mesh.vertexCount}, maxUvErr={maxUvErr:F6}");
        }
    }
}
