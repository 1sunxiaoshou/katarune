using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AnimeStudio;
using Newtonsoft.Json;

public static partial class GameExtractor
{
    // GI 7.3, ConfigAnimatorEventPattern (MonoBehaviour). Keep serialized order, raw
    // arguments and offsets. These codes are not Unity's AnimationEvent enumeration.
    private record PatternEvent(int offset, int kind, float value, int[] flags, string[] strings,
        float[] floats, int[] tail, string[] ss2, int[] yy);
    private record PatternGroup(string label, int offset, PatternEvent[] events);
    private record Pattern(string file, long cabOffset, string cab, string pathID, string name,
        string scriptPathID, string sha256, int bytes, PatternGroup[] groups);

    private static Pattern DecodePattern(MapEntry row, string cab, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        using var reader = new BinaryReader(stream);
        int I() => reader.ReadInt32();
        int Count(int limit)
        {
            int n = I();
            if (n < 0 || n > limit || n > stream.Length - stream.Position)
                throw new InvalidDataException($"事件表 {row.Name} 计数无效 @ {stream.Position - 4}");
            return n;
        }
        string S()
        {
            int n = Count(1 << 20);
            var s = new UTF8Encoding(false, true).GetString(reader.ReadBytes(n));
            for (int j = 0; j < (-n & 3); j++)
                if (reader.ReadByte() != 0) throw new InvalidDataException("事件表字符串未对齐");
            return s;
        }
        T[] ArrayOf<T>(int n, Func<T> next)
        {
            var a = new T[n];
            for (int i = 0; i < n; i++) a[i] = next();
            return a;
        }
        PatternEvent ReadEvent() => new((int)stream.Position, I(), reader.ReadSingle(), ArrayOf(3, I),
            ArrayOf(Count(200), S), ArrayOf(Count(200), reader.ReadSingle), ArrayOf(4, I),
            ArrayOf(Count(1000), S), ArrayOf(Count(1000), I));
        PatternGroup ReadGroup()
        {
            var pos = (int)stream.Position;
            return new(S(), pos, ArrayOf(Count(6000), ReadEvent));
        }
        stream.Position = 20;
        string script = reader.ReadInt64().ToString();
        if (S() != row.Name) throw new InvalidDataException($"事件表名称错位：{row.Name}");
        var groups = ArrayOf(Count(200000), ReadGroup);
        if (stream.Position != bytes.Length) throw new InvalidDataException($"事件表存在未解析尾部：{row.Name}");
        return new(Path.GetFileName(row.Source), row.Offset, cab, row.PathID.ToString(), row.Name,
            script, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.Length, groups);
    }

    private static List<Pattern> ReadPatterns(List<MapEntry> entries, Game game)
    {
        var result = new List<Pattern>();
        AssetsHelper.Minimal = true;
        try
        {
            foreach (var block in entries.Where(e => e.Type == "EventPattern").GroupBy(e => e.Source))
            {
                var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
                var lookup = block.ToDictionary(e => (e.Offset, e.PathID));
                try
                {
                    mgr.LoadFiles(block.Key);
                    foreach (var file in mgr.assetsFileList)
                    foreach (var info in file.m_Objects.Where(o => (int)o.classID == 114))
                    {
                        if (!lookup.Remove((file.offset, info.m_PathID), out var row)) continue;
                        var r = new ObjectReader(file.reader, file, info, game);
                        r.Reset();
                        byte[] data = r.ReadBytes((int)info.byteSize);
                        long script = BitConverter.ToInt64(data, 20);
                        var meta = file.m_Objects.Single(o => o.m_PathID == script && (int)o.classID == 115);
                        var sr = new ObjectReader(file.reader, file, meta, game);
                        sr.Reset();
                        if (BitConverter.ToInt32(data, 16) != 0 || sr.ReadAlignedString() != "ConfigAnimatorEventPattern")
                            throw new InvalidDataException($"不支持的事件组件：{row.Name}");
                        result.Add(DecodePattern(row, file.fileName, data));
                    }
                    if (lookup.Count > 0) throw new InvalidDataException($"事件索引已过期：{Path.GetFileName(block.Key)}");
                }
                finally { mgr.Clear(); }
            }
        }
        finally { AssetsHelper.Minimal = false; }
        Console.WriteLine($"已核对 {result.Count} 份事件表，共 {result.Sum(p => p.groups.Sum(g => g.events.Length))} 条记录。");
        return result;
    }

    private static Pattern[] DisplayPatterns(CharSpec ch, List<Pattern> all)
    {
        string actor = ch.ModelName["Avatar_".Length..];
        string shortName = actor.Split('_').Last();
        // Select by group, not by file name. Shared, per-character and dedicated
        // _Show tables can all contribute. Never import an NPC group by substring.
        bool Match(string s) =>
            (s.StartsWith("Manekin_" + shortName + "_Show", StringComparison.Ordinal) &&
                Regex.IsMatch(s, @"_Show\d+(_|$)")) ||
            s == "TeamConfig_" + actor || s == "TeamConfig_BS_" + actor || s == "TeamConfig_AS_" + actor;
        var found = all.Select(p => p with { groups = p.groups.Where(g => Match(g.label)).ToArray() })
            .Where(p => p.groups.Length > 0).ToArray();
        var duplicate = found.SelectMany(p => p.groups).GroupBy(g => g.label).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null) throw new InvalidDataException($"重复展示事件组：{duplicate.Key}");
        var related = all.Select(t => t with { groups = t.groups.Where(g =>
                g.label.StartsWith("Manekin_" + shortName + "_", StringComparison.Ordinal) && !Match(g.label)).ToArray() })
            .Where(t => t.groups.Length > 0);
        // A named reference group can identify an otherwise argument-less switch.
        // It is evidence only: it must never enter the display timeline.
        var guards = found.Select(t => t.sha256).ToHashSet();
        var references = all.Where(t => guards.Contains(t.sha256)).Select(t => t with
        {
            groups = t.groups.Where(g => g.label == shortName + "_NoIK").ToArray()
        }).Where(t => t.groups.Length > 0);
        return found.Concat(ExpressionPatterns(ch, all)).Concat(related).Concat(references).ToArray();
    }

    // Some characters put expression events in a separate table shared by the
    // whole team UI. CombatEmotion also contains explicitly named Show clips.
    // Match both the owning avatar and the display section, never a partial name.
    private static Pattern[] ExpressionPatterns(CharSpec ch, List<Pattern> all)
    {
        string key = ch.ModelName.Split('_').Last();
        string prefix = "Emo_Avatar_" + key + "_";
        bool Match(string table, PatternGroup group)
        {
            if (!group.label.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var suffix = group.label[prefix.Length..];
            if (table == "EventPattern_Manekin_TeamEmotion")
                return Regex.IsMatch(suffix, @"^TeamConfig_\d+(BS|Loop|AS)$");
            if (table != "EventPattern_" + ch.ModelName["Avatar_".Length..] + "_CombatEmotion") return false;
            var show = Regex.Match(suffix, @"(?:^|_)(Show_\d+(?:BS|AS|Loop(?:_[A-Z])?)?)$");
            if (!show.Success) return false;
            var expected = "Cs_Emo_Avatar_" + key + "_" + show.Groups[1].Value;
            return group.events.Any(e => e.kind == 35 && e.value == 0 &&
                e.strings.Any(path => path.Split('/').Last() == expected));
        }
        return all.Select(t => t with { groups = t.groups.Where(g => Match(t.name, g)).ToArray() })
            .Where(t => t.groups.Length > 0).ToArray();
    }

    private static HashSet<string> NamedEffects(Pattern[] patterns) =>
        patterns.SelectMany(p => p.groups).SelectMany(g => g.events)
            .SelectMany(e => e.strings.Where(s => s.StartsWith("Eff_Avatar_", StringComparison.Ordinal) ||
                e.kind == 0 && s == e.strings.FirstOrDefault() && s.StartsWith("Eff_", StringComparison.Ordinal)))
            .ToHashSet(StringComparer.Ordinal);

    private static object ControllerData(AnimatorController ac, GameObject owner = null, GameObject root = null,
        ILookup<long, MapEntry> indexed = null)
    {
        var clips = ac.m_AnimationClips.Select((p, index) =>
        {
            var cab = ResolveCabName(ac.assetsFile, p.m_FileID).ToLowerInvariant();
            var name = p.TryGet(out var clip) ? clip.Name :
                indexed?[p.m_PathID].Where(q => q.Type == "AnimationClip").Select(q => q.Name).Distinct().SingleOrDefault();
            return new { index, cab, pathID = p.m_PathID.ToString(), name };
        }).ToArray();
        return new
        {
            name = ac.Name, cab = ac.assetsFile.fileName, pathID = ac.m_PathID.ToString(),
            ownerPathID = owner?.m_PathID.ToString(), ownerPath = owner == null ? null : ChildPath(root, owner),
            clips, tos = ac.m_TOS.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
            controller = ac.m_Controller
        };
    }

    private static void ExportNpcController(CharSpec ch, List<MapEntry> entries, Game game, string controllerDir)
    {
        var name = "NPC_" + ch.ModelName;
        var candidates = entries.Where(e => e.Type == "AnimatorController" &&
            (e.Name == name || e.Name == name + "_Edit")).ToArray();
        if (candidates.Length == 0) return;
        var entry = candidates.Where(e => e.Name == name).SingleOrDefault() ?? candidates.Single(e => e.Name == name + "_Edit");
        var manager = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
        try
        {
            LoadSingleCab(manager, entry.Source, entry.Offset);
            var controller = manager.assetsFileList.SelectMany(f => f.Objects).OfType<AnimatorController>()
                .Single(c => c.m_PathID == entry.PathID && c.Name == entry.Name);
            var clips = entries.Where(e => e.Type == "AnimationClip" && e.Name.StartsWith("Ani_Avatar_NPC_", StringComparison.Ordinal))
                .ToLookup(e => e.PathID);
            File.WriteAllText(Path.Combine(controllerDir, "Npc.json"),
                JsonConvert.SerializeObject(ControllerData(controller, indexed: clips), PrettyJson));
        }
        finally { manager.Clear(); }
    }

    private static string ChildPath(GameObject root, GameObject go)
    {
        var names = new Stack<string>();
        while (go != root)
        {
            names.Push(go.Name);
            if (names.Count > 256 || !go.m_Transform.m_Father.TryGet(out var tr) || !tr.m_GameObject.TryGet(out go))
                throw new InvalidDataException("控制器层级未解析：" + root.Name);
        }
        return string.Join('/', names);
    }

    private static (object anchors, object rendererTable) ReadVisualEntity(GameObject root, Dictionary<long, int> types)
    {
        var transforms = CollectSubtree(root).Where(go => go.m_Transform != null)
            .ToDictionary(go => go.m_Transform.m_PathID);
        var anchors = new List<object>();
        object rendererTable = null;
        foreach (var component in GetComponents<MonoBehaviour>(root))
        {
            if (component.m_Script == null || !component.m_Script.TryGet(out var script) ||
                script.m_ClassName != "MonoVisualEntityTool") continue;
            if (rendererTable != null) throw new InvalidDataException("重复的展示实体组件：" + root.Name);
            var r = component.reader;
            var saved = r.Position;
            try
            {
                r.Reset();
                r.Position += 12; // m_GameObject
                bool enabled = r.ReadByte() != 0;
                r.Position += 15; // alignment and m_Script
                r.ReadAlignedString();
                int count = r.ReadInt32();
                if (count < 0 || count > 2048) throw new InvalidDataException("挂点表长度异常：" + root.Name);
                for (int i = 0; i < count; i++)
                {
                    var slot = r.ReadAlignedString();
                    int file = r.ReadInt32();
                    long id = r.ReadInt64();
                    if (r.Position > r.byteStart + r.byteSize)
                        throw new InvalidDataException("挂点记录越界：" + root.Name);
                    string path = file == 0 && transforms.TryGetValue(id, out var target) ? ChildPath(root, target) : null;
                    anchors.Add(new { slot, fileID = file, pathID = id.ToString(), path });
                }
                // GI 7.3 MonoVisualEntityTool: the renderer list immediately follows
                // the anchors. The first word after each local PPtr controls the
                // renderer. The separate slot bytes need not agree with that word.
                int length = r.ReadInt32();
                if (length < 0 || length > 2048) throw new InvalidDataException("展示渲染器表长度异常：" + root.Name);
                var seen = new HashSet<long>();
                var rows = new List<object>(length);
                for (int i = 0; i < length; i++)
                {
                    var offset = r.Position - r.byteStart;
                    int file = r.ReadInt32();
                    long id = r.ReadInt64();
                    int visible = r.ReadInt32(), auxiliaryRaw = r.ReadInt32(), slots = r.ReadInt32();
                    if (file != 0 || id == 0 || !seen.Add(id) || !types.TryGetValue(id, out var type) ||
                        visible is not (0 or 1) || slots < 0 || slots > 256 || offset + 24 + slots > r.byteSize)
                        throw new InvalidDataException($"展示渲染器记录无效：{root.Name} @ {offset}");
                    var slotFlags = r.ReadBytes(slots).Select(b => (int)b).ToArray();
                    r.AlignStream();
                    rows.Add(new { offset, rendererID = id.ToString(), type = ((ClassIDType)type).ToString(),
                        visible = visible == 1, auxiliaryRaw, slotFlags });
                }
                rendererTable = new { script = script.m_ClassName, componentID = component.m_PathID.ToString(), enabled, rows };
            }
            finally { r.Position = saved; }
        }
        return (anchors, rendererTable);
    }

    // Select the serialized files referenced by this prefab, including siblings
    // in the same block. Loading an entire block also pulls in unrelated scenes.
    private static void LoadPrefabCabs(AssetsManager manager, string rootCab)
    {
        var index = CabIndex;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var todo = new Queue<string>();
        todo.Enqueue(rootCab);
        AssetsHelper.ClearOffsets();
        try
        {
            while (todo.TryDequeue(out var cab))
            {
                if (!seen.Add(cab)) continue;
                if (!index.TryGetValue(cab, out var row) &&
                    !index.TryGetValue(cab.ToLowerInvariant(), out row) &&
                    !index.TryGetValue("CAB-" + cab[4..], out row)) continue;
                if (!TryLocateCab(cab, out var file, out var offset) || offset < 0) continue;
                var path = Path.GetFullPath(file);
                if (!manager.OffsetData.TryGetValue(path, out var offsets)) manager.OffsetData[path] = offsets = [];
                if (!offsets.Contains(offset)) offsets.Add(offset);
                AssetsHelper.AddCABOffset(cab, path, offset);
                foreach (var dep in row.Dependencies ?? []) if (dep.StartsWith("CAB-", StringComparison.OrdinalIgnoreCase))
                    todo.Enqueue(dep);
            }
            if (manager.OffsetData.Count == 0) throw new InvalidDataException("预制体依赖未定位：" + rootCab);
            manager.ResolveDependencies = false;
            manager.LoadFiles(manager.OffsetData.Keys.ToArray());
        }
        finally
        {
            AssetsHelper.ClearOffsets();
            manager.OffsetData.Clear();
        }
    }

    private static object[] EmbeddedEffects(GameObject root, Game game, string directory)
    {
        var owners = CollectSubtree(root).Where(go => go.Name.StartsWith("Eff_", StringComparison.Ordinal) &&
            EffectExtractor.HasEffectComponents(InspectSubtreeComponents(go).Components))
            .Select(go => (go.m_PathID, path: ChildPath(root, go))).ToArray();
        var roots = owners.Where(item => !owners.Any(o => item.path.StartsWith(o.path + "/", StringComparison.Ordinal))).ToArray();
        if (roots.Length == 0) return [];
        var output = new List<object>();
        var mgr = new AssetsManager { Game = game, Silent = true };
        try
        {
            var cab = root.assetsFile.fileName;
            LoadPrefabCabs(mgr, cab);
            var sf = mgr.assetsFileList.Single(f => f.fileName.Equals(cab, StringComparison.OrdinalIgnoreCase));
            foreach (var (id, path) in roots)
            {
                var node = sf.Objects.OfType<GameObject>().Single(g => g.m_PathID == id);
                var subfolder = "Embedded/" + id;
                var folder = Path.Combine(directory, subfolder);
                var toon = Path.Combine(folder, "ToonSource");
                var errors = new List<string>();
                var notes = new List<string>();
                var source = new { cab, pathID = id.ToString(), path };
                var ok = EffectExtractor.ExportEffectPrefab(node.Name, node, mgr, folder, toon,
                    (mat, m, td, em, et, cb, errs) => { int count = cb.Value; ExportMaterial(mat, m, td, em, et, ref count, errs); cb.Value = count; },
                    new(StringComparer.Ordinal), new(), new EffectExtractor.Box<int>(0), errors, notes, source);
                if (!ok || errors.Count > 0) throw new InvalidDataException("内嵌特效提取失败 " + path + " " + string.Join(", ", errors));
                output.Add(new { source, subfolder, notes });
            }
        }
        finally { mgr.Clear(); }
        return output.ToArray();
    }

    // The Animation component has a default PPtr independent of m_Animations[0].
    // Check the serialized array against the parsed pointers before using its tail.
    private static object LegacyPlayback(GameObject root, GameObject owner, Animation animation)
    {
        var r = animation.reader;
        long saved = r.Position;
        try
        {
            r.Reset();
            if (r.ReadInt32() != 0 || r.ReadInt64() != owner.m_PathID)
                throw new InvalidDataException("旧版动画挂载不一致：" + owner.Name);
            bool enabled = r.ReadBoolean();
            r.AlignStream();
            var file = r.ReadInt32();
            long clip = r.ReadInt64();
            int count = r.ReadInt32();
            if (count != animation.m_Animations.Count) throw new InvalidDataException("旧版动画数量不一致：" + owner.Name);
            foreach (var p in animation.m_Animations)
                if (r.ReadInt32() != p.m_FileID || r.ReadInt64() != p.m_PathID)
                    throw new InvalidDataException("旧版动画列表不一致：" + owner.Name);
            int wrapMode = r.ReadInt32();
            byte play = r.ReadByte();
            if (play > 1 || r.Position > r.byteStart + r.byteSize) throw new InvalidDataException("旧版动画标记无效：" + owner.Name);
            return new
            {
                name = root.Name, rootID = root.m_PathID.ToString(), sourceCab = root.assetsFile.fileName,
                ownerPath = ChildPath(root, owner), ownerPathID = owner.m_PathID.ToString(), enabled,
                defaultCab = ResolveCabName(owner.assetsFile, file), defaultID = clip.ToString(), wrapMode,
                playAutomatically = play == 1, componentID = animation.m_PathID.ToString()
            };
        }
        finally { r.Position = saved; }
    }

    private static List<object> DisplayPlayback(Pattern[] patterns, List<MapEntry> entries, Game game, List<object> receivers)
    {
        var required = NamedEffects(patterns);
        var playback = new List<object>();
        foreach (var group in entries.Where(e => e.Type == "GameObject" && required.Contains(e.Name))
                     .GroupBy(e => (e.Source, e.Offset)))
        {
            var manager = new AssetsManager { Game = game, Silent = true };
            try
            {
                LoadSingleCab(manager, group.Key.Source, group.Key.Offset);
                foreach (var entry in group)
                {
                    var root = manager.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                        .SingleOrDefault(g => g.m_PathID == entry.PathID && g.Name == entry.Name);
                    if (root?.m_Transform?.m_Father?.m_PathID != 0) continue;
                    receivers.Add(ReadEffectReceiver(root, game));
                    foreach (var go in CollectSubtree(root))
                        foreach (var legacy in GetComponents<Animation>(go))
                            playback.Add(LegacyPlayback(root, go, legacy));
                }
            }
            finally { manager.Clear(); }
        }
        return playback;
    }

    private static void ExportDisplay(CharSpec ch, Pattern[] patterns, List<MapEntry> entries, Game game, string dir)
    {
        if (patterns.Length == 0) throw new InvalidDataException($"未找到 {ch.Id} 的展示事件组。");
        var eventDir = Directory.CreateDirectory(Path.Combine(dir, "Events")).FullName;
        var controllerDir = Directory.CreateDirectory(Path.Combine(dir, "Controllers")).FullName;
        // Keep independent event tables and conditional groups distinct from
        // direct state bindings, so the latter cannot accidentally activate them.
        var references = patterns.Where(p => p.groups.All(g => g.label.EndsWith("_NoIK", StringComparison.Ordinal))).ToArray();
        patterns = patterns.Except(references).ToArray();
        var sequences = patterns.Where(p => p.groups.All(g => g.label.StartsWith("Emo_Avatar_", StringComparison.Ordinal))).ToArray();
        var conditional = patterns.Where(p => p.groups.All(g => g.label.StartsWith("Manekin_", StringComparison.Ordinal) &&
            !Regex.IsMatch(g.label, @"_Show\d+(_|$)"))).ToArray();
        patterns = patterns.Except(sequences).Except(conditional).ToArray();
        if (conditional.Length > 0)
            File.WriteAllText(Path.Combine(eventDir, "Conditional.json"),
                JsonConvert.SerializeObject(new { version = 1, model = ch.ModelName, tables = conditional }, PrettyJson));
        File.WriteAllText(Path.Combine(eventDir, "Show.json"), JsonConvert.SerializeObject(
            new { version = 1, model = ch.ModelName, tables = patterns, effects = NamedEffects(patterns).Order(StringComparer.Ordinal) }, PrettyJson));
        string requested = ch.ModelName + "_Manekin";
        var bindings = new List<(string cab, long id, object source)>();
        var expressionNames = patterns.Concat(sequences).SelectMany(p => p.groups).SelectMany(g => g.events)
            .Where(e => e.kind == 35).SelectMany(e => e.strings).Select(s => s.Split('/').Last())
            .Where(s => s.StartsWith("Cs_Emo_", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal).ToArray();
        FaceManager faceManager = null;
        var displayPaths = new Dictionary<uint, string>();
        var receivers = new List<object>();
        var displayMaterials = new List<object>();
        var displayComponents = new List<object>();
        var legacy = DisplayPlayback(patterns, entries, game, receivers);
        foreach (var e in entries.Where(q => q.Type == "GameObject" && q.Name == requested))
        {
            var m = new AssetsManager { Game = game, Silent = true };
            try
            {
                LoadSingleCab(m, e.Source, e.Offset);
                var root = m.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                    .Single(g => g.m_PathID == e.PathID && g.Name == requested);
                CollectTransformTos(root, displayPaths);
                var ids = root.assetsFile.m_Objects.ToDictionary(v => v.m_PathID, v => (int)v.classID);
                var (anchors, rendererTable) = ReadVisualEntity(root, ids);
                displayComponents.Add(new
                {
                    cab = root.assetsFile.fileName, pathID = root.m_PathID.ToString(),
                    rendererTable,
                    components = RootControlComponents(root, game, "MonoAnimationIKEventHelper", "EmoSync")
                });
                foreach (var go in CollectSubtree(root))
                foreach (var renderer in GetComponents<SkinnedMeshRenderer>(go))
                    displayMaterials.Add(new
                    {
                        sourceCab = root.assetsFile.fileName, rootID = root.m_PathID.ToString(),
                        path = ChildPath(root, go), rendererID = renderer.m_PathID.ToString(),
                        // The component's own flag is independent of the entity table.
                        enabled = EffectExtractor.ReadRendererEnabled(renderer),
                        slots = renderer.m_Materials.Select(p => new
                        {
                            cab = ResolveCabName(renderer.assetsFile, p.m_FileID), pathID = p.m_PathID.ToString()
                        }).ToArray()
                    });
                if (expressionNames.Length > 0)
                {
                    if (faceManager != null) throw new InvalidDataException("表情控制器来源不唯一：" + requested);
                    faceManager = ReadFaceManager(root, game);
                }
                var embedded = EmbeddedEffects(root, game, controllerDir);
                var nodes = CollectSubtree(root).Select(go => new
                {
                    path = ChildPath(root, go), id = go.m_PathID.ToString(),
                    active = EffectExtractor.ReadActive(go),
                    components = go.m_Components.Select(ptr => ptr.TryGet(out var component) ? component.type.ToString() :
                            ids.TryGetValue(ptr.m_PathID, out int type) ? type.ToString() : "?")
                        .Where(type => type != "Transform").ToArray()
                }).ToArray();
                foreach (var anim in GetComponents<Animator>(root))
                {
                    var ptr = anim.m_Controller;
                    if (ptr == null || ptr.m_PathID == 0) continue;
                    bindings.Add((ResolveCabName(anim.assetsFile, ptr.m_FileID), ptr.m_PathID,
                        new { file = Path.GetFileName(e.Source), offset = e.Offset, cab = root.assetsFile.fileName,
                            pathID = e.PathID.ToString(), animator = anim.m_PathID.ToString(), nodes, embedded, anchors }));
                }
            }
            finally { m.Clear(); }
        }
        var candidates = entries.Where(e => e.Type == "AnimatorController" && e.Name == requested).ToList();
        var matched = new List<object>();
        var indexed = entries.Where(e => e.Type == "AnimationClip").ToLookup(e => e.PathID);
        var extra = new Dictionary<(string, long), MapEntry>();
        foreach (var e in candidates)
        {
            var mgr = new AssetsManager { Game = game, Silent = true };
            try
            {
                LoadSingleCab(mgr, e.Source, e.Offset);
                var ac = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<AnimatorController>()
                    .Single(o => o.m_PathID == e.PathID && o.Name == requested);
                var pointers = bindings.Where(b => b.id == ac.m_PathID &&
                    b.cab.Equals(ac.assetsFile.fileName, StringComparison.OrdinalIgnoreCase)).Select(b => b.source).ToArray();
                if (pointers.Length == 0 && bindings.Count > 0) continue;
                foreach (var clip in ac.m_AnimationClips)
                {
                    if (clip.m_PathID == 0) continue;
                    var names = indexed[clip.m_PathID].Select(v => v.Name).Distinct().ToArray();
                    if (names.Length != 1)
                        throw new InvalidDataException($"{requested} 片段不能唯一匹配：{clip.m_PathID}");
                    if (!names[0].StartsWith("Eff_Ani_", StringComparison.Ordinal)) continue;
                    var cab = ResolveCabName(ac.assetsFile, clip.m_FileID);
                    if (!AssetsHelper.TryGetCABLocation(cab, out var full, out var offset))
                        throw new InvalidDataException($"{requested} 附加层 CAB 缺失：{cab}");
                    var source = indexed[clip.m_PathID].Single(v => v.Offset == offset &&
                        Path.GetFileName(v.Source).Equals(Path.GetFileName(full), StringComparison.OrdinalIgnoreCase));
                    extra[(cab, clip.m_PathID)] = source;
                }
                matched.Add(new { file = Path.GetFileName(e.Source), offset = e.Offset, bindings = pointers, paths = displayPaths, legacy,
                    display = ControllerData(ac, indexed: indexed) });
            }
            finally { mgr.Clear(); }
        }
        if (matched.Count != 1) throw new InvalidDataException($"未唯一定位 {requested}，匹配数 {matched.Count}");
        if (extra.Count > 0)
        {
            var layerDir = Directory.CreateDirectory(Path.Combine(controllerDir, "Animations")).FullName;
            var tos = new Dictionary<uint, string>(displayPaths);
            LoadTosFromFile(Path.Combine(dir, "OriginalAvatar.json"), tos);
            var problems = new List<string>();
            if (extra.Values.DistinctBy(v => v.Name).Count() != extra.Count)
                throw new InvalidDataException($"展示层同名片段需要核对：{requested}");
            if (ExportAnimations(extra.Values.ToList(), game, layerDir, tos, problems, new()) != extra.Count ||
                problems.Count > 0)
                throw new InvalidDataException($"展示附加层未全部导出：{requested} {string.Join(", ", problems)}");
        }
        if (expressionNames.Length > 0)
        {
            if (faceManager == null) throw new InvalidDataException("缺少表情控制器：" + requested);
            var clips = expressionNames.Select(name =>
            {
                var rows = entries.Where(e => e.Type == "SequenceClipBakeData" && e.Name == name).ToArray();
                if (rows.Length != 1) throw new InvalidDataException($"表情来源不唯一 {name}，匹配数 {rows.Length}");
                return ReadExpression(rows[0], game, faceManager);
            }).ToArray();
            File.WriteAllText(Path.Combine(eventDir, "Expressions.json"), JsonConvert.SerializeObject(
                new { version = 1, model = ch.ModelName, tables = sequences, manager = faceManager, clips }, PrettyJson));
        }
        var presets = ReadDisplayPresets(ch, patterns.Concat(conditional), entries, game, eventDir);
        File.WriteAllText(Path.Combine(eventDir, "ControlBindings.json"), JsonConvert.SerializeObject(
            new { version = 1, model = ch.ModelName, references, receivers, displayMaterials, displayComponents, presets }, PrettyJson));
        File.WriteAllText(Path.Combine(controllerDir, "Manekin.json"), JsonConvert.SerializeObject(matched.Single(), PrettyJson));
        ExportNpcController(ch, entries, game, controllerDir);
        Console.WriteLine($"{ch.Id} 角色展示：{patterns.Length} 份表，{patterns.Sum(t => t.groups.Length)} 组，{NamedEffects(patterns).Count} 个特效名，{bindings.Count} 个模型控制器引用。");
    }

    private static void ExportShared(CharSpec ch, List<MapEntry> entries, Game game, string dir, List<string> errors, List<string> notes)
    {
        var body = ch.ModelName.Split('_')[1];
        var clips = new[] { "RunBS", "RunCycle", "SprintBS", "SprintCycle" }
            .Select(s => $"Ani_Avatar_{body}_{s}").ToArray();
        var selected = new List<MapEntry>();
        foreach (var name in clips)
        {
            var matches = entries.Where(e => e.Name == name && e.Type == "AnimationClip").ToList();
            if (matches.Count != 1) errors.Add($"共用体型动作未唯一定位：{name}，候选数 {matches.Count}");
            else selected.Add(matches.Single());
        }
        var folder = Directory.CreateDirectory(Path.Combine(dir, "SharedBody")).FullName;
        ExportAnimations(selected, game, folder, new Dictionary<uint, string>(), errors, notes);
    }
}
