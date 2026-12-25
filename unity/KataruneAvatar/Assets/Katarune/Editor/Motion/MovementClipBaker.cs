using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    // Optional local test assets. Import only the two missing motions, never the demo scene or controllers.
    public static class MovementClipBaker
    {
        private const string Input = "Assets/KataruneLocal/MovementSource/";
        private const string Output = "Assets/KataruneLocal/Resources/MovementTest/";

        [MenuItem("Katarune/Bake local movement test clips")]
        public static void Bake()
        {
            const string model = Input + "CharacterModel.fbx";
            var importer = AssetImporter.GetAtPath(model) as ModelImporter;
            if (!importer) throw new FileNotFoundException(model);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(model).OfType<UnityEngine.Avatar>().First(a => a.isHuman && a.isValid);
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
            try
            {
                // Generic Mixamo curves must write transforms before Humanoid conversion.
                if (root.TryGetComponent<Animator>(out var animator)) UnityEngine.Object.DestroyImmediate(animator);
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var hips = root.GetComponentsInChildren<Transform>().Single(b => b.name == "mixamorig:Hips");
                if (hips.parent != root.transform) throw new InvalidDataException("Unexpected Mixamo root");
                Directory.CreateDirectory(Output);
                AssetDatabase.Refresh();
                using var handler = new HumanPoseHandler(avatar, root.transform);
                foreach (var name in new[] { "Dash", "Roll" })
                {
                    var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(Input + name + ".anim");
                    if (!source || source.length <= 0f) throw new InvalidDataException(name);
                    var pose = new HumanPose();
                    var curves = Enumerable.Range(0, HumanTrait.MuscleCount + 7).Select(_ => new AnimationCurve()).ToArray();
                    var count = Mathf.CeilToInt(source.length * 60);
                    var prior = Quaternion.identity;
                    for (var i = 0; i <= count; i++)
                    {
                        var time = source.length * i / count;
                        source.SampleAnimation(root, time);
                        handler.GetHumanPose(ref pose);
                        var q = pose.bodyRotation;
                        if (Quaternion.Dot(q, prior) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        prior = q;
                        // Movement is supplied by the rigidbody, only bake vertical displacement.
                        for (var j = 0; j < 3; j++) curves[j].AddKey(time, j == 1 ? pose.bodyPosition.y : 0f);
                        for (var j = 0; j < 4; j++) curves[j + 3].AddKey(time, q[j]);
                        for (var j = 0; j < pose.muscles.Length; j++) curves[j + 7].AddKey(time, pose.muscles[j]);
                    }
                    if (curves[1].keys.Max(k => k.value) - curves[1].keys.Min(k => k.value) < .02f)
                        throw new InvalidDataException("No vertical motion sampled in " + name + " hips=" + hips.localPosition);
                    var result = new AnimationClip { frameRate = 60, name = name };
                    var rootNames = new[] { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
                    for (var j = 0; j < curves.Length; j++)
                    {
                        var property = j < 7 ? rootNames[j] : HumanTrait.MuscleName[j - 7];
                        if (property.Contains(" Stretched") || property.Contains(" Spread"))
                            property = property.Replace("Left ", "LeftHand.").Replace("Right ", "RightHand.").Replace(' ', '.');
                        AnimationUtility.SetEditorCurve(result, EditorCurveBinding.FloatCurve("", typeof(Animator), property), curves[j]);
                    }
                    result.EnsureQuaternionContinuity();
                    if (!result.humanMotion || result.length <= 0f) throw new InvalidDataException(name);
                    AssetDatabase.CreateAsset(result, Output + name + ".anim");
                    Debug.Log($"Baked {name} {result.length:F3}s, pelvis {curves[1].keys.Min(k => k.value):F2}..{curves[1].keys.Max(k => k.value):F2}");
                }
                AssetDatabase.SaveAssets();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
