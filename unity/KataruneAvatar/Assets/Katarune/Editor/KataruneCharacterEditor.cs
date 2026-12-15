using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniHumanoid;
using UniVRM10;
using UnityEditor;
using UnityEngine;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;

namespace Katarune.Avatar.Editor
{
    [CustomEditor(typeof(KataruneCharacter))]
    public sealed partial class KataruneCharacterEditor : UnityEditor.Editor
    {
        private static readonly Channel[] Channels = (Channel[])Enum.GetValues(typeof(Channel));
        private static readonly string[] Labels =
        {
            "开心 Happy", "放松 Relaxed", "难过 Sad", "生气 Angry", "惊讶 Surprised", "眨眼 Blink",
            "口型 Aa", "口型 Ih", "口型 Ou", "口型 Ee", "口型 Oh",
            "向左看", "向右看", "向上看", "向下看"
        };

        public override void OnInspectorGUI()
        {
            var config = (KataruneCharacter)target;
            var root = config.gameObject;
            var human = root.GetComponent<Humanoid>();
            var vrm = root.GetComponent<Vrm10Instance>();
            var movement = root.GetComponent<PrefabLocomotion>();
            var springs = root.GetComponent<PrefabSpringProfile>();
            var meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.sharedMesh && r.sharedMesh.blendShapeCount > 0).ToArray();

            EditorGUILayout.LabelField("人物能力", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("身体", human ? "Humanoid" : "缺少 Humanoid 映射");
            EditorGUILayout.LabelField("移动预设", movement ? movement.form.ToString() : "未指定");
            EditorGUILayout.LabelField("物理链", vrm ? $"UniVRM · {vrm.SpringBone.Springs.Count}" :
                $"PrefabSpringProfile · {springs?.chains?.Length ?? 0}");
            EditorGUILayout.LabelField("视线", vrm && vrm.Vrm ? $"UniVRM · {vrm.Vrm.LookAt.LookAtType}" :
                "头颈跟随，眼部可绑定形态键");
            EditorGUILayout.HelpBox("身体尺寸、步态和播放资源来自人物包清单。授权只影响 AI，手动播放和自动行为独立。", MessageType.Info);
            DrawReport(config, vrm);

            serializedObject.Update();
            DrawCapabilities(config, vrm);
            var bindings = serializedObject.FindProperty(nameof(config.bindings));
            if (vrm)
            {
                EditorGUILayout.HelpBox("表情、视线和口型由 UniVRM 接管。请在 VRM 的 Expression 和 LookAt 中编辑。", MessageType.Info);
                if (bindings.arraySize > 0) EditorGUILayout.PropertyField(bindings, new GUIContent("冲突的形态键绑定"), true);
            }
            else
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(config.eyeRange)), new GUIContent("眼部满幅角度 (°)", "X 水平，Y 垂直。方向以人物自身为准。"));
                EditorGUILayout.LabelField(config.useCapabilities ? "自动通道" : "面部绑定", $"{meshes.Length} 个网格");
                if (meshes.Length == 0)
                    EditorGUILayout.HelpBox("未找到形态键。仍可使用身体动作和头颈跟随。", MessageType.Warning);
                else if (!config.useCapabilities && GUILayout.Button("按同名形态键补全空缺"))
                    MatchNames(bindings, meshes);
                DrawBindings(bindings, config.useCapabilities);
            }
            serializedObject.ApplyModifiedProperties();
        }

        private static void DrawReport(KataruneCharacter config, Vrm10Instance vrm)
        {
            try { CharacterPrefab.Validate(config.gameObject); }
            catch (InvalidDataException error)
            {
                EditorGUILayout.HelpBox(error.Message, MessageType.Error);
                return;
            }
            if (config.useCapabilities) return;
            var available = vrm ? VrmChannels(vrm) : config.bindings.Select(b => b.channel).ToHashSet();
            string Summary(bool bound) => string.Join("、", Channels.Where(c => available.Contains(c) == bound &&
                (!vrm || c < Channel.LookLeft)).Select(c => Labels[(int)c]));
            var present = Summary(true);
            EditorGUILayout.HelpBox("已绑定  " + (present.Length == 0 ? "无" : present), MessageType.Info);
            var missing = Summary(false);
            if (missing.Length > 0) EditorGUILayout.HelpBox("可选能力未绑定  " + missing, MessageType.Warning);
        }

        private static HashSet<Channel> VrmChannels(Vrm10Instance vrm)
        {
            var keys = UniVrmAvatarDriver.ReadExpressions(vrm, out var custom);
            foreach (var pair in UniVrmAvatarDriver.BuildAffectFallbacks(custom))
                if (pair.Value.Length > 0) keys.Add(UniVrmAvatarDriver.GetAffectKey(pair.Key));
            if (custom.ContainsKey("eyeBlinkLeft") || custom.ContainsKey("eyeBlinkRight")) keys.Add(ExpressionKey.Blink);
            return Channels.Where(c => keys.Contains(PrefabFace.Key(c))).ToHashSet();
        }

        private static void Add(SerializedProperty bindings, Channel channel, SkinnedMeshRenderer mesh, string shape)
        {
            var index = bindings.arraySize++;
            var row = bindings.GetArrayElementAtIndex(index);
            row.FindPropertyRelative("channel").enumValueIndex = (int)channel;
            row.FindPropertyRelative("renderer").objectReferenceValue = mesh;
            row.FindPropertyRelative("shape").stringValue = shape;
            row.FindPropertyRelative("weight").floatValue = 100f;
            row.isExpanded = true;
        }

        internal static void MatchNames(SerializedProperty bindings, SkinnedMeshRenderer[] meshes)
        {
            var used = new HashSet<Channel>();
            for (int i = 0; i < bindings.arraySize; i++)
                used.Add((Channel)bindings.GetArrayElementAtIndex(i).FindPropertyRelative("channel").enumValueIndex);
            var shapes = meshes.SelectMany(r => Enumerable.Range(0, r.sharedMesh.blendShapeCount)
                .Select(i => (mesh: r, name: r.sharedMesh.GetBlendShapeName(i), index: i)))
                .ToLookup(p => p.name, StringComparer.OrdinalIgnoreCase);
            foreach (var channel in Channels)
            {
                if (used.Contains(channel)) continue;
                var matches = shapes[channel.ToString()];
                if (matches.Count() != 1) continue;
                var match = matches.First();
                if (!Mathf.Approximately(match.mesh.GetBlendShapeWeight(match.index), 100f))
                    Add(bindings, channel, match.mesh, match.name);
            }
        }

        private static void DrawBindings(SerializedProperty bindings, bool automatic)
        {
            for (int i = 0; i < bindings.arraySize; i++)
            {
                var row = bindings.GetArrayElementAtIndex(i);
                var channel = row.FindPropertyRelative("channel");
                if (automatic && channel.enumValueIndex < (int)Channel.Blink) continue;
                var renderer = row.FindPropertyRelative("renderer");
                var shape = row.FindPropertyRelative("shape");
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    row.isExpanded = EditorGUILayout.Foldout(row.isExpanded, $"{i + 1}   {channel.enumDisplayNames.ElementAtOrDefault(channel.enumValueIndex)}   {shape.stringValue}", true);
                    if (GUILayout.Button("移除", GUILayout.Width(48)))
                    {
                        bindings.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
                if (!row.isExpanded) continue;
                EditorGUI.BeginChangeCheck();
                var offset = automatic ? (int)Channel.Blink : 0;
                var selected = EditorGUILayout.Popup("语义", channel.enumValueIndex - offset, automatic ? Labels[offset..] : Labels);
                if (EditorGUI.EndChangeCheck()) channel.enumValueIndex = selected + offset;
                EditorGUILayout.PropertyField(renderer, new GUIContent("蒙皮网格"));
                var skin = renderer.objectReferenceValue as SkinnedMeshRenderer;
                if (skin && skin.sharedMesh)
                {
                    var mesh = skin.sharedMesh;
                    var names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
                    var index = Array.IndexOf(names, shape.stringValue);
                    var hint = string.IsNullOrEmpty(shape.stringValue) ? "请选择" : "未找到 " + shape.stringValue;
                    var choice = EditorGUILayout.Popup("形态键", index + 1, names.Prepend(hint).ToArray());
                    if (choice > 0) shape.stringValue = names[choice - 1];
                    if (choice > 0) EditorGUILayout.LabelField("初始权重", skin.GetBlendShapeWeight(choice - 1).ToString("0.##"));
                }
                EditorGUILayout.PropertyField(row.FindPropertyRelative("weight"), new GUIContent("目标权重"));
            }
            if (GUILayout.Button("添加绑定")) Add(bindings, automatic ? Channel.Blink : Channel.Happy, null, "");
        }
    }
}
