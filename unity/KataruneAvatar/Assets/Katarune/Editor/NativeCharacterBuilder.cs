using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UniHumanoid;
using SpringKind = Katarune.Avatar.PrefabSpringProfile.Kind;
using Channel = Katarune.Avatar.KataruneCharacter.Channel;

namespace Katarune.Avatar.Editor
{
    public static class NativeCharacterBuilder
    {
        private const string Root = "Assets/KataruneLocal/PrefabCharacters/";
        private static readonly (string id, string model, string type)[] Models = {
            ("marionette", "Avatar_Girl_Claymore_MarionetteNew", "Girl"),
            ("columbina", "Avatar_Girl_Catalyst_Columbina", "Girl"),
            ("klee", "Avatar_Loli_Catalyst_Klee", "Loli")
        };
        internal static bool HasModel(string id) => Models.Any(m => m.id == id);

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

        // Only explicit Replace tracks occupy the base layer. A same-named
        // accessory track in the synced layer cannot replace a Humanoid clip.
        private static string Replacement(string name) => name switch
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

        private static Dictionary<string,Dictionary<string,string>> Import()
        {
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Set KATARUNE_CHARACTER_SOURCE");
            var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            foreach (var (id, name, type) in Models)
            {
                var fbx = files.Single(f => Path.GetFileName(f) == name + ".fbx");
                Stage(fbx, Root + id + "/model.fbx");
                var standby = files.SingleOrDefault(f => Path.GetFileName(f) == "Ani_" + name + "_Standby.anim");
                if (standby != null) Stage(standby, Root + id + "/accessory-standby.anim");
                foreach (var png in Directory.GetFiles(Path.GetDirectoryName(fbx), "*.png", SearchOption.AllDirectories))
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
            foreach (var (id, model, type) in Models)
            {
                var selected = selections[id] = new Dictionary<string,string>();
                void Select(string key, string name, bool required)
                {
                    var replacement = clips["Ani_" + model + "_Replace_" + Replacement(name)].SingleOrDefault();
                    var file = replacement ?? clips["Ani_Avatar_" + type + "_" + name].SingleOrDefault();
                    if (file == null)
                    {
                        if (required) throw new FileNotFoundException("Missing " + type + "/" + name);
                        Debug.LogWarning($"NATIVE {id} missing optional {name}");
                        return;
                    }
                    var folder = replacement != null ? id : type;
                    Stage(file, Root + folder + "/" + key + ".anim");
                    selected.Add(key, folder);
                }
                foreach (var pair in Motions) Select(pair.Key, pair.Value, true);
                foreach (var pair in Additional) Select(pair.Key, pair.Value.clip, false);
                foreach (var gait in new[] { "Walk", "Run", "Sprint" })
                    if (clips.Contains("Ani_" + model + "_Replace_" + gait + "ToIdleR"))
                        Select(gait.ToLowerInvariant() + "-stop-right", gait + "ToIdleR", false);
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

        private static AssetBundleBuild Bundle(string name, string file, string address) =>
            new AssetBundleBuild { assetBundleName = name, assetNames = new[] { file }, addressableNames = new[] { address } };

        private static void BuildClips(Dictionary<string,Dictionary<string,string>> selections, List<AssetBundleBuild> builds)
        {
            var built = new HashSet<string>();
            foreach (var selection in selections.Values)
            foreach (var (key, type) in selection)
            {
                var dir = Root + type + "/";
                if (!built.Add(dir + key)) continue;
                var source = AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + key + ".anim");
                Debug.Log($"NATIVE clip {type}/{key}");
                var body = AvatarHumanoidClipValidator.ExtractHumanoidBody(source);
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
                builds.Add(Bundle(type.ToLowerInvariant() + "/" + key + ".bundle", dir + key + ".asset", AvatarMotionPacks.LibraryAssetName));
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

        private static Material Toon(string dir, string role, Shader shader)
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
                m.SetFloat("_CustomMaterialType", dir == Root + "marionette/" ? .7f : 1f);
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
            var skinOnFourthBand = dir == Root + "marionette/";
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
        private static Mesh OpenEyeSockets(Mesh source, string dir)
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
            if (source.subMeshCount != 1 || islands.Length < 2 ||
                islands[0].Count() != 1100 * 3 || islands[1].Count() != 634 * 3)
                throw new InvalidDataException("桑多涅 Face_Eye 网格已变化，请核对眼部覆盖层。");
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

        private static void BindSprings(Humanoid human, float height)
        {
            static SpringKind? Classify(Transform bone)
            {
                var name = bone.name;
                if (name.StartsWith("Bone_Hair") || name.StartsWith("+Hair")) return SpringKind.Hair;
                if (name.StartsWith("Bone_Skirt") || name.StartsWith("+Skirt")) return SpringKind.Skirt;
                if (name.StartsWith("Bone_Hem") || name.StartsWith("Bone_Overcoat") ||
                    name.StartsWith("Bone_Bowknot") || name.StartsWith("Bone_Sleeve") ||
                    name.StartsWith("Bone_Let") || name.StartsWith("Bone_Metal") || name.StartsWith("+BagB")) return SpringKind.Ribbon;
                return null;
            }

            // Shared roots stay anchored. Each parallel spring must own a disjoint
            // path, including where a skirt continues into a differently named hem.
            var bones = human.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(s => s.bones).Where(b => b && Classify(b).HasValue).Distinct().ToArray();
            var source = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_SOURCE");
            var model = Models.Single(m => m.id == human.name).model;
            if (Directory.EnumerateFiles(source, "Ani_" + model + "_Standby.anim", SearchOption.AllDirectories).Any())
                NativeSpringImport.ApplyStandby(bones,
                    AssetDatabase.LoadAssetAtPath<AnimationClip>(Root + human.name + "/accessory-standby.anim"));
            var children = bones.ToLookup(b => b.parent);
            var movable = bones.Where(b => children[b].Count() <= 1).ToHashSet();
            var chains = new List<PrefabSpringProfile.Chain>();
            foreach (var start in bones)
            {
                if (!movable.Contains(start) || movable.Contains(start.parent)) continue;
                var path = new List<Transform>();
                for (var bone = start; bone && movable.Contains(bone); bone = children[bone].SingleOrDefault())
                    path.Add(bone);
                if (path.Count < 2) continue;
                var last = path[^1];
                // Keep a chain ending just before a fork if all its branches are
                // static leaves. A parallel spring must never depend on a moving parent.
                var fork = children[last].SingleOrDefault();
                if (fork && children[fork].Any(b => children[b].Any())) continue;
                for (var i = 1; i < path.Count; i++)
                    if (Vector3.Distance(path[i].position, path[i - 1].position) < .001f)
                        throw new InvalidDataException("Zero length spring joint: " + path[i].name);

                // UniVRM uses the last transform as a tail. Extend the chain so the
                // last weighted bone also receives a rotation.
                var tip = new GameObject("SpringTip").transform;
                tip.SetParent(last, false);
                tip.position = fork ? fork.position : last.position + (last.position - path[^2].position) * .65f;
                path.Add(tip);
                var kind = Classify(start).Value;
                var (stiffness, drag, degrees, radius) = kind switch {
                    SpringKind.Hair => (1.3f, .35f, 22f, .006f),
                    SpringKind.Skirt => (2.3f, .48f, 32f, .009f),
                    _ => (1.55f, .39f, 24f, .005f)
                };
                chains.Add(new PrefabSpringProfile.Chain {
                    kind = kind, joints = path.ToArray(), stiffness = stiffness * height / 1.6f,
                    drag = drag, limitDegrees = degrees, radius = height * radius
                });
            }
            if (!chains.Any(c => c.kind == SpringKind.Hair) || !chains.Any(c => c.kind == SpringKind.Skirt))
                throw new InvalidDataException("Missing hair or skirt chains on " + human.name);

            PrefabSpringProfile.Volume Capsule(Transform bone, Transform end, float radius)
                => new() { bone = bone, localEnd = end ? bone.InverseTransformPoint(end.position) : Vector3.zero,
                    radius = radius * height / Mathf.Max(.001f, bone.lossyScale.magnitude / Mathf.Sqrt(3f)) };
            var profile = human.gameObject.AddComponent<PrefabSpringProfile>();
            profile.chains = chains.ToArray();
            BindRearHems(human, profile.chains);
            NativeSpringImport.Apply(profile, model, Path.Combine(source, "物理配置", human.name + ".json"));
            profile.volumes = new[] {
                Capsule(human.Head, null, .061f), Capsule(human.Spine, human.Chest, .062f),
                Capsule(human.Chest, human.Neck, .066f),
                Capsule(human.LeftUpperLeg, human.LeftLowerLeg, .047f),
                Capsule(human.RightUpperLeg, human.RightLowerLeg, .047f),
                Capsule(human.LeftLowerLeg, human.LeftFoot, .032f),
                Capsule(human.RightLowerLeg, human.RightFoot, .032f)
            };
            Debug.Log($"NATIVE {human.name} springs " + string.Join(", ",
                chains.GroupBy(c => c.kind).Select(g => $"{g.Key}={g.Count()}")));
        }

        // The visible hem can extend well past the last spring particle. Keep
        // one skinned contact point per rear panel without reading meshes at runtime.
        private static void BindRearHems(Humanoid human, PrefabSpringProfile.Chain[] chains)
        {
            var panels = new Dictionary<Transform, int>();
            for (var i = 0; i < chains.Length; i++)
            {
                var c = chains[i];
                if (c.kind != SpringKind.Skirt || c.joints[^1].position.z >= human.Hips.position.z - 4 * c.radius)
                    continue;
                foreach (var bone in c.joints[0].GetComponentsInChildren<Transform>(true))
                    panels[bone] = i;
            }
            if (panels.Count == 0) return;
            var lowest = Enumerable.Repeat(float.PositiveInfinity, chains.Length).ToArray();
            foreach (var skin in human.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = skin.bones;
                if (!bones.Any(b => b && panels.ContainsKey(b))) continue;
                var mesh = skin.sharedMesh;
                var weights = mesh.boneWeights;
                var bind = mesh.bindposes;
                var vertices = mesh.vertices;
                for (var i = 0; i < weights.Length; i++)
                {
                    var index = weights[i].boneIndex0;
                    var bone = bones[index];
                    if (!bone || !panels.TryGetValue(bone, out var panel)) continue;
                    var local = bind[index].MultiplyPoint3x4(vertices[i]);
                    var y = bone.TransformPoint(local).y;
                    if (y >= lowest[panel]) continue;
                    lowest[panel] = y;
                    chains[panel].hemBone = bone;
                    chains[panel].localHem = local;
                }
            }
        }

        private static AvatarPackageBody Prefab(string id, string type, Dictionary<string,string> selection, List<AssetBundleBuild> builds)
        {
            var dir = Root + id + "/";
            var importer = (ModelImporter)AssetImporter.GetAtPath(dir + "model.fbx");
            if (importer.globalScale != 100f || importer.importAnimation || (id == "marionette" && importer.weldVertices))
            {
                if (id == "marionette") importer.weldVertices = false;
                importer.globalScale = 100f;
                importer.importAnimation = false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "model.fbx");
            var root = new GameObject(id);
            try
            {
                var modelRoot = UnityEngine.Object.Instantiate(model, root.transform, false);
                foreach (var animator in root.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);
                var humanoid = Bind(root);
                var shader = Shader.Find("URPGenshinToon");
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Toon shader unavailable");
                var materials = new Dictionary<string,Material>();
                var bounds = new Bounds(humanoid.Hips.position,Vector3.zero);
                var outlineIndex = 0;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is not SkinnedMeshRenderer skin || renderer.name is "EyeStar" or "EffectMesh")
                    {
                        UnityEngine.Object.DestroyImmediate(renderer);
                        continue;
                    }
                    if (id == "marionette" && skin.name == "Face_Eye")
                        skin.sharedMesh = OpenEyeSockets(skin.sharedMesh, dir);
                    skin.updateWhenOffscreen = true;
                    for (var i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                        if (skin.sharedMesh.GetBlendShapeName(i).EndsWith("_Default"))
                            skin.SetBlendShapeWeight(i, 100f);
                    skin.sharedMaterials = skin.sharedMaterials.Select(m =>
                    {
                        var role = m.name.Split("_Mat_").Last();
                        if (!materials.TryGetValue(role, out var mat))
                            materials[role] = mat = Toon(dir,role,shader);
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
                    var mesh = new Mesh();
                    skin.BakeMesh(mesh);
                    foreach (var v in mesh.vertices) bounds.Encapsulate(skin.transform.TransformPoint(v));
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
                var height = bounds.size.y;
                Debug.Log($"NATIVE {id} size={bounds} foot={humanoid.LeftFoot.position:F3} hips={humanoid.Hips.position:F3}");
                if (!(height > .65f && height < 2.5f)) throw new InvalidDataException("Check FBX scale " + id);
                modelRoot.transform.position -= Vector3.up * bounds.min.y;
                BindSprings(humanoid, height);
                var movement = root.AddComponent<PrefabLocomotion>();
                movement.form = Enum.Parse<PrefabLocomotion.Form>(type);
                var speeds = PrefabLocomotion.For(movement.form);
                var path = dir + "character.prefab";
                root.SetActive(false);
                if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new InvalidDataException(path);
                builds.Add(CharacterPrefabBuilder.Model(id, path));
                var scale = humanoid.Hips.position.y / .82f;
                AvatarPackageWalk Gait(string key, float speed)
                {
                    var cycle = AssetDatabase.LoadAssetAtPath<AnimationClip>(Root + selection[key] + "/" + key + ".anim");
                    if (!cycle || cycle.length <= 0f) throw new InvalidDataException("Missing gait cycle " + key);
                    return new AvatarPackageWalk {
                        action = key, metersPerSecond = speed,
                        stride = new AvatarPackageStride { cycleMeters = speed * cycle.length /
                            (key == "walk" ? 1f : PrefabLocomotion.Preset.Pace) }
                    };
                }
                return new AvatarPackageBody {
                    height=height, radius=height*.14f, walk=Gait("walk", speeds.Walk),
                    gaits=new[] {Gait("run", speeds.Run), Gait("sprint", speeds.Sprint)},
                    grounding=new AvatarPackageGrounding {ankleHeight=humanoid.LeftFoot.position.y, maxPelvisOffset=.085f*scale}
                };
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Build()
        {
            var output = Environment.GetEnvironmentVariable("KATARUNE_CHARACTER_OUTPUT");
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Set KATARUNE_CHARACTER_OUTPUT");
            Directory.CreateDirectory(output);
            var selections = Import();
            foreach (var file in Directory.GetFiles(Root,"*.png",SearchOption.AllDirectories))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\','/'));
                var shadowRamp = file.EndsWith("_Shadow_Ramp.png") || file.EndsWith("Specular_Ramp.png");
                var normalMap = file.EndsWith("_Normalmap.png");
                var highlight = file.EndsWith("EyeHighlight_Diffuse.png");
                var ramp = file.EndsWith("Pupil_Blend_Ramp.png") || file.EndsWith("Pupil_Packed_Ramp.png");
                var srgb = !highlight && (file.EndsWith("_Diffuse.png") || file.EndsWith("_Ramp.png"));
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
            BuildClips(selections,builds);
            CharacterPrefabBuilder.BuildBundles(output, builds);
            foreach (var (id, _, _) in Models)
            {
                var actions = selections[id].Keys.Select(key => new AvatarPackageAction {
                    id=Guid.NewGuid().ToString(), key=key, name=key,
                    playback=new AvatarPackagePlayback { motion=selections[id][key].ToLowerInvariant()+"/"+key+".bundle",
                        kind=Loop(key) ? "loop" : "oneShot", layer="body", blendSeconds=.16f }
                }).ToArray();
                var package = new AvatarCharacterPackage {
                    id=id, model=id+".prefab.bundle", body=bodies[id], actions=actions, version="1.0.0",
                    idle=new AvatarPackageIdle { @base=actions.Single(a => a.key=="idle").id },
                    bindings=Array.Empty<AvatarActionBinding>()
                };
                File.WriteAllText(Path.Combine(output,id+".json"), JsonUtility.ToJson(package,true));
            }
            Debug.Log("NATIVE packages built");
        }
    }
}
