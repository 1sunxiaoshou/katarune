using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static class OriginalRigImport
    {
        // Native Avatar constants in 6000.3 wrap skeletons, poses and hands in "data".
        static void Transfer(SerializedProperty field, JToken source, bool verify)
        {
            if (source is JObject obj)
            {
                using var data = field.FindPropertyRelative("data");
                foreach (var item in obj.Properties())
                {
                    var key = item.Name.Length == 1 ? item.Name.ToLowerInvariant() : item.Name;
                    using var child = (data ?? field).FindPropertyRelative(key);
                    if (child == null)
                    {
                        if (field.name == "m_Human" && key is "m_Handles" or "m_ColliderArray" or
                            "m_ColliderIndex" or "m_GlobalScale" or "m_RootMotionBoneName" or
                            "m_HasTranslationDoF" or "m_HasExtraRoot" or "m_SkeletonHasParents") continue;
                        if (key == "m_UseNextLevelForRootMotionSkeleton" && !(bool)item.Value) continue;
                        throw new InvalidDataException(field.propertyPath + "." + key);
                    }
                    Transfer(child, item.Value, verify);
                }
                return;
            }
            if (source is JArray array && field.isArray)
            {
                if (!verify) field.arraySize = array.Count;
                if (field.arraySize != array.Count) throw new InvalidDataException(field.propertyPath);
                for (var i = 0; i < array.Count; i++)
                {
                    using var child = field.GetArrayElementAtIndex(i);
                    Transfer(child, array[i], verify);
                }
                return;
            }
            switch (field.propertyType)
            {
                case SerializedPropertyType.Integer:
                    if (!verify) field.longValue = (long)source;
                    if (field.longValue == (long)source) return;
                    break;
                case SerializedPropertyType.Boolean:
                    if (!verify) field.boolValue = (bool)source;
                    if (field.boolValue == (bool)source) return;
                    break;
                case SerializedPropertyType.Float:
                    if (!verify) field.floatValue = (float)source;
                    if (field.floatValue == (float)source && float.IsFinite(field.floatValue)) return;
                    break;
                case SerializedPropertyType.String:
                    if (!verify) field.stringValue = (string)source;
                    if (field.stringValue == (string)source) return;
                    break;
            }
            throw new InvalidDataException($"{field.propertyPath} ({field.propertyType}) expected {source}");
        }

        static void Constants(UnityEngine.Avatar rig, JObject json, bool verify)
        {
            using var serialized = new SerializedObject(rig);
            using var size = serialized.FindProperty("m_AvatarSize");
            using var value = serialized.FindProperty("m_Avatar");
            using var paths = serialized.FindProperty("m_TOS");
            Transfer(size, json["m_AvatarSize"], verify);
            Transfer(value, json["m_Avatar"], verify);
            var table = (JObject)json["m_TOS"];
            if (!verify) paths.arraySize = table.Count;
            if (paths.arraySize != table.Count) throw new InvalidDataException("Path table size");
            var entries = table.Properties().ToArray();
            for (var i = 0; i < paths.arraySize; i++)
            {
                using var pair = paths.GetArrayElementAtIndex(i);
                using var id = pair.FindPropertyRelative("first");
                using var path = pair.FindPropertyRelative("second");
                if (!verify) id.longValue = uint.Parse(entries[i].Name);
                Transfer(path, table[id.longValue.ToString()], verify);
            }
            if (!verify) serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Run() => ImportSources(false);
        public static void RunWithDetailUV() => ImportSources(true);

        static void ImportSources(bool detailUV)
        {
            var input = Environment.GetEnvironmentVariable("KATARUNE_RESTORE_INPUT");
            if (!Path.IsPathFullyQualified(input)) throw new InvalidDataException("Expected absolute rig directory");
            if (File.Exists(Path.Combine(input, "OriginalAvatar.json"))) Import(input, detailUV);
            else
            {
                var sources = Directory.GetDirectories(input)
                    .Where(d => File.Exists(Path.Combine(d, "OriginalAvatar.json"))).ToArray();
                if (sources.Length == 0) throw new InvalidDataException("No rig sources");
                foreach (var source in sources) Import(source, detailUV);
            }
        }

        // Reject unsupported native layouts before handing arrays to the engine.
        static void ValidateLayout(JToken avatar, uint[] ids)
        {
            var human = avatar["m_Human"];
            var skeleton = human["m_Skeleton"];
            var bones = skeleton["m_ID"].Values<uint>().ToArray();
            var map = avatar["m_HumanSkeletonIndexArray"].Values<int>().ToArray();
            var inverse = avatar["m_HumanSkeletonReverseIndexArray"].Values<int>().ToArray();
            var axes = skeleton["m_AxesArray"].Count();
            if (ids.Length is < 1 or > 4096 || ids.Distinct().Count() != ids.Length ||
                avatar["m_DefaultPose"]["m_X"].Count() != ids.Length ||
                avatar["m_SkeletonNameIDArray"].Count() != ids.Length ||
                avatar["m_AvatarSkeleton"]["m_AxesArray"].Any() ||
                avatar["m_AvatarSkeleton"]["m_Node"].Any(n => (int)n["m_AxesId"] != -1) ||
                (int)avatar["m_RootMotionBoneIndex"] != -1 || avatar["m_RootMotionSkeleton"]["m_Node"].Any() ||
                human["m_Handles"].Any() || human["m_ColliderArray"].Any() ||
                human["m_ColliderIndex"].Values<int>().Any(i => i != -1) ||
                bones.Length == 0 || map.Length != bones.Length || inverse.Length != ids.Length ||
                skeleton["m_Node"].Count() != bones.Length || human["m_SkeletonPose"]["m_X"].Count() != bones.Length ||
                human["m_HumanBoneIndex"].Count() != 25 || human["m_HumanBoneMass"].Count() != 25 ||
                human["m_LeftHand"]["m_HandBoneIndex"].Count() != 15 ||
                human["m_RightHand"]["m_HandBoneIndex"].Count() != 15)
                throw new InvalidDataException("Unsupported Avatar layout");
            for (var i = 0; i < bones.Length; i++)
            {
                var node = skeleton["m_Node"][i];
                var parent = (int)node["m_ParentId"];
                var axis = (int)node["m_AxesId"];
                if (map[i] < 0 || map[i] >= ids.Length || inverse[map[i]] != i || ids[map[i]] != bones[i] ||
                    (i == 0 ? parent != -1 : parent < 0 || parent >= i) || axis < -1 || axis >= axes)
                    throw new InvalidDataException("Invalid human hierarchy at " + i);
            }
            if (inverse.Where((index, i) => index != -1 &&
                (index < 0 || index >= map.Length || map[index] != i)).Any() ||
                BoneIndices(human).Any(i => i < -1 || i >= bones.Length))
                throw new InvalidDataException("Invalid humanoid indices");
        }

        internal static void Import(string input, bool detailUV, string targetFolder = null)
        {
            var file = Directory.GetFiles(Path.Combine(input, "Model"), "*.fbx").Single();
            var json = JObject.Parse(File.ReadAllText(Path.Combine(input, "OriginalAvatar.json")));
            var avatar = json["m_Avatar"];
            var paths = json["m_TOS"];
            var skeleton = avatar["m_AvatarSkeleton"];
            var ids = skeleton["m_ID"].Values<uint>().ToArray();
            ValidateLayout(avatar, ids);
            var names = ids.Select(id => (string)paths[id.ToString()]).ToArray();
            if (names.Length == 0 || names[0] != "" || names.Distinct().Count() != names.Length ||
                names.Length != skeleton["m_Node"].Count() || names.Length != avatar["m_AvatarSkeletonPose"]["m_X"].Count())
                throw new InvalidDataException("Invalid skeleton / pose sizes");
            for (var i = 0; i < names.Length; i++)
            {
                var path = names[i];
                var parent = (int)skeleton["m_Node"][i]["m_ParentId"];
                var slash = path.LastIndexOf('/');
                if (unchecked((uint)Animator.StringToHash(path)) != ids[i] ||
                    (i == 0 ? parent != -1 : parent < 0 || parent >= i ||
                        names[parent] != (slash < 0 ? "" : path.Substring(0, slash))))
                    throw new InvalidDataException("Skeleton path mismatch " + path);
            }

            const string local = "Assets/KataruneLocal";
            if (targetFolder == null) Directory.CreateDirectory(local);
            var folder = targetFolder ?? local + "/Rig_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(folder);
            Debug.Log("RIG_FOLDER " + json["Name"] + " " + folder);
            var model = folder + "/Model.fbx";
            File.Copy(file, model);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            importer.animationType = ModelImporterAnimationType.Generic;
            // The exported coordinates already use the Avatar's metre units.
            importer.useFileScale = false;
            importer.importAnimation = true;
            importer.preserveHierarchy = true;
            OriginalAvatarBuilder.PreserveFbxOrder(importer);
            importer.SaveAndReimport();
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
            try
            {
                var hips = (int)avatar["m_Human"]["m_HumanBoneIndex"][0];
                var hipPath = names[(int)avatar["m_HumanSkeletonIndexArray"][hips]];
                var nodes = root.GetComponentsInChildren<Transform>(true);
                var origin = nodes.Single(t => t.Find(hipPath));
                var hip = origin.Find(hipPath);
                var reference = avatar["m_DefaultPose"]["m_X"][(int)avatar["m_HumanSkeletonIndexArray"][hips]]["t"];
                var expected = new Vector3((float)reference["X"], (float)reference["Y"], (float)reference["Z"]).magnitude;
                var actual = hip.localPosition.magnitude;
                Debug.Log($"RIG_SCALE hips={actual:F5} reference={expected:F5}");
                // FBX and Avatar can have different poses, but must agree on units.
                if (!(expected > 0 && Mathf.Abs(actual / expected - 1) < 0.1f))
                    throw new InvalidDataException("FBX and Avatar hip offsets disagree. Check model units.");
                var byPath = origin.GetComponentsInChildren<Transform>(true)
                    .ToDictionary(t => AnimationUtility.CalculateTransformPath(t, origin));
                var missing = names.Except(byPath.Keys).ToArray();
                Debug.Log($"RIG_PATHS nodes={names.Length} actual={byPath.Count} missing={missing.Length} {string.Join(", ", missing)}");
                var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins.Length == 0) throw new InvalidDataException("No skin");
                foreach (var skin in skins)
                {
                    if (!skin.sharedMesh || skin.bones.Length == 0 || skin.bones.Length != skin.sharedMesh.bindposes.Length ||
                        skin.bones.Any(t => !t || !t.IsChildOf(origin) || !names.Contains(AnimationUtility.CalculateTransformPath(t, origin))))
                        throw new InvalidDataException("Skin binding mismatch " + skin.name);
                }
                if (missing.Any(path => !System.Text.RegularExpressions.Regex.IsMatch(path, @"^[^/]+_LOD[1-9][0-9]*$") ||
                    !byPath.ContainsKey(path.Substring(0, path.LastIndexOf("_LOD", StringComparison.Ordinal)))))
                    throw new InvalidDataException("Incomplete FBX hierarchy");
                Debug.Log("RIG_SKINS " + skins.Length);
                foreach (var skin in skins)
                    Debug.Log($"RIG_MATERIAL {skin.name} {string.Join(",", skin.sharedMaterials.Select(m => m.name))}");
                var toon = Path.Combine(input, "ToonSource");
                if (detailUV)
                {
                    var targets = Directory.GetFiles(toon, "*.uv1").Concat(Directory.GetFiles(toon, "*.uv3"))
                        .Select(Path.GetFileNameWithoutExtension).Distinct()
                        .Where(n => n == "Body");
                    foreach (var name in targets)
                    {
                        var target = skins.Single(s => s.name == name);
                        Debug.Log($"RIG_UV_INPUT {name} vertices={target.sharedMesh.vertexCount}");
                        OriginalAvatarBuilder.RestoreDetailUV(target, toon, folder);
                        Debug.Log("RIG_UV " + name);
                    }
                }
                var rig = UnityEngine.AvatarBuilder.BuildGenericAvatar(origin.gameObject, "");
                rig.name = "Original";
                Constants(rig, json, false);
                var asset = folder + "/Original.asset";
                AssetDatabase.CreateAsset(rig, asset);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceUpdate);
                rig = AssetDatabase.LoadAssetAtPath<UnityEngine.Avatar>(asset);
                Constants(rig, json, true);
                if (!rig.isValid || !rig.isHuman) throw new InvalidDataException("Invalid Humanoid");
                foreach (var existing in root.GetComponentsInChildren<Animator>(true))
                    if (existing.transform != origin) UnityEngine.Object.DestroyImmediate(existing);
                var animator = origin.GetComponent<Animator>();
                if (!animator) animator = origin.gameObject.AddComponent<Animator>();
                animator.avatar = rig;
                animator.Rebind();
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/Character.prefab");
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    var loaded = instance.GetComponentsInChildren<Animator>(true).Single();
                    if (loaded.avatar != rig) throw new InvalidDataException("Lost Avatar reference");
                    loaded.Rebind();
                    ValidateBones(loaded, avatar["m_Human"], paths);
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static int[] BoneIndices(JToken human) => human["m_HumanBoneIndex"].Values<int>()
            .Concat(human["m_LeftHand"]["m_HandBoneIndex"].Values<int>())
            .Concat(human["m_RightHand"]["m_HandBoneIndex"].Values<int>()).ToArray();

        static void ValidateBones(Animator animator, JToken human, JToken paths)
        {
            // Native Avatar constants insert UpperChest after Chest. The public enum appends it.
            var order = Enumerable.Range(0, (int)HumanBodyBones.LastBone).Select(i => (HumanBodyBones)i)
                .Where(b => b != HumanBodyBones.UpperChest).ToList();
            order.Insert(order.IndexOf(HumanBodyBones.Chest) + 1, HumanBodyBones.UpperChest);
            var indices = BoneIndices(human);
            if (indices.Length != order.Count) throw new InvalidDataException("Unexpected humanoid layout");
            for (var i = 0; i < indices.Length; i++)
            {
                var bone = animator.GetBoneTransform(order[i]);
                var expected = indices[i] == -1 ? null : (string)paths[human["m_Skeleton"]["m_ID"][indices[i]].ToString()];
                var actual = bone ? AnimationUtility.CalculateTransformPath(bone, animator.transform) : null;
                if (actual != expected) throw new InvalidDataException($"Unexpected {order[i]} mapping {actual} expected {expected}");
            }
            Debug.Log($"RIG_HUMAN mapped={indices.Count(i => i >= 0)} origin={animator.name}");
        }
    }
}

