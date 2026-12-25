using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public sealed class OriginalFrameReview : EditorWindow
    {
        [MenuItem("Katarune/原始动作逐帧检查")]
        public static void Open()
        {
            var w = GetWindow<OriginalFrameReview>(true, "原始动作逐帧检查");
            w.minSize = new Vector2(730, 540);
            if (w.position.width < 820 || w.position.height < 650)
            {
                var main = EditorGUIUtility.GetMainWindowPosition();
                float width = Mathf.Min(1000, main.width * .85f), height = Mathf.Min(900, main.height * .88f);
                w.position = new Rect(main.center.x - width/2, main.center.y - height/2, width, height);
            }
            w.Show();
            w.Focus();
            var path = Environment.GetEnvironmentVariable("KATARUNE_REVIEW_PACKAGE");
            if (File.Exists(path)) w.Load(path);
        }

        private PreviewRenderUtility view;
        private NativePackageMotionSampler sampler;
        private readonly List<AssetBundle> bundles = new();
        private readonly List<IPackageMotionSource> tracks = new();
        private readonly List<string> labels = new();
        private int a, b, start = 49, entry, overlap = 24;
        private float frame;
        private bool raw, half;
        private readonly List<IPackageMotionSource> originals = new();
        private IPackageMotionSource Track(int index) => raw ? originals[index] ?? tracks[index] : tracks[index];

        [MenuItem("Katarune/检查修正前待机")]
        public static void ReviewRaw()
        {
            var window = GetWindow<OriginalFrameReview>(true, "原始动作逐帧检查");
            if (window.sampler == null) Open();
            if (window.sampler == null || window.originals[0] == null) return;
            window.raw = true;
            window.Jump(27.5f);
            window.Focus();
        }

        private void Jump(float target)
        {
            a = 0;
            playing = dual = false;
            half = true;
            frame = target;
            yaw = 0; pitch = 1; height = .69f; zoom = .64f;
            Repaint();
        }
        private float yaw = 25, pitch = 4, zoom = 1.12f, height = .92f;
        private bool dual, playing;
        private double last;
        private string error;
        private static readonly Dictionary<string,string> Names = new()
        {
            ["idle"]="自动待机", ["show-01"]="闲置待机 01", ["show-02"]="闲置待机 02",
            ["walk"]="行走", ["run"]="跑步", ["run-start"]="走转跑", ["run-to-walk"]="跑转走",
            ["walk-stop-left"]="行走停步", ["run-stop-left"]="跑步停步", ["sprint"]="冲刺循环",
            ["sprint-start"]="冲刺起步", ["sprint-stop-left"]="冲刺停步", ["sprint-to-run"]="冲刺转跑"
        };

        private void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (!this || sampler != null) return;
                var path = Environment.GetEnvironmentVariable("KATARUNE_REVIEW_PACKAGE");
                if (File.Exists(path)) Load(path);
            };
        }
        private void OnDisable() => Clear();
        private void Clear()
        {
            playing = false;
            foreach (var t in tracks) t.Dispose();
            foreach (var t in originals) t?.Dispose();
            originals.Clear();
            tracks.Clear(); labels.Clear();
            sampler?.Dispose(); sampler = null;
            view?.Cleanup(); view = null;
            foreach(var bundle in bundles) if(bundle) bundle.Unload(true);
            bundles.Clear();
        }

        private AssetBundle Bundle(string file)
        {
            var result = AssetBundle.LoadFromFile(file);
            if (!result) throw new InvalidDataException("资源已占用或加载失败 " + Path.GetFileName(file));
            bundles.Add(result);
            return result;
        }
        private void Load(string file)
        {
            Clear(); error = null;
            try
            {
                var package = JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(file));
                var template = Bundle(package.model).LoadAsset<GameObject>(CharacterPrefab.Address);
                CharacterPrefab.Validate(template);
                view = new PreviewRenderUtility();
                var model = Object.Instantiate(template);
                view.AddSingleGO(model);
                var rig = model.GetComponent<OriginalAvatarBinding>();
                if (!rig) throw new InvalidDataException("需要原始 Avatar 角色。");
                model.SetActive(true);
                sampler = new NativePackageMotionSampler(null, rig);
                foreach(var item in Names)
                {
                    var action = package.actions.FirstOrDefault(x => x.key == item.Key);
                    if(action == null) continue;
                    var pack = Bundle(action.playback.motion);
                    var clip = AvatarMotionPacks.ValidatePackageClip(pack.LoadAsset<AvatarMotionLibrary>(AvatarMotionPacks.LibraryAssetName));
                    void Add(AnimationClip c,string suffix)
                    {
                        var key = item.Key + suffix;
                        if (!rig.pairs.Any(p => p.action == key && p.auxiliary)) throw new InvalidDataException("缺少辅骨 " + key);
                        tracks.Add(sampler.Create(c, key));
                        labels.Add(item.Value + "   " + key);
                        // Only change the preview instance while creating the second playable.
                        // Keep the exact same body clip, timing and auxiliary mask in both views.
                        var i = Array.FindIndex(rig.pairs, p => p.action == key);
                        var pair = rig.pairs[i];
                        var folder = Environment.GetEnvironmentVariable("KATARUNE_ORIGINAL_SOURCE")
                            ?? "Assets/KataruneLocal/OriginalSample";
                        var slot = NativeCharacterBuilder.BodyMotionSlots().FirstOrDefault(s => s.key == item.Key);
                        var sourceName = pair.auxiliary.name;
                        if (!sourceName.StartsWith("Ani_Avatar_", StringComparison.Ordinal) && slot.suffix != null &&
                            Directory.Exists(folder))
                            sourceName = Directory.GetFiles(folder, "Ani_Avatar_*_" + slot.suffix + suffix + ".anim")
                                .Select(Path.GetFileNameWithoutExtension).SingleOrDefault() ?? sourceName;
                        var original = sourceName.StartsWith("Ani_Avatar_", StringComparison.Ordinal)
                            ? AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "/" + sourceName + ".anim")
                            : null;
                        if (!original || original.name != sourceName) originals.Add(null);
                        else
                        {
                            try
                            {
                                rig.pairs[i].auxiliary = original;
                                originals.Add(sampler.Create(c, key));
                            }
                            finally { rig.pairs[i] = pair; }
                        }
                    }
                    Add(clip,"");
                    if(pack.Contains(AvatarMotionPacks.MirrorAssetName))
                    {
                        var mirror = pack.LoadAsset<AnimationClip>(AvatarMotionPacks.MirrorAssetName);
                        AvatarMotionPacks.ValidateMirror(clip, mirror);
                        Add(mirror,"+Mirror");
                    }
                }
                a=0;b=1;frame=0;dual=false;raw=half=false;
                var skirt = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Bone_SkirtA01_M");
                Debug.Log($"SKIRT_SOURCE bone={skirt != null} original={originals[0] != null} label={labels[0]} aux={rig.pairs.First(p=>p.action=="idle").auxiliary.name}");
                if (skirt && originals[0] != null && labels[0].EndsWith("   idle", StringComparison.Ordinal))
                {
                    foreach (var n in new[] { 27, 93 })
                    {
                        Quaternion Pose(IPackageMotionSource track, float at)
                        {
                            sampler.BeginMix();
                            sampler.AddInput(track, at / 60f, 1f);
                            sampler.EvaluateMix(null, null, 0, 0);
                            return skirt.localRotation;
                        }
                        var left = Pose(originals[0], n);
                        var mid = Pose(originals[0], n + .5f);
                        var right = Pose(originals[0], n + 1);
                        var fixedMid = Pose(tracks[0], n + .5f);
                        Debug.Log($"SKIRT_REVIEW frame={n}.5 rawDelta={Quaternion.Angle(left, mid):F3} fixedDelta={Quaternion.Angle(left, fixedMid):F3} keyDelta={Quaternion.Angle(left,right):F3}");
                    }
                }
                view.camera.clearFlags=CameraClearFlags.SolidColor;
                view.camera.backgroundColor=new Color(.52f,.59f,.66f);
                view.camera.orthographic=true;
                view.camera.nearClipPlane=.02f; view.camera.farClipPlane=30;
                view.lights[0].intensity=1.15f; view.lights[0].transform.rotation=Quaternion.Euler(40,200,0);
                view.lights[1].intensity=.5f;
                view.ambientColor=Color.gray;
                Debug.Log("FRAME_REVIEW loaded " + package.version + " tracks=" + tracks.Count);
                Repaint();
            }
            catch(Exception e){ Clear(); error=e.Message; Debug.LogException(e); }
        }

        private int End(int i) => Mathf.RoundToInt(tracks[i].Duration*60);
        private int Limit => dual ? start + Mathf.Max(overlap, End(b)*2) : End(a);
        private void Update()
        {
            if (!playing || sampler==null) return;
            var n=(int)((EditorApplication.timeSinceStartup-last)*60);
            if(n<1)return;
            last+=n/60d; frame=(frame+n)%(Limit+1); Repaint();
        }
        private void Preset(string left,string right,int exit,int span)
        {
            a=labels.FindIndex(s=>s.EndsWith("   "+left,StringComparison.Ordinal));
            b=labels.FindIndex(s=>s.EndsWith("   "+right,StringComparison.Ordinal));
            if(a<0||b<0){ a=0;b=0;dual=false;return; }
            start=exit;overlap=span;entry=0;dual=true;frame=start;playing=false;
        }
        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("加载运行清单",GUILayout.Width(110)))
            {
                var f=EditorUtility.OpenFilePanel("选择已验证的运行清单","","json");
                if(f.Length>0) Load(f);
            }
            if(sampler!=null)
            {
                if(GUILayout.Button("待机首帧")){a=0;frame=0;playing=false;dual=false;}
                if(GUILayout.Button("待机 → 01"))Preset("idle","show-01",90,12);
                if(GUILayout.Button("走 → 跑"))Preset("walk","run-start",32,16);
                if(GUILayout.Button("跑 → 走"))Preset("run","run-to-walk",12,18);
                if(GUILayout.Button("冲刺 49"))Preset("sprint-start","sprint",49,24);
                if(GUILayout.Button("冲刺 51"))Preset("sprint-start","sprint",51,22);
            }
            EditorGUILayout.EndHorizontal();
            if (sampler==null){EditorGUILayout.HelpBox(error??"请选择本地运行清单。",MessageType.Info);return;}
            EditorGUILayout.BeginHorizontal();
            a=EditorGUILayout.Popup(a,labels.ToArray());
            dual=GUILayout.Toggle(dual,"混合",GUILayout.Width(60));
            using(new EditorGUI.DisabledScope(!dual))b=EditorGUILayout.Popup(b,labels.ToArray());
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            raw = GUILayout.Toggle(raw, "修正前辅骨", GUILayout.Width(95));
            half = GUILayout.Toggle(half, "半帧步进", GUILayout.Width(86));
            if (GUILayout.Button("待机 27.5 帧", GUILayout.Width(105))) Jump(27.5f);
            if (GUILayout.Button("待机 93.5 帧", GUILayout.Width(105))) Jump(93.5f);
            GUILayout.Label(!raw ? "人物包 · 已修正" : originals[a] == null || dual && originals[b] == null
                ? "缺少源文件的轨道使用人物包" : "原始 .anim · 未修正");
            EditorGUILayout.EndHorizontal();
            if(dual)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUIUtility.labelWidth=80;
                start=Mathf.Clamp(EditorGUILayout.IntField("起混帧",start),0,End(a));
                entry=Mathf.Clamp(EditorGUILayout.IntField("进入帧",entry),0,End(b));
                overlap=Mathf.Clamp(EditorGUILayout.IntField("混合帧数",overlap),1,300);
                EditorGUIUtility.labelWidth=0;
                EditorGUILayout.EndHorizontal();
            }
            var e=Event.current;
            void Step(int n){playing=false; frame=Mathf.Clamp(frame+n*(half ? .5f : 1f),0,Limit);Repaint();}
            if(e.type==EventType.KeyDown && !EditorGUIUtility.editingTextField)
            {
                if(e.keyCode==KeyCode.LeftArrow || e.keyCode==KeyCode.RightArrow){ Step((e.keyCode==KeyCode.LeftArrow?-1:1)*(e.shift?10:1));e.Use(); }
                else if(e.keyCode==KeyCode.Space){playing=!playing;last=EditorApplication.timeSinceStartup;e.Use();}
            }
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button(playing?"暂停":"播放",GUILayout.Width(55))){playing=!playing;last=EditorApplication.timeSinceStartup;}
            if(GUILayout.Button("◀",GUILayout.Width(35)))Step(-1);
            if(GUILayout.Button("▶",GUILayout.Width(35)))Step(1);
            EditorGUI.BeginChangeCheck();
            var f2=EditorGUILayout.Slider(frame,0,Limit);
            if(EditorGUI.EndChangeCheck()){playing=false;frame=half ? Mathf.Round(f2*2)/2 : Mathf.Round(f2);}
            frame = Mathf.Clamp(frame,0,Limit);
            EditorGUILayout.EndHorizontal();
            var t=dual?Mathf.Clamp01((frame-start)/(float)overlap):0;
            var weight=Mathf.SmoothStep(0,1,t);
            float At(int i,float n)=>n<=End(i)?n:n%Math.Max(1,End(i));
            float fa=At(a,frame),fb=At(b,entry+Math.Max(0,frame-start));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"60 Hz    {frame/60f:F3} s     A {fa}/{End(a)}"+(dual?$"     B {fb}/{End(b)}     B 权重 {weight:P1}":""));
            if(GUILayout.Button("正面",GUILayout.Width(56)))yaw=0;
            if(GUILayout.Button("侧面",GUILayout.Width(56)))yaw=90;
            if(GUILayout.Button("背面",GUILayout.Width(56)))yaw=180;
            if(GUILayout.Button("复位",GUILayout.Width(56))){yaw=25;pitch=4;zoom=1.12f;height=.92f;}
            EditorGUILayout.EndHorizontal();
            GUILayout.Label("← / → 步进     Shift 加速     空格播放     拖动旋转     右键升降     滚轮缩放     ·     独立采样，无移动物理和 IK",EditorStyles.miniLabel);
            var rect=GUILayoutUtility.GetRect(100,100,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
            if(rect.Contains(e.mousePosition))
            {
                if(e.type==EventType.MouseDown){GUI.FocusControl(null);e.Use();}
                if(e.type==EventType.MouseDrag){if(e.button==0){yaw+=e.delta.x*.5f;pitch=Mathf.Clamp(pitch+e.delta.y*.4f,-85,85);}else height+=e.delta.y*zoom*.003f;e.Use();Repaint();}
                if(e.type==EventType.ScrollWheel){zoom=Mathf.Clamp(zoom+e.delta.y*.04f,.15f,4f);e.Use();Repaint();}
            }
            if(e.type!=EventType.Repaint || rect.height<8)return;
            sampler.BeginMix();
            sampler.AddInput(Track(a),fa/60f,1-weight);
            sampler.AddInput(Track(b),fb/60f,weight);
            sampler.EvaluateMix(null,null,0,0);
            view.BeginPreview(rect,GUIStyle.none);
            var camera=view.camera;
            camera.orthographicSize=zoom;
            var dir=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
            camera.transform.position=Vector3.up*height+dir*5;
            camera.transform.LookAt(Vector3.up*height);
            view.Render(true);
            var image=view.EndPreview();
            GUI.DrawTexture(rect,image,ScaleMode.StretchToFill,false);
        }
    }
}
