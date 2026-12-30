using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AnimeStudio;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static partial class GameExtractor
{
    // Keep paths relative and IDs lossless. One cache covers future rosters as well.
    private record CatalogRow(string Name, string Type, string File, string PathID, long Offset);
    private record CatalogFile(string Stamp, CatalogRow[] Rows);

    private static Dictionary<string, string> ResourceBlocks(string gameDir)
    {
        var root = Directory.GetParent(gameDir)?.Parent?.Parent?.FullName;
        var persistent = Path.Combine(root ?? "", "Persistent", "res_versions_persist");
        var streaming = Path.Combine(root ?? "", "StreamingAssets", "res_versions_streaming");
        string manifest = File.Exists(persistent) ? persistent : streaming;
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(manifest))
        {
            foreach (var file in Directory.EnumerateFiles(gameDir, "*.blk", SearchOption.AllDirectories))
                result.Add(Path.GetRelativePath(gameDir, file).Replace('\\', '/'), file);
            return result;
        }
        foreach (var line in File.ReadLines(manifest))
        {
            if (!line.StartsWith('{')) continue;
            var entry = JObject.Parse(line);
            var name = (string)entry["remoteName"];
            if (name == null || !name.EndsWith(".blk", StringComparison.OrdinalIgnoreCase)) continue;
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\Ablocks/[\w/-]+\.blk\z"))
                throw new InvalidDataException("资源清单含无效块名。");
            var file = new[] { "Persistent", "StreamingAssets" }
                .Select(sub => Path.Combine(root, sub, "AssetBundles", name))
                .FirstOrDefault(f => File.Exists(f) && new FileInfo(f).Length == (long)entry["fileSize"]);
            result.Add(name, file ?? throw new FileNotFoundException($"版本清单与本地资源不符：{name}"));
        }
        return result;
    }

    private static List<MapEntry> CharacterCatalog(string path, string gameDir, Game game)
    {
        var blocks = ResourceBlocks(gameDir);
        if (blocks.Count == 0) throw new InvalidDataException("没有可读取的游戏资源块。");
        var signature = new StringBuilder("character-catalog-v5\n");
        foreach (var (name, full) in blocks.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            var file = new FileInfo(full);
            signature.AppendLine($"{name}|{file.Length}|{file.LastWriteTimeUtc.Ticks}");
        }
        var stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature.ToString())));
        CatalogFile index = File.Exists(path) ? JsonConvert.DeserializeObject<CatalogFile>(File.ReadAllText(path)) : null;
        if (index == null || index.Stamp != stamp)
        {
            var hits = new ConcurrentBag<CatalogRow>();
            int completed = 0;
            AssetsHelper.Minimal = true;
            try
            {
                Parallel.ForEach(blocks, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(2, Environment.ProcessorCount) }, pair =>
                {
                    var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
                    try
                    {
                        mgr.LoadFiles(pair.Value);
                        if (mgr.assetsFileList.Count == 0) throw new InvalidDataException($"无法读取 {pair.Key}");
                        foreach (var sf in mgr.assetsFileList)
                        {
                            // Scripts define event assets even when a file name is abbreviated or misspelled.
                            Dictionary<long, string> displayScripts = null;
                            foreach (var script in sf.m_Objects)
                            {
                                if ((int)script.classID != 115) continue;
                                var sr = new ObjectReader(sf.reader, sf, script, game);
                                sr.Reset();
                                int length = sr.ReadInt32();
                                if (length == 26 && sr.ReadBytes(length).AsSpan().SequenceEqual("ConfigAnimatorEventPattern"u8))
                                    (displayScripts ??= [])[script.m_PathID] = "EventPattern";
                                else if (length == 20 && sr.ReadBytes(length).AsSpan().SequenceEqual("SequenceClipBakeData"u8))
                                    (displayScripts ??= [])[script.m_PathID] = "SequenceClipBakeData";
                                else if (length == 23 && sr.ReadBytes(length).AsSpan().SequenceEqual("ConfigAuxObjectRegistry"u8))
                                    (displayScripts ??= [])[script.m_PathID] = "ConfigAuxObjectRegistry";
                            }
                            foreach (var obj in sf.m_Objects)
                            {
                                int cls = (int)obj.classID;
                                if (cls is not (1 or 74 or 90 or 91 or 114) || cls == 114 && displayScripts == null) continue;
                                string component = null;
                                var r = new ObjectReader(sf.reader, sf, obj, game);
                                r.Reset();
                                if (cls == 114)
                                {
                                    if (obj.byteSize < 32) continue;
                                    r.Position += 16;
                                    if (r.ReadInt32() != 0 || !displayScripts.TryGetValue(r.ReadInt64(), out component)) continue;
                                }
                                long skip = cls switch { 1 => 8 + 12L * r.ReadInt32(), 114 => 28, _ => 0 };
                                if (skip < 0 || skip + 4 > obj.byteSize) continue;
                                r.Position = r.byteStart + skip;
                                int len = r.ReadInt32();
                                if (len < 4 || len > 512 || len > obj.byteSize - skip - 4) continue;
                                var name = Encoding.UTF8.GetString(r.ReadBytes(len));
                                bool keep = cls switch
                                {
                                    1 => name.StartsWith("Avatar_", StringComparison.Ordinal) ||
                                        name.StartsWith("CharacterArkhe", StringComparison.Ordinal) ||
                                        name.StartsWith("SkillObj_", StringComparison.Ordinal) || name.StartsWith("Eff_", StringComparison.Ordinal),
                                    74 => name.StartsWith("Ani_", StringComparison.Ordinal) ||
                                        name.StartsWith("Eff_Ani_", StringComparison.Ordinal),
                                    114 => component == "EventPattern" || name.StartsWith("Cs_Emo_", StringComparison.Ordinal) ||
                                        component == "ConfigAuxObjectRegistry" && name == "Aux_BuffShaders_Character",
                                    91 => name.StartsWith("Avatar_", StringComparison.Ordinal) ||
                                        name.StartsWith("NPC_Avatar_", StringComparison.Ordinal),
                                    _ => name.StartsWith("Avatar_", StringComparison.Ordinal)
                                };
                                if (keep)
                                    hits.Add(new(name, component ?? ((ClassIDType)cls).ToString(),
                                        pair.Key, obj.m_PathID.ToString(), sf.offset));
                            }
                        }
                    }
                    finally { mgr.Clear(); }
                    int n = Interlocked.Increment(ref completed);
                    if (n % 50 == 0 || n == blocks.Count) Console.WriteLine($"扫描角色索引 {n}/{blocks.Count}，已找到 {hits.Count} 项。");
                });
            }
            finally { AssetsHelper.Minimal = false; }
            index = new CatalogFile(stamp, hits.OrderBy(e => e.File, StringComparer.Ordinal).ThenBy(e => e.Offset)
                .ThenBy(e => e.PathID, StringComparer.Ordinal).ToArray());
            if (!index.Rows.Any(e => e.Type == "EventPattern") || !index.Rows.Any(e => e.Type == "Avatar"))
                throw new InvalidDataException("未识别角色骨架或事件表，请检查资源版本。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, JsonConvert.SerializeObject(index));
            File.Move(tmp, path, true);
        }
        Console.WriteLine($"角色索引包含 {index.Rows.Length} 项，覆盖 {blocks.Count} 个资源块。");
        return index.Rows.Select(e => new MapEntry(e.Name, e.Type, blocks[e.File], long.Parse(e.PathID), e.Offset)).ToList();
    }
}
