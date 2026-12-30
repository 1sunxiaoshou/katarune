using System.Security.Cryptography;
using System.Text;
using AnimeStudio;
using Newtonsoft.Json;

public static partial class GameExtractor
{
    // GI 7.3 display clips address a ClipShapeManager slot. The serialized property
    // can be zero and blend shape indices differ between renderers and characters.
    private record FaceSlot(int slot, int property, string targetID, string targetType, int index,
        float rest, string renderer, string shape);
    private record FaceManager(string cab, string pathID, string sha256, string dataID, FaceSlot[] slots, object[] eyeKeys);

    // EyeKey stores two eye pivots, two pupil bones and two tooth bones on
    // this version. Keep the actual referenced transforms and raw channel IDs.
    private static object ReadEyeKey(GameObject root, Game game, long id)
    {
        var sf = root.assetsFile;
        var obj = sf.m_Objects.Single(x => (int)x.classID == 114 && x.m_PathID == id);
        var reader = new ObjectReader(sf.reader, sf, obj, game);
        reader.Reset();
        var raw = reader.ReadBytes((int)obj.byteSize);
        var bones = CollectSubtree(root).Where(g => g.m_Transform != null)
            .ToDictionary(g => g.m_Transform.m_PathID);
        var targets = new List<object>();
        if (raw.Length == 224 && BitConverter.ToInt32(raw, 28) == 0)
        {
            foreach (int offset in new[] { 36, 48, 60, 72, 140, 152 })
            {
                long pathID = BitConverter.ToInt64(raw, offset + 4);
                if (pathID == 0) continue;
                if (BitConverter.ToInt32(raw, offset) != 0 || !bones.TryGetValue(pathID, out var bone))
                    throw new InvalidDataException($"EyeKey 骨骼未解析 {root.Name}/{pathID}");
                targets.Add(new { offset, pathID = pathID.ToString(), path = ChildPath(root, bone) });
            }
        }
        return new { pathID = id.ToString(), sha256 = Convert.ToHexString(SHA256.HashData(raw)), targets, raw };
    }

    private static string ScriptName(SerializedFile file, long script, Game game)
    {
        var meta = file.m_Objects.Single(o => o.m_PathID == script && (int)o.classID == 115);
        var sr = new ObjectReader(file.reader, file, meta, game);
        sr.Reset();
        return sr.ReadAlignedString();
    }

    private static FaceManager ReadFaceManager(GameObject root, Game game)
    {
        var sf = root.assetsFile;
        var members = CollectSubtree(root).Select(o => o.m_PathID).ToHashSet();
        var scripts = sf.m_Objects.Where(o => (int)o.classID == 115)
            .ToDictionary(o => o.m_PathID, o => ScriptName(sf, o.m_PathID, game));
        var names = new Dictionary<long, string>();
        var managers = new List<(long path, byte[] raw)>();
        foreach (var o in sf.m_Objects.Where(o => (int)o.classID == 114 && o.byteSize >= 32))
        {
            var r = new ObjectReader(sf.reader, sf, o, game);
            r.Reset();
            r.Position += 4;
            if (!members.Contains(r.ReadInt64())) continue;
            r.Position += 4;
            if (r.ReadInt32() != 0 || !scripts.TryGetValue(r.ReadInt64(), out var name)) continue;
            names[o.m_PathID] = name;
            if (name != "ClipShapeManager") continue;
            r.Reset();
            managers.Add((o.m_PathID, r.ReadBytes((int)o.byteSize)));
        }
        if (managers.Count != 1) throw new InvalidDataException($"{root.Name} 的 ClipShapeManager 数量异常：{managers.Count}");
        var (id, raw) = managers[0];
        int count = BitConverter.ToInt32(raw, 80);
        if (BitConverter.ToInt32(raw, 28) != 0 || count is < 1 or > 1024 || 84 + 48 * count > raw.Length)
            throw new InvalidDataException("不支持的 ClipShapeManager 布局：" + root.Name);

        var model = new AssetsManager { Game = game, Silent = true };
        try
        {
            LoadPrefabCabs(model, sf.fileName);
            var renderers = model.assetsFileList.Single(f => sf.fileName.Equals(f.fileName, StringComparison.OrdinalIgnoreCase))
                .Objects.OfType<SkinnedMeshRenderer>().ToDictionary(s => s.m_PathID);
            var slots = new FaceSlot[count];
            for (int i = 0; i < count; i++)
            {
                int p = 84 + i * 48;
                int prop = BitConverter.ToInt32(raw, p);
                long skin = BitConverter.ToInt64(raw, p + 20), component = BitConverter.ToInt64(raw, p + 32);
                int index = BitConverter.ToInt32(raw, p + 40);
                float rest = BitConverter.ToSingle(raw, p + 44);
                if (BitConverter.ToInt32(raw, p + 16) != 0 || BitConverter.ToInt32(raw, p + 28) != 0 ||
                    skin != 0 && component != 0 || !float.IsFinite(rest))
                    throw new InvalidDataException($"不支持的表情引用 {root.Name}/{i}");
                if (skin == 0)
                {
                    slots[i] = new(i, prop, component.ToString(), names.GetValueOrDefault(component), index, rest, null, null);
                    continue;
                }
                if (!renderers.TryGetValue(skin, out var r) || !r.m_GameObject.TryGet(out var go) ||
                    !members.Contains(go.m_PathID) || !r.m_Mesh.TryGet(out var mesh) || mesh.m_Shapes?.channels == null ||
                    index < 0 || index >= mesh.m_Shapes.channels.Count)
                    throw new InvalidDataException($"表情通道无对应网格 {root.Name}/{i} renderer={skin} index={index}");
                slots[i] = new(i, prop, skin.ToString(), "SkinnedMeshRenderer", index, rest, go.Name, mesh.m_Shapes.channels[index].name);
            }
            return new(sf.fileName, id.ToString(), Convert.ToHexString(SHA256.HashData(raw)),
                BitConverter.ToInt64(raw, 36).ToString(), slots, slots.Where(s => s.targetType == "EyeKey")
                    .Select(s => s.targetID).Distinct().Select(t => ReadEyeKey(root, game, long.Parse(t))).ToArray());
        }
        finally { model.Clear(); }
    }

    private static object ReadExpression(MapEntry e, Game game, FaceManager manager)
    {
        var m = new AssetsManager { Game = game, Silent = true };
        try
        {
            LoadSingleCab(m, e.Source, e.Offset);
            var sf = m.assetsFileList.Single(f => f.m_Objects.Any(o => (int)o.classID == 114 && o.m_PathID == e.PathID));
            var obj = sf.m_Objects.Single(o => o.m_PathID == e.PathID);
            var reader = new ObjectReader(sf.reader, sf, obj, game);
            reader.Reset();
            var raw = reader.ReadBytes((int)obj.byteSize);
            if (BitConverter.ToInt32(raw, 16) != 0 || ScriptName(sf, BitConverter.ToInt64(raw, 20), game) != "SequenceClipBakeData")
                throw new InvalidDataException("表情脚本不符：" + e.Name);
            using var r = new BinaryReader(new MemoryStream(raw));
            r.BaseStream.Position = 28;
            string Text()
            {
                int size = r.ReadInt32();
                if (size < 0 || size > 4096) throw new InvalidDataException("表情名称长度越界：" + e.Name);
                string result = Encoding.UTF8.GetString(r.ReadBytes(size));
                r.BaseStream.Position = (r.BaseStream.Position + 3) & ~3L;
                return result;
            }
            if (Text() != e.Name) throw new InvalidDataException("表情索引不匹配：" + e.Name);
            var used = new HashSet<int>();
            object Section()
            {
                float duration = r.ReadSingle();
                int mode = r.ReadInt32();
                var label = Text();
                int[] flags = [r.ReadInt32(), r.ReadInt32(), r.ReadInt32()];
                int count = r.ReadInt32();
                if (!(duration > 0 && float.IsFinite(duration)) || count < 0 || count > manager.slots.Length)
                    throw new InvalidDataException("表情片段头部无效：" + e.Name);
                var tracks = new object[count];
                for (int i = 0; i < count; i++)
                {
                    int property = r.ReadInt32(), n = r.ReadInt32();
                    if (n is < 1 or > 36000) throw new InvalidDataException("表情关键帧数无效：" + e.Name);
                    var keys = new float[n][];
                    for (int j = 0; j < n; j++)
                    {
                        // Preserve signed time, values in percent, and infinite (stepped) tangents.
                        var key = keys[j] = [r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()];
                        if (!float.IsFinite(key[0]) || !float.IsFinite(key[1]) || float.IsNaN(key[2]) || float.IsNaN(key[3]) ||
                            j > 0 && key[0] <= keys[j - 1][0])
                            throw new InvalidDataException("表情关键帧无效：" + e.Name);
                    }
                    int pre = r.ReadInt32(), post = r.ReadInt32(), order = r.ReadInt32(), slot = r.ReadInt32();
                    if (pre != 2 || post != 2 || order != 4 || slot < 0 || slot >= manager.slots.Length || !used.Add(slot))
                        throw new InvalidDataException($"表情曲线模式或通道不支持：{e.Name}/{slot}");
                    tracks[i] = new { slot, property, pre, post, order, keys };
                }
                if (r.ReadInt32() != 0) throw new InvalidDataException("表情段含未解析的附加数据：" + e.Name);
                return new { duration, mode, label, flags, tracks };
            }
            var sections = new[] { Section(), Section() };
            int count = r.ReadInt32();
            if (count < 0 || r.BaseStream.Position + 92L * count + 8 != raw.Length)
                throw new InvalidDataException("表情尾部布局不匹配：" + e.Name);
            var extra = new { count, bytesPerRecord = 92, data = r.ReadBytes(count * 92), a = r.ReadInt32(), b = r.ReadInt32() };
            return new { name = e.Name, file = Path.GetFileName(e.Source), offset = e.Offset, cab = sf.fileName,
                pathID = e.PathID.ToString(), sha256 = Convert.ToHexString(SHA256.HashData(raw)), sections, extra };
        }
        finally { m.Clear(); }
    }
}
