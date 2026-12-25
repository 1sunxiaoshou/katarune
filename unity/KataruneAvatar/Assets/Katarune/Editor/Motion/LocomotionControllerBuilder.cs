using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public static class LocomotionControllerBuilder
    {
        private const string Path = "Assets/Katarune/Resources/" + LocomotionController.Resource + ".controller";

        [MenuItem("Katarune/Generate locomotion controller")]
        public static void Generate()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Path);
            if (controller)
            {
                if (!AssetDatabase.MakeEditable(Path)) throw new IOException(Path);
                controller.layers = System.Array.Empty<AnimatorControllerLayer>();
                controller.parameters = System.Array.Empty<AnimatorControllerParameter>();
                foreach (var child in AssetDatabase.LoadAllAssetsAtPath(Path))
                    if (child && child != controller) Object.DestroyImmediate(child, true);
                controller.AddLayer("Base Layer");
            }
            else controller = AnimatorController.CreateAnimatorControllerAtPath(Path);

            var machine = controller.layers[0].stateMachine;
            controller.AddParameter(LocomotionController.Request, AnimatorControllerParameterType.Int);
            int index = 0;
            foreach (var (key, name) in LocomotionController.States)
            {
                var state = machine.AddState(name, new Vector3(300 + 260 * (index % 3), 90 * (index / 3)));
                if (index == 0) machine.defaultState = state;
                var normal = Branch(controller, key);
                if (PackageMotionInstance.Selector(key) is { } parameter)
                {
                    var id = "@" + parameter;
                    controller.AddParameter(id, AnimatorControllerParameterType.Float);
                    var tree = new BlendTree { name = name, blendType = BlendTreeType.Simple1D,
                        blendParameter = id, useAutomaticThresholds = false };
                    AssetDatabase.AddObjectToAsset(tree, controller);
                    tree.AddChild(normal, 0f);
                    tree.AddChild(Branch(controller, key + "+Mirror"), 1f);
                    state.motion = tree;
                }
                else state.motion = normal;
                var edge = machine.AddAnyStateTransition(state);
                edge.hasExitTime = false;
                edge.hasFixedDuration = true;
                edge.duration = LocomotionController.DefaultBlendSeconds;
                edge.canTransitionToSelf = false;
                edge.interruptionSource = TransitionInterruptionSource.SourceThenDestination;
                edge.orderedInterruption = false;
                edge.AddCondition(AnimatorConditionMode.Equals, ++index, LocomotionController.Request);
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        // Stable clip identities allow runtime packages to share one controller without
        // serializing any character assets or coupling the two skeletons.
        private static AnimationClip Branch(AnimatorController owner, string key)
        {
            var clip = new AnimationClip { name = key, frameRate = 60 };
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Transform),
                "m_LocalPosition.x"), AnimationCurve.Constant(0, 1, 0));
            AssetDatabase.AddObjectToAsset(clip, owner);
            return clip;
        }
    }
}
