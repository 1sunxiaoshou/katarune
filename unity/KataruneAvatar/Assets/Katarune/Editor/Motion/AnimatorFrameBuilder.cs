using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static class AnimatorFrameBuilder
    {
        [MenuItem("Katarune/Configure Animator frame sampling")]
        public static void Generate()
        {
            const string folder = "Assets/Katarune/Resources/";
            foreach (var guid in AssetDatabase.FindAssets("t:AnimatorController", new[] { folder + "Ground" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".controller")) continue;
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                foreach (var item in controller.layers[0].stateMachine.states)
                {
                    item.state.timeParameterActive = false;
                    item.state.timeParameter = "";
                    EditorUtility.SetDirty(item.state);
                }
                for (int i = controller.parameters.Length - 1; i >= 0; i--)
                    if (controller.parameters[i].name.StartsWith(AnimatorFrame.Parameter + "/"))
                        controller.RemoveParameter(i);
                EditorUtility.SetDirty(controller);
            }
            const string template = folder + AnimatorFrame.Resource + ".controller";
            if (!AssetDatabase.LoadAssetAtPath<AnimatorController>(template))
            {
                var controller = AnimatorController.CreateAnimatorControllerAtPath(template);
                var state = controller.layers[0].stateMachine.AddState(AnimatorFrame.Resource);
                var slot = new AnimationClip { name = AnimatorFrame.Resource };
                AnimationUtility.SetEditorCurve(slot, EditorCurveBinding.FloatCurve("", typeof(Transform),
                    "m_LocalPosition.x"), AnimationCurve.Constant(0, 1, 0));
                AssetDatabase.AddObjectToAsset(slot, controller);
                state.motion = slot;
                Bind(controller, state, AnimatorFrame.Parameter);
            }
            AssetDatabase.SaveAssets();
        }

        private static void Bind(AnimatorController controller, AnimatorState state, string name)
        {
            if (!controller.parameters.Any(p => p.name == name))
                controller.AddParameter(name, AnimatorControllerParameterType.Float);
            state.timeParameter = name;
            state.timeParameterActive = true;
            EditorUtility.SetDirty(state);
            EditorUtility.SetDirty(controller);
        }
    }
}
