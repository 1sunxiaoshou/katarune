using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    // AnimatorOverrideController replaces clips only. Bake phase differences
    // at import time so the base graph remains the sole editable state machine.
    [ScriptedImporter(2, "groundoverride")]
    public sealed class GroundOverrideImporter : ScriptedImporter
    {
        [Serializable] private class Profile
        {
            public string baseController = "";
            public Period[] periods = {};
            public Edge[] overrides = {};
        }

        [Serializable] private class Period
        {
            public string key = "";
            public int frames = 0;
        }

        [Serializable] private class Edge
        {
            public string source = "", target = "";
            public float exitFrame = 0, entryFrame = 0;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var data = JsonUtility.FromJson<Profile>(File.ReadAllText(ctx.assetPath));
            var path = Path.GetDirectoryName(ctx.assetPath).Replace(Path.DirectorySeparatorChar, '/') + "/" + data.baseController + ".controller";
            ctx.DependsOnArtifact(path);
            var master = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!master) throw new InvalidDataException(path);
            var copies = new Dictionary<Object, Object>();
            foreach (var original in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var clone = (Object)Activator.CreateInstance(original.GetType());
                EditorUtility.CopySerialized(original, clone);
                copies.Add(original, clone);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out _, out long id);
                ctx.AddObjectToAsset(id.ToString(), clone);
            }
            // Relink subassets, including the synchronized layer's motion table.
            foreach (var clone in copies.Values)
            {
                using var serialized = new SerializedObject(clone);
                var prop = serialized.GetIterator();
                while (prop.Next(true))
                    if (prop.propertyType == SerializedPropertyType.ObjectReference &&
                        prop.objectReferenceValue && copies.TryGetValue(prop.objectReferenceValue, out var local))
                        prop.objectReferenceValue = local;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            var graph = (AnimatorController)copies[master];
            graph.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            var periods = data.periods.ToDictionary(p => p.key, p => p.frames);
            foreach (var clip in copies.Values.OfType<AnimationClip>())
            {
                var key = clip.name.Split('/')[^1].Split('+')[0];
                if (!periods.TryGetValue(key, out var frames)) continue;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.stopTime = frames / clip.frameRate;
                AnimationUtility.SetEditorCurve(clip, AnimationUtility.GetCurveBindings(clip).Single(),
                    AnimationCurve.Constant(0f, settings.stopTime, 0f));
                AnimationUtility.SetAnimationClipSettings(clip, settings);
            }
            var states = graph.layers[0].stateMachine.states.ToDictionary(s => s.state.tag, s => s.state);
            foreach (var edge in data.overrides)
            {
                var source = states[edge.source];
                var target = states[edge.target];
                var edges = source.transitions.Where(t => t.destinationState == target).ToArray();
                if (edges.Length == 0) throw new InvalidDataException(edge.source + " -> " + edge.target);
                foreach (var t in edges)
                {
                    t.exitTime = edge.exitFrame / Frames(source);
                    t.offset = edge.entryFrame / Frames(target);
                    t.name = $"{source.name}  F{edge.exitFrame:0.###} > {target.name}  F{edge.entryFrame:0.###}";
                }
            }
            ctx.SetMainObject(graph);
        }

        private static float Frames(AnimatorState state) =>
            state.motion.averageDuration * ((AnimationClip)state.motion).frameRate;
    }
}
