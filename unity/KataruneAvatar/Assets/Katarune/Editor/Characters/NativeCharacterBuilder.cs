using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UniHumanoid;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;

namespace Katarune.Avatar.Editor
{
    public static partial class NativeCharacterBuilder
    {
        private const string Root = "Assets/KataruneLocal/PrefabCharacters/";
        // Optional offline FBX converter. The authored prefab and original-avatar builders
        // are independent of this input catalog.
        private sealed class Sample
        {
            public string id, model, type;
            public bool floating, openEyeSockets, skinOnFourthBand;
            public JArray actions;
            public JToken Action(string key) => actions.FirstOrDefault(a => (string)a["key"] == key);
        }

        private static Sample[] Models = Array.Empty<Sample>();

        private static Sample[] ReadRoster()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            var path = Path.Combine(source ?? "", "nativeRoster.json");
            var ids = new HashSet<string> { "default", "desktop", "girl", "loli", "lady" };
            var models = new List<Sample>();
            foreach (var row in JArray.Parse(File.ReadAllText(path)))
            {
                string id = (string)row["id"], model = (string)row["model"];
                if (!Regex.IsMatch(id ?? "", @"\A[a-z][a-z0-9-]{0,39}\z") ||
                    !ids.Add(id) || !Regex.IsMatch(model ?? "", @"\AAvatar_(Girl|Lady|Loli)_[A-Za-z0-9_]+\z"))
                    throw new InvalidDataException("素材目录中的角色标识无效。");
                models.Add(new Sample { id = id, model = model, type = model.Split('_')[1],
                    floating = (bool?)row["floating"] ?? false, openEyeSockets = (bool?)row["openEyeSockets"] ?? false,
                    skinOnFourthBand = (bool?)row["skinOnFourthBand"] ?? false, actions = (JArray)row["actions"] ?? new JArray() });
            }
            if (models.Count == 0) throw new InvalidDataException("素材目录中的角色清单为空。");
            return models.ToArray();
        }

        private static bool HasModel(string id) => Models.Any(m => m.id == id);

        internal static void BindOriginalFace(KataruneCharacter config, bool requirePupilMesh = false)
        {
            var meshes = config.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            // Animator.Rebind clears imported blend shape weights. Restore the original neutral pose
            // when binding the face so prefab builds and local previews use the same initial state.
            foreach (var skin in meshes)
            {
                if (!skin.sharedMesh) continue;
                for (var i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                    if (skin.sharedMesh.GetBlendShapeName(i).EndsWith("_Default", StringComparison.Ordinal))
                        skin.SetBlendShapeWeight(i, 100f);
            }
            var bindings = new List<KataruneCharacter.Binding>();
            var original = config.GetComponent<OriginalAvatarBinding>();
            var head = original.GetBone(HumanBodyBones.Head);
            var pupil = meshes.SingleOrDefault(m => m.name == "Pupil");
            var lids = meshes.Single(m => m.name == "Face_Eye");
            var mouth = meshes.Single(m => m.name == "Face");
            var brows = meshes.Single(m => m.name == "Brow");
            if (requirePupilMesh && !pupil)
                throw new InvalidDataException("缺少 Pupil 蒙皮网格。");

            Transform Pivot(string side)
            {
                var pivot = head.Find($"+EyeBone {side} A01");
                var skin = pivot ? pivot.Find($"+EyeBone {side} A02") : null;
                if (pupil)
                {
                    if (!skin || !pupil.bones.Contains(skin))
                        throw new InvalidDataException($"瞳孔蒙皮与眼骨链不匹配 ({side})。");
                    return pivot;
                }
                if (pivot && skin && (lids.bones.Contains(skin) || mouth.bones.Contains(skin)))
                    return pivot;
                if (pivot) return pivot;
                throw new InvalidDataException($"缺少眼骨节点 +EyeBone {side} A01。");
            }
            config.leftEyePivot = Pivot("L");
            config.rightEyePivot = Pivot("R");
            config.absolutePoseDefaults = new[] {
                new KataruneCharacter.ShapeTarget { renderer = brows, shape = "Brow_Default" },
                new KataruneCharacter.ShapeTarget { renderer = lids, shape = "Eye_Default" },
                new KataruneCharacter.ShapeTarget { renderer = mouth, shape = "Mouth_Default" }
            };
            void Add(Channel channel, SkinnedMeshRenderer mesh, string shape, float weight) =>
                bindings.Add(new KataruneCharacter.Binding { channel = channel, renderer = mesh, shape = shape, weight = weight });
            Add(Channel.Blink, lids, "Eye_WinkA_L", 100);
            Add(Channel.Blink, lids, "Eye_WinkA_R", 100);
            Add(Channel.Aa, mouth, "Mouth_A01", 100);
            Add(Channel.Ih, mouth, "Mouth_Open01", 100);
            Add(Channel.Ou, mouth, "Mouth_A01", 20);
            Add(Channel.Ou, mouth, "Mouth_Open01", 80);
            Add(Channel.Ee, mouth, "Mouth_A01", 40);
            Add(Channel.Ee, mouth, "Mouth_Open01", 60);
            Add(Channel.Oh, mouth, "Mouth_A01", 70);
            Add(Channel.Oh, mouth, "Mouth_Open01", 30);
            config.bindings = bindings.ToArray();
            config.ValidateBindings(false);
        }

        // Only the local sample set uses these mutually exclusive default poses.
        // Never guess by substring or change an artist's saved bindings.
        internal static void BindSampleFace(KataruneCharacter config)
        {
            var meshes = config.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var bindings = new List<KataruneCharacter.Binding>();
            void Pose(Channel channel, string rest, params string[] shapes)
            {
                var candidates = meshes.Where(r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex(rest) >= 0 &&
                    shapes.All(s => r.sharedMesh.GetBlendShapeIndex(s) >= 0)).ToArray();
                if (candidates.Length != 1) return;
                var mesh = candidates[0];
                float Weight(string name) => mesh.GetBlendShapeWeight(mesh.sharedMesh.GetBlendShapeIndex(name));
                if (!Mathf.Approximately(Weight(rest), 100f) || shapes.Any(s => !Mathf.Approximately(Weight(s), 0f))) return;
                bindings.Add(new KataruneCharacter.Binding { channel = channel, renderer = mesh, shape = rest, weight = 0 });
                foreach (var shape in shapes)
                    bindings.Add(new KataruneCharacter.Binding { channel = channel, renderer = mesh, shape = shape, weight = 100 });
            }
            Pose(Channel.Blink, "Eye_Default", "Eye_WinkA_L", "Eye_WinkA_R");
            Pose(Channel.Happy, "Brow_Default", "Brow_Smily_L", "Brow_Smily_R");
            Pose(Channel.Happy, "Mouth_Default", "Mouth_Smile01");
            Pose(Channel.Angry, "Brow_Default", "Brow_Angry_L", "Brow_Angry_R");
            Pose(Channel.Sad, "Brow_Default", "Brow_Trouble_L", "Brow_Trouble_R");
            Pose(Channel.Surprised, "Brow_Default", "Brow_Up_L", "Brow_Up_R");
            Pose(Channel.Aa, "Mouth_Default", "Mouth_A01");
            config.bindings = bindings.ToArray();
        }

        private static readonly Dictionary<string,string> Motions = new()
        {
            ["idle"]="Standby", ["walk"]="WalkCycle", ["run"]="RunCycle", ["sprint"]="SprintCycle",
            ["run-start"]="RunBS", ["sprint-start"]="SprintBS", ["run-to-walk"]="RunToWalk",
            ["sprint-to-run"]="SprintToRun", ["turn-left"]="TurnL", ["walk-stop-left"]="WalkStopL",
            ["run-stop-left"]="RunStopL", ["sprint-stop-left"]="SprintStopL", ["jump"]="Jump",
            ["jump-walk"]="JumpForWalkL", ["jump-run"]="JumpForRunL", ["jump-sprint"]="JumpForSprintL",
            ["land-low"]="FallToGroundL", ["land-high"]="FallToGroundH", ["land-run"]="FallToGroundRunBS",
            ["land-sprint"]="FallToGroundSprintBS", ["roll"]="FallToGroundRunBSH",
            ["walk-rise"]="WalkUpHill5D", ["walk-descent"]="WalkDownHill5D",
            ["run-rise"]="RunUpHill5D", ["run-descent"]="RunDownHill50D",
            ["walk-uphill"]="WalkUpHill60D", ["walk-downhill"]="WalkDownHill60D",
            ["run-uphill"]="RunUpHill60D", ["run-downhill"]="RunDownHill60D"
        };
        // Additional NormalMove body clips can be previewed independently of
        // water, flight or ledge traversal support in the current room motor.
        private static readonly Dictionary<string,(string clip, bool loop)> Additional = new()
        {
            ["fall-loop"]=("DropDown",true),
            ["sit-down"]=("Sit01BSF",false), ["sit-idle"]=("Sit01Loop",true), ["sit-up"]=("Sit01UpF",false),
            ["step-low"]=("JumpUpstairsLowL",false), ["step-high"]=("JumpUpstairsHighL",false),
            ["ledge-medium"]=("ClimbToStandbyM",false), ["ledge-high"]=("ClimbToStandbyH",false),
            ["ledge-slope"]=("ClimbToStandbyHillH",false),
            ["wall-ready"]=("JumpOnWallPA",false), ["wall-grab"]=("JumpOnWallPB",false),
            ["wall-jump"]=("JumpOffWall",false), ["wall-slip-front"]=("ClimbSlipWallF",true),
            ["wall-slip-back"]=("ClimbSlipWallB",true),
            ["climb-start-a"]=("StandbyToClimbPA",false), ["climb-start-b"]=("StandbyToClimbPB",false),
            ["climb-up"]=("ClimbU",true), ["climb-down"]=("ClimbD",true),
            ["climb-left"]=("ClimbL",true), ["climb-right"]=("ClimbR",true),
            ["climb-idle-up"]=("ClimbIdleU",true), ["climb-idle-down"]=("ClimbIdleD",true),
            ["climb-idle-left"]=("ClimbIdleL",true), ["climb-idle-middle"]=("ClimbIdleLM",true),
            ["climb-dash-up"]=("ClimbDashU",false), ["climb-dash-left"]=("ClimbDashL",false),
            ["climb-dash-diagonal"]=("ClimbDashLU",false),
            ["glide-start"]=("FlyStart",false), ["glide"]=("FlyNormal",true),
            ["glide-fast"]=("FlyFast",true), ["glide-slow"]=("FlySlow",true),
            ["glide-left"]=("FlyTurnL",true), ["glide-right"]=("FlyTurnR",true),
            ["swim-idle"]=("SwimStandby",true), ["swim-forward"]=("SwimF",true),
            ["swim-left"]=("SwimL",true), ["swim-right"]=("SwimR",true),
            ["swim-dash"]=("SwimDash",true), ["swim-dash-left"]=("SwimDashL",true),
            ["swim-dash-right"]=("SwimDashR",true), ["swim-jump"]=("SwimJump",false),
            ["swim-fall"]=("SwimJumpDrop",true), ["swim-entry"]=("SwimJumpToWater",false),
            ["dive-entry"]=("DiveJumpToWater",false)
        };

        internal static IEnumerable<(string key, string suffix, bool loop)> BodyMotionSlots()
        {
            foreach (var item in Motions) yield return (item.Key, item.Value, Loop(item.Key));
            foreach (var item in Additional) yield return (item.Key, item.Value.clip, item.Value.loop);
        }

        private static readonly (string actionKey, string slotKey, string suffix)[] InteractiveSlots =
        {
            ("greet", "greet", "Greet01"),
            ("nod", "nod", "Nod01"),
            ("shake-head", "shake-head", "ShakeHead01"),
            ("talk-gesture", "talk-gesture", "Talk03"),
            ("clap", "clap", "Clap01"),
            ("encourage", "encourage", "Encourage01"),
            ("talk", "talk-enter", "Chat01BS"), ("talk", "talk", "Chat01Loop"), ("talk", "talk-exit", "Chat01AS"),
            ("think", "think-enter", "Think01BS"), ("think", "think", "Think01Loop"), ("think", "think-exit", "Think01AS"),
            ("cheer", "cheer-enter", "Cheer01BS"), ("cheer", "cheer", "Cheer01Loop"), ("cheer", "cheer-exit", "Cheer01AS"),
            ("confused", "confused-enter", "Confuse01BS"), ("confused", "confused", "Confuse01Loop"), ("confused", "confused-exit", "Confuse01AS"),
            ("shrug", "shrug-enter", "Shrug01BS"), ("shrug", "shrug", "Shrug01Loop"), ("shrug", "shrug-exit", "Shrug01AS"),
            ("point", "point-enter", "PointF01BS"), ("point", "point", "PointF01Loop"), ("point", "point-exit", "PointF01AS"),
            ("akimbo", "akimbo-enter", "Akimbo01BS"), ("akimbo", "akimbo", "Akimbo01Loop"), ("akimbo", "akimbo-exit", "Akimbo01AS"),
            ("hold-arms", "hold-arms-enter", "HoldArm01BS"), ("hold-arms", "hold-arms", "HoldArm01Loop"), ("hold-arms", "hold-arms-exit", "HoldArm01AS"),
            ("afraid", "afraid-enter", "Afraid01BS"), ("afraid", "afraid", "Afraid01Loop"), ("afraid", "afraid-exit", "Afraid01AS"),
            ("downcast", "downcast-enter", "Downcast01BS"), ("downcast", "downcast", "Downcast01Loop"), ("downcast", "downcast-exit", "Downcast01AS"),
            ("alert", "alert-enter", "Alert01BS"), ("alert", "alert", "Alert01Loop"), ("alert", "alert-exit", "Alert01AS"),
            ("read", "read-enter", "PersonalRead01BS"), ("read", "read", "PersonalRead01Loop"), ("read", "read-exit", "PersonalRead01AS"),
            ("whisper", "whisper-enter", "Whisper01BS"), ("whisper", "whisper", "Whisper01Loop"), ("whisper", "whisper-exit", "Whisper01AS"),
            ("point-left", "point-left-enter", "PointL01BS"), ("point-left", "point-left", "PointL01Loop"), ("point-left", "point-left-exit", "PointL01AS"),
            ("point-right", "point-right-enter", "PointR01BS"), ("point-right", "point-right", "PointR01Loop"), ("point-right", "point-right-exit", "PointR01AS"),
        };

        internal static IEnumerable<(string actionKey, string slotKey, string suffix)> InteractiveMotionSlots() => InteractiveSlots;

        // Only explicit Replace tracks occupy the base layer. A same-named
        // accessory track in the synced layer cannot replace a Humanoid clip.
        internal static string Replacement(string name) => name switch
        {
            "WalkCycle" => "Walk", "RunCycle" => "Run", "SprintCycle" => "Sprint",
            "WalkStopL" => "WalkToIdleL", "RunStopL" => "RunToIdleL", "SprintStopL" => "SprintToIdleL",
            "RunBS" => "WalkToRun", "FallToGroundRunBS" => "FallToGroundRun",
            "FallToGroundRunBSH" => "FallToGroundRunHard", "FallToGroundSprintBS" => "FallToGroundSprint",
            "JumpForWalkL" or "JumpForRunL" or "JumpForSprintL" => name[..^1],
            _ => name
        };

        private static void Stage(string file, string dest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            if (!File.Exists(dest) || File.GetLastWriteTimeUtc(file) != File.GetLastWriteTimeUtc(dest))
                File.Copy(file, dest, true);
        }

        private static Dictionary<string,Dictionary<string,string>> Import(HashSet<(string, string)> segments)
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Set KATARUNE_CHARACTER_SOURCE");
            var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            foreach (var sample in Models)
            {
                var (id, name) = (sample.id, sample.model);
                var fbx = files.Single(f => Path.GetFileName(f) == name + ".fbx");
                Stage(fbx, Root + id + "/model.fbx");
                var standby = files.SingleOrDefault(f => Path.GetFileName(f) == "Ani_" + name + "_Standby.anim");
                if (standby != null) Stage(standby, Root + id + "/accessory-standby.anim");
                foreach (var png in Directory.GetFiles(Path.GetDirectoryName(fbx), "*.png", SearchOption.TopDirectoryOnly))
                {
                    var tex = Path.GetFileNameWithoutExtension(png).Split("_Tex_").Last();
                    if (tex.EndsWith("_Diffuse") || tex.EndsWith("_Lightmap") || tex.EndsWith("_Normalmap") || tex.EndsWith("_Shadow_Ramp") ||
                        tex is "Pupil_Blend_Ramp" or "Pupil_Packed_Ramp" or "Pupil_Matcap_Mask" or "Specular_Ramp" or "FaceLightmap" or "FaceSDF" or "Face_Shadow" or "Face01_Shadow" or "MetalMap")
                        Stage(png, Root + id + "/" + tex + ".png");
                }
            }
            var clips = files.Where(f => f.EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
                .ToLookup(f => Path.GetFileNameWithoutExtension(f));
            var selections = new Dictionary<string,Dictionary<string,string>>();
            // Build every body type once, even when all sampled characters override a slot.
            foreach (var type in Enum.GetNames(typeof(PrefabLocomotion.Form)))
            {
                var selected = selections[type] = new Dictionary<string,string>();
                void Select(string key, string name, bool required)
                {
                    var file = clips["Ani_Avatar_" + type + "_" + name].SingleOrDefault();
                    if (file == null)
                    {
                        if (required) throw new FileNotFoundException("Missing " + type + "/" + name);
                        Debug.LogWarning($"NATIVE {type} missing optional {name}");
                        return;
                    }
                    Stage(file, Root + type + "/" + key + ".anim");
                    selected.Add(key, type);
                }
                foreach (var pair in Motions) Select(pair.Key, pair.Value, true);
                foreach (var pair in Additional) Select(pair.Key, pair.Value.clip, false);
            }
            foreach (var sample in Models)
            {
                var (id, model, type) = (sample.id, sample.model, sample.type);
                var selected = selections[id] = new Dictionary<string, string>(selections[type]);
                void Replace(string key, string name)
                {
                    var replacement = clips["Ani_" + model + "_Replace_" + Replacement(name)].SingleOrDefault();
                    if (replacement == null) return;
                    Stage(replacement, Root + id + "/" + key + ".anim");
                    selected[key] = id;
                }
                foreach (var pair in Motions) Replace(pair.Key, pair.Value);
                foreach (var pair in Additional) Replace(pair.Key, pair.Value.clip);
                foreach (var gait in new[] { "Walk", "Run", "Sprint" })
                    Replace(gait.ToLowerInvariant() + "-stop-right", gait + "ToIdleR");
                Replace("step-low-right", "JumpUpstairsLowR");
                Replace("step-high-right", "JumpUpstairsHighR");
                StageSignatureClips(clips, sample, selected, segments);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return selections;
        }

        private static void Save(UnityEngine.Object asset, string path)
        {
            var previous = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (previous == null) AssetDatabase.CreateAsset(asset, path);
            else
            {
                EditorUtility.CopySerialized(asset, previous);
                EditorUtility.SetDirty(previous);
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        private static void BuildClips(Dictionary<string,Dictionary<string,string>> selections, List<AssetBundleBuild> builds,
            HashSet<(string, string)> segments)
        {
            var built = new HashSet<string>();
            foreach (var selection in selections.Values)
            foreach (var (key, type) in selection)
            {
                var dir = Root + type + "/";
                if (!built.Add(dir + key)) continue;
                // Imported full rigs can be much larger than the baked clips.
                // Bound peak memory when authoring all forms in one batch.
                if (built.Count % 32 == 0 || segments.Contains((type, key)))
                {
                    AssetDatabase.SaveAssets();
                    EditorUtility.UnloadUnusedAssetsImmediate();
                }
                var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + key + ".anim");
                Debug.Log($"NATIVE clip {type}/{key}");
                bool segmented = segments.Contains((type, key));
                float[] durations = null;
                var body = segmented
                    ? JoinSignatureClips(dir + key, out durations)
                    : AvatarHumanoidClipValidator.ExtractHumanoidBody(source);
                var settings = AnimationUtility.GetAnimationClipSettings(body);
                settings.loopTime = Loop(key);
                if (settings.loopTime && Motions.ContainsKey(key) && key.Contains('-'))
                {
                    var gait = key.Split('-')[0];
                    var flatDir = type is "Lady" or "Girl" or "Loli" ? type : selection[gait];
                    var flat = AssetDatabase.LoadAssetAtPath<AnimationClip>(Root + flatDir + "/" + gait + ".anim");
                    settings.cycleOffset = MatchStride(flat, source);
                }
                AnimationUtility.SetAnimationClipSettings(body, settings);
                var path = dir + key + "-body.anim";
                Save(body, path);
                var library = ScriptableObject.CreateInstance<AvatarMotionLibrary>();
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                library.Configure(null, new[] { new AvatarActionDefinition(key, key, clip) }, true);
                library.StampPack(key);
                AvatarMotionPacks.ValidatePackageClip(library);
                Save(library, dir + key + ".asset");
                AvatarSourceTracks tracks = null;
                if (SourceTrackBuilder.Keep(HasModel(type)))
                {
                    var originals = segmented ? Sections.Select(part =>
                        AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + key + "-" + part + ".anim")).ToArray() : new[] { source };
                    tracks = SourceTrackBuilder.Save(dir + key + "-tracks.asset", settings.cycleOffset, originals);
                    // A transform or shape curve can extend beyond the last muscle key.
                    // Use the actual join boundaries, never stretch the source curves.
                    float remaining = clip.length;
                    for (int i = 0; i < tracks.parts.Length; i++)
                    {
                        float seconds = i == tracks.parts.Length - 1 ? remaining : durations[i];
                        tracks.parts[i].bodySeconds = seconds;
                        remaining -= seconds;
                    }
                    tracks.Validate(clip.length);
                    EditorUtility.SetDirty(tracks);
                }
                builds.Add(SourceTrackBuilder.Bundle(type.ToLowerInvariant() + "/" + key + ".bundle",
                    dir + key + ".asset", tracks));
            }
        }

        // Match the sign and timing of alternating foot contacts, even when
        // the incline cycle starts on a different leg than its level counterpart.
        private static float MatchStride(AnimationClip flat, AnimationClip incline)
        {
            const int samples = 64;
            float[] Steps(AnimationClip clip)
            {
                AnimationCurve Foot(string side) => AnimationUtility.GetEditorCurve(clip,
                    EditorCurveBinding.FloatCurve("", typeof(Animator), side + "FootT.y"));
                var left = Foot("Left");
                var right = Foot("Right");
                if (left == null || right == null) throw new InvalidDataException("Missing foot phase " + clip.name);
                return Enumerable.Range(0, samples).Select(i =>
                {
                    float t = i * clip.length / samples;
                    return left.Evaluate(t) - right.Evaluate(t);
                }).ToArray();
            }
            var a = Steps(flat);
            var b = Steps(incline);
            var shift = Enumerable.Range(0, samples).OrderByDescending(offset =>
                a.Select((v, i) => v * b[(i + offset) % samples]).Sum()).First();
            Debug.Log($"NATIVE {incline.name} stride phase={shift}/{samples}");
            return shift / (float)samples;
        }

        private static bool Loop(string key) => Additional.TryGetValue(key, out var item) ? item.loop :
            key is "walk" or "run" or "sprint" or "idle" ||
            key.EndsWith("-rise") || key.EndsWith("-descent") || key.EndsWith("-uphill") || key.EndsWith("-downhill");

        private static Humanoid Bind(GameObject root)
        {
            var nodes = root.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name) => nodes.Single(t => t.name == "Bip001 " + name);
            var bones = new Dictionary<HumanBodyBones,Transform> {
                [HumanBodyBones.Hips] = Bone("Pelvis"), [HumanBodyBones.Spine] = Bone("Spine"),
                [HumanBodyBones.Chest] = Bone("Spine1"), [HumanBodyBones.UpperChest] = Bone("Spine2"),
                [HumanBodyBones.Neck] = Bone("Neck"), [HumanBodyBones.Head] = Bone("Head")
            };
            // The exported hip skin is weighted to a sibling of the Humanoid
            // pelvis. Its local transform tracks are constant in the movement
            // clips. Preserve its bind offset and inherit the final pose incl. IK.
            var pelvis = bones[HumanBodyBones.Hips];
            var hipSkin = pelvis.parent.Find("+PelvisTwist CF A01");
            if (hipSkin && hipSkin.childCount == 0)
                hipSkin.SetParent(pelvis, worldPositionStays: true);

            void Align(Transform from, Transform to, Vector3 direction)
                => from.rotation = Quaternion.FromToRotation(to.position - from.position, direction) * from.rotation;
            foreach (var side in new[] { "Left", "Right" })
            {
                Transform Add(string bone, string name)
                {
                    var node = Bone(side.Substring(0, 1) + " " + name);
                    bones.Add(Enum.Parse<HumanBodyBones>(side + bone), node);
                    return node;
                }
                var thigh = Add("UpperLeg","Thigh");
                var calf = Add("LowerLeg","Calf");
                var ankle = Add("Foot","Foot");
                Add("Toes","Toe0");
                Add("Shoulder","Clavicle");
                var arm = Add("UpperArm","UpperArm");
                var elbow = Add("LowerArm","Forearm");
                var hand = Add("Hand","Hand");
                var axis = side == "Left" ? Vector3.left : Vector3.right;
                Align(arm, elbow, axis);
                Align(elbow, hand, axis);
                Align(thigh, calf, Vector3.down);
                Align(calf, ankle, Vector3.down);
                var fingers = new[] { "Thumb", "Index", "Middle", "Ring", "Little" };
                var segments = new[] { "Proximal", "Intermediate", "Distal" };
                for (int i=0; i<5; i++)
                    for (int j=0; j<3; j++)
                        Add(fingers[i] + segments[j], "Finger" + i + (j == 0 ? "" : j.ToString()));
            }
            var humanoid = root.AddComponent<Humanoid>();
            humanoid.AssignBones(bones.Select(b => (b.Key,b.Value)));
            return humanoid;
        }

        // The source brows are separate left/right absolute poses. A v3
        // expression addresses one shape. Bake a symmetric delta against
        // the neutral brows, leaving the mouth and eyelids free for speech.
        internal static Mesh ExpressionBrowMesh(Mesh source, string dir)
        {
            var mesh = UnityEngine.Object.Instantiate(source);
            var path = dir + "BrowExpressions.asset";
            var n = mesh.vertexCount;
            var vertices = new Vector3[n];
            var normals = new Vector3[n];
            var tangents = new Vector3[n];
            foreach (var pose in new[] { "Smily", "Shy", "Trouble", "Angry", "Up" })
            {
                var position = new Vector3[n];
                var normal = new Vector3[n];
                var tangent = new Vector3[n];
                void Add(string shape, float weight)
                {
                    var i = source.GetBlendShapeIndex(shape);
                    if (i < 0 || source.GetBlendShapeFrameCount(i) != 1)
                        throw new InvalidDataException("缺少眉部形态键 " + shape);
                    source.GetBlendShapeFrameVertices(i, 0, vertices, normals, tangents);
                    for (var v = 0; v < n; v++)
                    {
                        position[v] += weight * vertices[v];
                        normal[v] += weight * normals[v];
                        tangent[v] += weight * tangents[v];
                    }
                }
                Add("Brow_Default", -1);
                Add("Brow_" + pose + "_L", 1);
                Add("Brow_" + pose + "_R", 1);
                mesh.AddBlendShapeFrame("Brow_" + pose, 100f, position, normal, tangent);
            }
            Save(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        private static Material Toon(string dir, string role, Shader shader, bool skinOnFourthBand)
        {
            var path = dir + role + ".mat";
            var m = new Material(shader) { name = role };
            var face = role is "Face" or "Brow" or "Eye";
            var region = face ? "Face" : role switch {
                "Dress01" => "Body01", "VeilShadow" => "Veil", "Ribbon" => "Dress", _ => role
            };
            Texture2D Find(params string[] names) => names.Select(n =>
                AssetDatabase.LoadAssetAtPath<Texture2D>(dir + n + ".png")).FirstOrDefault(t => t != null);
            var diffuse = Find(region + "_Diffuse", region + "01_Diffuse", "Body_Diffuse");
            if (!diffuse) throw new InvalidDataException(dir + role);
            m.SetTexture("_BaseMap", diffuse);
            m.SetTexture("_ShadowRamp", Find(region + "_Shadow_Ramp", "Body_Shadow_Ramp"));
            // Sample masks only in the UV layout of the selected diffuse atlas.
            var atlas = diffuse.name[..^"_Diffuse".Length];
            var light = Find(atlas + "_Lightmap");
            if (face)
            {
                m.EnableKeyword("_IS_FACE");
                m.SetFloat("_IsFace", 1f);
                m.SetFloat("_FaceBlushStrength", 0f);
                // Faces have an SDF instead of the body material-ID mask. Use
                // the skin row from the corresponding body's shadow ramp.
                m.SetFloat("_UseCustomMaterialType", 1f);
                m.SetFloat("_CustomMaterialType", skinOnFourthBand ? .7f : 1f);
                m.SetTexture("_FaceLightMap", Find("FaceSDF","FaceLightmap"));
                m.SetTexture("_FaceShadow", Find("Face01_Shadow","Face_Shadow"));
            }
            else if (region == "Pupil" && diffuse.name == "Pupil01_Diffuse")
            {
                void BindLayer(string slot, string texture)
                {
                    var layer = Find(texture);
                    if (!layer) throw new InvalidDataException($"Missing {dir}{texture}.png");
                    m.SetTexture(slot, layer);
                }
                BindLayer("_PupilGear", "Pupil02_Diffuse");
                BindLayer("_PupilCore", "Pupil03_Diffuse");
                BindLayer("_PupilReflection", "Pupil04_Diffuse");
                BindLayer("_PupilRamp", "Pupil_Blend_Ramp");
                BindLayer("_EyeHighlight", "EyeHighlight_Diffuse");
                BindLayer("_PupilMatcap", "Pupil_Matcap_Mask");
                BindLayer("_PupilPackedRamp", "Pupil_Packed_Ramp");
                m.EnableKeyword("_LAYERED_PUPIL");
            }
            else if (region != "Pupil" && light)
            {
                // Sample preset: diffuse alpha masks emission on opaque hair,
                // skin and cloth. Never reuse a face or cutout opacity mask.
                if (region != "Veil" && (atlas.StartsWith("Body") || atlas.StartsWith("Hair") || atlas.StartsWith("Dress")))
                    m.SetFloat("_KazeEmission", .2f);
                m.SetTexture("_LightMap", light);
                m.SetTexture("_MetalMap", Find("MetalMap"));
                var specularRamp = Find("Specular_Ramp");
                if (specularRamp) m.SetTexture("_SpecularRamp", specularRamp);
                m.EnableKeyword("_SPECULAR");
                m.SetFloat("_UseSpecular", 1f);
                m.SetFloat("_SpecularSmoothness", 5f);
                m.SetFloat("_NonmetallicIntensity", .3f);
                m.SetFloat("_MetallicIntensity", 8f);
                var normal = Find(atlas + "_Normalmap");
                if (normal)
                {
                    m.SetTexture("_NormalMap", normal);
                    m.SetFloat("_UseNormalMap", 1f);
                    m.EnableKeyword("_NORMAL_MAP");
                }
            }
            if (role == "Face" || m.IsKeywordEnabled("_SPECULAR"))
            {
                m.EnableKeyword("_RIM");
                m.SetFloat("_UseRim", 1f);
                m.SetFloat("_RimIntensity", .5f);
                m.SetFloat("_RimThreshold", .5f);
                m.SetFloat("_RimOffset", 5f);
            }
            // Single-layer cloth needs its visible back faces shaded before the inverted hull.
            if (!face) m.SetFloat("_Cull", 0f);
            m.SetVector("_LightDirectionMultiplier", new Vector4(1f, .5f, 1f, 0f));
            m.SetFloat("_ShadowOffset", .1f);
            m.SetFloat("_ShadowSmoothness", .4f);
            m.SetColor("_ShadowColor", new Color(1.1f, 1.1f, 1.1f));
            m.SetFloat("_OutlineZOffset", .4f);
            m.SetFloat("_KazeOutlineZOffset", face || role.StartsWith("Dress") || role == "Ribbon" ? .5f : .1f);
            m.SetFloat("_OutlineWidth", .27f);
            // The ramp ID is local to the atlas. Keep skin borders warm, hair
            // borders dark and use cooler hues on fabric and metal.
            var skinInk = new Color(.52f, .35f, .33f);
            var fabricInk = new Color(.30f, .26f, .35f);
            var hairInk = new Color(.28f, .18f, .15f);
            m.SetColor("_OutlineColor", region == "Hair" ? hairInk : skinOnFourthBand ? fabricInk : skinInk);
            m.SetColor("_OutlineColor2", skinOnFourthBand ? skinInk : fabricInk);
            m.SetColor("_OutlineColor3", new Color(.39f, .36f, .45f));
            m.SetColor("_OutlineColor4", new Color(.43f, .33f, .35f));
            m.SetColor("_OutlineColor5", region == "Hair" ? hairInk : new Color(.22f, .16f, .20f));
            if (role is "Eye" or "Brow" or "Pupil" || region == "Veil")
            {
                m.SetShaderPassEnabled("SRPDefaultUnlit", false);
                if (region == "Veil")
                {
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetFloat("_Cutoff", .45f);
                }
            }
            m.SetVector("_OutlineWidthParams", new Vector4(0, 6, .7f, 1f));
            Save(m,path);
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        // This export includes an additional solid face shell covering both eye sockets.
        // Omit its triangles in a local copy, preserving skinning, vertex indices and blend shapes.
        internal static Mesh OpenEyeSockets(Mesh source, string dir)
        {
            var triangles = source.triangles;
            var parent = Enumerable.Range(0, source.vertexCount).ToArray();
            int Island(int vertex)
            {
                while (parent[vertex] != vertex) vertex = parent[vertex];
                return vertex;
            }
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var root = Island(triangles[i]);
                parent[Island(triangles[i + 1])] = root;
                parent[Island(triangles[i + 2])] = root;
            }
            var islands = triangles.GroupBy(Island).OrderByDescending(group => group.Count()).ToArray();
            // Check the known topology, never strip an arbitrary character's largest mesh.
            if (source.subMeshCount != 1 || islands.Length < 2)
                throw new InvalidDataException("Face_Eye 缺少独立的眼部覆盖层。");
            var topology = (triangles.Length / 3, islands[0].Count() / 3, islands[1].Count() / 3);
            if (topology != (3540, 1100, 634) && topology != (3746, 1396, 800))
                throw new InvalidDataException($"未核实的 Face_Eye 覆盖层拓扑 {topology}。");
            var mesh = UnityEngine.Object.Instantiate(source);
            mesh.triangles = triangles.Where(index => Island(index) != islands[0].Key).ToArray();
            var path = dir + "FaceEye.asset";
            Save(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        // Weld only for computing the outline normal. Keep split vertices,
        // original normals, skin weights and all surface UVs intact.
        private static Mesh WithOutlineNormals(Mesh source, string path)
        {
            var points = source.vertices;
            var normals = source.normals;
            var tangents = source.tangents;
            if (normals.Length != points.Length || tangents.Length != points.Length)
                throw new InvalidDataException("Missing outline tangent basis: " + source.name);
            if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord7))
                throw new InvalidDataException("Outline UV channel already in use: " + source.name);

            var sums = new Dictionary<Vector3, Vector3>();
            for (var i = 0; i < points.Length; i++)
            {
                sums.TryGetValue(points[i], out var sum);
                sums[points[i]] = sum + normals[i];
            }
            var encoded = new List<Vector3>(points.Length);
            for (var i = 0; i < points.Length; i++)
            {
                var n = normals[i].normalized;
                var t = ((Vector3)tangents[i]).normalized;
                var b = Vector3.Cross(n, t) * tangents[i].w;
                var smooth = sums[points[i]].normalized;
                if (Vector3.Dot(smooth, n) <= 0f || b.sqrMagnitude < .001f) smooth = n;
                var local = new Vector3(Vector3.Dot(smooth, t), Vector3.Dot(smooth, b), Vector3.Dot(smooth, n));
                encoded.Add((local + Vector3.one) * .5f);
            }
            var mesh = UnityEngine.Object.Instantiate(source);
            mesh.SetUVs(7, encoded);
            Save(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        // Base accessory pose is authored separately from the shared body motion.
        // Only sample rotation on non-Humanoid skinned transforms; no events or components.
        private static void ApplyStandby(Humanoid human, AnimationClip standby)
        {
            if (!standby) return;
            var skeleton = human.Hips.parent;
            var reserved = new HashSet<Transform>();
            foreach (var mapped in human.BoneMap.Select(p => p.Item1))
                for (var b = mapped; b && b != skeleton; b = b.parent) reserved.Add(b);
            var bones = human.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(s => s.bones)
                .Where(b => b && b.IsChildOf(skeleton) && !reserved.Contains(b))
                .Distinct().ToArray();
            var bindings = AnimationUtility.GetCurveBindings(standby)
                .Where(b => b.type == typeof(Transform) && b.propertyName.StartsWith("m_LocalRotation."))
                .ToLookup(b => b.path.Split('/').Last());
            var count = 0;
            foreach (var bone in bones)
            {
                var axes = bindings[bone.name].OrderBy(b => b.propertyName[^1]).ToArray();
                if (axes.Length != 4) continue;
                float Value(int index) => AnimationUtility.GetEditorCurve(standby, axes[index]).Evaluate(0);
                // Ordinal suffix order is w, x, y, z.
                var pose = new Quaternion(Value(1), Value(2), Value(3), Value(0));
                if (Mathf.Abs(Quaternion.Dot(pose, pose) - 1f) > .01f ||
                    !float.IsFinite(pose.w) || !(Quaternion.Angle(pose, bone.localRotation) < 60f)) continue;
                bone.localRotation = pose.normalized;
                count++;
            }
            Debug.Log($"NATIVE {standby.name} accessory rotations={count}");
        }

        private static void BindAccessoriesAndColliders(Humanoid human, float height, string model, string dir)
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            if (Directory.EnumerateFiles(source, "Ani_" + model + "_Standby.anim", SearchOption.AllDirectories).Any())
            {
                var path = dir + "accessory-standby";
                var standby = AssetDatabase.LoadAssetAtPath<AnimationClip>(path + ".anim");
                ApplyStandby(human, standby);
                if (SourceTrackBuilder.Keep(true))
                    human.gameObject.AddComponent<PrefabAccessoryMotion>().standby =
                        SourceTrackBuilder.Save(path + "-tracks.asset", 0f, standby);
            }
            PrefabClothBridge.AttachBodyColliders(human, height);
        }

        private static GameObject ImportRig(string dir, GameObject root)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(dir + "model.fbx");
            if (importer.globalScale != 100f || importer.importAnimation || importer.weldVertices)
            {
                importer.weldVertices = false;
                importer.globalScale = 100f;
                importer.importAnimation = false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "model.fbx");
            var instance = UnityEngine.Object.Instantiate(model, root.transform, false);
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
                UnityEngine.Object.DestroyImmediate(animator);
            return instance;
        }

        private static void IncludeBounds(SkinnedMeshRenderer skin, ref Bounds bounds)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                foreach (var v in mesh.vertices) bounds.Encapsulate(skin.transform.TransformPoint(v));
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        private static AvatarPackageBody Prefab(string id, string type, Dictionary<string,string> selection, List<AssetBundleBuild> builds)
        {
            var dir = Root + id + "/";
            var root = new GameObject(id);
            try
            {
                var sample = Models.Single(m => m.id == id);
                var modelRoot = ImportRig(dir, root);
                var humanoid = Bind(root);
                var shader = Shader.Find("URPGenshinToon");
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Toon shader unavailable");
                var materials = new Dictionary<string,Material>();
                var bounds = new Bounds(humanoid.Hips.position,Vector3.zero);
                var outlineIndex = 0;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is not SkinnedMeshRenderer skin)
                    {
                        if (renderer.sharedMaterials.Any(m => m && m.shader && m.shader.name == "Standard"))
                        {
                            renderer.enabled = false;
                            Debug.LogWarning($"未转换的 FBX 材质，已保留并停用 {renderer.name}。");
                        }
                        continue;
                    }
                    if (sample.openEyeSockets && skin.name == "Face_Eye")
                        skin.sharedMesh = OpenEyeSockets(skin.sharedMesh, dir);
                    if (skin.sharedMesh.GetBlendShapeIndex("Brow_Default") >= 0)
                        skin.sharedMesh = ExpressionBrowMesh(skin.sharedMesh, dir);
                    skin.updateWhenOffscreen = true;
                    for (var i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                        if (skin.sharedMesh.GetBlendShapeName(i).EndsWith("_Default"))
                            skin.SetBlendShapeWeight(i, 100f);
                    skin.sharedMaterials = skin.sharedMaterials.Select(m =>
                    {
                        var role = m.name.Split("_Mat_").Last();
                        if (!materials.TryGetValue(role, out var mat))
                            materials[role] = mat = Toon(dir, role, shader, sample.skinOnFourthBand);
                        return mat;
                    }).ToArray();
                    var outlined = skin.sharedMaterials.Where(m => m.IsKeywordEnabled("_SPECULAR") &&
                        !m.IsKeywordEnabled("_ALPHATEST_ON")).ToArray();
                    if (outlined.Length > 0)
                    {
                        skin.sharedMesh = WithOutlineNormals(skin.sharedMesh, dir + "Outline-" + outlineIndex++ + ".asset");
                        foreach (var material in outlined)
                        {
                            material.SetFloat("_UseSmoothNormal", 1f);
                            EditorUtility.SetDirty(material);
                        }
                    }
                    IncludeBounds(skin, ref bounds);
                }
                var height = bounds.size.y;
                Debug.Log($"NATIVE {id} size={bounds} foot={humanoid.LeftFoot.position:F3} hips={humanoid.Hips.position:F3}");
                if (!(height > .65f && height < 2.5f)) throw new InvalidDataException("Check FBX scale " + id);
                modelRoot.transform.position -= Vector3.up * bounds.min.y;
                BindAccessoriesAndColliders(humanoid, height, sample.model, dir);
                var movement = root.AddComponent<PrefabLocomotion>();
                movement.form = Enum.Parse<PrefabLocomotion.Form>(type);
                var path = dir + "character.prefab";
                root.SetActive(false);
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new InvalidDataException(path);
                builds.Add(CharacterPrefabBuilder.Model(id, path, BindSampleFace));
                var scale = humanoid.Hips.position.y / .82f;
                var body = new AvatarPackageBody {
                    height=height, radius=height*.14f,
                    grounding=new AvatarPackageGrounding {ankleHeight=humanoid.LeftFoot.position.y, maxPelvisOffset=.085f*scale}
                };
                Gaits(body, type, key => selection[key]);
                return body;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_OUTPUT");
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Set KATARUNE_CHARACTER_OUTPUT");
            Directory.CreateDirectory(output);
            var segments = new HashSet<(string, string)>();
            Models = ReadRoster();
            var selections = Import(segments);
            foreach (var file in Directory.GetFiles(Root,"*.png",SearchOption.AllDirectories))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\','/'));
                var shadowRamp = file.EndsWith("_Shadow_Ramp.png") || file.EndsWith("Specular_Ramp.png");
                var normalMap = file.EndsWith("_Normalmap.png");
                var highlight = file.EndsWith("EyeHighlight_Diffuse.png");
                var ramp = file.EndsWith("Pupil_Blend_Ramp.png") || file.EndsWith("Pupil_Packed_Ramp.png");
                var srgb = !highlight && (file.Contains("_Diffuse") || file.EndsWith("_Ramp.png"));
                var pupil = highlight || ramp || file.EndsWith("Pupil_Matcap_Mask.png") ||
                    Path.GetFileName(file).StartsWith("Pupil0");
                if (importer.sRGBTexture != srgb ||
                    (normalMap && importer.textureCompression != TextureImporterCompression.Uncompressed) || (shadowRamp &&
                    (importer.wrapMode != TextureWrapMode.Clamp || importer.mipmapEnabled)) || (pupil &&
                    (importer.wrapMode != TextureWrapMode.Clamp || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                    (ramp && importer.mipmapEnabled))))
                {
                    importer.sRGBTexture = srgb;
                    if (normalMap) importer.textureCompression = TextureImporterCompression.Uncompressed;
                    if (shadowRamp)
                    {
                        importer.wrapMode = TextureWrapMode.Clamp;
                        importer.mipmapEnabled = false;
                    }
                    if (pupil)
                    {
                        importer.wrapMode = TextureWrapMode.Clamp;
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        if (ramp) importer.mipmapEnabled = false;
                    }
                    importer.SaveAndReimport();
                }
            }
            var builds = new List<AssetBundleBuild>();
            var bodies = Models.ToDictionary(m => m.id,m => Prefab(m.id, m.type, selections[m.id], builds));
            AssetDatabase.SaveAssets();
            EditorUtility.UnloadUnusedAssetsImmediate();
            BuildClips(selections, builds, segments);
            CharacterPrefabBuilder.BuildBundles(output, builds);
            foreach (var build in builds.Where(b => b.assetBundleName.EndsWith(".prefab.bundle")))
                CharacterPrefabBuilder.WriteModelInfo(output, build.assetBundleName,
                    AssetDatabase.LoadAssetAtPath<GameObject>(build.assetNames[0]));
            foreach (var type in Enum.GetNames(typeof(PrefabLocomotion.Form)))
                bodies[type] = TypeDefaults(type);
            foreach (var id in selections.Keys)
            {
                var actions = selections[id].Keys.Select(key => new AvatarPackageAction {
                    id=Guid.NewGuid().ToString(), key=key, name=key,
                    playback=new AvatarPackagePlayback { motion=selections[id][key].ToLowerInvariant()+"/"+key+".bundle",
                        kind=Loop(key) ? "loop" : "oneShot", layer="body", blendSeconds=.16f }
                }).ToArray();
                var sample = Models.FirstOrDefault(m => m.id == id);
                string Role(string key) => (string)sample?.Action(key)?["role"];
                var package = new AvatarCharacterPackage { descriptorVersion = 1,
                    id=id, model=id+".prefab.bundle", prefab=HasModel(id), bodyType=sample?.type.ToLowerInvariant(), body=bodies[id], actions=actions, version="1.0.0",
                    idle=new AvatarPackageIdle {
                        @base=actions.Single(a => a.key=="idle").id,
                        variations=actions.Where(a => Role(a.key) == "variation").Select(a => a.id).ToArray()
                    },
                    entrance=actions.FirstOrDefault(a => Role(a.key) == "entrance")?.id,
                    bindings=Array.Empty<AvatarActionBinding>()
                };
                var manifest = JObject.Parse(JsonUtility.ToJson(package));
                // JsonUtility expands null inline classes to zero-filled structs.
                // A missing stride explicitly selects time-based playback.
                for (var i = 0; i < package.body.gaits.Length; i++)
                    if (package.body.gaits[i].stride == null)
                        manifest["body"]["gaits"][i]["stride"]?.Parent?.Remove();
                File.WriteAllText(Path.Combine(output,id+".json"), manifest.ToString());
            }
            Debug.Log("NATIVE packages built");
        }

        [MenuItem("Katarune/人物/清理旧物理并补齐 Magica 身体碰撞体")]
        public static void RefreshLocalBodyColliders()
        {
            if (!PrefabClothBridge.Available)
                throw new InvalidOperationException("未检测到 Magica Cloth 2。");
            foreach (var sample in ReadRoster())
            {
                var path = Root + sample.id + "/character.prefab";
                if (!File.Exists(path)) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var removed = 0;
                    foreach (var node in root.GetComponentsInChildren<Transform>(true))
                        removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(node.gameObject);
                    var human = root.GetComponent<Humanoid>();
                    if (human && !root.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("MC2_")))
                    {
                        var bounds = new Bounds(human.Hips.position, Vector3.zero);
                        foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            IncludeBounds(skin, ref bounds);
                        var height = bounds.size.y > .4f && bounds.size.y < 2.5f ? bounds.size.y : 1.6f;
                        PrefabClothBridge.AttachBodyColliders(human, height);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"NATIVE refreshed {sample.id} removedMissing={removed}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
