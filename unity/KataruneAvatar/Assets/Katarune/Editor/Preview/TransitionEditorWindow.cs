using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Editor
{
    public sealed class TransitionEditorWindow : EditorWindow
    {
        const string LastFile = "Katarune.TransitionEditor.LastManifest";
        static readonly float[] Speeds = { .1f, .25f, .5f, 1f };
        static readonly string[] Rates = { "0.1×", "0.25×", "0.5×", "1×" };
        static readonly string[] Metrics = { "世界高度 Y · cm", "世界前后 Z · cm", "世界位置 X · cm", "局部旋转变化 · °/帧", "高度变化 · cm/帧" };
        static readonly Color Teal = new(.15f, .78f, .73f);
        static readonly Color Gold = new(1f, .68f, .25f);
        TransitionPreview preview;
        TransitionLane body, aux;
        string[] files, characters, keys;
        string message;
        int character, a, b, frame, radius = 24, speed = 1, bone, metric;
        bool linked = true, playing, repeat = true, dirty = true;
        double last;
        float yaw = 25, pitch = 4, zoom = 1.05f, height = .8f;
        float[] values;
        Vector2 scroll;

        [MenuItem("Katarune/动画衔接编辑器")]
        public static void Open()
        {
            var window = GetWindow<TransitionEditorWindow>("动画衔接编辑器");
            window.minSize = new Vector2(860, 610);
            window.Show();
        }

        void OnEnable()
        {
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.delayCall += Restore;
        }

        void Restore()
        {
            if (!this || preview != null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var path = EditorPrefs.GetString(LastFile, Environment.GetEnvironmentVariable("KATARUNE_REVIEW_PACKAGE") ?? "");
            if (File.Exists(path)) Load(path);
        }

        void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Clear();
            if (state == PlayModeStateChange.EnteredEditMode) Restore();
        }

        void OnDisable()
        {
            EditorApplication.delayCall -= Restore;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            Clear();
        }

        void Clear()
        {
            playing = false;
            preview?.Dispose();
            preview = null;
        }

        void Load(string path)
        {
            Clear();
            try
            {
                files = Directory.GetFiles(Path.GetDirectoryName(path), "*.json").OrderBy(p => p).ToArray();
                characters = files.Select(Path.GetFileNameWithoutExtension).ToArray();
                character = Math.Max(0, Array.FindIndex(files, p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
                preview = new TransitionPreview(path);
                keys = preview.clips.Select(c => c.key).ToArray();
                bone = 0;
                if (!Preset("run-start", "run", -1, 28)) Choose(0, 1);
                EditorPrefs.SetString(LastFile, path);
            }
            catch (Exception ex) { Clear(); message = ex.Message; }
            Repaint();
        }

        bool Preset(string from, string to, int exit, int entry)
        {
            int i = Array.IndexOf(keys, from), j = Array.IndexOf(keys, to);
            if (i < 0 || j < 0) { message = "角色缺少该动作组合"; return false; }
            Choose(i, j, exit, entry);
            return true;
        }

        void Choose(int i, int j, int exit = -1, int entry = 0)
        {
            try
            {
                preview.Select(i, j);
                a = i; b = j;
                body = aux = new TransitionLane
                {
                    exit = exit < 0 ? preview.A.Last : Mathf.Min(exit, preview.A.Last),
                    entry = Mathf.Min(entry, preview.B.Last)
                };
                linked = true;
                message = null;
                dirty = true;
                Seek(0);
            }
            catch (Exception ex)
            {
                if (preview.A == null) throw;
                message = ex.Message;
            }
        }

        void Seek(int f)
        {
            playing = false;
            frame = Mathf.Clamp(f, -radius, radius);
            Repaint();
        }

        void Toggle()
        {
            if (!playing && frame == radius) frame = -radius;
            playing = !playing;
            last = EditorApplication.timeSinceStartup;
            Repaint();
        }

        void Update()
        {
            if (!playing || preview == null) return;
            var rate = 60d * Speeds[speed];
            var n = (int)((EditorApplication.timeSinceStartup - last) * rate);
            if (n < 1) return;
            last += n / rate;
            frame += n;
            if (frame > radius)
            {
                if (repeat) frame = (frame + radius) % (2 * radius + 1) - radius;
                else Seek(radius);
            }
            Repaint();
        }

        void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("退出播放模式后可编辑动作衔接。", MessageType.Info);
                return;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("打开运行清单…", EditorStyles.toolbarButton, GUILayout.Width(120)))
                {
                    var path = EditorUtility.OpenFilePanel("选择原始角色运行清单", Path.GetDirectoryName(EditorPrefs.GetString(LastFile, "")) ?? "", "json");
                    if (path.Length > 0) { Load(path); GUIUtility.ExitGUI(); }
                }
                if (preview != null)
                {
                    var index = EditorGUILayout.Popup(character, characters, EditorStyles.toolbarPopup, GUILayout.Width(125));
                    if (index != character) { Load(files[index]); GUIUtility.ExitGUI(); }
                    if (GUILayout.Button("起跑 → 跑步", EditorStyles.toolbarButton)) Preset("run-start", "run", -1, 28);
                    if (GUILayout.Button("跑步 → 左停", EditorStyles.toolbarButton)) Preset("run", "run-stop-left", 19, 0);
                    if (GUILayout.Button("跑步 → 右停", EditorStyles.toolbarButton)) Preset("run", "run-stop-left+Mirror", 39, 0);
                    if (GUILayout.Button("左停 → 待机", EditorStyles.toolbarButton)) Preset("run-stop-left", "idle", -1, 0);
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("仅预览  ·  60 Hz", EditorStyles.miniLabel);
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            if (preview == null)
            {
                EditorGUILayout.HelpBox("打开「Unity逐帧检查」中的角色 JSON。加载后可直接切换同目录的其他角色，无需进入播放模式。", MessageType.Info);
                return;
            }
            var e = Event.current;
            if (e.type == EventType.KeyDown && !EditorGUIUtility.editingTextField)
            {
                if (e.keyCode == KeyCode.Space) { Toggle(); e.Use(); }
                else if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow)
                {
                    Seek(frame + (e.keyCode == KeyCode.LeftArrow ? -1 : 1) * (e.shift ? 10 : 1));
                    e.Use();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                var area = GUILayoutUtility.GetRect(200, 210, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(394)))
                {
                    scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Width(394), GUILayout.Height(Mathf.Max(208, position.height - 315)));
                    Controls();
                    EditorGUILayout.EndScrollView();
                }
                DrawModel(area);
            }
            Transport();
            Timeline("主骨", body);
            Timeline("辅骨", linked ? body : aux);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                bone = EditorGUILayout.Popup(bone, preview.boneNames);
                metric = EditorGUILayout.Popup(metric, Metrics, GUILayout.Width(180));
                if (EditorGUI.EndChangeCheck()) dirty = true;
                if (GUILayout.Button("正面", GUILayout.Width(50))) yaw = 0;
                if (GUILayout.Button("侧面", GUILayout.Width(50))) yaw = 90;
                if (GUILayout.Button("背面", GUILayout.Width(50))) yaw = 180;
                if (GUILayout.Button("复位", GUILayout.Width(50))) { yaw = 25; pitch = 4; zoom = 1.05f; height = .8f; }
            }
            DrawGraph(GUILayoutUtility.GetRect(100, 115, GUILayout.ExpandWidth(true)));
            GUILayout.Label("空格 播放   ·   ← → 单帧   ·   Shift 加速   ·   拖动时间轴定位   ·   左键旋转 / 右键升降 / 滚轮缩放   ·   无物理、足部 IK 和运行时平滑", EditorStyles.centeredGreyMiniLabel);
        }

        void Controls()
        {
            var width = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 92;
            try
            {
                var i = EditorGUILayout.Popup("A  离开动作", a, keys);
                var j = EditorGUILayout.Popup("B  目标动作", b, keys);
                if (i != a || j != b) Choose(i, j);
                EditorGUI.BeginChangeCheck();
                Lane("主骨骼", ref body, false);
                linked = EditorGUILayout.ToggleLeft("辅助骨骼跟随主骨骼", linked);
                if (linked) aux = body;
                using (new EditorGUI.DisabledScope(linked)) Lane("辅助骨骼", ref aux, true);
                if (EditorGUI.EndChangeCheck()) dirty = true;
                EditorGUILayout.HelpBox("退出帧是最后一帧纯 A。第 0 帧开始采入 B，混合为 0 时直接切换。辅骨延迟为负时提前切换。换动作会重置参数。", MessageType.None);
            }
            finally { EditorGUIUtility.labelWidth = width; }
        }

        void Lane(string label, ref TransitionLane lane, bool delayed)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label(label, EditorStyles.boldLabel);
            lane.exit = EditorGUILayout.IntSlider("A  退出帧", lane.exit, 0, preview.A.Last);
            lane.entry = EditorGUILayout.IntSlider("B  进入帧", lane.entry, 0, preview.B.Last);
            lane.blend = EditorGUILayout.IntSlider("混合帧数", lane.blend, 0, 60);
            if (delayed) lane.delay = EditorGUILayout.IntSlider("辅骨延迟", lane.delay, -30, 30);
            lane.smooth = EditorGUILayout.Toggle("平滑曲线", lane.smooth);
            var t = frame - lane.delay;
            GUILayout.Label($"A  F{preview.A.At(lane.exit + t + 1)}      B  F{preview.B.At(lane.entry + t)}      B 权重  {lane.Weight(frame):P0}", EditorStyles.miniLabel);
        }

        void Transport()
        {
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(playing ? "暂停" : "播放", GUILayout.Width(60))) Toggle();
            if (GUILayout.Button("−1", GUILayout.Width(38))) Seek(frame - 1);
            if (GUILayout.Button("+1", GUILayout.Width(38))) Seek(frame + 1);
            if (GUILayout.Button("切点", GUILayout.Width(50))) Seek(0);
            speed = EditorGUILayout.Popup(speed, Rates, GUILayout.Width(65));
            repeat = GUILayout.Toggle(repeat, "循环", GUILayout.Width(52));
            GUILayout.Label("前后帧", GUILayout.Width(48));
            var next = EditorGUILayout.IntSlider(radius, 5, 120, GUILayout.Width(160));
            if (radius != next) { radius = next; dirty = true; Seek(frame); }
            var f = EditorGUILayout.IntSlider(frame, -radius, radius);
            if (f != frame) Seek(f);
        }

        float X(Rect r, int f) => Mathf.Lerp(r.x, r.xMax, (f + radius) / (2f * radius));

        void Scrub(Rect r)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition) && e.button == 0)
            {
                GUI.FocusControl(null);
                GUIUtility.hotControl = id;
            }
            if (GUIUtility.hotControl != id) return;
            if (e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
            else if (e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
            {
                Seek(Mathf.RoundToInt(Mathf.InverseLerp(r.x, r.xMax, e.mousePosition.x) * radius * 2) - radius);
                e.Use();
            }
        }

        void Markers(Rect r)
        {
            EditorGUI.DrawRect(new Rect(X(r, 0), r.y, 1, r.height), Color.white);
            EditorGUI.DrawRect(new Rect(X(r, frame) - 1, r.y, 2, r.height), new Color(1, .35f, .42f));
        }

        void Timeline(string title, TransitionLane lane)
        {
            var r = GUILayoutUtility.GetRect(100, 20, GUILayout.ExpandWidth(true));
            Scrub(r);
            if (Event.current.type != EventType.Repaint) return;
            for (var i = -radius; i <= radius; i++)
            {
                var x = X(r, i);
                var half = r.width / (4 * radius);
                EditorGUI.DrawRect(Rect.MinMaxRect(Mathf.Max(r.x, x - half), r.y, Mathf.Min(r.xMax, x + half + .5f), r.yMax),
                    Color.Lerp(Teal, Gold, lane.Weight(i)) * new Color(.58f, .58f, .58f, 1));
            }
            GUI.Label(r, "  " + title + "  A", EditorStyles.whiteLabel);
            GUI.Label(new Rect(r.xMax - 25, r.y, 24, r.height), "B", EditorStyles.whiteLabel);
            Markers(r);
        }

        void DrawGraph(Rect rect)
        {
            var r = new Rect(rect.x + 66, rect.y + 9, rect.width - 142, rect.height - 18);
            Scrub(r);
            if (Event.current.type != EventType.Repaint) return;
            if (dirty)
            {
                values = new float[2 * radius + 1];
                var target = preview.bones[bone];
                var previous = Quaternion.identity;
                float lastY = 0;
                for (int f = -radius - 1; f <= radius; ++f)
                {
                    preview.Sample(body, aux, f, linked);
                    var p = target.position * 100;
                    if (f >= -radius)
                        values[f + radius] = metric switch
                        {
                            0 => p.y, 1 => p.z, 2 => p.x,
                            3 => Quaternion.Angle(previous, target.localRotation),
                            _ => p.y - lastY
                        };
                    previous = target.localRotation;
                    lastY = p.y;
                }
                preview.Sample(body, aux, frame, linked);
                dirty = false;
            }
            EditorGUI.DrawRect(rect, new Color(.09f, .115f, .15f));
            float min = values.Min(), max = values.Max();
            float Y(float v) => Mathf.Lerp(r.yMax, r.y, max == min ? .5f : Mathf.InverseLerp(min, max, v));
            if (min < 0 && max > 0) EditorGUI.DrawRect(new Rect(r.x, Y(0), r.width, 1), Color.gray);
            var points = new Vector3[values.Length];
            for (int i = 0; i < points.Length; ++i) points[i] = new Vector3(X(r, i - radius), Y(values[i]));
            Handles.BeginGUI();
            using (new Handles.DrawingScope(Teal)) Handles.DrawAAPolyLine(2.5f, points);
            Handles.EndGUI();
            Markers(r);
            var pt = points[frame + radius];
            EditorGUI.DrawRect(new Rect(pt.x - 3, pt.y - 3, 6, 6), Gold);
            GUI.Label(new Rect(5, r.y - 6, 61, 22), max.ToString("F2"), EditorStyles.whiteLabel);
            GUI.Label(new Rect(5, r.yMax - 12, 61, 22), min.ToString("F2"), EditorStyles.whiteLabel);
            GUI.Label(new Rect(r.xMax + 8, r.center.y - 18, 66, 43), $"F{frame}\n{values[frame + radius]:F2}", EditorStyles.whiteLabel);
        }

        void DrawModel(Rect r)
        {
            var e = Event.current;
            if (r.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDown) { GUI.FocusControl(null); e.Use(); }
                if (e.type == EventType.MouseDrag)
                {
                    if (e.button == 0) { yaw += e.delta.x * .5f; pitch = Mathf.Clamp(pitch + e.delta.y * .4f, -85, 85); }
                    else height += e.delta.y * zoom * .003f;
                    e.Use(); Repaint();
                }
                if (e.type == EventType.ScrollWheel)
                {
                    zoom = Mathf.Clamp(zoom + e.delta.y * .04f, .1f, 4);
                    e.Use(); Repaint();
                }
            }
            if (e.type != EventType.Repaint || r.height < 8 || r.width < 8) return;
            preview.Sample(body, aux, frame, linked);
            var view = preview.view;
            view.BeginPreview(r, GUIStyle.none);
            var camera = view.camera;
            camera.orthographicSize = zoom;
            var target = Vector3.up * height;
            camera.transform.position = target + Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * 5;
            camera.transform.LookAt(target);
            view.Render(true);
            GUI.DrawTexture(r, view.EndPreview(), ScaleMode.StretchToFill, false);
        }
    }
}
