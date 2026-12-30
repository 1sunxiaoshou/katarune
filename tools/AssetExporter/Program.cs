using System.IO.Compression;
using System.Text.Json;
using AnimeStudio;

Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("""
        AssetExporter - Katarune 独立 Unity/原神资产提取与完整性校验工具

        用法 1（提取原神角色并校验完整性）：
          AssetExporter extract --cab-map <gi_730.bin> --out <输出目录> [--game-dir <blocks目录>]
            [--catalog <全角色索引.json> | --asset-map <旧索引.json>] [--roster <清单.json>] [--character <id:ModelName[:PropPrefix]> ...]

          --catalog 自动缓存角色与事件索引。--index-only 仅建索引，--controls-only 仅导出角色展示表和控制器。
          --props-only 仅更新道具与特效，--anims-only 仅更新人物动作。完整导出须使用新目录。

        用法 2（检查已有资源包/资产并与 FBX 比对）：
          AssetExporter <新输出目录> <输入文件> [依赖文件 ...] [--fbx 模型.fbx]

        返回码：0 全部通过，1 参数或运行失败，2 导出完成但存在完整性错误或 FBX 差异。
        """);
    return args.Contains("--help") || args.Contains("-h") ? 0 : 1;
}

if (args[0] == "extract")
{
    try
    {
        return GameExtractor.Run(args[1..]);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : $"提取失败（{ex.GetBaseException().GetType().Name}）：{ex.GetBaseException().Message}");
        return 1;
    }
}

if (args.Length < 2)
{
    Console.Error.WriteLine("参数不足，使用 --help 查看用法。");
    return 1;
}

var manager = new AssetsManager { Game = GameManager.GetGame(GameType.Normal), Silent = true };
DirectoryInfo temp = null;
try
{
    var output = Path.GetFullPath(args[0]);
    var inputs = new List<string>();
    string fbx = null;
    for (int i = 1; i < args.Length; i++)
    {
        if (args[i] == "--fbx" && i + 1 < args.Length && fbx == null)
        {
            fbx = args[++i];
            continue;
        }
        if (args[i].StartsWith("--") || !File.Exists(args[i]))
            throw new InvalidDataException($"第 {i + 1} 个参数无效或文件不存在，使用 --help 查看用法。");
        var input = Path.GetFullPath(args[i]);
        if (input.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            input.EndsWith(".katarune-character", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(input);
            var manifest = zip.GetEntry("manifest.json");
            if (manifest == null || manifest.Length > 1024 * 1024) throw new InvalidDataException("角色包清单无效。");
            using var stream = manifest.Open();
            using var json = JsonDocument.Parse(stream);
            var model = json.RootElement.GetProperty("model").GetString();
            var entry = zip.GetEntry(model);
            if (entry == null || !model.EndsWith(".prefab.bundle") || entry.Length > 512L * 1024 * 1024)
                throw new InvalidDataException("需要包含原生 Prefab 的角色包。");
            temp ??= Directory.CreateTempSubdirectory();
            input = Path.Combine(temp.FullName, $"{i}.bundle");
            entry.ExtractToFile(input);
        }
        inputs.Add(input);
    }
    if (inputs.Count == 0) throw new InvalidDataException("缺少 Unity 输入文件。");
    if (fbx != null && !File.Exists(fbx)) throw new InvalidDataException("FBX 文件不存在。");
    manager.LoadFiles(inputs.ToArray());
    return Exporter.Run(manager.assetsFileList, output, fbx);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : $"导出失败（{ex.GetType().Name}），请检查输入格式、依赖和输出权限。");
    return 1;
}
finally
{
    manager.Clear();
    temp?.Delete(true);
}
