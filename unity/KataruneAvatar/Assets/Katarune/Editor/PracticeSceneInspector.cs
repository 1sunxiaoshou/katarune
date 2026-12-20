using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    [CustomEditor(typeof(PracticeSceneController))]
    public sealed class PracticeSceneInspector : UnityEditor.Editor
    {
        [MenuItem("Katarune/练习场/打开练习场并选择控制器")]
        private static void OpenCourt()
        {
            const string path = "Assets/Scenes/MovementRange.unity";
            var controller = Object.FindFirstObjectByType<PracticeSceneController>();
            if (!controller)
            {
                if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(path);
                controller = Object.FindFirstObjectByType<PracticeSceneController>();
            }
            if (controller) Selection.activeGameObject = controller.gameObject;
        }

        private void Field(string key, string label) =>
            EditorGUILayout.PropertyField(serializedObject.FindProperty(key), new GUIContent(label));

        private static void Heading(string label)
        {
            EditorGUILayout.Space(7);
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        }

        public override void OnInspectorGUI()
        {
            var practice = (PracticeSceneController)target;
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                EditorGUI.BeginChangeCheck();
                Field("character", "测试人物");
                if (EditorGUI.EndChangeCheck())
                {
                    serializedObject.ApplyModifiedProperties();
                    Undo.RecordObject(practice, "选择练习角色");
                    practice.ResetSpeeds();
                    EditorUtility.SetDirty(practice);
                    serializedObject.Update();
                }
                if (GUILayout.Button("在 Project 中定位人物 Prefab"))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(practice.PrefabPath);
                    if (asset) EditorGUIUtility.PingObject(asset);
                    else Debug.LogWarning("尚未导入 " + practice.PrefabPath);
                }
                Field("spawnPoint", "出生点");
                Field("previewCamera", "预览相机");
                Field("court", "场地");
            }
            if (!practice.PackageReady)
                EditorGUILayout.HelpBox("缺少本地人物包，请先在项目根目录执行 npm run build:characters", MessageType.Warning);
            else EditorGUILayout.HelpBox("点击 Play 测试，Esc 释放鼠标。点击 Game 继续。运行中调参不会保存到人物包。", MessageType.Info);

            Heading("移动与跳跃");
            Field("walk", "步行速度 (m/s)");
            Field("run", "跑步速度 (m/s)");
            Field("sprint", "持续冲刺 (m/s)");
            if (GUILayout.Button("恢复当前体形的默认速度"))
            {
                serializedObject.ApplyModifiedProperties();
                Undo.RecordObject(practice, "恢复体形速度");
                practice.ResetSpeeds();
                EditorUtility.SetDirty(practice);
                serializedObject.Update();
            }
            Field("jumpHeight", "跳跃高度 (m)");
            Field("gravity", "重力大小 (m/s²)");
            if (EditorApplication.isPlaying && practice.Motor && practice.Motor.PracticeProfile)
            {
                Heading("角色转向（运行时）");
                using var profile = new SerializedObject(practice.Motor.PracticeProfile);
                void TurnField(string key, string label) =>
                    EditorGUILayout.PropertyField(profile.FindProperty(key), new GUIContent(label));
                TurnField(nameof(RoomMovementProfile.targetRotationReachTime), "方向键转身时间 (s)");
                TurnField(nameof(RoomMovementProfile.dashRotationTime), "突进起步平滑时间 (s)");
                profile.ApplyModifiedProperties();
            }
            Heading("刹车与降速");
            Field("brakeInertia", "惯性倍率");
            Field("brakePlayback", "刹车动画播放倍率");
            Field("brakeBlendSeconds", "混合时间 (s)");
            Heading("镜头与渲染");
            Field("distance", "相机最远距离 (m)");
            Field("fieldOfView", "垂直视野 (°)");
            Field("kaze", "Kaze 基准渲染");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("kaze").boolValue))
                Field("postProcess", "Kaze 后处理");
            Heading("调试显示");
            Field("showVelocity", "实际速度");
            Field("showAnimation", "动作和状态机");
            Field("showCollider", "角色胶囊 (Gizmos)");
            Field("showFootIK", "脚部 IK 目标 (Gizmos)");
            serializedObject.ApplyModifiedProperties();
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        private static void DrawPractice(PracticeSceneController practice, GizmoType _)
        {
            var motor = practice.Motor;
            if (!motor) return;
            using var scope = new Handles.DrawingScope(Color.cyan);
            if (practice.showCollider)
            {
                var capsule = motor.PracticeCapsule;
                var centre = capsule.transform.TransformPoint(capsule.center);
                var extent = Vector3.up * Mathf.Max(0, capsule.height * .5f - capsule.radius);
                foreach (int sign in new[] { -1, 1 })
                {
                    var p = centre + extent * sign;
                    Handles.DrawWireDisc(p, Vector3.up, capsule.radius);
                    Handles.DrawWireArc(p, Vector3.right, Vector3.forward, -180 * sign, capsule.radius);
                    Handles.DrawWireArc(p, Vector3.forward, Vector3.right, 180 * sign, capsule.radius);
                    foreach (var axis in new[] { Vector3.forward, Vector3.right })
                    {
                        var at = centre + axis * (capsule.radius * sign);
                        Handles.DrawLine(at - extent, at + extent);
                    }
                }
            }
            if (practice.showFootIK && motor.PracticeFeet != null)
                foreach (var t in new[] { motor.PracticeFeet.LeftTarget, motor.PracticeFeet.RightTarget })
                    if (t) Handles.SphereHandleCap(0, t.position, Quaternion.identity, .075f, EventType.Repaint);
        }
    }
}
