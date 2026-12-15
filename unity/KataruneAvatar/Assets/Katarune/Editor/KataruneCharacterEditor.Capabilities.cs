using System;
using System.IO;
using System.Linq;
using UniVRM10;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public sealed partial class KataruneCharacterEditor
    {
        private string _filter = "";
        private string _manifestPath;
        private string _manifestError;
        private static readonly string[] Kinds = { "全部", "动作", "演出", "表情" };
        private int _kind;

        private void DrawCapabilities(KataruneCharacter config, Vrm10Instance vrm)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("人物能力声明", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("useCapabilities"),
                new GUIContent("启用逐项授权", "关闭后恢复旧包规则，允许非待机动作、演出和预设情绪。"));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("从清单同步动作与演出…")) EditManifest(config, false);
                using (new EditorGUI.DisabledScope(!config.useCapabilities || !vrm))
                    if (GUILayout.Button("另存 VRM 清单…")) EditManifest(config, true);
            }
            if (_manifestError != null) EditorGUILayout.HelpBox(_manifestError, MessageType.Error);
            if (!config.useCapabilities)
            {
                EditorGUILayout.HelpBox("旧包模式会开放所有非待机动作、演出和支持的预设表情。启用逐项授权后，未勾选项不提供给 AI。", MessageType.Warning);
                return;
            }

            var actions = serializedObject.FindProperty("actions");
            var expressions = serializedObject.FindProperty("expressions");
            EditorGUILayout.HelpBox("同步保留同标识、同类型的编辑，移除清单中已删除的动作。待机不参与授权。表情使用一个形态键或已有 VRM 表情，强度 100%。", MessageType.Info);
            _kind = GUILayout.Toolbar(_kind, Kinds);
            _filter = EditorGUILayout.TextField("搜索标识或名称", _filter);
            for (var i = 0; i < actions.arraySize; i++)
            {
                var row = actions.GetArrayElementAtIndex(i);
                var kind = row.FindPropertyRelative("kind").stringValue == "performance" ? 2 : 1;
                if (!Visible(row, kind)) continue;
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                DrawEntry(row, kind);
            }
            if (_kind != 0 && _kind != 3) return;
            for (var i = 0; i < expressions.arraySize; i++)
            {
                var item = expressions.GetArrayElementAtIndex(i);
                var row = item.FindPropertyRelative("expression");
                if (!Visible(row, 3)) continue;
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                DrawEntry(row, 3);
                if (!row.isExpanded) continue;
                var source = row.FindPropertyRelative("source");
                if (vrm && vrm.Vrm)
                    ChooseSource(source, "VRM 表情", UniVrmAvatarDriver.ReadExpressions(vrm, out _)
                        .Where(UniVrmAvatarDriver.CanDeclare).Select(k => k.Name).OrderBy(n => n).ToArray());
                else if (!vrm)
                {
                    var renderer = item.FindPropertyRelative("renderer");
                    EditorGUILayout.PropertyField(renderer, new GUIContent("蒙皮网格"));
                    var skin = renderer.objectReferenceValue as SkinnedMeshRenderer;
                    if (skin && skin.sharedMesh)
                        ChooseSource(source, "形态键", Enumerable.Range(0, skin.sharedMesh.blendShapeCount)
                            .Select(skin.sharedMesh.GetBlendShapeName).ToArray());
                }
                if (GUILayout.Button("移除此表情"))
                {
                    expressions.DeleteArrayElementAtIndex(i);
                    break;
                }
            }
            if (GUILayout.Button("添加自定义表情"))
            {
                _filter = "";
                var item = expressions.GetArrayElementAtIndex(expressions.arraySize++);
                item.FindPropertyRelative("renderer").objectReferenceValue = null;
                var row = item.FindPropertyRelative("expression");
                foreach (var field in new[] { "key", "name", "description", "source" })
                    row.FindPropertyRelative(field).stringValue = "";
                row.FindPropertyRelative("allowAi").boolValue = false;
                row.isExpanded = true;
            }
        }

        private bool Visible(SerializedProperty row, int kind) => (_kind == 0 || _kind == kind) &&
            (row.FindPropertyRelative("name").stringValue.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
             row.FindPropertyRelative("key").stringValue.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0);

        private static void DrawEntry(SerializedProperty row, int kind)
        {
            var key = row.FindPropertyRelative("key");
            var label = row.FindPropertyRelative("name");
            var allowed = row.FindPropertyRelative("allowAi");
            using (new EditorGUILayout.HorizontalScope())
            {
                row.isExpanded = EditorGUILayout.Foldout(row.isExpanded,
                    $"{Kinds[kind]}   {label.stringValue}   {key.stringValue}", true);
                allowed.boolValue = GUILayout.Toggle(allowed.boolValue, "允许 AI 调用", GUILayout.Width(100));
            }
            if (!row.isExpanded) return;
            using (new EditorGUI.DisabledScope(kind != 3))
                EditorGUILayout.PropertyField(key, new GUIContent("稳定标识"));
            EditorGUILayout.PropertyField(label, new GUIContent("名称"));
            EditorGUILayout.PropertyField(row.FindPropertyRelative("description"), new GUIContent("用途说明"));
        }

        private static void ChooseSource(SerializedProperty source, string label, string[] names)
        {
            var index = Array.IndexOf(names, source.stringValue);
            var hint = string.IsNullOrEmpty(source.stringValue) ? "请选择" : "找不到 " + source.stringValue;
            var selected = EditorGUILayout.Popup(label, index + 1, names.Prepend(hint).ToArray());
            if (selected > 0) source.stringValue = names[selected - 1];
        }

        private void EditManifest(KataruneCharacter config, bool export)
        {
            serializedObject.ApplyModifiedProperties();
            _manifestError = null;
            try
            {
                var path = export && File.Exists(_manifestPath) ? _manifestPath :
                    EditorUtility.OpenFilePanel("选择人物包清单", "", "json");
                if (string.IsNullOrEmpty(path)) return;
                var manifest = CharacterManifest.Read(path);
                if (export)
                {
                    CharacterPrefab.Validate(config.gameObject);
                    manifest.PrepareVrmExport(config);
                    var destination = EditorUtility.SaveFilePanel("保存人物包清单", Path.GetDirectoryName(path), "manifest", "json");
                    if (!string.IsNullOrEmpty(destination)) File.WriteAllText(destination, manifest.ToString());
                }
                else
                {
                    Undo.RecordObject(config, "同步人物能力");
                    manifest.Sync(config);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(config);
                    EditorUtility.SetDirty(config);
                    _manifestPath = path;
                }
            }
            catch (Exception error) { _manifestError = error.Message; }
            finally { serializedObject.Update(); }
        }
    }
}
