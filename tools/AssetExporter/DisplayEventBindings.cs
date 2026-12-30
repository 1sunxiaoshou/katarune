using AnimeStudio;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static partial class GameExtractor
{
    // Capture the actual recipients while their CAB is already loaded. A material
    // or controller with the same display name is not necessarily the same asset.
    private static object ReadEffectReceiver(GameObject root, Game game)
    {
        var sf = root.assetsFile;
        var controllers = CollectSubtree(root).SelectMany(go => GetComponents<Animator>(go)
            .Where(a => a.m_Controller != null && a.m_Controller.m_PathID != 0)
            .Select(a => new
            {
                ownerPath = ChildPath(root, go), ownerPathID = go.m_PathID.ToString(),
                cab = ResolveCabName(a.assetsFile, a.m_Controller.m_FileID),
                pathID = a.m_Controller.m_PathID.ToString()
            })).ToArray();
        var plugins = RootControlComponents(root, game, "MonoEffectPluginAnimatorPose", "MonoEffectPluginAnimatorPoseV2", "MonoEffect");
        return new { name = root.Name, cab = sf.fileName, pathID = root.m_PathID.ToString(), controllers, plugins };
    }

    private record ControlComponent(string script, string pathID, bool enabled, byte[] raw);

    private static ControlComponent[] RootControlComponents(GameObject root, Game game, params string[] names)
    {
        var sf = root.assetsFile;
        var result = new List<ControlComponent>();
        foreach (var item in sf.m_Objects.Where(o => (int)o.classID == 114 && o.byteSize >= 32))
        {
            var r = new ObjectReader(sf.reader, sf, item, game);
            r.Reset();
            if (r.ReadInt32() != 0 || r.ReadInt64() != root.m_PathID) continue;
            bool enabled = r.ReadByte() != 0;
            r.Position += 3;
            if (r.ReadInt32() != 0) continue;
            long id = r.ReadInt64();
            if (id == 0) continue;
            var script = ScriptName(sf, id, game);
            if (!names.Contains(script)) continue;
            r.Reset();
            var raw = r.ReadBytes(checked((int)item.byteSize));
            if (raw.Length != item.byteSize) throw new InvalidDataException("展示组件读取不完整 " + script);
            result.Add(new(script, item.m_PathID.ToString(), enabled, raw));
        }
        return result.ToArray();
    }

    private static byte[] ReadControlObject(SerializedFile sf, Game game, long id, string script, long owner = 0)
    {
        var obj = sf.m_Objects.Single(o => o.m_PathID == id && (int)o.classID == 114);
        var reader = new ObjectReader(sf.reader, sf, obj, game);
        reader.Reset();
        var bytes = reader.ReadBytes(checked((int)obj.byteSize));
        if (bytes.Length != obj.byteSize || bytes.Length < 32 || BitConverter.ToInt32(bytes, 0) != 0 ||
            BitConverter.ToInt64(bytes, 4) != owner || BitConverter.ToInt32(bytes, 16) != 0 ||
            ScriptName(sf, BitConverter.ToInt64(bytes, 20), game) != script)
            throw new InvalidDataException("展示组件引用不符 " + script);
        return bytes;
    }

    private static string ControlName(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length < 0 || length > 4096 || length > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new InvalidDataException("展示引用字符串长度无效");
        var value = new UTF8Encoding(false, true).GetString(reader.ReadBytes(length));
        for (int i = 0; i < (-length & 3); i++)
            if (reader.ReadByte() != 0) throw new InvalidDataException("展示引用字符串未对齐");
        return value;
    }

    private static Dictionary<string, string> ControlRegistry(byte[] raw, string name)
    {
        using var reader = new BinaryReader(new MemoryStream(raw, false));
        reader.BaseStream.Position = 28;
        if (ControlName(reader) != name) throw new InvalidDataException("展示注册表名称不符");
        int count = reader.ReadInt32();
        if (count < 0 || count > 10000) throw new InvalidDataException("展示注册表数量无效");
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++) paths.Add(ControlName(reader), ControlName(reader));
        if (reader.BaseStream.Position != raw.Length) throw new InvalidDataException("展示注册表存在未解析尾部");
        return paths;
    }

    private static object ReadPropertyList(SerializedFile sf, Game game, long id, long owner)
    {
        var raw = ReadControlObject(sf, game, id, "ShaderProperty_General", owner);
        using var reader = new BinaryReader(new MemoryStream(raw, false));
        reader.BaseStream.Position = 56;
        int count = reader.ReadInt32();
        if (count < 1 || count > 256) throw new InvalidDataException("展示材质属性表数量无效");
        var properties = Enumerable.Range(0, count).Select(_ => new
            { type = reader.ReadInt32(), name = ControlName(reader) }).ToArray();
        if (reader.BaseStream.Length - reader.BaseStream.Position != 12 || reader.ReadBytes(12).Any(x => x != 0) ||
            properties.Any(p => !p.name.StartsWith('_')) || properties.DistinctBy(p => p.name).Count() != count)
            throw new InvalidDataException("展示材质属性表不匹配");
        return new { pathID = id.ToString(), properties, raw };
    }

    // GI 7.3: retain both ShaderProperty_General pointers and the complete input,
    // including the header and interpolation fields of MonoBuffShader_Lerp.
    private static object ReadDisplayPreset(CharSpec ch, MapEntry row, string path, Game game, string dir)
    {
        var mgr = new AssetsManager { Game = game, Silent = true };
        try
        {
            LoadSingleCab(mgr, row.Source, row.Offset);
            var cab = mgr.assetsFileList.Single(sf => sf.m_Objects.Any(o => o.m_PathID == row.PathID)).fileName;
            mgr.Clear();
            LoadPrefabCabs(mgr, cab);
            var sf = mgr.assetsFileList.Single(f => f.fileName == cab);
            var root = sf.Objects.OfType<GameObject>().Single(g => g.m_PathID == row.PathID && g.Name == row.Name);
            var component = GetComponents<MonoBehaviour>(root).Single(m => m.m_Script.TryGet(out var s) &&
                s.m_ClassName == "MonoBuffShader_Lerp");
            var raw = ReadControlObject(sf, game, component.m_PathID, "MonoBuffShader_Lerp", row.PathID);
            using var r = new BinaryReader(new MemoryStream(raw, false));
            r.BaseStream.Position = 136;
            int count = r.ReadInt32();
            if (count < 1 || count > 1024) throw new InvalidDataException("展示材质表数量无效");
            string folder = Directory.CreateDirectory(Path.Combine(dir, "Presets", row.Name, "ToonSource")).FullName;
            var properties = new Dictionary<long, object>();
            var rows = new List<object>();
            var textures = new Dictionary<long, (string Name, int Length)>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            var errors = new List<string>();
            int cubes = 0;
            for (int i = 0; i < count; i++)
            {
                var key = ControlName(r);
                int file = r.ReadInt32();
                long id = r.ReadInt64();
                var selectors = new string[2];
                for (int j = 0; j < selectors.Length; j++)
                {
                    if (r.ReadInt32() != 0) throw new InvalidDataException("展示材质引用外部属性表");
                    long selector = r.ReadInt64();
                    if (!properties.ContainsKey(selector)) properties.Add(selector, ReadPropertyList(sf, game, selector, row.PathID));
                    selectors[j] = selector.ToString();
                }
                if (!key.StartsWith(ch.ModelName + "_Mat_", StringComparison.Ordinal)) continue;
                var source = ResolveCabName(sf, file);
                var dep = mgr.assetsFileList.Single(f => f.fileName.Equals(source, StringComparison.OrdinalIgnoreCase));
                var mat = dep.Objects.OfType<Material>().Single(m => m.m_PathID == id);
                if (!Regex.IsMatch(mat.Name, @"\A[A-Za-z0-9_]+\z") || known.Contains(mat.Name))
                    throw new InvalidDataException("展示材质名称不合法或重复 " + mat.Name);
                ExportMaterial(mat, mgr, folder, known, textures, ref cubes, errors);
                rows.Add(new { key, selectors, name = mat.Name, cab = source, pathID = id.ToString() });
            }
            if (r.BaseStream.Length - r.BaseStream.Position != 60 || r.ReadBytes(60).Any(b => b != 0))
                throw new InvalidDataException("展示材质表尾部不符");
            if (errors.Count > 0) throw new InvalidDataException(string.Join(", ", errors));
            return new
            {
                name = row.Name, path, cab, pathID = row.PathID.ToString(), component = component.m_PathID.ToString(),
                sha256 = Convert.ToHexString(SHA256.HashData(raw)), raw, properties = properties.Values, rows
            };
        }
        finally { mgr.Clear(); }
    }

    private static object ReadDisplayPresets(CharSpec ch, IEnumerable<Pattern> patterns, List<MapEntry> entries, Game game, string dir)
    {
        var keys = patterns.SelectMany(p => p.groups).SelectMany(g => g.events)
            .Where(e => e.kind == 64).SelectMany(e => e.strings).Distinct().ToArray();
        if (keys.Length == 0) return null;
        var index = entries.Single(e => e.Type == "ConfigAuxObjectRegistry" && e.Name == "Aux_BuffShaders_Character");
        var mgr = new AssetsManager { Game = game, Silent = true };
        string cab;
        byte[] raw;
        try
        {
            LoadSingleCab(mgr, index.Source, index.Offset);
            var file = mgr.assetsFileList.Single(f => f.m_Objects.Any(o => o.m_PathID == index.PathID));
            cab = file.fileName;
            raw = ReadControlObject(file, game, index.PathID, index.Type);
        }
        finally { mgr.Clear(); }
        var registry = ControlRegistry(raw, index.Name);
        var items = new List<object>();
        foreach (var key in keys)
        {
            if (!registry.TryGetValue(key, out var path) || path != "BuffShader/" + key ||
                !Regex.IsMatch(key, @"\ACharacterArkhe[A-Za-z0-9_]+\z"))
                throw new InvalidDataException("未识别的展示材质预设 " + key);
            var row = entries.Single(e => e.Type == "GameObject" && e.Name == key);
            items.Add(ReadDisplayPreset(ch, row, path, game, dir));
        }
        return new { registry = index.Name, cab, pathID = index.PathID.ToString(), sha256 = Convert.ToHexString(SHA256.HashData(raw)), items };
    }
}
