using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AnimeStudio;
using Newtonsoft.Json;
using Asset = AnimeStudio.Object;

public static partial class GameExtractor
{
    private record SourceRef(string Cab, string PathID);
    private record CharSpec(string Id, string ModelName, string PropPrefix,
        Dictionary<string, SourceRef> EffectSources = null);
    private record MapEntry(string Name, string Type, string Source, long PathID, long Offset);

    private static readonly JsonSerializerSettings PrettyJson = new()
    {
        Formatting = Formatting.Indented,
        ReferenceLoopHandling = ReferenceLoopHandling.Ignore
    };

    public static int Run(string[] args)
    {
        string cabMapPath = null, gameDir = null, outDir = null, assetMapPath = null, rosterPath = null, stageOutDir = null, bodyInteractiveOutDir = null, animSuffix = null;
        bool animsOnly = false, propsOnly = false, updateEffectsMap = false, patchMaterialMeta = false, dryRun = false;
        string catalog = null;
        bool indexOnly = false, controlsOnly = false;
        var chars = new List<CharSpec>();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"缺少参数值：{args[i]}");
            switch (args[i])
            {
                case "--cab-map": cabMapPath = Path.GetFullPath(Next()); break;
                case "--game-dir": gameDir = Path.GetFullPath(Next()); break;
                case "--out": outDir = Path.GetFullPath(Next()); break;
                case "--stage-out": stageOutDir = Path.GetFullPath(Next()); break;
                case "--export-body-interactive": bodyInteractiveOutDir = Path.GetFullPath(Next()); break;
                case "--anim-suffix": animSuffix = Next(); break;
                case "--asset-map": assetMapPath = Path.GetFullPath(Next()); break;
                case "--catalog": catalog = Path.GetFullPath(Next()); break;
                case "--index-only": indexOnly = true; break;
                case "--controls-only": controlsOnly = true; break;
                case "--roster": rosterPath = Path.GetFullPath(Next()); break;
                case "--anims-only": animsOnly = true; break;
                case "--props-only": propsOnly = true; break;
                case "--update-effects-map": updateEffectsMap = true; break;
                case "--patch-material-meta": patchMaterialMeta = true; break;
                case "--dry-run": dryRun = true; break;
                case "--character":
                    var parts = Next().Split(':');
                    if (parts.Length is < 2 or > 3) throw new InvalidDataException("角色参数格式应为 id:ModelName[:PropPrefix]");
                    chars.Add(new CharSpec(parts[0], parts[1], parts.Length == 3 ? parts[2] : InferPropPrefix(parts[1])));
                    break;
                default: throw new InvalidDataException($"未知参数：{args[i]}");
            }
        }

        if (rosterPath != null)
        {
            if (!File.Exists(rosterPath)) throw new InvalidDataException("角色清单文件不存在：" + rosterPath);
            var list = JsonConvert.DeserializeObject<List<CharSpec>>(File.ReadAllText(rosterPath))
                ?? throw new InvalidDataException("角色清单格式无效。");
            foreach (var c in list)
                chars.Add(c with { PropPrefix = string.IsNullOrWhiteSpace(c.PropPrefix) ? InferPropPrefix(c.ModelName) : c.PropPrefix });
        }

        if (string.IsNullOrWhiteSpace(cabMapPath) || !File.Exists(cabMapPath))
            throw new InvalidDataException("请通过 --cab-map 指定有效的 CABMap 文件（如 gi_730.bin）。");
        bool bodyInteractiveMode = !string.IsNullOrWhiteSpace(bodyInteractiveOutDir);
        if ((indexOnly || controlsOnly || bodyInteractiveMode) && catalog == null) throw new InvalidDataException("索引、展示提取或体型互动动作导出需要 --catalog。");
        if (new[] { indexOnly, controlsOnly, animsOnly, propsOnly, patchMaterialMeta, bodyInteractiveMode }.Count(v => v) > 1)
            throw new InvalidDataException("一次只可选择一种增量模式。");
        if (dryRun && !patchMaterialMeta) throw new InvalidDataException("--dry-run 仅支持 --patch-material-meta。");
        if (catalog != null && assetMapPath != null) throw new InvalidDataException("请选择 --catalog 或 --asset-map。");
        if (!indexOnly && !bodyInteractiveMode && string.IsNullOrWhiteSpace(outDir))
            throw new InvalidDataException("请通过 --out 指定输出目录。");
        foreach (var c in chars)
            if (!Regex.IsMatch(c.Id ?? "", @"\A[a-z][a-z0-9-]{0,39}\z") ||
                !Regex.IsMatch(c.ModelName ?? "", @"\AAvatar_[A-Za-z0-9_]+\z") ||
                !Regex.IsMatch(c.PropPrefix ?? "", @"\A[A-Za-z0-9_]+\z"))
                throw new InvalidDataException("角色名称或资源前缀无效。");
        if (!indexOnly && !bodyInteractiveMode && chars.Count == 0)
            throw new InvalidDataException("请至少通过 --character 或 --roster 指定一个角色。");

        // 1. Load and strictly verify CABMap (never silently proceed with an empty dependency index).
        AssetsHelper.Minimal = false;
        if (!AssetsHelper.LoadCABMap(cabMapPath))
            throw new InvalidDataException("CABMap 加载失败：" + cabMapPath);
        int cabCount = GetCabMapCount();
        if (cabCount <= 0)
            throw new InvalidDataException("CABMap 为空，无法进行依赖解析：" + cabMapPath);
        var baseDir = GetCabBaseFolder();
        Console.WriteLine($"已加载 CABMap：{cabCount:N0} 条记录。");

        if (string.IsNullOrWhiteSpace(gameDir))
        {
            if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir))
                throw new InvalidDataException("无法从 CABMap 推断 blocks 目录，请指定 --game-dir。");
            gameDir = Path.GetFileName(baseDir.TrimEnd('\\', '/')) == "00"
                ? Path.GetDirectoryName(baseDir.TrimEnd('\\', '/'))!
                : baseDir;
        }
        if (!Directory.Exists(gameDir))
            throw new InvalidDataException("游戏资源目录不存在：" + gameDir);

        var game = GameManager.GetGame(GameType.GI);

        // 2. Load or build targeted AssetMap for requested characters.
        List<MapEntry> entries;
        if (catalog != null)
        {
            entries = CharacterCatalog(catalog, gameDir, game);
            if (indexOnly) return 0;
            if (bodyInteractiveMode) return ExportBodyInteractive(bodyInteractiveOutDir!, entries, game);
        }
        else if (assetMapPath != null && File.Exists(assetMapPath) && !updateEffectsMap)
        {
            entries = JsonConvert.DeserializeObject<List<MapEntry>>(File.ReadAllText(assetMapPath))
                ?? throw new InvalidDataException("AssetMap JSON 无效。");
            Console.WriteLine($"已加载缓存 AssetMap：{entries.Count} 条匹配项。");
        }
        else if (assetMapPath != null && File.Exists(assetMapPath) && updateEffectsMap)
        {
            entries = JsonConvert.DeserializeObject<List<MapEntry>>(File.ReadAllText(assetMapPath))
                ?? throw new InvalidDataException("AssetMap JSON 无效。");
            var effEntries = ScanBlocks(gameDir, game, chars, effectsOnly: true);
            var existingKeys = new HashSet<(string, string, string, long, long)>(
                entries.Select(e => (e.Name, e.Type, Path.GetFullPath(e.Source), e.PathID, e.Offset)));
            int added = 0;
            foreach (var e in effEntries)
            {
                if (existingKeys.Add((e.Name, e.Type, Path.GetFullPath(e.Source), e.PathID, e.Offset)))
                {
                    entries.Add(e);
                    added++;
                }
            }
            entries = entries.OrderBy(e => e.Type).ThenBy(e => e.Name).ThenBy(e => e.Source).ThenBy(e => e.Offset).ToList();
            File.WriteAllText(assetMapPath, JsonConvert.SerializeObject(entries, PrettyJson));
            Console.WriteLine($"已增量更新 AssetMap：{assetMapPath}（新增 {added} 条特效根节点，总计 {entries.Count} 条）");
        }
        else
        {
            entries = ScanBlocks(gameDir, game, chars, effectsOnly: false);
            if (assetMapPath != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(assetMapPath)!);
                File.WriteAllText(assetMapPath, JsonConvert.SerializeObject(entries, PrettyJson));
                Console.WriteLine($"已保存 AssetMap 缓存：{assetMapPath}（{entries.Count} 条）");
            }
        }

        Directory.CreateDirectory(outDir);
        if (!string.IsNullOrEmpty(stageOutDir)) Directory.CreateDirectory(stageOutDir);
        var summary = new List<object>();
        var distinctMaterialHeaders = new Dictionary<(string Cab, long PathId), MaterialHeaderAggregate>();
        int totalErrors = 0;
        var patterns = catalog != null && !patchMaterialMeta && !animsOnly ? ReadPatterns(entries, game) : null;

        foreach (var ch in chars)
        {
            Console.WriteLine($"\n========== 提取角色：{ch.Id} ({ch.ModelName}) ==========");
            Console.Out.Flush();
            var charOut = Path.Combine(outDir, $"{ch.Id}_{ch.ModelName}");
            var tables = patterns == null ? null : DisplayPatterns(ch, patterns);
            if (controlsOnly)
            {
                ExportDisplay(ch, tables, entries, game, charOut);
                continue;
            }
            var report = patchMaterialMeta
                ? PatchCharacterMaterialMeta(ch, entries, game, gameDir, outDir, charOut, stageOutDir, dryRun, distinctMaterialHeaders)
                : animsOnly
                    ? ExtractAnimationsOnly(ch, entries, game, charOut, cabCount, animSuffix)
                    : propsOnly
                        ? ExtractPropsOnly(ch, entries, game, charOut, cabCount, tables)
                        : ExtractCharacter(ch, entries, game, charOut, cabCount, tables);
            summary.Add(report.Summary);
            totalErrors += report.ErrorCount;
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        if (controlsOnly) return 0;
        if (!patchMaterialMeta)
        {
            File.WriteAllText(Path.Combine(outDir, "extract_summary.json"),
                JsonConvert.SerializeObject(new { cabMapEntries = cabCount, totalErrors, characters = summary }, PrettyJson));
        }
        else if (!dryRun)
        {
            var metaDest = !string.IsNullOrEmpty(stageOutDir) ? stageOutDir : outDir;
            var headersList = distinctMaterialHeaders.Values
                .OrderBy(h => h.Name, StringComparer.Ordinal)
                .ThenBy(h => h.MaterialCab, StringComparer.OrdinalIgnoreCase)
                .ThenBy(h => h.MaterialPathId)
                .Select(h => new
                {
                    name = h.Name,
                    materialCab = h.MaterialCab,
                    materialPathId = h.MaterialPathId.ToString(),
                    rawSha256 = h.Header.RawSha256,
                    relativePaths = h.RelativePaths.OrderBy(p => p, StringComparer.Ordinal).ToArray(),
                    shader = new
                    {
                        file = h.ShaderFile,
                        cab = h.ShaderCab,
                        id = h.ShaderId.ToString(),
                        name = h.ShaderName
                    },
                    keywords = h.Header.Keywords,
                    m_ShaderKeywords = h.Header.RawKeywords,
                    queue = h.Header.CustomRenderQueue,
                    stringTagMap = h.Header.StringTagMap,
                    disabled = h.Header.DisabledShaderPasses,
                    lightmapFlags = h.Header.LightmapFlags,
                    instancingFlags = h.Header.InstancingFlags,
                    textureSlotTailRaw = h.Header.TextureSlotTailRaw
                }).ToArray();

            File.WriteAllText(Path.Combine(metaDest, "MaterialHeaders.json"),
                JsonConvert.SerializeObject(new
                {
                    totalJsonFiles = distinctMaterialHeaders.Values.Sum(h => h.RelativePaths.Count),
                    distinctMaterials = headersList.Length,
                    distinctShaders = headersList.Select(h => (h.shader.cab.ToLowerInvariant(), h.shader.id)).Distinct().Count(),
                    totalErrors,
                    materials = headersList
                }, PrettyJson));
            File.WriteAllText(Path.Combine(metaDest, "material_meta_summary.json"),
                JsonConvert.SerializeObject(new { cabMapEntries = cabCount, totalErrors, distinctMaterials = headersList.Length, characters = summary }, PrettyJson));
        }
        Console.WriteLine($"\n全部完成：{chars.Count} 个角色，总错误数 {totalErrors}。");
        return totalErrors == 0 ? 0 : 2;
    }

    private static string InferPropPrefix(string modelName)
    {
        var last = modelName.Split('_').Last();
        return last.EndsWith("New", StringComparison.Ordinal) ? last[..^3] : last;
    }

    private static Dictionary<string, AssetsHelper.Entry> CabIndex =>
        typeof(AssetsHelper).GetField("CABMap", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?.GetValue(null) as Dictionary<string, AssetsHelper.Entry>;

    private static int GetCabMapCount() => CabIndex?.Count ?? 0;

    private static string GetCabBaseFolder()
    {
        var field = typeof(AssetsHelper).GetField("BaseFolder", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        return field?.GetValue(null) as string ?? "";
    }

    private static string NpcAnimPrefix(string modelName) =>
        modelName.StartsWith("Avatar_", StringComparison.OrdinalIgnoreCase)
            ? "Ani_Avatar_NPC_" + modelName["Avatar_".Length..] + "_"
            : "Ani_Avatar_NPC_" + modelName + "_";

    private static bool IsCharacterAnimation(string clipName, string modelName) =>
        clipName.StartsWith("Ani_" + modelName + "_", StringComparison.OrdinalIgnoreCase) ||
        clipName.StartsWith(NpcAnimPrefix(modelName), StringComparison.OrdinalIgnoreCase);

    private static void LoadKanbanTos(CharSpec ch, List<MapEntry> entries, Game game, Dictionary<uint, string> tos)
    {
        var kanbanEntry = entries.FirstOrDefault(e =>
            e.Type == "AnimatorController" &&
            e.Name.Equals(ch.ModelName + "_Kanban", StringComparison.OrdinalIgnoreCase));
        if (kanbanEntry == null) return;
        var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
        try
        {
            LoadSingleCab(mgr, kanbanEntry.Source, kanbanEntry.Offset);
            var ctrl = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<AnimatorController>()
                .FirstOrDefault(c => c.m_PathID == kanbanEntry.PathID);
            if (ctrl?.m_TOS != null)
                foreach (var kv in ctrl.m_TOS) tos.TryAdd(kv.Key, kv.Value);
        }
        finally { mgr.Clear(); }
    }

    private static int ExportBodyInteractive(string outDir, List<MapEntry> entries, Game game)
    {
        var bodies = new (string Folder, string Body, string Template)[]
        {
            ("girl", "Girl", "Girl_Sword_PlayerGirl"),
            ("loli", "Loli", "Loli_Claymore_Aino"),
            ("lady", "Lady", "Lady_Bow_Yelan"),
        };
        var genericClips = new[]
        {
            "Greet01", "Talk03", "Clap01", "Encourage01",
            "Chat01BS", "Chat01Loop", "Chat01AS",
            "Think01BS", "Think01Loop", "Think01AS",
            "Cheer01BS", "Cheer01Loop", "Cheer01AS",
            "Confuse01BS", "Confuse01Loop", "Confuse01AS",
            "Shrug01BS", "Shrug01Loop", "Shrug01AS",
            "PointF01BS", "PointF01Loop", "PointF01AS",
            "Akimbo01BS", "Akimbo01Loop", "Akimbo01AS",
            "HoldArm01BS", "HoldArm01Loop", "HoldArm01AS",
            "Afraid01BS", "Afraid01Loop", "Afraid01AS",
            "Downcast01BS", "Downcast01Loop", "Downcast01AS",
            "Alert01BS", "Alert01Loop", "Alert01AS",
            "PointL01BS", "PointL01Loop", "PointL01AS",
            "PointR01BS", "PointR01Loop", "PointR01AS",
        };
        var templateClips = new[] { "Nod01", "ShakeHead01" };

        var clipLookup = entries
            .Where(e => e.Type == "AnimationClip")
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        int totalErrors = 0;
        foreach (var (folder, body, template) in bodies)
        {
            var dest = Path.Combine(outDir, folder);
            Directory.CreateDirectory(dest);
            var wanted = new List<MapEntry>();
            var errors = new List<string>();
            var notes = new List<string>();
            foreach (var stem in genericClips)
            {
                var name = $"Ani_Avatar_NPC_{body}_{stem}";
                if (clipLookup.TryGetValue(name, out var entry)) wanted.Add(entry);
                else errors.Add($"缺失通用互动动作：{name}");
            }
            foreach (var stem in templateClips)
            {
                var name = $"Ani_Avatar_NPC_{template}_{stem}";
                if (clipLookup.TryGetValue(name, out var entry)) wanted.Add(entry);
                else errors.Add($"缺失模板互动动作：{name}");
            }
            int exported = ExportAnimations(wanted, game, dest, new Dictionary<uint, string>(), errors, notes);
            Console.WriteLine($"体型 {folder}: 导出 {exported}/{wanted.Count}，错误 {errors.Count}");
            foreach (var err in errors) Console.Error.WriteLine("  [ERROR] " + err);
            totalErrors += errors.Count;
        }
        return totalErrors == 0 ? 0 : 2;
    }

    private static List<MapEntry> ScanBlocks(string blocksDir, Game game, List<CharSpec> chars, bool effectsOnly = false)
    {
        var blkFiles = Directory.GetFiles(blocksDir, "*.blk", SearchOption.AllDirectories);
        Console.WriteLine($"正在扫描 {blkFiles.Length} 个 .blk 文件以定位 {chars.Count} 个角色的{(effectsOnly ? "特效根节点 (Eff_*)" : "模型、骨架、控制器、动画、附属模型与特效根节点")}...");

        var modelSet = new HashSet<string>(chars.Select(c => c.ModelName), StringComparer.OrdinalIgnoreCase);
        var controllerSet = new HashSet<string>(chars.Select(c => c.ModelName).Concat(chars.Select(c => c.ModelName + "_Kanban")), StringComparer.OrdinalIgnoreCase);
        var avatarSet = new HashSet<string>(chars.Select(c => c.ModelName + "_ModelAvatar"), StringComparer.OrdinalIgnoreCase);
        var animPrefixes = chars.Select(c => "Ani_" + c.ModelName + "_")
            .Concat(chars.Select(c => NpcAnimPrefix(c.ModelName)))
            .Concat(chars.Select(c => "Ani_SkillObj_" + c.PropPrefix)).ToArray();
        var propRegexes = chars.Select(c => new Regex($@"^SkillObj_{Regex.Escape(c.PropPrefix)}[A-Za-z0-9_]*_Model$", RegexOptions.IgnoreCase | RegexOptions.Compiled)).ToArray();
        var effPrefixes = chars.Select(c => "Eff_" + c.ModelName + "_")
            .Concat(chars.Select(c => "Eff_" + c.PropPrefix + "_"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        static bool IsPrefabRoot(GameObject go) =>
            go.m_Transform == null || go.m_Transform.m_Father == null || go.m_Transform.m_Father.m_PathID == 0;

        bool Matches(Asset obj)
        {
            var name = obj.Name;
            if (string.IsNullOrEmpty(name)) return false;
            if (effectsOnly)
            {
                return obj is GameObject go &&
                    effPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) &&
                    IsPrefabRoot(go);
            }
            return obj.type switch
            {
                ClassIDType.GameObject => modelSet.Contains(name) ||
                    propRegexes.Any(r => r.IsMatch(name)) ||
                    (obj is GameObject go && effPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) && IsPrefabRoot(go)),
                ClassIDType.Avatar => avatarSet.Contains(name),
                ClassIDType.AnimatorController => controllerSet.Contains(name),
                ClassIDType.AnimationClip => animPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)),
                _ => false
            };
        }

        var results = new ConcurrentBag<MapEntry>();
        int done = 0;
        var parallelOpts = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(Environment.ProcessorCount, 4)) };
        Parallel.ForEach(blkFiles, parallelOpts, blk =>
        {
            var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
            try
            {
                mgr.LoadFiles(blk);
                foreach (var sf in mgr.assetsFileList)
                {
                    long offset = sf.offset;
                    foreach (var obj in sf.Objects)
                    {
                        if (Matches(obj))
                            results.Add(new MapEntry(obj.Name, obj.type.ToString(), blk, obj.m_PathID, offset));
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"扫描警告 {Path.GetFileName(blk)}: {ex.Message}");
            }
            finally
            {
                mgr.Clear();
            }
            int n = Interlocked.Increment(ref done);
            if (n % 200 == 0 || n == blkFiles.Length)
                Console.WriteLine($"  扫描进度：{n}/{blkFiles.Length}（已找到 {results.Count} 项）");
        });

        return results.OrderBy(e => e.Type).ThenBy(e => e.Name).ThenBy(e => e.Source).ThenBy(e => e.Offset).ToList();
    }

    private static readonly HashSet<string> BuiltinExternals = new(StringComparer.OrdinalIgnoreCase)
    {
        "unity default resources", "unity_builtin_extra", "unity_default_resources"
    };

    // Load target .blk with AnimeStudio's built-in dependency resolver (backed by the verified CABMap).
    // Do not restrict the root .blk to a single offset, because sibling CABs in the same .blk (meshes,
    // materials, cubemaps) would otherwise be skipped by ResolveDependencies.
    private static void LoadWithDependencies(AssetsManager manager, string blkPath)
    {
        AssetsHelper.ClearOffsets();
        manager.OffsetData.Clear();
        manager.ResolveDependencies = true;
        manager.LoadFiles(Path.GetFullPath(blkPath));
        AssetsHelper.ClearOffsets();
        manager.OffsetData.Clear();
    }

    private static void LoadCabsFromBlk(AssetsManager manager, string blkPath, IReadOnlyList<long> offsets)
    {
        AssetsHelper.ClearOffsets();
        manager.OffsetData.Clear();
        var full = Path.GetFullPath(blkPath);
        var valid = offsets.Where(o => o >= 0).Distinct().ToList();
        if (valid.Count > 0)
        {
            manager.OffsetData[full] = valid;
            for (int i = 0; i < valid.Count; i++)
                AssetsHelper.AddCABOffset($"cab_{i}", full, valid[i]);
        }
        manager.ResolveDependencies = false;
        manager.LoadFiles(full);
        AssetsHelper.ClearOffsets();
        manager.OffsetData.Clear();
    }

    private static void LoadSingleCab(AssetsManager manager, string blkPath, long offset)
    {
        LoadCabsFromBlk(manager, blkPath, offset >= 0 ? new[] { offset } : Array.Empty<long>());
    }

    private record CharResult(object Summary, int ErrorCount);

    private static CharResult ExtractAnimationsOnly(CharSpec ch, List<MapEntry> entries, Game game, string charOut, int cabCount, string animSuffix = null)
    {
        var animDir = Path.Combine(charOut, "Animations");
        Directory.CreateDirectory(animDir);
        var errors = new List<string>();
        var notes = new List<string>();
        var animEntries = entries
            .Where(e => e.Type == "AnimationClip" && IsCharacterAnimation(e.Name, ch.ModelName) &&
                (string.IsNullOrEmpty(animSuffix) || e.Name.EndsWith(animSuffix, StringComparison.OrdinalIgnoreCase) ||
                 e.Name.EndsWith(animSuffix + "+Mirror", StringComparison.OrdinalIgnoreCase)))
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var tos = new Dictionary<uint, string>();
        LoadTosFromFile(Path.Combine(charOut, "OriginalAvatar.json"), tos);
        LoadTosFromFile(Path.Combine(charOut, "Controller.json"), tos);
        LoadKanbanTos(ch, entries, game, tos);
        int exportedAnims = ExportAnimations(animEntries, game, animDir, tos, errors, notes);
        if (exportedAnims == 0 && string.IsNullOrEmpty(animSuffix)) errors.Add($"未导出任何角色动画：Ani_{ch.ModelName}_*");
        // Update existing integrity.json if present so model/prop stats are preserved
        var integrityPath = Path.Combine(charOut, "integrity.json");
        if (File.Exists(integrityPath))
        {
            var doc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(integrityPath));
            if (string.IsNullOrEmpty(animSuffix) && doc["stats"] is Newtonsoft.Json.Linq.JObject st) st["animations"] = exportedAnims;
            var oldNotes = doc["notes"]?.Values<string>().Where(n => !n.StartsWith("动画转换异常", StringComparison.Ordinal)).ToList() ?? [];
            oldNotes.AddRange(notes);
            doc["notes"] = new Newtonsoft.Json.Linq.JArray(oldNotes.Distinct(StringComparer.Ordinal));
            var oldErrors = doc["errors"]?.Values<string>().Where(e => !e.StartsWith("动画", StringComparison.Ordinal)).ToList() ?? [];
            oldErrors.AddRange(errors);
            doc["errors"] = new Newtonsoft.Json.Linq.JArray(oldErrors);
            doc["ok"] = oldErrors.Count == 0;
            File.WriteAllText(integrityPath, doc.ToString(Formatting.Indented));
            Console.WriteLine($"  动画重导：{exportedAnims}/{animEntries.Count}，错误 {errors.Count}，结果：{(oldErrors.Count == 0 ? "PASS" : "FAIL")}");
            foreach (var e in errors.Take(10)) Console.WriteLine("    [ERROR] " + e);
            Console.Out.Flush();
            return new CharResult(doc, oldErrors.Count);
        }
        return WriteIntegrity(charOut, ch, cabCount, errors, notes, new { animations = exportedAnims });
    }

    private static CharResult ExtractPropsOnly(CharSpec ch, List<MapEntry> entries, Game game, string charOut, int cabCount, Pattern[] tables)
    {
        var propsDir = Path.Combine(charOut, "Props");
        Directory.CreateDirectory(propsDir);
        var errors = new List<string>();
        var notes = new List<string>();
        var propEntries = entries
            .Where(e => e.Type == "GameObject" && Regex.IsMatch(e.Name, $@"^SkillObj_{Regex.Escape(ch.PropPrefix)}[A-Za-z0-9_]*_Model$", RegexOptions.IgnoreCase))
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var exportedProps = ExportProps(propEntries, entries, game, propsDir, errors, notes);
        var effectsDir = Path.Combine(charOut, "Effects");
        if (tables != null) ExportDisplay(ch, tables, entries, game, charOut);
        var exportedEffects = ExportShowEffects(ch, entries, game, effectsDir, errors, notes, tables);
        int fixedAnchors = ResolveExistingAnimAnchors(charOut);
        if (fixedAnchors > 0) notes.Add($"已补齐角色动画中的挂点路径：{fixedAnchors} 个文件");
        var integrityPath = Path.Combine(charOut, "integrity.json");
        if (File.Exists(integrityPath))
        {
            var doc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(integrityPath));
            if (doc["stats"] is Newtonsoft.Json.Linq.JObject st)
            {
                st["props"] = new Newtonsoft.Json.Linq.JArray(exportedProps);
                st["effects"] = new Newtonsoft.Json.Linq.JArray(exportedEffects);
            }
            static bool IsPropMsg(string s) =>
                s.StartsWith("附属模型", StringComparison.Ordinal) ||
                s.StartsWith("待机特效", StringComparison.Ordinal) ||
                s.StartsWith("已导出纯粒子", StringComparison.Ordinal) ||
                s.StartsWith("已补齐角色动画中的挂点路径", StringComparison.Ordinal) ||
                s.StartsWith("道具动画", StringComparison.Ordinal) ||
                s.StartsWith("特效", StringComparison.Ordinal) ||
                s.StartsWith("[PS_", StringComparison.Ordinal) ||
                s.StartsWith("[PSR_", StringComparison.Ordinal) ||
                s.StartsWith("[TRAIL_", StringComparison.Ordinal) ||
                s.StartsWith("[LINE_", StringComparison.Ordinal);
            var oldNotes = doc["notes"]?.Values<string>().Where(n => !IsPropMsg(n)).ToList() ?? [];
            oldNotes.AddRange(notes);
            doc["notes"] = new Newtonsoft.Json.Linq.JArray(oldNotes);
            var oldErrors = doc["errors"]?.Values<string>().Where(e => !IsPropMsg(e)).ToList() ?? [];
            oldErrors.AddRange(errors);
            doc["errors"] = new Newtonsoft.Json.Linq.JArray(oldErrors);
            doc["ok"] = oldErrors.Count == 0;
            File.WriteAllText(integrityPath, doc.ToString(Formatting.Indented));
            Console.WriteLine($"  道具重导：{exportedProps.Count} 个，待机特效：{exportedEffects.Count} 个，错误 {errors.Count}，结果：{(oldErrors.Count == 0 ? "PASS" : "FAIL")}");
            foreach (var e in errors.Take(10)) Console.WriteLine("    [ERROR] " + e);
            Console.Out.Flush();
            return new CharResult(doc, oldErrors.Count);
        }
        return WriteIntegrity(charOut, ch, cabCount, errors, notes, new { props = exportedProps, effects = exportedEffects });
    }

    private static CharResult ExtractCharacter(CharSpec ch, List<MapEntry> entries, Game game, string charOut, int cabCount, Pattern[] tables)
    {
        if (Directory.Exists(charOut) && Directory.EnumerateFileSystemEntries(charOut).Any())
            throw new InvalidDataException($"目标角色目录已存在，完整提取请使用新目录：{ch.Id}");
        Directory.CreateDirectory(charOut);
        if (tables != null) ExportDisplay(ch, tables, entries, game, charOut);
        var modelDir = Path.Combine(charOut, "Model");
        var toonDir = Path.Combine(charOut, "ToonSource");
        var animDir = Path.Combine(charOut, "Animations");
        var propsDir = Path.Combine(charOut, "Props");
        Directory.CreateDirectory(modelDir);
        Directory.CreateDirectory(toonDir);
        Directory.CreateDirectory(animDir);
        Directory.CreateDirectory(propsDir);

        var errors = new List<string>();
        var notes = new List<string>();

        // --- 1. Main Character Prefab + Avatar + Materials + Textures + FBX ---
        var prefabCandidates = entries.Where(e => e.Type == "GameObject" && e.Name.Equals(ch.ModelName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (prefabCandidates.Count == 0)
        {
            errors.Add($"未在游戏资源中找到角色模型 GameObject：{ch.ModelName}");
            return WriteIntegrity(charOut, ch, cabCount, errors, notes, null);
        }

        AssetsManager bestMgr = null;
        GameObject bestRoot = null;
        SkinnedMeshRenderer[] bestSkins = [];
        MapEntry bestEntry = null;

        foreach (var cand in prefabCandidates)
        {
            var mgr = new AssetsManager { Game = game, Silent = true };
            LoadSingleCab(mgr, cand.Source, cand.Offset);
            var go = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                .FirstOrDefault(g => g.m_PathID == cand.PathID && g.m_Name.Equals(ch.ModelName, StringComparison.OrdinalIgnoreCase));
            if (go == null) { mgr.Clear(); continue; }
            var subtree = CollectSubtree(go);
            var skins = subtree.SelectMany(GetComponents<SkinnedMeshRenderer>).ToArray();
            bool hasAnimator = subtree.Any(g => GetComponents<Animator>(g).Any());
            if (skins.Length > bestSkins.Length || (skins.Length == bestSkins.Length && hasAnimator && bestRoot == null))
            {
                bestMgr?.Clear();
                bestMgr = mgr;
                bestRoot = go;
                bestSkins = skins;
                bestEntry = cand;
            }
            else mgr.Clear();
        }
        if (bestMgr != null && bestEntry != null)
        {
            bestMgr.Clear();
            LoadWithDependencies(bestMgr, bestEntry.Source);
            bestRoot = bestMgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                .First(g => g.m_PathID == bestEntry.PathID);
            bestSkins = CollectSubtree(bestRoot).SelectMany(GetComponents<SkinnedMeshRenderer>).ToArray();
        }

        if (bestMgr == null || bestRoot == null || bestSkins.Length == 0)
        {
            errors.Add($"角色 {ch.ModelName} 的所有候选预制体均缺少 SkinnedMeshRenderer。");
            return WriteIntegrity(charOut, ch, cabCount, errors, notes, null);
        }

        object modelStats;
        try
        {
            var subtree = CollectSubtree(bestRoot);
            var renderers = subtree.SelectMany(GetComponents<Renderer>)
                .Where(r => r is SkinnedMeshRenderer or MeshRenderer)
                .ToArray();

            // Export FBX using AnimeStudio ModelConverter + ModelExporter
            var fbxPath = Path.Combine(modelDir, ch.ModelName + ".fbx");
            var converted = new ModelConverter(bestRoot, CreateConvertOptions(game), Array.Empty<AnimationClip>());
            var fbxOpts = new AnimeStudio.Fbx.ExportOptions
            {
                eulerFilter = true,
                filterPrecision = 0.25f,
                exportAllNodes = true,
                exportSkins = true,
                exportAnimations = false,
                exportBlendShape = true,
                castToBone = false,
                boneSize = 10,
                scaleFactor = 1f,
                fbxVersion = 3,
                fbxFormat = 0
            };
            ModelExporter.ExportFbx(fbxPath, converted, fbxOpts);
            foreach (var tex in converted.TextureList)
            {
                if (tex.Data is { Length: > 0 } && !string.IsNullOrEmpty(tex.Name))
                    File.WriteAllBytes(Path.Combine(modelDir, SanitizeFileName(tex.Name)), tex.Data);
            }

            // Export ToonSource materials, raw textures/cubemaps, and UV3 maps, while strictly validating every reference
            var exportedMaterials = new HashSet<string>(StringComparer.Ordinal);
            var exportedTextures = new Dictionary<long, (string Name, int Length)>();
            int cubemapCount = 0;
            int totalBlendShapes = 0;
            var uvMeshes = new List<string>();

            foreach (var r in renderers)
            {
                r.m_GameObject.TryGet(out var go);
                string rName = go?.m_Name ?? r.m_PathID.ToString();
                var skin = r as SkinnedMeshRenderer;
                var meshPtr = skin?.m_Mesh ?? go?.m_MeshFilter?.m_Mesh;
                if (meshPtr == null || !meshPtr.TryGet(out var mesh))
                {
                    var extCab = meshPtr != null ? ResolveCabName(r.assetsFile, meshPtr.m_FileID) : "";
                    if (BuiltinExternals.Contains(extCab))
                    {
                        notes.Add($"渲染器 {rName} 使用 Unity 内置网格 ({extCab}, id={meshPtr?.m_PathID})");
                        continue;
                    }
                    errors.Add($"渲染器 {rName} 缺失 Mesh 引用 (file={meshPtr?.m_FileID}, cab={extCab}, id={meshPtr?.m_PathID})");
                    continue;
                }

                if (mesh.m_VertexCount <= 0 || mesh.m_Vertices?.Length != mesh.m_VertexCount * 3 ||
                    mesh.m_Indices == null || mesh.m_Indices.Any(idx => idx >= mesh.m_VertexCount) ||
                    mesh.m_SubMeshes.Sum(s => (long)s.indexCount) != mesh.m_Indices.Count ||
                    mesh.m_SubMeshes.Any(s => s.topology != GfxPrimitiveType.Triangles || s.indexCount % 3 != 0))
                {
                    errors.Add($"网格 {rName}/{mesh.Name} 顶点、索引或子网格结构异常");
                }

                if (skin != null)
                {
                    if (skin.m_Bones == null || skin.m_Bones.Count == 0 || skin.m_Bones.Count != mesh.m_BindPose?.Length)
                        errors.Add($"蒙皮渲染器 {rName} 骨骼数 ({skin.m_Bones?.Count ?? 0}) 与 BindPose ({mesh.m_BindPose?.Length ?? 0}) 不匹配");
                    else
                    {
                        for (int bi = 0; bi < skin.m_Bones.Count; bi++)
                            if (skin.m_Bones[bi] == null || !skin.m_Bones[bi].TryGet(out _))
                                errors.Add($"蒙皮渲染器 {rName} 缺失骨骼引用 bones[{bi}]");
                    }
                    totalBlendShapes += mesh.m_Shapes?.channels?.Count ?? 0;

                    // Export UV3 (m_UV2) when present
                    if (mesh.m_UV2 != null && mesh.m_UV2.Length >= mesh.m_VertexCount * 2)
                    {
                        WriteUvMap(toonDir, rName, mesh);
                        uvMeshes.Add(rName);
                    }
                }

                if (r.m_Materials == null || r.m_Materials.Count < mesh.m_SubMeshes.Count)
                    errors.Add($"渲染器 {rName} 有 {mesh.m_SubMeshes.Count} 个子网格，但仅 {r.m_Materials?.Count ?? 0} 个材质槽");

                for (int mi = 0; mi < (r.m_Materials?.Count ?? 0); mi++)
                {
                    var matPtr = r.m_Materials[mi];
                    if (matPtr == null || matPtr.m_PathID == 0 || !matPtr.TryGet(out var mat))
                    {
                        errors.Add($"渲染器 {rName}.materials[{mi}] 材质引用缺失 (file={matPtr?.m_FileID}, id={matPtr?.m_PathID})");
                        continue;
                    }
                    ExportMaterial(mat, bestMgr, toonDir, exportedMaterials, exportedTextures, ref cubemapCount, errors);
                }
            }

            // Strictly verify exported FBX against source Unity Renderers & SubMeshes
            var fbxModels = Fbx.Read(fbxPath);
            var fbxDiffs = new List<string>();
            var modelRenderers = new List<object>();
            foreach (var r in renderers)
            {
                r.m_GameObject.TryGet(out var go);
                string rName = go?.m_Name ?? r.m_PathID.ToString();
                var skin = r as SkinnedMeshRenderer;
                var meshPtr = skin?.m_Mesh ?? go?.m_MeshFilter?.m_Mesh;
                if (meshPtr == null || !meshPtr.TryGet(out var mesh)) continue;
                var counts = mesh.m_SubMeshes.Select(s => (int)s.indexCount / 3).ToArray();
                var slots = r.m_Materials.Select(p => p != null && p.TryGet(out var m) ? m.Name : null).ToArray();
                modelRenderers.Add(RendererBinding(go, r, counts, slots));
                CheckFbxRenderer(rName, counts, slots, fbxModels, fbxDiffs);
            }
            // The FBX only carries per-polygon assignments. Preserve every renderer slot,
            // including repeated draws of the last submesh, as for prop.meta.json.
            File.WriteAllText(Path.Combine(charOut, "model.meta.json"),
                JsonConvert.SerializeObject(new { renderers = modelRenderers }, PrettyJson));
            foreach (var diff in fbxDiffs) errors.Add("FBX 校验差异：" + diff);

            // Export OriginalAvatar.json (prefer Animator.m_Avatar, fallback to AssetMap Avatar entry)
            Avatar avatar = subtree.SelectMany(GetComponents<Animator>)
                .Select(a => a.m_Avatar != null && a.m_Avatar.TryGet(out var av) ? av : null)
                .FirstOrDefault(av => av != null);
            AssetsManager extraAvatarMgr = null;
            if (avatar == null)
            {
                var avEntry = entries.FirstOrDefault(e => e.Type == "Avatar" && e.Name.Equals(ch.ModelName + "_ModelAvatar", StringComparison.OrdinalIgnoreCase));
                if (avEntry != null)
                {
                    extraAvatarMgr = new AssetsManager { Game = game, Silent = true };
                    LoadSingleCab(extraAvatarMgr, avEntry.Source, avEntry.Offset);
                    avatar = extraAvatarMgr.assetsFileList.SelectMany(f => f.Objects).OfType<Avatar>()
                        .FirstOrDefault(a => a.m_PathID == avEntry.PathID);
                }
            }
            if (avatar == null) errors.Add($"缺失 Avatar：{ch.ModelName}_ModelAvatar");
            else ExportAvatar(avatar, Path.Combine(charOut, "OriginalAvatar.json"), errors);
            extraAvatarMgr?.Clear();

            // Export Controller.json
            var ctrlEntry = entries.FirstOrDefault(e => e.Type == "AnimatorController" && e.Name.Equals(ch.ModelName, StringComparison.OrdinalIgnoreCase));
            int controllerStates = 0;
            if (ctrlEntry == null)
            {
                errors.Add($"缺失 AnimatorController：{ch.ModelName}");
            }
            else
            {
                var ctrlMgr = new AssetsManager { Game = game, Silent = true };
                try
                {
                    LoadSingleCab(ctrlMgr, ctrlEntry.Source, ctrlEntry.Offset);
                    var ctrl = ctrlMgr.assetsFileList.SelectMany(f => f.Objects).OfType<AnimatorController>()
                        .FirstOrDefault(c => c.m_PathID == ctrlEntry.PathID);
                    if (ctrl == null) errors.Add($"无法加载 AnimatorController：{ch.ModelName}");
                    else controllerStates = ExportController(ctrl, Path.Combine(charOut, "Controller.json"));
                }
                finally { ctrlMgr.Clear(); }
            }

            var animTos = new Dictionary<uint, string>();
            if (avatar?.m_TOS != null)
                foreach (var kv in avatar.m_TOS) animTos[kv.Key] = kv.Value;
            CollectTransformTos(bestRoot, animTos);
            LoadTosFromFile(Path.Combine(charOut, "Controller.json"), animTos);
            LoadKanbanTos(ch, entries, game, animTos);

            // Release main model AssetsManager memory before exporting animations and props
            bestMgr.Clear();
            GC.Collect();

            // Export Animations
            var animEntries = entries
                .Where(e => e.Type == "AnimationClip" && IsCharacterAnimation(e.Name, ch.ModelName))
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            int exportedAnims = ExportAnimations(animEntries, game, animDir, animTos, errors, notes);
            if (exportedAnims == 0) errors.Add($"未导出任何角色动画：Ani_{ch.ModelName}_*");
            if (tables != null) ExportShared(ch, entries, game, charOut, errors, notes);

            // Export Props (reuse loaded AssetsManager across props sharing the same .blk)
            var propEntries = entries
                .Where(e => e.Type == "GameObject" && Regex.IsMatch(e.Name, $@"^SkillObj_{Regex.Escape(ch.PropPrefix)}[A-Za-z0-9_]*_Model$", RegexOptions.IgnoreCase))
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var exportedProps = ExportProps(propEntries, entries, game, propsDir, errors, notes);
            var effectsDir = Path.Combine(charOut, "Effects");
            var exportedEffects = ExportShowEffects(ch, entries, game, effectsDir, errors, notes, tables);

            modelStats = new
            {
                renderers = renderers.Length,
                skinnedRenderers = bestSkins.Length,
                materials = exportedMaterials.Count,
                textures = exportedTextures.Count,
                cubemaps = cubemapCount,
                blendShapes = totalBlendShapes,
                uv3Meshes = uvMeshes,
                loadedSerializedFiles = bestMgr.assetsFileList.Count,
                fbxDifferences = fbxDiffs.Count,
                avatar = avatar?.Name,
                controllerStates,
                animations = exportedAnims,
                props = exportedProps,
                effects = exportedEffects
            };
        }
        finally
        {
            bestMgr.Clear();
        }

        return WriteIntegrity(charOut, ch, cabCount, errors, notes, modelStats);
    }

    private static CharResult WriteIntegrity(string charOut, CharSpec ch, int cabCount, List<string> errors, List<string> notes, object stats)
    {
        var report = new
        {
            id = ch.Id,
            modelName = ch.ModelName,
            ok = errors.Count == 0,
            cabMapEntries = cabCount,
            stats,
            errors,
            notes
        };
        File.WriteAllText(Path.Combine(charOut, "integrity.json"), JsonConvert.SerializeObject(report, PrettyJson));
        Console.WriteLine($"  结果：{(errors.Count == 0 ? "PASS" : $"FAIL ({errors.Count} 个错误)")}");
        foreach (var e in errors.Take(15)) Console.WriteLine("    [ERROR] " + e);
        Console.Out.Flush();
        return new CharResult(report, errors.Count);
    }

    private static List<GameObject> CollectSubtree(GameObject root)
    {
        var list = new List<GameObject>();
        var visited = new HashSet<long>();
        void Visit(GameObject go)
        {
            if (go == null || !visited.Add(go.m_PathID)) return;
            list.Add(go);
            if (go.m_Transform?.m_Children == null) return;
            foreach (var childPtr in go.m_Transform.m_Children)
                if (childPtr != null && childPtr.TryGet(out var childT) && childT.m_GameObject.TryGet(out var childGo))
                    Visit(childGo);
        }
        Visit(root);
        return list;
    }

    private static IEnumerable<T> GetComponents<T>(GameObject go) where T : Component
    {
        if (go.m_Components == null) yield break;
        foreach (var ptr in go.m_Components)
            if (ptr != null && ptr.TryGet(out var comp) && comp is T typed)
                yield return typed;
    }

    private static string ResolveCabName(SerializedFile source, int fileId)
    {
        if (fileId == 0) return Path.GetFileName(source.fileName);
        int idx = fileId - 1;
        return idx >= 0 && idx < source.m_Externals.Count ? Path.GetFileName(source.m_Externals[idx].fileName) : "";
    }

    private static Asset FindRawObject(SerializedFile source, int fileId, long pathId, AssetsManager manager)
    {
        if (pathId == 0) return null;
        SerializedFile target = null;
        if (fileId == 0) target = source;
        else
        {
            var cab = ResolveCabName(source, fileId);
            if (!string.IsNullOrEmpty(cab))
                target = manager.assetsFileList.FirstOrDefault(f =>
                    Path.GetFileName(f.fileName).Equals(cab, StringComparison.OrdinalIgnoreCase));
        }
        return target?.Objects.FirstOrDefault(o => o.m_PathID == pathId);
    }

    private static bool TryExportRawCubemap(Asset rawObj, string toonDir,
        Dictionary<long, (string Name, int Length)> exportedTextures, ref int cubemapCount, List<string> errors)
    {
        if (rawObj == null || rawObj.type != ClassIDType.Cubemap) return false;
        try
        {
            var r = rawObj.reader;
            long saved = r.Position;
            r.Reset();
            string name = r.ReadAlignedString();
            var v = rawObj.version;
            if ((v[0] == 2017 && v[1] >= 3) || v[0] > 2017)
            {
                r.ReadInt32(); // m_ForcedFallbackFormat
                r.ReadBoolean(); // m_DownscaleFallback
                if (v[0] > 2020 || (v[0] == 2020 && v[1] >= 2)) r.ReadBoolean();
                r.AlignStream();
            }
            int width = r.ReadInt32();
            int height = r.ReadInt32();
            int completeImageSize = r.ReadInt32();
            if (v[0] >= 2020) r.ReadInt32(); // m_MipsStripped
            var format = (TextureFormat)r.ReadInt32();
            int mipCount = r.ReadInt32();
            r.ReadInt32(); // m_IsReadable + flags (4 bytes aligned)
            r.ReadInt32(); // m_StreamingMipmapsPriority (GI 2017.4 backport)
            int imageCount = r.ReadInt32();
            r.ReadInt32(); // m_TextureDimension
            int filterMode = r.ReadInt32();
            int aniso = r.ReadInt32();
            float mipBias = r.ReadSingle();
            int wrapMode = r.ReadInt32();
            if (v[0] >= 2017) { r.ReadInt32(); r.ReadInt32(); }
            r.ReadInt32(); // m_LightmapFormat
            int colorSpace = r.ReadInt32();
            int inlineSize = r.ReadInt32();
            byte[] data;
            if (inlineSize > 0)
            {
                data = r.ReadBytes(inlineSize);
                r.AlignStream();
            }
            else
            {
                r.AlignStream();
                // StreamingInfo: offset (uint64 in GI 7.3.0), size (uint32), path (string)
                ulong streamOffset = r.ReadUInt64();
                uint streamSize = r.ReadUInt32();
                string streamPath = r.ReadAlignedString();
                var resReader = new ResourceReader(streamPath, rawObj.assetsFile, (long)streamOffset, streamSize);
                data = resReader.GetData();
            }
            r.Position = saved;

            if (data == null || data.Length == 0)
            {
                errors.Add($"Cubemap {name} ({rawObj.m_PathID}) 图像数据为空");
                return true;
            }
            if (!exportedTextures.TryGetValue(rawObj.m_PathID, out var prev))
            {
                cubemapCount++;
                File.WriteAllBytes(Path.Combine(toonDir, $"{rawObj.m_PathID}.tex"), data);
                File.WriteAllText(Path.Combine(toonDir, $"{rawObj.m_PathID}.json"), JsonConvert.SerializeObject(new
                {
                    Name = name,
                    m_Width = width,
                    m_Height = height,
                    format = format.ToString(),
                    m_MipCount = mipCount,
                    m_TextureSettings = new { m_FilterMode = filterMode, m_Aniso = aniso, m_MipBias = mipBias, m_WrapMode = wrapMode },
                    m_ColorSpace = colorSpace,
                    m_ImageCount = imageCount
                }, PrettyJson));
                exportedTextures[rawObj.m_PathID] = (name, data.Length);
            }
            else if (prev.Length != data.Length)
            {
                errors.Add($"Cubemap PathID 冲突：{rawObj.m_PathID} ({prev.Name} vs {name})");
            }
            return true;
        }
        catch (Exception ex)
        {
            errors.Add($"Cubemap 解析失败 ({rawObj.m_PathID}): {ex.Message}");
            return true;
        }
    }

    private static void ExportMaterial(Material mat, AssetsManager manager, string toonDir, HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures, ref int cubemapCount, List<string> errors)
    {
        if (!exportedMaterials.Add(mat.Name)) return;
        var props = mat.m_SavedProperties;
        var tree = mat.ToType();

        if (mat.m_Shader == null || mat.m_Shader.m_PathID == 0)
            errors.Add($"材质 {mat.Name} 缺少 Shader 引用");

        var texList = new List<object>();
        foreach (var pair in props.m_TexEnvs)
        {
            var env = pair.Value;
            var ptr = env.m_Texture;
            int fileId = ptr?.m_FileID ?? 0;
            long pathId = ptr?.m_PathID ?? 0;
            string cab = ptr != null ? ResolveCabName(mat.assetsFile, fileId) : "";

            if (pathId != 0)
            {
                if (!ptr!.TryGet(out var asset))
                {
                    var rawObj = FindRawObject(mat.assetsFile, fileId, pathId, manager);
                    if (!TryExportRawCubemap(rawObj, toonDir, exportedTextures, ref cubemapCount, errors))
                        errors.Add($"材质 {mat.Name}.{pair.Key} 贴图引用缺失 (file={fileId}, cab={cab}, id={pathId}, rawType={rawObj?.type.ToString() ?? "null"})");
                }
                else if (asset is Texture2D tex && tex.image_data?.Size > 0)
                {
                    var data = tex.image_data.GetData();
                    if (data == null || data.Length != tex.image_data.Size)
                    {
                        errors.Add($"材质 {mat.Name}.{pair.Key} ({tex.Name}) 贴图数据不完整 (expected={tex.image_data.Size}, actual={data?.Length ?? 0})");
                    }
                    else if (!exportedTextures.TryGetValue(tex.m_PathID, out var prev))
                    {
                        var (colorSpace, imageCount) = ReadTextureMeta(tex);
                        if (imageCount == 6) cubemapCount++;
                        File.WriteAllBytes(Path.Combine(toonDir, $"{tex.m_PathID}.tex"), data);
                        File.WriteAllText(Path.Combine(toonDir, $"{tex.m_PathID}.json"), JsonConvert.SerializeObject(new
                        {
                            tex.Name,
                            tex.m_Width,
                            tex.m_Height,
                            format = tex.m_TextureFormat.ToString(),
                            tex.m_MipCount,
                            tex.m_TextureSettings,
                            m_ColorSpace = colorSpace,
                            m_ImageCount = imageCount
                        }, PrettyJson));
                        exportedTextures[tex.m_PathID] = (tex.Name, data.Length);
                    }
                    else if (prev.Length != data.Length)
                    {
                        errors.Add($"贴图 PathID 冲突：{tex.m_PathID} ({prev.Name} vs {tex.Name})");
                    }
                }
                else
                {
                    errors.Add($"材质 {mat.Name}.{pair.Key} 贴图无法导出 (class={asset.GetType().Name}, type={asset.type}, id={pathId})");
                }
            }

            texList.Add(new
            {
                slot = pair.Key,
                ptr = new { file = fileId, cab, id = pathId },
                scale = new { X = env.m_Scale.X, Y = env.m_Scale.Y },
                offset = new { X = env.m_Offset.X, Y = env.m_Offset.Y }
            });
        }

        // Explicitly verify CubeMap completeness when enabled
        bool cubeEnabled = props.m_Floats.Any(f => f.Key == "_EnableCubeMap" && f.Value > 0.5f);
        if (cubeEnabled)
        {
            var cm = props.m_TexEnvs.FirstOrDefault(t => t.Key == "_CubeMap");
            long cmId = cm.Value?.m_Texture?.m_PathID ?? 0;
            if (cmId == 0 || !File.Exists(Path.Combine(toonDir, $"{cmId}.tex")))
                errors.Add($"材质 {mat.Name} 启用了 _EnableCubeMap，但 _CubeMap 贴图缺失 (id={cmId})");
        }

        var hdr = ReadMaterialHeader(mat, out var hdrErr);
        if (hdrErr != null) errors.Add($"材质 {mat.Name} 头部元数据解析失败：{hdrErr}");
        string shaderName = ResolveShaderName(mat, manager, GameManager.GetGame(GameType.GI));

        var matObj = new
        {
            mat.Name,
            shader = new
            {
                file = mat.m_Shader?.m_FileID ?? 0,
                cab = mat.m_Shader != null ? ResolveCabName(mat.assetsFile, mat.m_Shader.m_FileID) : "",
                id = mat.m_Shader?.m_PathID ?? 0,
                name = shaderName
            },
            tex = texList,
            floats = props.m_Floats.Select(f => new { f.Key, f.Value }).ToArray(),
            ints = props.m_Ints?.Select(f => new { f.Key, f.Value }).ToArray() ?? [],
            colors = props.m_Colors.Select(c => new { c.Key, Value = new { c.Value.R, c.Value.G, c.Value.B, c.Value.A } }).ToArray(),
            keywords = hdr.Keywords,
            m_ShaderKeywords = hdr.RawKeywords,
            queue = hdr.CustomRenderQueue,
            m_CustomRenderQueue = hdr.CustomRenderQueue,
            disabled = hdr.DisabledShaderPasses,
            disabledShaderPasses = hdr.DisabledShaderPasses,
            stringTagMap = hdr.StringTagMap,
            lightmapFlags = hdr.LightmapFlags,
            instancingFlags = hdr.InstancingFlags,
            textureSlotTailRaw = hdr.TextureSlotTailRaw
        };
        File.WriteAllText(Path.Combine(toonDir, SanitizeFileName(mat.Name) + ".json"), JsonConvert.SerializeObject(matObj, PrettyJson));
    }

    private sealed record MaterialHeaderMeta(
        string RawKeywords,
        string[] Keywords,
        uint LightmapFlags,
        uint InstancingFlags,
        int CustomRenderQueue,
        string[] DisabledShaderPasses,
        Dictionary<string, string> StringTagMap,
        Dictionary<string, uint> TextureSlotTailRaw,
        string RawSha256);

    private sealed class MaterialHeaderAggregate
    {
        public string Name;
        public string MaterialCab;
        public long MaterialPathId;
        public int ShaderFile;
        public string ShaderCab;
        public long ShaderId;
        public string ShaderName;
        public MaterialHeaderMeta Header;
        public HashSet<string> RelativePaths = new(StringComparer.Ordinal);
    }

    private static readonly Dictionary<(string Cab, long PathId), string> ShaderNameCache = new();

    private static string TryReadLengthPrefixedShaderName(byte[] raw)
    {
        // Unity 2017.4 SerializedShader stores m_Name as a 4-byte aligned length-prefixed ASCII string.
        // Prefer miHoYo/... first, then standard Unity shader families (Standard, Particles/, Legacy Shaders/, Hidden/, etc.).
        string fallback = null;
        for (int pos = 0; pos + 8 <= raw.Length; pos += 4)
        {
            int len = BitConverter.ToInt32(raw, pos);
            if (len < 4 || len > 160 || pos + 4 + len > raw.Length) continue;
            bool ok = true;
            bool hasSlash = false;
            for (int i = 0; i < len; i++)
            {
                byte b = raw[pos + 4 + i];
                if (b < 0x20 || b > 0x7E) { ok = false; break; }
                if (b == (byte)'/') hasSlash = true;
            }
            if (!ok) continue;
            // Verify zero alignment padding bytes after string
            int pad = (4 - (len & 3)) & 3;
            for (int p = 0; p < pad && pos + 4 + len + p < raw.Length; p++)
                if (raw[pos + 4 + len + p] != 0) { ok = false; break; }
            if (!ok) continue;

            string s = System.Text.Encoding.ASCII.GetString(raw, pos + 4, len);
            if (s.StartsWith("miHoYo/", StringComparison.Ordinal)) return s;
            if (fallback == null && (
                s == "Standard" ||
                s.StartsWith("Particles/", StringComparison.Ordinal) ||
                s.StartsWith("Legacy Shaders/", StringComparison.Ordinal) ||
                s.StartsWith("Hidden/", StringComparison.Ordinal) ||
                s.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) ||
                s.StartsWith("Mobile/", StringComparison.Ordinal) ||
                s.StartsWith("Sprites/", StringComparison.Ordinal) ||
                s.StartsWith("UI/", StringComparison.Ordinal) ||
                s.StartsWith("Unlit/", StringComparison.Ordinal) ||
                s.StartsWith("FX/", StringComparison.Ordinal) ||
                s.StartsWith("Nature/", StringComparison.Ordinal) ||
                s.StartsWith("Custom/", StringComparison.Ordinal) ||
                (hasSlash && !s.Contains('.') && !s.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                 !s.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                 char.IsLetter(s[0]))))
            {
                fallback = s;
            }
        }
        return fallback;
    }

    private static bool TryReadAlignedAscii(byte[] raw, ref int pos, int minLen, int maxLen, out string value)
    {
        value = null;
        if (pos < 0 || pos + 4 > raw.Length) return false;
        int len = BitConverter.ToInt32(raw, pos);
        if (len < minLen || len > maxLen || pos + 4 + len > raw.Length) return false;
        for (int i = 0; i < len; i++)
        {
            byte b = raw[pos + 4 + i];
            if (b < 0x20 || b > 0x7E) return false;
        }
        int pad = (4 - (len & 3)) & 3;
        if (pos + 4 + len + pad > raw.Length) return false;
        for (int p = 0; p < pad; p++)
            if (raw[pos + 4 + len + p] != 0) return false;
        value = len == 0 ? "" : System.Text.Encoding.ASCII.GetString(raw, pos + 4, len);
        pos += 4 + len + pad;
        return true;
    }

    private static bool LooksLikePlatformBlobHeader(byte[] raw, int pos)
    {
        // Unity Shader tail after m_ParsedForm:
        // vector<uint32> platforms (n >= 1, each in 1..40),
        // vector<uint32> offsets, vector<uint32> compressedLengths, vector<uint32> decompressedLengths,
        // vector<uint8> compressedBlob (non-empty and ending near EOF).
        if (pos + 4 > raw.Length) return false;
        int n = BitConverter.ToInt32(raw, pos);
        if (n < 1 || n > 16) return false;
        int p = pos + 4;
        if (p + n * 4 > raw.Length) return false;
        for (int i = 0; i < n; i++)
        {
            uint plat = BitConverter.ToUInt32(raw, p + i * 4);
            if (plat < 1 || plat > 40) return false;
        }
        p += n * 4;
        // 1D vectors: offsets[n], compressedLengths[n], decompressedLengths[n]
        if (p + 12 + n * 12 <= raw.Length)
        {
            int n1 = BitConverter.ToInt32(raw, p);
            int p2 = p + 4 + n * 4;
            int n2 = BitConverter.ToInt32(raw, p2);
            int p3 = p2 + 4 + n * 4;
            int n3 = BitConverter.ToInt32(raw, p3);
            if (n1 == n && n2 == n && n3 == n)
            {
                bool ok = true;
                uint prevOff = 0;
                for (int i = 0; i < n; i++)
                {
                    uint off = BitConverter.ToUInt32(raw, p + 4 + i * 4);
                    uint cl = BitConverter.ToUInt32(raw, p2 + 4 + i * 4);
                    uint dl = BitConverter.ToUInt32(raw, p3 + 4 + i * 4);
                    if (i == 0 && off != 0) { ok = false; break; }
                    if (off < prevOff) { ok = false; break; }
                    if (cl == 0 || dl == 0) { ok = false; break; }
                    prevOff = off;
                }
                if (ok) return true;
            }
        }
        // 2D vectors (vector<vector<uint32>> of outer length n)
        if (p + 4 <= raw.Length && BitConverter.ToInt32(raw, p) == n)
        {
            int cur = p + 4;
            bool ok = true;
            for (int v = 0; v < 3 && ok; v++)
            {
                if (v > 0)
                {
                    if (cur + 4 > raw.Length || BitConverter.ToInt32(raw, cur) != n) { ok = false; break; }
                    cur += 4;
                }
                for (int i = 0; i < n; i++)
                {
                    if (cur + 4 > raw.Length) { ok = false; break; }
                    int inner = BitConverter.ToInt32(raw, cur);
                    if (inner < 1 || inner > 4096) { ok = false; break; }
                    cur += 4 + inner * 4;
                    if (cur > raw.Length) { ok = false; break; }
                }
            }
            if (ok) return true;
        }
        return false;
    }

    private static string TryReadSerializedShaderName(byte[] raw)
    {
        // Structurally locate SerializedShader.m_Name (which sits AFTER m_SubShaders so UsePass
        // strings like "miHoYo/Shadow/ShadowMapPass/LSPSM" are never mistaken for the shader name):
        //   string m_Name
        //   string m_CustomEditorName
        //   string m_FallbackName
        //   vector<SerializedShaderDependency> m_Dependencies (each: string from, string to)
        //   bool m_DisableNoSubshadersMessage (aligned to 4B)
        //   [optional GI extra fields up to 16B]
        //   vector platforms, vector offsets, vector compressedLengths, vector decompressedLengths
        string match = null;
        for (int start = 0; start + 24 <= raw.Length; start += 4)
        {
            int pos = start;
            if (!TryReadAlignedAscii(raw, ref pos, 2, 160, out var name)) continue;
            if (!TryReadAlignedAscii(raw, ref pos, 0, 160, out _)) continue; // m_CustomEditorName
            if (!TryReadAlignedAscii(raw, ref pos, 0, 160, out _)) continue; // m_FallbackName
            if (pos + 4 > raw.Length) continue;
            int depCount = BitConverter.ToInt32(raw, pos);
            if (depCount < 0 || depCount > 64) continue;
            pos += 4;
            bool depsOk = true;
            for (int d = 0; d < depCount; d++)
            {
                if (!TryReadAlignedAscii(raw, ref pos, 0, 160, out _) ||
                    !TryReadAlignedAscii(raw, ref pos, 0, 160, out _))
                {
                    depsOk = false;
                    break;
                }
            }
            if (!depsOk || pos + 4 > raw.Length) continue;
            if (raw[pos] > 1) continue; // m_DisableNoSubshadersMessage bool
            pos += 4;

            // Verify platforms/offsets/compressedLengths/decompressedLengths immediately follow (allow small GI header padding).
            bool tailOk = false;
            for (int delta = 0; delta <= 16; delta += 4)
            {
                if (LooksLikePlatformBlobHeader(raw, pos + delta))
                {
                    tailOk = true;
                    break;
                }
            }
            if (!tailOk) continue;
            match = name;
        }
        return match;
    }

    private static string ExtractShaderNameFromRawBytes(byte[] raw)
    {
        if (raw == null || raw.Length < 8) return null;
        // 1. Exact structural SerializedShader.m_Name match (avoids UsePass / Fallback collisions).
        var structural = TryReadSerializedShaderName(raw);
        if (!string.IsNullOrWhiteSpace(structural)) return structural;
        // 2. Fallback: top-level m_Name at offset 0 if non-empty.
        int p0 = 0;
        if (TryReadAlignedAscii(raw, ref p0, 2, 160, out var topName) && !string.IsNullOrWhiteSpace(topName))
            return topName;
        // 3. Last resort: length-prefixed shader name scan.
        return TryReadLengthPrefixedShaderName(raw);
    }

    private static string ExtractShaderNameFromObject(Asset obj, SerializedFile sf)
    {
        if (obj is Shader sh)
        {
            if (!string.IsNullOrWhiteSpace(sh.m_ParsedForm?.m_Name)) return sh.m_ParsedForm.m_Name;
            if (!string.IsNullOrWhiteSpace(sh.m_Name)) return sh.m_Name;
        }
        if (obj != null && obj.byteSize > 8)
        {
            var r = obj.reader;
            long sv = r.Position;
            try
            {
                r.Reset();
                var raw = r.ReadBytes((int)obj.byteSize);
                var name = ExtractShaderNameFromRawBytes(raw);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            catch { }
            finally { r.Position = sv; }
        }
        if (sf != null && obj != null)
            return ExtractShaderNameFromAssetBundle(sf, obj.m_PathID);
        return null;
    }

    private static string ExtractShaderNameFromAssetBundle(SerializedFile sf, long pathId)
    {
        if (sf == null) return null;
        foreach (var ab in sf.Objects.OfType<AssetBundle>())
        {
            if (ab.m_Container == null) continue;
            foreach (var kv in ab.m_Container)
            {
                if (kv.Value?.asset != null && kv.Value.asset.m_PathID == pathId && !string.IsNullOrWhiteSpace(kv.Key))
                    return kv.Key;
            }
        }
        return null;
    }

    private static string ExtractShaderNameFromSerializedFile(SerializedFile sf, long pathId)
    {
        if (sf == null) return null;
        var obj = sf.Objects.FirstOrDefault(o => o.m_PathID == pathId);
        if (obj != null)
        {
            var found = ExtractShaderNameFromObject(obj, sf);
            if (!string.IsNullOrWhiteSpace(found)) return found;
        }
        // AnimeStudio skips Shader objects whose constructor throws on GI 7.3.0 variants,
        // so read raw bytes directly via SerializedFile.m_Objects + sf.reader.
        var oi = sf.m_Objects?.FirstOrDefault(o => o.m_PathID == pathId);
        if (oi != null && oi.byteSize > 8 && sf.reader != null)
        {
            var r = sf.reader;
            long sv = r.Position;
            try
            {
                r.Position = oi.byteStart;
                var raw = r.ReadBytes((int)oi.byteSize);
                var name = ExtractShaderNameFromRawBytes(raw);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            catch { }
            finally { r.Position = sv; }
        }
        return ExtractShaderNameFromAssetBundle(sf, pathId);
    }

    private static bool TryLocateCab(string cab, out string blkPath, out long offset)
    {
        blkPath = null;
        offset = -1;
        if (string.IsNullOrWhiteSpace(cab)) return false;
        var name = Path.GetFileName(cab);
        if (BuiltinExternals.Contains(name)) return false;
        if (AssetsHelper.TryGetCABLocation(name, out blkPath, out offset) && !string.IsNullOrEmpty(blkPath) && File.Exists(blkPath))
            return true;
        if (AssetsHelper.TryGetCABLocation(name.ToLowerInvariant(), out blkPath, out offset) && !string.IsNullOrEmpty(blkPath) && File.Exists(blkPath))
            return true;
        if (name.StartsWith("cab-", StringComparison.OrdinalIgnoreCase) &&
            AssetsHelper.TryGetCABLocation("CAB-" + name[4..], out blkPath, out offset) && !string.IsNullOrEmpty(blkPath) && File.Exists(blkPath))
            return true;
        return false;
    }

    private static Dictionary<string, string> _cachedBlkLookup;
    private static string _cachedBlkLookupDir;

    private static Dictionary<string, string> GetBlkLookup(string gameDir)
    {
        if (_cachedBlkLookup != null && string.Equals(_cachedBlkLookupDir, gameDir, StringComparison.OrdinalIgnoreCase))
            return _cachedBlkLookup;
        _cachedBlkLookupDir = gameDir;
        _cachedBlkLookup = Directory.GetFiles(gameDir, "*.blk", SearchOption.AllDirectories)
            .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return _cachedBlkLookup;
    }

    private static string ResolveShaderName(Material mat, AssetsManager manager, Game game)
    {
        if (mat?.m_Shader == null || mat.m_Shader.m_PathID == 0) return null;
        string cab = ResolveCabName(mat.assetsFile, mat.m_Shader.m_FileID) ?? "";
        long pathId = mat.m_Shader.m_PathID;
        var key = (cab.ToLowerInvariant(), pathId);
        if (ShaderNameCache.TryGetValue(key, out var cached)) return cached;

        string found = null;
        if (mat.m_Shader.TryGet(out var shader) && shader != null)
            found = ExtractShaderNameFromObject(shader, shader.assetsFile);
        if (string.IsNullOrWhiteSpace(found))
        {
            SerializedFile loadedSf = mat.m_Shader.m_FileID == 0
                ? mat.assetsFile
                : manager.assetsFileList.FirstOrDefault(f =>
                    Path.GetFileName(f.fileName).Equals(cab, StringComparison.OrdinalIgnoreCase));
            if (loadedSf != null)
                found = ExtractShaderNameFromSerializedFile(loadedSf, pathId);
        }
        if (string.IsNullOrWhiteSpace(found) && TryLocateCab(cab, out var blkPath, out var offset))
        {
            var smgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
            try
            {
                LoadSingleCab(smgr, blkPath, offset);
                foreach (var sf in smgr.assetsFileList)
                {
                    found = ExtractShaderNameFromSerializedFile(sf, pathId);
                    if (!string.IsNullOrWhiteSpace(found)) break;
                }
            }
            catch { }
            finally { smgr.Clear(); }
        }
        ShaderNameCache[key] = found;
        return found;
    }

    private static MaterialHeaderMeta ReadMaterialHeader(Material mat, out string error)
    {
        error = null;
        var r = mat.reader;
        long saved = r.Position;
        try
        {
            r.Reset();
            var rawBytes = r.ReadBytes((int)mat.byteSize);
            var rawSha256 = Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant();

            r.Reset();
            long endPos = r.byteStart + r.byteSize;
            _ = r.ReadAlignedString(); // m_Name
            _ = new PPtr<Shader>(r);   // m_Shader

            // GI 7.3.0 Material header order:
            // aligned m_ShaderKeywords, uint32 lightmapFlags, uint32 instancingFlags (bools + align),
            // int32 m_CustomRenderQueue, map<string,string> stringTagMap, vector<string> disabledShaderPasses
            string rawKw = r.ReadAlignedString();
            uint lightmapFlags = r.ReadUInt32();
            uint instancingFlags = r.ReadUInt32();
            int customQueue = r.ReadInt32();

            int tagCount = r.ReadInt32();
            if (tagCount < 0 || tagCount > 256)
                throw new InvalidDataException($"stringTagMap count out of range: {tagCount} at +{r.Position - r.byteStart}");
            var tags = new Dictionary<string, string>(tagCount, StringComparer.Ordinal);
            for (int i = 0; i < tagCount; i++)
            {
                var k = r.ReadAlignedString();
                var v = r.ReadAlignedString();
                tags[k] = v;
            }

            int disabledCount = r.ReadInt32();
            if (disabledCount < 0 || disabledCount > 256)
                throw new InvalidDataException($"disabledShaderPasses count out of range: {disabledCount} at +{r.Position - r.byteStart}");
            var disabled = new string[disabledCount];
            for (int i = 0; i < disabledCount; i++)
                disabled[i] = r.ReadAlignedString();

            // Strict alignment verification + GI 7.3.0 per-slot 4-byte textureSlotTailRaw after m_Offset.
            int expectedTexCount = mat.m_SavedProperties?.m_TexEnvs?.Count ?? 0;
            if (r.Position + 4 > endPos)
                throw new InvalidDataException($"unexpected EOF before m_SavedProperties at +{r.Position - r.byteStart}/{r.byteSize}");
            int peekTexCount = r.ReadInt32();
            if (peekTexCount != expectedTexCount)
                throw new InvalidDataException($"m_TexEnvs count mismatch after header: expected {expectedTexCount}, got {peekTexCount} at +{r.Position - r.byteStart - 4}/{r.byteSize}");

            var texTails = new Dictionary<string, uint>(expectedTexCount, StringComparer.Ordinal);
            long texStartPos = r.Position;
            bool parsedWithTail = false;
            // Try GI 7.3.0 layout (with 4-byte tail after m_Offset), verified against m_Floats count & first key.
            try
            {
                for (int i = 0; i < expectedTexCount; i++)
                {
                    string slotKey = r.ReadAlignedString();
                    string expectedKey = mat.m_SavedProperties.m_TexEnvs[i].Key;
                    if (!string.Equals(slotKey, expectedKey, StringComparison.Ordinal))
                        throw new InvalidDataException($"tex slot[{i}] key mismatch: expected '{expectedKey}', got '{slotKey}'");
                    _ = r.ReadInt32(); _ = r.ReadInt64(); // PPtr<Texture>
                    _ = r.ReadSingle(); _ = r.ReadSingle(); // m_Scale
                    _ = r.ReadSingle(); _ = r.ReadSingle(); // m_Offset
                    uint tailRaw = r.ReadUInt32();
                    texTails[slotKey] = tailRaw;
                }
                int expectedFloatCount = mat.m_SavedProperties?.m_Floats?.Count ?? 0;
                int peekFloatCount = r.ReadInt32();
                if (peekFloatCount != expectedFloatCount)
                    throw new InvalidDataException($"m_Floats count mismatch after m_TexEnvs(+tail): expected {expectedFloatCount}, got {peekFloatCount}");
                if (expectedFloatCount > 0)
                {
                    string firstFloat = r.ReadAlignedString();
                    if (!string.Equals(firstFloat, mat.m_SavedProperties.m_Floats[0].Key, StringComparison.Ordinal))
                        throw new InvalidDataException($"first m_Floats key mismatch: '{firstFloat}'");
                }
                parsedWithTail = true;
            }
            catch
            {
                texTails.Clear();
                r.Position = texStartPos;
            }

            if (!parsedWithTail)
            {
                // Standard Unity 2017.4 layout without 4-byte tail
                for (int i = 0; i < expectedTexCount; i++)
                {
                    string slotKey = r.ReadAlignedString();
                    string expectedKey = mat.m_SavedProperties.m_TexEnvs[i].Key;
                    if (!string.Equals(slotKey, expectedKey, StringComparison.Ordinal))
                        throw new InvalidDataException($"tex slot[{i}] key mismatch (no-tail): expected '{expectedKey}', got '{slotKey}'");
                    _ = r.ReadInt32(); _ = r.ReadInt64();
                    _ = r.ReadSingle(); _ = r.ReadSingle();
                    _ = r.ReadSingle(); _ = r.ReadSingle();
                }
                int expectedFloatCount = mat.m_SavedProperties?.m_Floats?.Count ?? 0;
                int peekFloatCount = r.ReadInt32();
                if (peekFloatCount != expectedFloatCount)
                    throw new InvalidDataException($"m_Floats count mismatch after m_TexEnvs(no-tail): expected {expectedFloatCount}, got {peekFloatCount}");
            }

            var keywords = string.IsNullOrWhiteSpace(rawKw)
                ? Array.Empty<string>()
                : rawKw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new MaterialHeaderMeta(rawKw ?? "", keywords, lightmapFlags, instancingFlags, customQueue, disabled, tags, texTails, rawSha256);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return new MaterialHeaderMeta("", Array.Empty<string>(), 0, 0, -1, Array.Empty<string>(), new Dictionary<string, string>(), new Dictionary<string, uint>(), "");
        }
        finally { r.Position = saved; }
    }

    private sealed class LiveMaterialSnapshot
    {
        public string Name;
        public string MaterialCab;
        public long MaterialPathId;
        public int ShaderFile;
        public string ShaderCab;
        public long ShaderId;
        public string ShaderName;
        public MaterialHeaderMeta Header;
        public (string Slot, long Id, int ScaleX, int ScaleY, int OffX, int OffY)[] TexSig;
        public (string Key, int Bits)[] FloatSig;
        public (string Key, int R, int G, int B, int A)[] ColorSig;
    }

    private static bool MatchesMaterialJson(LiveMaterialSnapshot live, Newtonsoft.Json.Linq.JObject doc)
    {
        if (!string.Equals(live.Name, (string)doc["Name"], StringComparison.Ordinal)) return false;
        if (live.ShaderId != ((long?)doc["shader"]?["id"] ?? 0L)) return false;
        var docCab = (string)doc["shader"]?["cab"] ?? "";
        if (!string.Equals(live.ShaderCab, docCab, StringComparison.OrdinalIgnoreCase)) return false;

        var texArr = doc["tex"] as Newtonsoft.Json.Linq.JArray;
        if (texArr == null || texArr.Count != live.TexSig.Length) return false;
        for (int i = 0; i < live.TexSig.Length; i++)
        {
            var t = texArr[i];
            var s = live.TexSig[i];
            if (!string.Equals((string)t["slot"], s.Slot, StringComparison.Ordinal)) return false;
            if (((long?)t["ptr"]?["id"] ?? 0L) != s.Id) return false;
            if (BitConverter.SingleToInt32Bits((float)t["scale"]["X"]) != s.ScaleX ||
                BitConverter.SingleToInt32Bits((float)t["scale"]["Y"]) != s.ScaleY ||
                BitConverter.SingleToInt32Bits((float)t["offset"]["X"]) != s.OffX ||
                BitConverter.SingleToInt32Bits((float)t["offset"]["Y"]) != s.OffY)
                return false;
        }

        var flArr = doc["floats"] as Newtonsoft.Json.Linq.JArray;
        if (flArr == null || flArr.Count != live.FloatSig.Length) return false;
        for (int i = 0; i < live.FloatSig.Length; i++)
        {
            var f = flArr[i];
            if (!string.Equals((string)f["Key"], live.FloatSig[i].Key, StringComparison.Ordinal)) return false;
            if (BitConverter.SingleToInt32Bits((float)f["Value"]) != live.FloatSig[i].Bits) return false;
        }

        var colArr = doc["colors"] as Newtonsoft.Json.Linq.JArray;
        if (colArr == null || colArr.Count != live.ColorSig.Length) return false;
        for (int i = 0; i < live.ColorSig.Length; i++)
        {
            var c = colArr[i];
            var cs = live.ColorSig[i];
            if (!string.Equals((string)c["Key"], cs.Key, StringComparison.Ordinal)) return false;
            var v = c["Value"];
            if (BitConverter.SingleToInt32Bits((float)v["R"]) != cs.R ||
                BitConverter.SingleToInt32Bits((float)v["G"]) != cs.G ||
                BitConverter.SingleToInt32Bits((float)v["B"]) != cs.B ||
                BitConverter.SingleToInt32Bits((float)v["A"]) != cs.A)
                return false;
        }
        return true;
    }

    private static CharResult PatchCharacterMaterialMeta(CharSpec ch, List<MapEntry> entries, Game game, string gameDir,
        string rootOutDir, string charOut, string stageOutDir, bool dryRun,
        Dictionary<(string Cab, long PathId), MaterialHeaderAggregate> distinctHeaders)
    {
        var errors = new List<string>();
        var toonDirs = new List<string>();
        var bodyToon = Path.Combine(charOut, "ToonSource");
        if (Directory.Exists(bodyToon)) toonDirs.Add(bodyToon);
        foreach (var sub in new[] { "Props", "Effects" })
        {
            var subRoot = Path.Combine(charOut, sub);
            if (!Directory.Exists(subRoot)) continue;
            toonDirs.AddRange(Directory.GetDirectories(subRoot, "ToonSource", SearchOption.AllDirectories));
        }

        var matFiles = new List<(string FilePath, string RelPath, Newtonsoft.Json.Linq.JObject Doc, string MatName)>();
        foreach (var dir in toonDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var jf in Directory.GetFiles(dir, "*.json"))
            {
                var stem = Path.GetFileNameWithoutExtension(jf);
                if (long.TryParse(stem, out _)) continue;
                var doc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(jf));
                if (doc["shader"] == null || doc["tex"] == null) continue;
                var relPath = Path.GetRelativePath(rootOutDir, jf).Replace('\\', '/');
                matFiles.Add((jf, relPath, doc, (string)doc["Name"] ?? stem));
            }
        }

        var blkFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seedCabs = new HashSet<(string Blk, long Offset)>();
        var blkLookup = GetBlkLookup(gameDir);

        foreach (var e in entries)
        {
            if (e.Type != "GameObject") continue;
            bool matchBody = string.Equals(e.Name, ch.ModelName, StringComparison.OrdinalIgnoreCase);
            bool matchProp = Regex.IsMatch(e.Name, $@"^SkillObj_{Regex.Escape(ch.PropPrefix)}[A-Za-z0-9_]*_Model$", RegexOptions.IgnoreCase);
            bool matchEff = (e.Name.StartsWith("Eff_" + ch.ModelName + "_", StringComparison.OrdinalIgnoreCase) ||
                e.Name.StartsWith("Eff_" + ch.PropPrefix + "_", StringComparison.OrdinalIgnoreCase)) &&
                ShowEffectActionRegex.IsMatch(e.Name);
            if ((matchBody || matchProp || matchEff) && File.Exists(e.Source))
            {
                var full = Path.GetFullPath(e.Source);
                blkFiles.Add(full);
                if (e.Offset >= 0) seedCabs.Add((full, e.Offset));
            }
        }
        foreach (var metaFile in Directory.GetFiles(charOut, "*.json", SearchOption.AllDirectories))
        {
            var fn = Path.GetFileName(metaFile);
            if (fn is not ("prop.meta.json" or "effect.json")) continue;
            try
            {
                var d = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(metaFile));
                var srcBlk = (string)d["source"]?["file"];
                long srcOffset = (long?)d["source"]?["offset"] ?? -1L;
                if (!string.IsNullOrEmpty(srcBlk) && blkLookup.TryGetValue(srcBlk, out var fullBlk))
                {
                    var full = Path.GetFullPath(fullBlk);
                    blkFiles.Add(full);
                    if (srcOffset >= 0) seedCabs.Add((full, srcOffset));
                }
            }
            catch { }
        }

        var neededNames = new HashSet<string>(matFiles.Select(m => m.MatName), StringComparer.Ordinal);
        var matCatalog = new Dictionary<string, List<LiveMaterialSnapshot>>(StringComparer.Ordinal);
        var seenGlobalMat = new HashSet<(string, long)>();

        void CollectFromManager(AssetsManager mgr)
        {
            foreach (var sf in mgr.assetsFileList)
            {
                foreach (var mat in sf.Objects.OfType<Material>())
                {
                    if (!neededNames.Contains(mat.Name)) continue;
                    if (!seenGlobalMat.Add((sf.fileName.ToLowerInvariant(), mat.m_PathID))) continue;
                    var hdr = ReadMaterialHeader(mat, out var hdrErr);
                    if (hdrErr != null)
                    {
                        errors.Add($"材质 {mat.Name} ({sf.fileName}) 头部解析失败：{hdrErr}");
                        continue;
                    }
                    var sName = ResolveShaderName(mat, mgr, game);
                    var props = mat.m_SavedProperties;
                    var snap = new LiveMaterialSnapshot
                    {
                        Name = mat.Name,
                        MaterialCab = sf.fileName,
                        MaterialPathId = mat.m_PathID,
                        ShaderFile = mat.m_Shader?.m_FileID ?? 0,
                        ShaderCab = mat.m_Shader != null ? ResolveCabName(mat.assetsFile, mat.m_Shader.m_FileID) : "",
                        ShaderId = mat.m_Shader?.m_PathID ?? 0L,
                        ShaderName = sName,
                        Header = hdr,
                        TexSig = props.m_TexEnvs.Select(p => (
                            p.Key,
                            p.Value.m_Texture?.m_PathID ?? 0L,
                            BitConverter.SingleToInt32Bits(p.Value.m_Scale.X),
                            BitConverter.SingleToInt32Bits(p.Value.m_Scale.Y),
                            BitConverter.SingleToInt32Bits(p.Value.m_Offset.X),
                            BitConverter.SingleToInt32Bits(p.Value.m_Offset.Y))).ToArray(),
                        FloatSig = props.m_Floats.Select(f => (f.Key, BitConverter.SingleToInt32Bits(f.Value))).ToArray(),
                        ColorSig = props.m_Colors.Select(c => (
                            c.Key,
                            BitConverter.SingleToInt32Bits(c.Value.R),
                            BitConverter.SingleToInt32Bits(c.Value.G),
                            BitConverter.SingleToInt32Bits(c.Value.B),
                            BitConverter.SingleToInt32Bits(c.Value.A))).ToArray()
                    };
                    if (!matCatalog.TryGetValue(mat.Name, out var list))
                    {
                        list = new List<LiveMaterialSnapshot>();
                        matCatalog[mat.Name] = list;
                    }
                    list.Add(snap);
                }
            }
        }

        // Fast CAB-level BFS starting from exact prefab CAB offsets, avoiding full-.blk loads.
        var visitedCabs = new HashSet<(string Blk, long Offset)>();
        var frontier = new List<(string Blk, long Offset)>();
        foreach (var s in seedCabs)
            if (visitedCabs.Add(s)) frontier.Add(s);

        int wave = 0;
        while (frontier.Count > 0 && wave < 6)
        {
            wave++;
            var nextFrontier = new List<(string Blk, long Offset)>();
            foreach (var grp in frontier.GroupBy(x => x.Blk, StringComparer.OrdinalIgnoreCase))
            {
                var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
                try
                {
                    LoadCabsFromBlk(mgr, grp.Key, grp.Select(x => x.Offset).ToList());
                    CollectFromManager(mgr);
                    foreach (var sf in mgr.assetsFileList)
                    {
                        bool followExternals = sf.Objects.Any(o =>
                            o.type == ClassIDType.GameObject ||
                            o.type == ClassIDType.SkinnedMeshRenderer ||
                            o.type == ClassIDType.MeshRenderer ||
                            o.type == ClassIDType.ParticleSystemRenderer ||
                            o.type == ClassIDType.TrailRenderer ||
                            o.type == ClassIDType.LineRenderer);
                        if (!followExternals) continue;
                        foreach (var ext in sf.m_Externals)
                        {
                            if (TryLocateCab(ext.fileName, out var eBlk, out var eOff) && eOff >= 0)
                            {
                                var loc = (Path.GetFullPath(eBlk), eOff);
                                if (visitedCabs.Add(loc)) nextFrontier.Add(loc);
                            }
                        }
                    }
                }
                finally
                {
                    mgr.Clear();
                }
            }
            frontier = nextFrontier;
        }

        // Fallback: if any material JSON still lacks an exact bit-level match, scan full .blk dependencies.
        bool anyMissing = matFiles.Any(item =>
            !matCatalog.TryGetValue(item.MatName, out var cands) || !cands.Any(c => MatchesMaterialJson(c, item.Doc)));
        if (anyMissing)
        {
            foreach (var blk in blkFiles.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var mgr = new AssetsManager { Game = game, Silent = true };
                try
                {
                    LoadWithDependencies(mgr, blk);
                    CollectFromManager(mgr);
                }
                finally
                {
                    mgr.Clear();
                    GC.Collect();
                }
            }
        }

        int patched = 0, withKeywords = 0, withCustomQueue = 0, withDisabled = 0, withShaderName = 0, nonZeroTailSlots = 0;
        foreach (var item in matFiles)
        {
            if (!matCatalog.TryGetValue(item.MatName, out var cands) || cands.Count == 0)
            {
                errors.Add($"未在游戏资源中找到材质：{item.RelPath}");
                continue;
            }
            var exactMatches = cands.Where(c => MatchesMaterialJson(c, item.Doc)).ToList();
            if (exactMatches.Count == 0)
            {
                errors.Add($"材质属性位模式未精确匹配：{item.RelPath} (候选数={cands.Count})");
                continue;
            }
            // Prefer exact match with resolved shaderName if duplicates exist across CABs
            var match = exactMatches.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m.ShaderName)) ?? exactMatches[0];
            if (string.IsNullOrWhiteSpace(match.ShaderName))
                errors.Add($"材质缺失原始 Shader 名称：{item.RelPath} ({match.ShaderCab}|{match.ShaderId})");

            var hdr = match.Header;
            if (hdr.Keywords.Length > 0) withKeywords++;
            if (hdr.CustomRenderQueue >= 0) withCustomQueue++;
            if (hdr.DisabledShaderPasses.Length > 0) withDisabled++;
            if (!string.IsNullOrWhiteSpace(match.ShaderName)) withShaderName++;
            nonZeroTailSlots += hdr.TextureSlotTailRaw.Values.Count(v => v != 0);

            var aggKey = (match.MaterialCab.ToLowerInvariant(), match.MaterialPathId);
            if (!distinctHeaders.TryGetValue(aggKey, out var agg))
            {
                agg = new MaterialHeaderAggregate
                {
                    Name = match.Name,
                    MaterialCab = match.MaterialCab,
                    MaterialPathId = match.MaterialPathId,
                    ShaderFile = match.ShaderFile,
                    ShaderCab = match.ShaderCab,
                    ShaderId = match.ShaderId,
                    ShaderName = match.ShaderName,
                    Header = hdr
                };
                distinctHeaders[aggKey] = agg;
            }
            agg.RelativePaths.Add(item.RelPath);

            if (!dryRun)
            {
                if (item.Doc["shader"] is Newtonsoft.Json.Linq.JObject sObj)
                    sObj["name"] = match.ShaderName;
                item.Doc["keywords"] = new Newtonsoft.Json.Linq.JArray(hdr.Keywords);
                item.Doc["m_ShaderKeywords"] = hdr.RawKeywords;
                item.Doc["queue"] = hdr.CustomRenderQueue;
                item.Doc["m_CustomRenderQueue"] = hdr.CustomRenderQueue;
                item.Doc["disabled"] = new Newtonsoft.Json.Linq.JArray(hdr.DisabledShaderPasses);
                item.Doc["disabledShaderPasses"] = new Newtonsoft.Json.Linq.JArray(hdr.DisabledShaderPasses);
                item.Doc["stringTagMap"] = Newtonsoft.Json.Linq.JObject.FromObject(hdr.StringTagMap);
                item.Doc["lightmapFlags"] = hdr.LightmapFlags;
                item.Doc["instancingFlags"] = hdr.InstancingFlags;
                item.Doc["textureSlotTailRaw"] = Newtonsoft.Json.Linq.JObject.FromObject(hdr.TextureSlotTailRaw);

                var destFile = !string.IsNullOrEmpty(stageOutDir)
                    ? Path.Combine(stageOutDir, item.RelPath.Replace('/', Path.DirectorySeparatorChar))
                    : item.FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
                var tmp = destFile + ".tmp";
                File.WriteAllText(tmp, item.Doc.ToString(Formatting.Indented));
                File.Move(tmp, destFile, overwrite: true);
            }
            patched++;
        }

        Console.WriteLine($"  材质补齐{(dryRun ? "(DRY-RUN)" : "")}：{patched}/{matFiles.Count}（keywords={withKeywords}, queue>=0={withCustomQueue}, disabled={withDisabled}, shaderName={withShaderName}, nonZeroTail={nonZeroTailSlots}），错误 {errors.Count}，结果：{(errors.Count == 0 ? "PASS" : "FAIL")}");
        foreach (var e in errors.Take(10)) Console.WriteLine("    [ERROR] " + e);
        Console.Out.Flush();
        return new CharResult(new
        {
            character = ch.Id,
            model = ch.ModelName,
            totalMaterials = matFiles.Count,
            patched,
            withKeywords,
            withCustomQueue,
            withDisabled,
            withShaderName,
            nonZeroTailSlots,
            errors = errors.Count,
            ok = errors.Count == 0
        }, errors.Count);
    }

    private static void WriteUvMap(string toonDir, string rendererName, Mesh mesh)
    {
        int count = mesh.m_VertexCount;
        int s0 = mesh.m_UV0 != null && mesh.m_UV0.Length >= count * 2 ? mesh.m_UV0.Length / count : 0;
        int s1 = mesh.m_UV1 != null && mesh.m_UV1.Length >= count * 2 ? mesh.m_UV1.Length / count : 0;
        int s2 = mesh.m_UV2 != null && mesh.m_UV2.Length >= count * 2 ? mesh.m_UV2.Length / count : 0;
        int s3 = mesh.m_UV3 != null && mesh.m_UV3.Length >= count * 2 ? mesh.m_UV3.Length / count : 0;
        bool hasUv1 = s1 >= 2;
        bool hasColor = mesh.m_Colors != null && mesh.m_Colors.Length >= count * 4;

        using (var bw = new BinaryWriter(File.Create(Path.Combine(toonDir, rendererName + ".uvmap.bin"))))
        {
            bw.Write(0x5556334D);
            bw.Write(1);
            bw.Write(count);
            bw.Write(hasUv1 ? 1 : 0);
            bw.Write(hasColor ? 1 : 0);
            for (int i = 0; i < count; i++)
            {
                bw.Write(mesh.m_Vertices[i * 3]);
                bw.Write(mesh.m_Vertices[i * 3 + 1]);
                bw.Write(mesh.m_Vertices[i * 3 + 2]);
                bw.Write(s0 >= 2 ? mesh.m_UV0[i * s0] : 0f);
                bw.Write(s0 >= 2 ? mesh.m_UV0[i * s0 + 1] : 0f);
                bw.Write(hasUv1 ? mesh.m_UV1[i * s1] : 0f);
                bw.Write(hasUv1 ? mesh.m_UV1[i * s1 + 1] : 0f);
                bw.Write(s2 >= 2 ? mesh.m_UV2[i * s2] : 0f);
                bw.Write(s2 >= 2 ? mesh.m_UV2[i * s2 + 1] : 0f);
                bw.Write(hasColor ? mesh.m_Colors[i * 4] : 1f);
                bw.Write(hasColor ? mesh.m_Colors[i * 4 + 1] : 1f);
                bw.Write(hasColor ? mesh.m_Colors[i * 4 + 2] : 1f);
                bw.Write(hasColor ? mesh.m_Colors[i * 4 + 3] : 1f);
            }
            bw.Write(mesh.m_SubMeshes.Count);
            int offset = 0;
            foreach (var sub in mesh.m_SubMeshes)
            {
                int cnt = (int)sub.indexCount;
                bw.Write(cnt);
                for (int k = 0; k < cnt; k++)
                    bw.Write((int)mesh.m_Indices[offset + k]);
                offset += cnt;
            }
        }

        if (s0 >= 2 && s2 >= 2)
        {
            using var bw1 = new BinaryWriter(File.Create(Path.Combine(toonDir, rendererName + ".uv1")));
            using var bw3 = new BinaryWriter(File.Create(Path.Combine(toonDir, rendererName + ".uv3")));
            using var bw4 = s3 >= 2 ? new BinaryWriter(File.Create(Path.Combine(toonDir, rendererName + ".uv4"))) : null;
            for (int i = 0; i < count; i++)
            {
                bw1.Write(mesh.m_UV0[i * s0]); bw1.Write(mesh.m_UV0[i * s0 + 1]);
                bw3.Write(mesh.m_UV2[i * s2]); bw3.Write(mesh.m_UV2[i * s2 + 1]);
                if (bw4 != null)
                {
                    bw4.Write(mesh.m_UV3[i * s3]); bw4.Write(mesh.m_UV3[i * s3 + 1]);
                }
            }
        }
    }

    private static (int ColorSpace, int ImageCount) ReadTextureMeta(Texture2D tex)
    {
        var info = tex.ToType();
        if (info != null && info["m_ColorSpace"] != null)
        {
            int cs = Convert.ToInt32(info["m_ColorSpace"]);
            int ic = info["m_ImageCount"] != null ? Convert.ToInt32(info["m_ImageCount"]) : (tex.type == ClassIDType.Cubemap ? 6 : 1);
            return (cs, ic);
        }
        // Parse directly from the Unity Texture2D binary layout when TypeTrees are stripped (Unity 2017.4+).
        try
        {
            var r = tex.reader;
            long saved = r.Position;
            r.Reset();
            r.ReadAlignedString(); // m_Name
            var v = tex.version;
            if ((v[0] == 2017 && v[1] >= 3) || v[0] > 2017)
            {
                r.ReadInt32(); // m_ForcedFallbackFormat
                r.ReadBoolean(); // m_DownscaleFallback
                if (v[0] > 2020 || (v[0] == 2020 && v[1] >= 2)) r.ReadBoolean(); // m_IsAlphaChannelOptional
                r.AlignStream();
            }
            r.ReadInt32(); // m_Width
            r.ReadInt32(); // m_Height
            r.ReadInt32(); // m_CompleteImageSize
            if (v[0] >= 2020) r.ReadInt32(); // m_MipsStripped
            r.ReadInt32(); // m_TextureFormat
            r.ReadInt32(); // m_MipCount
            r.ReadInt32(); // m_IsReadable + flags (4 bytes aligned)
            r.ReadInt32(); // m_StreamingMipmapsPriority (GI 2017.4 backport)
            int imageCount = r.ReadInt32(); // m_ImageCount
            r.ReadInt32(); // m_TextureDimension
            // GLTextureSettings (2017+: filterMode, aniso, mipBias, wrapU, wrapV, wrapW)
            r.ReadInt32(); r.ReadInt32(); r.ReadSingle();
            r.ReadInt32();
            if (v[0] >= 2017) { r.ReadInt32(); r.ReadInt32(); }
            r.ReadInt32(); // m_LightmapFormat
            int colorSpace = r.ReadInt32(); // m_ColorSpace
            r.Position = saved;
            if (colorSpace is 0 or 1 && imageCount is >= 1 and <= 6)
                return (colorSpace, imageCount);
        }
        catch { }
        return (0, tex.type == ClassIDType.Cubemap ? 6 : 1);
    }

    private static void ExportAvatar(Avatar avatar, string outPath, List<string> errors)
    {
        if (avatar.m_Avatar == null || avatar.m_TOS == null || avatar.m_TOS.Count == 0)
        {
            errors.Add($"Avatar {avatar.Name} 数据不完整");
            return;
        }
        var tos = new Dictionary<string, string>();
        foreach (var kv in avatar.m_TOS)
            tos[kv.Key.ToString()] = kv.Value;
        var payload = new
        {
            avatar.Name,
            PathID = avatar.m_PathID,
            avatar.m_AvatarSize,
            avatar.m_Avatar,
            m_TOS = tos
        };
        File.WriteAllText(outPath, JsonConvert.SerializeObject(payload, PrettyJson));
    }

    private static int ExportController(AnimatorController ctrl, string outPath)
    {
        int states = ctrl.m_AnimationClips?.Count ?? 0;
        var clips = ctrl.m_AnimationClips?.Select(p =>
        {
            AnimationClip clip = null;
            bool ok = p != null && p.TryGet(out clip);
            return new { name = ok ? clip?.Name : null, fileID = p?.m_FileID ?? 0, pathID = p?.m_PathID ?? 0 };
        }).ToArray() ?? [];
        var payload = new
        {
            ControllerName = ctrl.Name,
            PathID = ctrl.m_PathID,
            AnimationClips = clips,
            Controller = ctrl.m_Controller,
            TOS = ctrl.m_TOS?.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value)
        };
        File.WriteAllText(outPath, JsonConvert.SerializeObject(payload, PrettyJson));
        return states;
    }

    // The game's ver=8 scalar metadata uses rate indices (1 => 3 bits). DBACL expects
    // bit widths for these tracks. Translate only the indices on a private input copy:
    // the Transform block, constants, ranges and packed samples remain byte-identical.
    private static byte[] PrepareDbAclScalars(byte[] data, string name)
    {
        const uint tag = 0xAC11AC11;
        if (data.Length < 52 || BitConverter.ToUInt32(data, 8) != tag) return data;
        int offset = 0;
        if (data[15] == 12)
        {
            uint size = BitConverter.ToUInt32(data, 0);
            if (size < 32 || size > data.Length) throw new InvalidDataException($"ACL Transform 长度无效：{name}");
            offset = checked((int)((size + 15u) & ~15u));
        }
        if (offset > data.Length - 52 || BitConverter.ToUInt32(data, offset + 8) != tag ||
            BitConverter.ToUInt16(data, offset + 12) != 8 || data[offset + 14] != 0 ||
            data[offset + 15] != 0 || BitConverter.ToUInt32(data, offset + 28) != 0)
            return data;

        var scalar = data.AsSpan(offset);
        int length = BitConverter.ToInt32(scalar);
        int count = BitConverter.ToInt32(scalar[16..]);
        int samples = BitConverter.ToInt32(scalar[20..]);
        int bitsPerFrame = BitConverter.ToInt32(scalar[32..]);
        int metadata = BitConverter.ToInt32(scalar[36..]);
        int values = BitConverter.ToInt32(scalar[48..]);
        if (length < 52 || length > scalar.Length || count is <= 0 or > 4096 || samples is <= 0 or > 100000 ||
            metadata < 20 || metadata > length - 32 - count || values < metadata + count ||
            bitsPerFrame < 0 || values + ((long)bitsPerFrame * samples + 7) / 8 > length - 32)
            throw new InvalidDataException($"ACL 标量轨布局无效：{name}");

        var copy = (byte[])data.Clone();
        var rates = copy.AsSpan(offset + 32 + metadata, count);
        int total = 0;
        for (int i = 0; i < rates.Length; i++)
        {
            if (rates[i] == 0) continue;
            if (rates[i] > 18) throw new InvalidDataException($"未支持的 ACL 标量位率 {rates[i]}：{name}");
            rates[i] += 2;
            total += rates[i];
        }
        if (total != bitsPerFrame)
            throw new InvalidDataException($"ACL 标量轨每帧位数不符：{name} ({total}/{bitsPerFrame})");
        return copy;
    }

    private static void NormalizeSelfContainedAclClip(AnimationClip clip, List<string> notes)
    {
        var mc = clip.m_MuscleClip?.m_Clip;
        if (mc?.m_ACLClip is not GIACLClip acl || acl.IsSet || acl.m_CurveCount == 0 || acl.m_ClipData is not { Length: > 0 })
            return;
        // Earlier ACL compressed_clip payloads hold transform tracks, not a
        // compressed_tracks stream. DBACL cannot decode this format.
        var bytes = acl.m_ClipData;
        if (bytes.Length >= 36 && BitConverter.ToUInt32(bytes, 8) == 0xac10ac10)
        {
            uint length = BitConverter.ToUInt32(bytes, 0);
            if (length < 36 || length > bytes.Length || bytes.Length - length > 3 ||
                BitConverter.ToUInt16(bytes, 16) * 10 != acl.m_CurveCount)
                throw new InvalidDataException($"旧版 ACL 头部与曲线数不一致：{clip.m_Name}");
            mc.m_ACLClip = new MHYACLClip
            {
                m_CurveCount = acl.m_CurveCount, m_ConstCurveCount = acl.m_ConstCurveCount,
                m_ClipData = AlignedAclClip(bytes), m_databaseData = acl.m_DatabaseData
            };
            notes.Add($"已启用旧版 ACL 解析：{clip.m_Name} ({acl.m_CurveCount} 条曲线)");
            return;
        }
        // Self-contained GI ACL clips (e.g. *_Adjust) have m_DatabaseData.Length == 0, which causes
        // AnimeStudio's GIACLClip.IsSet to return false and skip ProcessACLClip. Providing a non-empty
        // placeholder enables ProcessACLClip while DBACL reads all tracks directly from m_ClipData.
        acl.m_ClipData = PrepareDbAclScalars(bytes, clip.m_Name);
        acl.m_DatabaseData = [0];
        notes.Add($"已启用自包含 ACL 解析：{clip.m_Name} ({acl.m_CurveCount} 条曲线)");
    }

    // The MHY decoder requires a 16-byte aligned input. A byte array is only
    // guaranteed pointer alignment. Pin before checking so the GC cannot move it.
    private static byte[] AlignedAclClip(byte[] input)
    {
        for (int i = 0; i < 8; i++)
        {
            var copy = GC.AllocateArray<byte>((input.Length + 15) & ~15, pinned: true);
            if ((System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(copy, 0).ToInt64() & 15) != 0)
                continue;
            input.CopyTo(copy, 0);
            return copy;
        }
        throw new InvalidOperationException("无法分配对齐的 ACL 解压缓冲区。");
    }

    private static bool HasExportedCurves(string yaml) =>
        yaml.Contains("m_RotationCurves:\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_RotationCurves:\r\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_PositionCurves:\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_PositionCurves:\r\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_ScaleCurves:\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_ScaleCurves:\r\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_EulerCurves:\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_EulerCurves:\r\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_FloatCurves:\n  -", StringComparison.Ordinal) ||
        yaml.Contains("m_FloatCurves:\r\n  -", StringComparison.Ordinal);

    private static uint Crc32(string text)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    private static void CollectTransformTos(GameObject root, Dictionary<uint, string> tos)
    {
        void Walk(GameObject go, string prefix)
        {
            if (go?.m_Transform?.m_Children == null) return;
            foreach (var chp in go.m_Transform.m_Children)
            {
                if (chp == null || !chp.TryGet(out var ct) || !ct.m_GameObject.TryGet(out var cgo)) continue;
                var path = string.IsNullOrEmpty(prefix) ? cgo.m_Name : prefix + "/" + cgo.m_Name;
                tos.TryAdd(Crc32(path), path);
                Walk(cgo, path);
            }
        }
        Walk(root, "");
    }

    private static void LoadTosFromFile(string jsonPath, Dictionary<uint, string> tos)
    {
        if (!File.Exists(jsonPath)) return;
        try
        {
            var doc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(jsonPath));
            var obj = (doc["m_TOS"] ?? doc["TOS"]) as Newtonsoft.Json.Linq.JObject;
            if (obj == null) return;
            foreach (var prop in obj.Properties())
                if (uint.TryParse(prop.Name, out var hash) && prop.Value.Type == Newtonsoft.Json.Linq.JTokenType.String)
                    tos.TryAdd(hash, (string)prop.Value!);
        }
        catch { }
    }

    private static readonly Regex UnresolvedPathRegex = new(@"\bpath_(\d+)\b", RegexOptions.Compiled);

    private static readonly Dictionary<uint, string> KnownAvatarAnchors = new()
    {
        [Crc32("Root/CatalystL")] = "Root/CatalystL", // 2627491571
        [Crc32("Root/CatalystR")] = "Root/CatalystR", // 1720937360
        [Crc32("Root/CameraLook")] = "Root/CameraLook", // 3559852561
    };

    private static string ResolveAnimPaths(string yaml, Dictionary<uint, string> tos)
    {
        if (!yaml.Contains("path_", StringComparison.Ordinal)) return yaml;
        return UnresolvedPathRegex.Replace(yaml, m =>
        {
            if (!uint.TryParse(m.Groups[1].Value, out var hash)) return m.Value;
            if (tos != null && tos.TryGetValue(hash, out var resolved)) return resolved;
            if (KnownAvatarAnchors.TryGetValue(hash, out var anchor)) return anchor;
            return m.Value;
        });
    }

    private static int ResolveExistingAnimAnchors(string charOut)
    {
        var animDir = Path.Combine(charOut, "Animations");
        if (!Directory.Exists(animDir)) return 0;
        int updated = 0;
        foreach (var file in Directory.GetFiles(animDir, "*.anim"))
        {
            var text = File.ReadAllText(file);
            var replaced = ResolveAnimPaths(text, null);
            if (!string.Equals(replaced, text, StringComparison.Ordinal))
            {
                File.WriteAllText(file, replaced);
                updated++;
            }
        }
        return updated;
    }

    private static int ExportAnimations(List<MapEntry> animEntries, Game game, string animDir, Dictionary<uint, string> tos, List<string> errors, List<string> notes)
    {
        int exported = 0;
        foreach (var group in animEntries.GroupBy(e => (e.Source, e.Offset)))
        {
            var mgr = new AssetsManager { Game = game, Silent = true, ResolveDependencies = false };
            try
            {
                LoadSingleCab(mgr, group.Key.Source, group.Key.Offset);
                var byId = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<AnimationClip>()
                    .GroupBy(c => c.m_PathID).ToDictionary(g => g.Key, g => g.First());
                foreach (var entry in group)
                {
                    if (!byId.TryGetValue(entry.PathID, out var clip))
                    {
                        errors.Add($"无法加载动画片段：{entry.Name} ({entry.PathID})");
                        continue;
                    }
                    try
                    {
                        NormalizeSelfContainedAclClip(clip, notes);
                        var yaml = ResolveAnimPaths(clip.Convert(), tos);
                        if (string.IsNullOrWhiteSpace(yaml) || !yaml.Contains("AnimationClip:"))
                        {
                            errors.Add($"动画导出内容无效：{clip.Name}");
                            continue;
                        }
                        var mc = clip.m_MuscleClip?.m_Clip;
                        bool expectsCurves = (clip.m_ClipBindingConstant?.genericBindings?.Count ?? 0) > 0 &&
                            ((mc?.m_StreamedClip?.curveCount ?? 0) > 0 || (mc?.m_DenseClip?.m_CurveCount ?? 0) > 0 ||
                             (mc?.m_ConstantClip?.data?.Length ?? 0) > 0 || (mc?.m_ACLClip?.CurveCount ?? 0) > 0);
                        if (expectsCurves && !HasExportedCurves(yaml))
                        {
                            errors.Add($"动画曲线导出为空：{clip.Name} (bindings={clip.m_ClipBindingConstant?.genericBindings?.Count ?? 0})");
                            continue;
                        }
                        File.WriteAllText(Path.Combine(animDir, SanitizeFileName(clip.Name) + ".anim"), yaml);
                        exported++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"动画转换失败 {clip.Name} ({ex.GetType().Name}: {ex.Message})");
                    }
                }
            }
            finally { mgr.Clear(); }
        }
        return exported;
    }

    private static (int MeshRenderers, int UnresolvedChildren, int UnresolvedExternalComps, Dictionary<string, int> Components) InspectSubtreeComponents(GameObject root)
    {
        int meshRenderers = 0, unresolvedChildren = 0, unresolvedExtComps = 0;
        var comps = new Dictionary<string, int>(StringComparer.Ordinal);
        var visited = new HashSet<long>();
        void Visit(GameObject go)
        {
            if (go == null || !visited.Add(go.m_PathID)) return;
            if (go.m_Components != null)
            {
                foreach (var cp in go.m_Components)
                {
                    if (cp == null || cp.m_PathID == 0) continue;
                    if (cp.TryGet(out var comp))
                    {
                        var tn = comp.type.ToString();
                        comps[tn] = comps.GetValueOrDefault(tn) + 1;
                        if (comp is SkinnedMeshRenderer or MeshRenderer) meshRenderers++;
                    }
                    else if (cp.m_FileID == 0)
                    {
                        var raw = go.assetsFile.Objects.FirstOrDefault(o => o.m_PathID == cp.m_PathID);
                        var tn = raw != null ? raw.type.ToString() : "UnresolvedLocal";
                        comps[tn] = comps.GetValueOrDefault(tn) + 1;
                    }
                    else
                    {
                        unresolvedExtComps++;
                    }
                }
            }
            if (go.m_Transform?.m_Children == null) return;
            foreach (var chp in go.m_Transform.m_Children)
            {
                if (chp == null || chp.m_PathID == 0) continue;
                if (chp.TryGet(out var ctr) && ctr.m_GameObject.TryGet(out var cgo)) Visit(cgo);
                else unresolvedChildren++;
            }
        }
        Visit(root);
        return (meshRenderers, unresolvedChildren, unresolvedExtComps, comps);
    }

    private static string GetPrefabRootName(GameObject go)
    {
        var cur = go;
        var visited = new HashSet<long>();
        while (cur?.m_Transform?.m_Father != null && cur.m_Transform.m_Father.m_PathID != 0 && visited.Add(cur.m_PathID))
        {
            if (cur.m_Transform.m_Father.TryGet(out var fatherTr) && fatherTr.m_GameObject.TryGet(out var fatherGo))
                cur = fatherGo;
            else
                break;
        }
        return cur?.m_Name ?? go?.m_Name ?? "";
    }

    private static int ScorePropRootPriority(string propName, string rootName)
    {
        bool isQuest = rootName.Contains("Quest", StringComparison.OrdinalIgnoreCase);
        bool isThirdParty = rootName.Contains("ThirdParty", StringComparison.OrdinalIgnoreCase);
        bool isShowOrIdle = Regex.IsMatch(rootName, @"_(Show|TeamConfig|Standby|Idle)(_|$|\d)", RegexOptions.IgnoreCase);
        bool isCombatBurst = Regex.IsMatch(rootName, @"_(ElementalBurst|ElementalArt|Attack|Normal|Charge|Plunge|SkillObj)(_|$)", RegexOptions.IgnoreCase);
        if (isShowOrIdle && !isQuest && !isThirdParty) return 3;
        if (string.Equals(rootName, propName, StringComparison.OrdinalIgnoreCase)) return 2;
        if (!isCombatBurst && !isQuest && !isThirdParty) return 1;
        return 0;
    }

    private static List<string> ExportProps(List<IGrouping<string, MapEntry>> propGroups, List<MapEntry> allEntries, Game game, string propsDir,
        List<string> errors, List<string> notes)
    {
        var chosen = new List<(string PropName, MapEntry Entry, string ParentRoot, int Tier, List<object> Candidates)>();
        foreach (var group in propGroups)
        {
            MapEntry bestEntry = null;
            string bestRootName = null;
            int bestTier = -1;
            int bestSubScore = -1;
            string skipSummary = null;
            var candSummary = new List<object>();

            foreach (var cand in group)
            {
                var mgr = new AssetsManager { Game = game, Silent = true };
                try
                {
                    LoadSingleCab(mgr, cand.Source, cand.Offset);
                    var go = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                        .FirstOrDefault(g => g.m_PathID == cand.PathID);
                    if (go == null) continue;
                    var parentRoot = GetPrefabRootName(go);
                    var info = InspectSubtreeComponents(go);
                    // Never skip a candidate if unresolved children or external components exist; reload with full dependencies first.
                    if (info.MeshRenderers == 0 && (info.UnresolvedChildren > 0 || info.UnresolvedExternalComps > 0))
                    {
                        mgr.Clear();
                        LoadWithDependencies(mgr, cand.Source);
                        go = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                            .FirstOrDefault(g => g.m_PathID == cand.PathID);
                        if (go != null)
                        {
                            parentRoot = GetPrefabRootName(go);
                            info = InspectSubtreeComponents(go);
                        }
                    }
                    int subScore = info.MeshRenderers > 0 ? info.MeshRenderers * 100 + CollectSubtree(go).Count : (EffectExtractor.HasEffectComponents(info.Components) ? 1 : 0);
                    int tier = ScorePropRootPriority(group.Key, parentRoot);
                    candSummary.Add(new
                    {
                        file = Path.GetFileName(cand.Source),
                        offset = cand.Offset,
                        pathID = cand.PathID.ToString(),
                        parentRoot,
                        tier,
                        meshRenderers = info.MeshRenderers,
                        hasEffects = EffectExtractor.HasEffectComponents(info.Components)
                    });
                    if (subScore > 0 && (tier > bestTier || (tier == bestTier && subScore > bestSubScore)))
                    {
                        bestTier = tier;
                        bestSubScore = subScore;
                        bestEntry = cand;
                        bestRootName = parentRoot;
                    }
                    else if (bestEntry == null)
                    {
                        var compDesc = string.Join(", ", info.Components.OrderByDescending(k => k.Value).Select(k => $"{k.Key}×{k.Value}"));
                        skipSummary = $"仅含组件 [{compDesc}]，无网格或粒子组件（未解析子节点={info.UnresolvedChildren}，未解析外部组件={info.UnresolvedExternalComps}）";
                    }
                }
                finally { mgr.Clear(); }
            }
            if (bestEntry == null) notes.Add($"附属模型 {group.Key} 非网格/特效对象，已跳过：{skipSummary ?? "对象未找到"}");
            else chosen.Add((group.Key, bestEntry, bestRootName, bestTier, candSummary));
        }

        var exported = new List<string>();
        foreach (var blkGroup in chosen.GroupBy(x => Path.GetFullPath(x.Entry.Source), StringComparer.OrdinalIgnoreCase))
        {
            var mgr = new AssetsManager { Game = game, Silent = true };
            try
            {
                LoadWithDependencies(mgr, blkGroup.Key);
                foreach (var (propName, entry, parentRoot, tier, candSummary) in blkGroup)
                {
                    var root = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                        .FirstOrDefault(g => g.m_PathID == entry.PathID);
                    if (root == null) { errors.Add($"附属模型 {propName} 加载失败"); continue; }
                    var sourceMeta = new
                    {
                        file = Path.GetFileName(entry.Source),
                        offset = entry.Offset,
                        cab = root.assetsFile?.fileName,
                        pathID = entry.PathID.ToString(),
                        parentRoot,
                        priorityTier = tier,
                        candidates = candSummary
                    };
                    var renderers = CollectSubtree(root).SelectMany(GetComponents<Renderer>)
                        .Where(r => r is SkinnedMeshRenderer or MeshRenderer).ToArray();
                    if (renderers.Length > 0)
                    {
                        if (ExportSingleProp(propName, root, renderers, mgr, allEntries, game, propsDir, errors, notes, sourceMeta))
                            exported.Add(propName);
                    }
                    else
                    {
                        var effDir = Path.Combine(propsDir, SanitizeFileName(propName));
                        var toonDir = Path.Combine(effDir, "ToonSource");
                        var exportedMaterials = new HashSet<string>(StringComparer.Ordinal);
                        var exportedTextures = new Dictionary<long, (string Name, int Length)>();
                        var cubemapBox = new EffectExtractor.Box<int>(0);
                        if (EffectExtractor.ExportEffectPrefab(propName, root, mgr, effDir, toonDir,
                            (mat, m, td, em, et, cb, errs) => { int c = cb.Value; ExportMaterial(mat, m, td, em, et, ref c, errs); cb.Value = c; },
                            exportedMaterials, exportedTextures, cubemapBox, errors, notes, sourceMeta))
                        {
                            ExportPropAnimations(propName, root, mgr, allEntries, game, effDir, errors, notes);
                            notes.Add($"已导出纯粒子/特效附属对象：{propName} (材质={exportedMaterials.Count}, 纹理={exportedTextures.Count})");
                            exported.Add(propName);
                        }
                    }
                }
            }
            finally
            {
                mgr.Clear();
                GC.Collect();
            }
        }
        return exported;
    }

    private static readonly Regex ShowEffectActionRegex = new(
        @"_(Show|TeamConfig|Standby|Idle)(_|$|\d)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static List<string> ExportShowEffects(CharSpec ch, List<MapEntry> allEntries, Game game, string effectsDir,
        List<string> errors, List<string> notes, Pattern[] tables)
    {
        var required = NamedEffects(tables ?? []);
        var effPrefixes = new[] { "Eff_" + ch.ModelName + "_", "Eff_" + ch.PropPrefix + "_" };
        var effGroups = allEntries
            .Where(e => e.Type == "GameObject" &&
                (required.Contains(e.Name) || (effPrefixes.Any(p => e.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) &&
                ShowEffectActionRegex.IsMatch(e.Name))) &&
                !e.Name.Contains("ThirdParty", StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var chosen = new List<(string EffName, bool IsQuest, MapEntry Entry, string Cab, int NodeCount, List<object> Candidates)>();
        foreach (var group in effGroups)
        {
            MapEntry bestEntry = null;
            string bestCab = null;
            int bestNodes = -1;
            var preferred = ch.EffectSources?.GetValueOrDefault(group.Key);
            var candSummary = new List<object>();
            foreach (var cand in group.OrderBy(e => Path.GetFileName(e.Source), StringComparer.Ordinal)
                .ThenBy(e => e.Offset).ThenBy(e => e.PathID))
            {
                var mgr = new AssetsManager { Game = game, Silent = true };
                try
                {
                    LoadSingleCab(mgr, cand.Source, cand.Offset);
                    var go = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                        .FirstOrDefault(g => g.m_PathID == cand.PathID);
                    if (go == null) continue;
                    // Only accept genuine prefab roots (never nested child nodes).
                    if (go.m_Transform?.m_Father != null && go.m_Transform.m_Father.m_PathID != 0) continue;
                    var info = InspectSubtreeComponents(go);
                    int nodeCount = CollectSubtree(go).Count;
                    candSummary.Add(new
                    {
                        file = Path.GetFileName(cand.Source),
                        offset = cand.Offset,
                        cab = go.assetsFile?.fileName,
                        pathID = cand.PathID.ToString(),
                        nodeCount,
                        meshRenderers = info.MeshRenderers,
                        particleSystems = info.Components.GetValueOrDefault("ParticleSystem")
                    });
                    if (preferred != null && (!string.Equals(preferred.Cab, go.assetsFile.fileName, StringComparison.OrdinalIgnoreCase)
                        || preferred.PathID != cand.PathID.ToString())) continue;
                    if (nodeCount > bestNodes)
                    {
                        bestCab = go.assetsFile.fileName;
                        bestNodes = nodeCount;
                        bestEntry = cand;
                    }
                }
                finally { mgr.Clear(); }
            }
            if (bestEntry != null)
            {
                bool isQuest = group.Key.Contains("Quest", StringComparison.OrdinalIgnoreCase);
                chosen.Add((group.Key, isQuest, bestEntry, bestCab, bestNodes, candSummary));
            }
        }

        Directory.CreateDirectory(effectsDir);
        var exported = new List<string>();

        foreach (var blkGroup in chosen.GroupBy(x => Path.GetFullPath(x.Entry.Source), StringComparer.OrdinalIgnoreCase))
        {
            var mgr = new AssetsManager { Game = game, Silent = true };
            try
            {
                LoadWithDependencies(mgr, blkGroup.Key);
                foreach (var (effName, isQuest, entry, selectedCab, nodeCount, candSummary) in blkGroup)
                {
                    var root = mgr.assetsFileList.SelectMany(f => f.Objects).OfType<GameObject>()
                        .SingleOrDefault(g => g.m_PathID == entry.PathID && g.Name == effName &&
                            g.assetsFile.fileName.Equals(selectedCab, StringComparison.OrdinalIgnoreCase));
                    if (root == null) { errors.Add($"待机特效 {effName} 加载失败"); continue; }
                    var targetParent = isQuest ? Path.Combine(effectsDir, "Quest") : effectsDir;
                    var sourceMeta = new
                    {
                        file = Path.GetFileName(entry.Source),
                        offset = entry.Offset,
                        cab = root.assetsFile?.fileName,
                        pathID = entry.PathID.ToString(),
                        nodeCount,
                        isQuest,
                        candidates = candSummary
                    };
                    var renderers = CollectSubtree(root).SelectMany(GetComponents<Renderer>)
                        .Where(r => r is SkinnedMeshRenderer or MeshRenderer).ToArray();
                    if (renderers.Length > 0)
                    {
                        if (ExportSingleProp(effName, root, renderers, mgr, allEntries, game, targetParent, errors, notes, sourceMeta))
                            exported.Add(isQuest ? "Quest/" + effName : effName);
                    }
                    else
                    {
                        var effDir = Path.Combine(targetParent, SanitizeFileName(effName));
                        var toonDir = Path.Combine(effDir, "ToonSource");
                        var exportedMaterials = new HashSet<string>(StringComparer.Ordinal);
                        var exportedTextures = new Dictionary<long, (string Name, int Length)>();
                        var cubemapBox = new EffectExtractor.Box<int>(0);
                        if (EffectExtractor.ExportEffectPrefab(effName, root, mgr, effDir, toonDir,
                            (mat, m, td, em, et, cb, errs) => { int c = cb.Value; ExportMaterial(mat, m, td, em, et, ref c, errs); cb.Value = c; },
                            exportedMaterials, exportedTextures, cubemapBox, errors, notes, sourceMeta))
                        {
                            ExportPropAnimations(effName, root, mgr, allEntries, game, effDir, errors, notes);
                            exported.Add(isQuest ? "Quest/" + effName : effName);
                        }
                        else
                        {
                            notes.Add($"待机特效 {effName} 无网格或粒子组件，已跳过");
                        }
                    }
                }
            }
            finally
            {
                mgr.Clear();
                GC.Collect();
            }
        }
        if (ch.EffectSources != null)
            foreach (var name in ch.EffectSources.Keys.Except(chosen.Select(item => item.EffName)))
                errors.Add($"指定的展示特效来源不存在：{name}");
        foreach (var missing in required.Except(exported)) errors.Add($"待机特效引用缺失：{missing}");
        return exported;
    }

    // A child selected as a prop can be skinned to a sibling skeleton. Feed the
    // converter their nearest common ancestor, keeping only the requested meshes.
    private static ModelConverter ConvertPropModel(GameObject root, Renderer[] renderers, Game game)
    {
        static bool Includes(Transform candidate, Transform bone)
        {
            for (var t = bone; t != null; )
            {
                if (t == candidate) return true;
                if (t.m_Father == null || !t.m_Father.TryGet(out var parent)) break;
                t = parent;
            }
            return false;
        }

        var anchor = root.m_Transform;
        var path = root.m_Name;
        foreach (var skin in renderers.OfType<SkinnedMeshRenderer>())
        {
            foreach (var ptr in skin.m_Bones)
            {
                if (ptr == null || !ptr.TryGet(out var bone))
                    throw new InvalidDataException($"道具 {root.m_Name} 缺失蒙皮骨骼");
                while (!Includes(anchor, bone))
                {
                    if (!anchor.m_Father.TryGet(out var parent) || !parent.m_GameObject.TryGet(out var owner))
                        throw new InvalidDataException($"道具 {root.m_Name} 与骨骼没有共同父级");
                    anchor = parent;
                    path = owner.m_Name + "/" + path;
                }
            }
        }
        if (anchor == root.m_Transform)
            return new ModelConverter(root, CreateConvertOptions(game), Array.Empty<AnimationClip>());
        if (!anchor.m_GameObject.TryGet(out var rig))
            throw new InvalidDataException($"道具 {root.m_Name} 缺失骨架根节点");
        var model = new ModelConverter(rig, CreateConvertOptions(game), Array.Empty<AnimationClip>());
        bool Selected(string item) => ("/" + item + "/").Contains("/" + path + "/", StringComparison.Ordinal);
        model.MeshList.RemoveAll(m => !Selected(m.Path));
        model.MorphList.RemoveAll(m => !Selected(m.Path));
        var materials = model.MeshList.SelectMany(m => m.SubmeshList).Select(s => s.Material).ToHashSet();
        model.MaterialList.RemoveAll(m => !materials.Contains(m.Name));
        var textures = model.MaterialList.SelectMany(m => m.Textures).Select(t => t.Name).ToHashSet();
        model.TextureList.RemoveAll(t => !textures.Contains(t.Name));
        if (model.MeshList.Count != renderers.Length ||
            model.MeshList.Sum(m => m.BoneList?.Count(b => !string.IsNullOrEmpty(b.Path)) ?? 0) !=
            renderers.OfType<SkinnedMeshRenderer>().Sum(s => s.m_Bones.Count))
            throw new InvalidDataException($"道具 {root.m_Name} 蒙皮骨骼或网格数不匹配");
        return model;
    }

    // Animation and Animator components can be present even without a MeshRenderer.
    private static (int, Dictionary<uint, string>) ExportPropAnimations(string propName, GameObject bestRoot, AssetsManager mgr,
        List<MapEntry> allEntries, Game game, string dir, List<string> errors, List<string> notes, List<object> materialCurves = null)
    {
        // Export prop-specific AnimationClips from both loaded AnimatorControllers/dependencies and AssetMap.
        var propTos = new Dictionary<uint, string>();
        CollectTransformTos(bestRoot, propTos);
        var propStem = propName.EndsWith("_Model", StringComparison.OrdinalIgnoreCase) ? propName[..^6] : propName;
        var loadedPropClips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<(string cab, long id), string>();
        var bindings = new List<object>();
        var controllers = new List<object>();
        void AddClip(GameObject go, string component, int index, PPtr<AnimationClip> pointer)
        {
            if (pointer == null || pointer.m_PathID == 0) return;
            if (!pointer.TryGet(out var clip) || string.IsNullOrEmpty(clip.Name))
            {
                errors.Add($"道具动画引用未解析 {propName}: {pointer.m_FileID}/{pointer.m_PathID}");
                return;
            }
            // Base Layer and Effect can reference distinct clips with the same m_Name.
            var cab = clip.assetsFile.fileName.ToLowerInvariant();
            var key = (cab, clip.m_PathID);
            if (!files.TryGetValue(key, out var stem))
            {
                stem = SanitizeFileName(clip.Name);
                if (loadedPropClips.ContainsKey(stem)) stem += $"__{clip.m_PathID}";
                if (loadedPropClips.ContainsKey(stem)) stem += "__" + SanitizeFileName(cab);
                loadedPropClips.Add(stem, clip);
                files.Add(key, stem);
            }
            bindings.Add(new { ownerPathID = go.m_PathID.ToString(), component, index, cab,
                pathID = clip.m_PathID.ToString(), name = clip.Name, file = stem + ".anim" });
        }
        foreach (var go in CollectSubtree(bestRoot))
        {
            foreach (var legacy in GetComponents<Animation>(go))
            {
                if (go != bestRoot) CollectTransformTos(go, propTos);
                if (legacy.m_Animations != null)
                    for (int i = 0; i < legacy.m_Animations.Count; i++)
                        AddClip(go, "Animation", i, legacy.m_Animations[i]);
            }
            foreach (var animComp in GetComponents<Animator>(go))
            {
                if (go != bestRoot) CollectTransformTos(go, propTos);
                if (animComp.m_Avatar != null && animComp.m_Avatar.TryGet(out var av) && av.m_TOS != null)
                    foreach (var kv in av.m_TOS) propTos.TryAdd(kv.Key, kv.Value);
                if (animComp.m_Controller != null && animComp.m_Controller.TryGet(out var ctrl) && ctrl is AnimatorController ac)
                {
                    controllers.Add(ControllerData(ac, go, bestRoot));
                    if (ac.m_TOS != null) foreach (var kv in ac.m_TOS) propTos.TryAdd(kv.Key, kv.Value);
                    if (ac.m_AnimationClips != null)
                        for (int i = 0; i < ac.m_AnimationClips.Count; i++)
                            AddClip(go, "Animator", i, ac.m_AnimationClips[i]);
                }
            }
        }
        foreach (var c in mgr.assetsFileList.SelectMany(f => f.Objects).OfType<AnimationClip>())
        {
            if (!string.IsNullOrEmpty(c.Name) && c.Name.StartsWith("Ani_" + propStem + "_", StringComparison.OrdinalIgnoreCase))
                loadedPropClips.TryAdd(SanitizeFileName(c.Name), c);
        }

        var propAnims = allEntries
            .Where(e => e.Type == "AnimationClip" && e.Name.StartsWith("Ani_" + propStem + "_", StringComparison.OrdinalIgnoreCase) && !loadedPropClips.ContainsKey(SanitizeFileName(e.Name)))
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        int exportedPropAnims = 0;
        if (loadedPropClips.Count > 0 || propAnims.Count > 0)
        {
            var propAnimDir = Path.Combine(dir, "Animations");
            Directory.CreateDirectory(propAnimDir);
            foreach (var (stem, clip) in loadedPropClips.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    NormalizeSelfContainedAclClip(clip, notes);
                    var yaml = ResolveAnimPaths(clip.Convert(), propTos);
                    if (string.IsNullOrWhiteSpace(yaml) || !yaml.Contains("AnimationClip:") ||
                        (clip.m_MuscleClip?.m_Clip?.m_ACLClip?.CurveCount > 0 && !HasExportedCurves(yaml)))
                        throw new InvalidDataException("道具动画转换后无有效曲线");
                    File.WriteAllText(Path.Combine(propAnimDir, stem + ".anim"), yaml);
                    exportedPropAnims++;
                }
                catch (Exception ex)
                {
                    errors.Add($"道具动画转换失败 {propName}/{clip.Name}: {ex.Message}");
                }
            }
            if (propAnims.Count > 0)
                exportedPropAnims += ExportAnimations(propAnims, game, propAnimDir, propTos, errors, notes);
            if (bindings.Count > 0)
                File.WriteAllText(Path.Combine(propAnimDir, "ClipBindings.json"), JsonConvert.SerializeObject(bindings, PrettyJson));
            if (materialCurves != null)
                foreach (var animFile in Directory.GetFiles(propAnimDir, "*.anim"))
                    CollectYamlMaterialCurves(Path.GetFileNameWithoutExtension(animFile), File.ReadAllText(animFile), materialCurves);
        }
        if (controllers.Count != 0)
            File.WriteAllText(Path.Combine(dir, "Controllers.json"), JsonConvert.SerializeObject(controllers, PrettyJson));
        return (exportedPropAnims, propTos);
    }

    private static bool ExportSingleProp(string propName, GameObject bestRoot, Renderer[] bestRenderers, AssetsManager mgr,
        List<MapEntry> allEntries, Game game, string propsDir, List<string> errors, List<string> notes, object sourceMeta = null)
    {
        var dir = Path.Combine(propsDir, SanitizeFileName(propName));
        var toonDir = Path.Combine(dir, "ToonSource");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(toonDir);
        var fbxPath = Path.Combine(dir, SanitizeFileName(propName) + ".fbx");

        var conv = ConvertPropModel(bestRoot, bestRenderers, game);
        ModelExporter.ExportFbx(fbxPath, conv, new AnimeStudio.Fbx.ExportOptions
        {
            eulerFilter = true,
            filterPrecision = 0.25f,
            exportAllNodes = true,
            exportSkins = true,
            exportAnimations = false,
            exportBlendShape = true,
            castToBone = false,
            boneSize = 10,
            scaleFactor = 1f,
            fbxVersion = 3,
            fbxFormat = 0
        });
        foreach (var tex in conv.TextureList)
            if (tex.Data is { Length: > 0 } && !string.IsNullOrEmpty(tex.Name))
                File.WriteAllBytes(Path.Combine(dir, SanitizeFileName(tex.Name)), tex.Data);

        // Export prop ToonSource (materials JSON, raw textures/cubemaps, UV3) + verify FBX match
        var exportedMaterials = new HashSet<string>(StringComparer.Ordinal);
        var exportedTextures = new Dictionary<long, (string Name, int Length)>();
        int cubemapCount = 0;
        var rendererMeta = new List<object>();
        var fbxModels = Fbx.Read(fbxPath);
        var propDiffs = new List<string>();
        foreach (var r in bestRenderers)
        {
            r.m_GameObject.TryGet(out var go);
            string rName = go?.m_Name ?? r.m_PathID.ToString();
            var skin = r as SkinnedMeshRenderer;
            var meshPtr = skin?.m_Mesh ?? go?.m_MeshFilter?.m_Mesh;
            if (meshPtr == null || !meshPtr.TryGet(out var mesh))
            {
                var extCab = meshPtr != null ? ResolveCabName(r.assetsFile, meshPtr.m_FileID) : "";
                if (BuiltinExternals.Contains(extCab)) continue;
                errors.Add($"附属模型 {propName}/{rName} 缺失 Mesh");
                continue;
            }
            if (skin != null && mesh.m_UV2 != null && mesh.m_UV2.Length >= mesh.m_VertexCount * 2)
                WriteUvMap(toonDir, rName, mesh);
            bool hasUnassignedSlot = false;
            for (int i = 0; i < (r.m_Materials?.Count ?? 0); i++)
            {
                var mp = r.m_Materials[i];
                if (mp == null || mp.m_PathID == 0)
                {
                    hasUnassignedSlot = true;
                    notes.Add($"附属模型 {propName}/{rName}.materials[{i}] 原始预制体未分配材质");
                }
                else if (!mp.TryGet(out var mat))
                    errors.Add($"附属模型 {propName}/{rName}.materials[{i}] 缺失材质引用 (file={mp.m_FileID}, id={mp.m_PathID})");
                else
                    ExportMaterial(mat, mgr, toonDir, exportedMaterials, exportedTextures, ref cubemapCount, errors);
            }
            var counts = mesh.m_SubMeshes.Select(s => (int)s.indexCount / 3).ToArray();
            var slots = r.m_Materials.Select(p => p != null && p.TryGet(out var m) ? m.Name : null).ToArray();
            rendererMeta.Add(RendererBinding(go, r, counts, slots));
            if (hasUnassignedSlot) continue;
            CheckFbxRenderer(rName, counts, slots, fbxModels, propDiffs);
        }
        foreach (var d in propDiffs) errors.Add($"附属模型 {propName} FBX 差异：{d}");

        var materialCurves = new List<object>();
        var (exportedPropAnims, propTos) = ExportPropAnimations(propName, bestRoot, mgr, allEntries, game, dir, errors, notes, materialCurves);

        var materialDrivers = CollectMaterialDrivers(bestRoot);

        // Also export effect.json if this mesh prop contains child ParticleSystem / TrailRenderer / LineRenderer nodes.
        var cubemapBox = new EffectExtractor.Box<int>(cubemapCount);
        bool hasEffects = EffectExtractor.ExportEffectPrefab(propName, bestRoot, mgr, dir, toonDir,
            (mat, m, td, em, et, cb, errs) => { int c = cb.Value; ExportMaterial(mat, m, td, em, et, ref c, errs); cb.Value = c; },
            exportedMaterials, exportedTextures, cubemapBox, errors, notes, sourceMeta);
        cubemapCount = cubemapBox.Value;

        File.WriteAllText(Path.Combine(dir, "prop.meta.json"), JsonConvert.SerializeObject(new
        {
            name = propName,
            source = sourceMeta,
            renderers = rendererMeta,
            materials = exportedMaterials.OrderBy(x => x).ToArray(),
            textures = exportedTextures.Count,
            cubemaps = cubemapCount,
            animations = exportedPropAnims,
            hasEffects,
            materialCurves,
            materialDrivers,
            bones = propTos.Values.OrderBy(x => x).ToArray()
        }, PrettyJson));
        return true;
    }

    private static readonly Regex MaterialCurveEntryRegex = new(
        @"attribute:\s*(material\.[^\r\n]+)\r?\n\s*path:\s*([^\r\n]*)",
        RegexOptions.Compiled);

    private static void CollectYamlMaterialCurves(string clipName, string yaml, List<object> output)
    {
        if (!yaml.Contains("attribute: material.", StringComparison.Ordinal)) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in MaterialCurveEntryRegex.Matches(yaml))
        {
            var attr = m.Groups[1].Value.Trim();
            var path = m.Groups[2].Value.Trim();
            if (seen.Add(path + "|" + attr))
                output.Add(new { clip = clipName, path, attribute = attr });
        }
    }

    private static List<object> CollectMaterialDrivers(GameObject root)
    {
        var drivers = new List<object>();
        var visited = new HashSet<long>();
        void Walk(GameObject go, string prefix)
        {
            if (go == null || !visited.Add(go.m_PathID)) return;
            if (go.m_Components != null)
            {
                foreach (var cp in go.m_Components)
                {
                    if (cp == null || !cp.TryGet(out var comp) || comp is not MonoBehaviour mb) continue;
                    string scriptName = mb.m_Script != null && mb.m_Script.TryGet(out var script) ? script.m_ClassName : null;
                    if (string.IsNullOrEmpty(scriptName)) continue;
                    if (scriptName.Contains("Gradation", StringComparison.OrdinalIgnoreCase) ||
                        scriptName.Contains("ChangeAlpha", StringComparison.OrdinalIgnoreCase) ||
                        scriptName.Contains("Dissolve", StringComparison.OrdinalIgnoreCase) ||
                        scriptName.Contains("Modulator", StringComparison.OrdinalIgnoreCase) ||
                        scriptName.Contains("MonoEffect", StringComparison.OrdinalIgnoreCase))
                    {
                        drivers.Add(new { path = prefix, script = scriptName });
                    }
                }
            }
            if (go.m_Transform?.m_Children == null) return;
            foreach (var chp in go.m_Transform.m_Children)
            {
                if (chp == null || !chp.TryGet(out var ct) || !ct.m_GameObject.TryGet(out var cgo)) continue;
                var nextPath = string.IsNullOrEmpty(prefix) ? cgo.m_Name : prefix + "/" + cgo.m_Name;
                Walk(cgo, nextPath);
            }
        }
        Walk(root, "");
        return drivers;
    }

    private static object RendererBinding(GameObject go, Renderer renderer, int[] counts, string[] slots) => new
    {
        name = go.m_Name,
        skinned = renderer is SkinnedMeshRenderer,
        active = EffectExtractor.ReadActive(go),
        enabled = EffectExtractor.ReadRendererEnabled(renderer),
        triangles = counts,
        materials = slots
    };

    private static void CheckFbxRenderer(string rName, int[] counts, string[] slots, Fbx[] fbxModels, List<string> diffs)
    {
        if (fbxModels.Count(f => f.Model == rName) > 1)
        {
            bool matched = fbxModels.Where(f => f.Model == rName).Any(f =>
            {
                var tmp = new List<string>();
                Exporter.CheckFbx(rName, counts, slots, [f], tmp);
                return tmp.Count == 0;
            });
            if (!matched) diffs.Add($"{rName} 在同名 FBX 节点中无完全匹配项");
        }
        else
        {
            Exporter.CheckFbx(rName, counts, slots, fbxModels, diffs);
        }
    }

    private static ModelConverter.Options CreateConvertOptions(Game game) => new()
    {
        imageFormat = ImageFormat.Png,
        game = game,
        collectAnimations = false,
        exportMaterials = true,
        materials = new HashSet<Material>(),
        uvs = new Dictionary<string, (bool, int)>
        {
            ["UV0"] = (true, 0), ["UV1"] = (true, 1), ["UV2"] = (false, 0), ["UV3"] = (false, 0),
            ["UV4"] = (false, 0), ["UV5"] = (false, 0), ["UV6"] = (false, 0), ["UV7"] = (false, 0)
        },
        texs = new Dictionary<string, int>()
    };

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }
}
