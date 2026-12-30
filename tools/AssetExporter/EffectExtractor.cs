using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnimeStudio;
using Newtonsoft.Json;
using Object = AnimeStudio.Object;

internal static class EffectExtractor
{
    private static readonly JsonSerializerSettings PrettyJson = new() { Formatting = Formatting.Indented };

    private sealed class RawRenderer : Renderer
    {
        public RawRenderer(ObjectReader reader) : base(reader) { }
    }

    // The GI 7.3 release files have no TypeTree. AnimeStudio exposes the GameObject
    // name and components, but skips m_Tag and m_IsActive at the end of the object.
    internal static bool ReadActive(GameObject go)
    {
        var r = go.reader;
        var saved = r.Position;
        try
        {
            r.Reset();
            int count = r.ReadInt32();
            if (count != go.m_Components.Count) throw new InvalidDataException($"组件数不一致：{go.m_Name}");
            r.Position += 12L * count + 4; // component PPtrs and layer
            var name = r.ReadAlignedString();
            r.ReadUInt16(); // m_Tag
            byte active = r.ReadByte();
            if (name != go.m_Name || active > 1 || r.Position != r.byteStart + r.byteSize)
                throw new InvalidDataException($"无法确认节点初始状态：{go.m_Name}");
            return active != 0;
        }
        finally { r.Position = saved; }
    }

    internal static bool ReadRendererEnabled(Object component)
    {
        var r = component.reader;
        var saved = r.Position;
        try
        {
            r.Reset();
            r.Position += 12; // m_GameObject
            byte enabled = r.ReadByte();
            if (enabled > 1) throw new InvalidDataException($"渲染器开关无效：{component.m_PathID}");
            return enabled != 0;
        }
        finally { r.Position = saved; }
    }

    internal static bool HasEffectComponents(Dictionary<string, int> components) =>
        components.GetValueOrDefault("ParticleSystem") > 0 ||
        components.GetValueOrDefault("ParticleSystemRenderer") > 0 ||
        components.GetValueOrDefault("TrailRenderer") > 0 ||
        components.GetValueOrDefault("LineRenderer") > 0;

    internal static bool ExportEffectPrefab(
        string effectName,
        GameObject root,
        AssetsManager mgr,
        string outDir,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        List<string> errors,
        List<string> notes,
        object sourceMeta = null)
    {
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(toonDir);

        var objIndex = BuildObjectIndex(mgr);
        var stats = new ExportStats();
        var rootNode = BuildNode(root, objIndex, mgr, outDir, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors, notes, stats);
        if (stats.ParticleSystems == 0 && stats.Trails == 0 && stats.Lines == 0 && stats.Lights == 0)
            return false;

        foreach (var (target, type) in stats.Links)
            if (!stats.Components.TryGetValue(target, out var actual) || actual != type)
                errors.Add($"[EFFECT_REFERENCE] {effectName} requires {type} {target} in the exported hierarchy.");

        var payload = new
        {
            version = 2,
            name = effectName,
            toonSource = Path.GetRelativePath(outDir, toonDir).Replace('\\', '/'),
            followMode = stats.FollowMode ?? "FollowAll",
            followAnchors = stats.RootFollowAnchors,
            source = sourceMeta,
            summary = new
            {
                particleSystems = stats.ParticleSystems,
                particleSystemsExact = stats.ParticleSystemsExact,
                particleRenderersExact = stats.ParticleRenderersExact,
                trailRenderers = stats.Trails,
                lineRenderers = stats.Lines,
                lights = stats.Lights,
                particleMeshes = stats.MeshAudits.Count,
                particleMeshesVerified = stats.MeshAudits.Count(m => m.Verified),
                materials = exportedMaterials.OrderBy(x => x).ToArray(),
                textures = exportedTextures.Count
            },
            meshAudit = stats.MeshAudits,
            nodes = new[] { rootNode }
        };

        File.WriteAllText(Path.Combine(outDir, "effect.json"), JsonConvert.SerializeObject(payload, PrettyJson));
        return true;
    }

    internal sealed class Box<T> { public T Value; public Box(T value) => Value = value; }

    private sealed class MeshAuditRecord
    {
        public string File { get; set; }
        public string MeshName { get; set; }
        public long PathID { get; set; }
        public int VertexCount { get; set; }
        public int IndexCount { get; set; }
        public int SubMeshCount { get; set; }
        public int PositionStride { get; set; }
        public int NormalStride { get; set; }
        public bool HasNormals { get; set; }
        public bool HasTangents { get; set; }
        public bool HasColors { get; set; }
        public Dictionary<string, int> UvStrides { get; set; }
        public int BlendShapeCount { get; set; }
        public bool HasSkin { get; set; }
        public bool Verified { get; set; }
    }

    private sealed class ExportStats
    {
        public readonly Dictionary<string, ClassIDType> Components = new(StringComparer.Ordinal);
        public readonly List<(string Target, ClassIDType Type)> Links = new();
        public int ParticleSystems;
        public int ParticleSystemsExact;
        public int ParticleRenderersExact;
        public int Trails;
        public int Lines;
        public int Lights;
        public string FollowMode;
        public readonly List<object> RootFollowAnchors = new();
        public Dictionary<string, long> ExportedMeshPathIds = new(StringComparer.OrdinalIgnoreCase);
        public List<MeshAuditRecord> MeshAudits = new();
    }

    private static Dictionary<(SerializedFile, long), Object> BuildObjectIndex(AssetsManager mgr)
    {
        var dict = new Dictionary<(SerializedFile, long), Object>();
        foreach (var file in mgr.assetsFileList)
            foreach (var obj in file.Objects)
                dict.TryAdd((file, obj.m_PathID), obj);
        return dict;
    }

    private static Object ResolveComponent(GameObject go, PPtr<Component> cp, Dictionary<(SerializedFile, long), Object> index)
    {
        if (cp == null || cp.m_PathID == 0) return null;
        if (cp.TryGet(out var comp)) return comp;
        if (cp.m_FileID == 0 && index.TryGetValue((go.assetsFile, cp.m_PathID), out var raw))
            return raw;
        if (cp.m_FileID > 0 && cp.m_FileID <= go.assetsFile.m_Externals.Count)
        {
            var extName = go.assetsFile.m_Externals[cp.m_FileID - 1].fileName;
            foreach (var kv in index)
                if (string.Equals(kv.Key.Item1.fileName, extName, StringComparison.OrdinalIgnoreCase) && kv.Key.Item2 == cp.m_PathID)
                    return kv.Value;
        }
        return null;
    }

    private static object BuildNode(
        GameObject go,
        Dictionary<(SerializedFile, long), Object> index,
        AssetsManager mgr,
        string outDir,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        List<string> errors,
        List<string> notes,
        ExportStats stats)
    {
        var tr = go.m_Transform;
        var pos = tr != null ? new[] { tr.m_LocalPosition.X, tr.m_LocalPosition.Y, tr.m_LocalPosition.Z } : new[] { 0f, 0f, 0f };
        var rot = tr != null ? new[] { tr.m_LocalRotation.X, tr.m_LocalRotation.Y, tr.m_LocalRotation.Z, tr.m_LocalRotation.W } : new[] { 0f, 0f, 0f, 1f };
        var scl = tr != null ? new[] { tr.m_LocalScale.X, tr.m_LocalScale.Y, tr.m_LocalScale.Z } : new[] { 1f, 1f, 1f };

        object psData = null;
        object psrData = null;
        object trailData = null;
        object lineData = null;
        object lightData = null;

        if (go.m_Components != null)
        {
            foreach (var cp in go.m_Components)
            {
                var comp = ResolveComponent(go, cp, index);
                if (comp == null) continue;
                switch (comp.type)
                {
                    case ClassIDType.ParticleSystem:
                        psData = ParseParticleSystem(go.m_Name, comp, outDir, stats, errors, notes);
                        stats.ParticleSystems++;
                        break;
                    case ClassIDType.ParticleSystemRenderer:
                        psrData = ParseParticleSystemRenderer(go.m_Name, comp, mgr, outDir, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, stats, errors, notes);
                        break;
                    case ClassIDType.TrailRenderer:
                        trailData = ParseTrailRenderer(comp, mgr, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors, notes);
                        stats.Trails++;
                        break;
                    case ClassIDType.LineRenderer:
                        lineData = ParseLineRenderer(comp, mgr, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors, notes);
                        stats.Lines++;
                        break;
                    case ClassIDType.Light:
                        lightData = ParseLight(comp, stats);
                        stats.Lights++;
                        break;
                    case ClassIDType.MonoBehaviour:
                        if (comp is MonoBehaviour mb && mb.m_Script != null && mb.m_Script.TryGet(out var script))
                        {
                            var sn = script.m_ClassName ?? "";
                            if (sn == "MonoEffectPluginFollow" && go.m_Transform?.m_Father?.m_PathID == 0)
                            {
                                var reader = mb.reader;
                                var old = reader.Position;
                                try
                                {
                                    reader.Reset();
                                    reader.Position += 28;
                                    reader.ReadAlignedString(); // MonoBehaviour name
                                    int size = reader.ReadInt32();
                                    if (size < 0 || size > 1024 || reader.Position + size > reader.byteStart + reader.byteSize)
                                        throw new InvalidDataException("无效的特效挂点字符串：" + go.Name);
                                    var anchor = System.Text.Encoding.UTF8.GetString(reader.ReadBytes(size));
                                    stats.RootFollowAnchors.Add(new { name = anchor, pathID = mb.m_PathID.ToString(),
                                        cab = mb.assetsFile.fileName });
                                }
                                finally { reader.Position = old; }
                            }
                            if (sn.Contains("FollowPositionOnly", StringComparison.OrdinalIgnoreCase))
                                stats.FollowMode = "FollowPositionOnly";
                            else if (sn.Contains("AttachOnSpawn", StringComparison.OrdinalIgnoreCase))
                                stats.FollowMode = "AttachOnSpawn";
                        }
                        break;
                }
            }
        }

        var children = new List<object>();
        if (tr?.m_Children != null)
        {
            foreach (var chp in tr.m_Children)
            {
                if (chp != null && chp.TryGet(out var ctr) && ctr.m_GameObject.TryGet(out var cgo))
                    children.Add(BuildNode(cgo, index, mgr, outDir, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors, notes, stats));
            }
        }

        return new
        {
            name = go.m_Name,
            active = ReadActive(go),
            position = pos,
            rotation = rot,
            scale = scl,
            particleSystem = psData,
            particleRenderer = psrData,
            trailRenderer = trailData,
            lineRenderer = lineData,
            light = lightData,
            children
        };
    }

    // ==================== Primitive Unity 2017.4 Readers ====================

    private static float[] ReadVec2(ObjectReader r) => [r.ReadSingle(), r.ReadSingle()];
    private static float[] ReadVec3(ObjectReader r) => [r.ReadSingle(), r.ReadSingle(), r.ReadSingle()];
    private static float[] ReadColorRGBA(ObjectReader r) => [r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()];
    private static (int FileID, long PathID) ReadPPtrRaw(ObjectReader r) => (r.ReadInt32(), r.ReadInt64());

    private static List<float[]> ReadAnimationCurve(ObjectReader r)
    {
        int count = r.ReadInt32();
        if (count < 0 || count > 10000)
            throw new InvalidDataException($"AnimationCurve keyframe count out of range: {count} at offset {r.Position - r.byteStart}");
        var keys = new List<float[]>(count);
        for (int i = 0; i < count; i++)
        {
            float t = r.ReadSingle();
            float v = r.ReadSingle();
            float inSlope = r.ReadSingle();
            float outSlope = r.ReadSingle();
            keys.Add([t, v, inSlope, outSlope]);
        }
        _ = r.ReadInt32(); // m_PreInfinity
        _ = r.ReadInt32(); // m_PostInfinity
        _ = r.ReadInt32(); // m_RotationOrder
        return keys;
    }

    private static object ReadMinMaxCurve(ObjectReader r)
    {
        ushort state = r.ReadUInt16();
        r.AlignStream();
        if (state > 3)
            throw new InvalidDataException($"MinMaxCurve minMaxState out of range: {state} at offset {r.Position - r.byteStart}");
        float scalar = r.ReadSingle();
        float minScalar = r.ReadSingle();
        var maxCurve = ReadAnimationCurve(r);
        var minCurve = ReadAnimationCurve(r);
        return state switch
        {
            0 => new { mode = 0, constant = scalar },
            3 => new { mode = 3, constantMin = minScalar, constantMax = scalar },
            1 => new { mode = 1, multiplier = scalar, curve = maxCurve },
            2 => new { mode = 2, multiplier = scalar, curveMin = minCurve, curveMax = maxCurve },
            _ => new { mode = 0, constant = scalar }
        };
    }

    private static object ReadGradient(ObjectReader r)
    {
        var rawColors = new float[8][];
        for (int i = 0; i < 8; i++) rawColors[i] = ReadColorRGBA(r);
        var ctimes = new ushort[8];
        for (int i = 0; i < 8; i++) ctimes[i] = r.ReadUInt16();
        var atimes = new ushort[8];
        for (int i = 0; i < 8; i++) atimes[i] = r.ReadUInt16();
        int gradMode = r.ReadInt32();
        byte numColor = r.ReadByte();
        byte numAlpha = r.ReadByte();
        r.AlignStream();
        if (numColor > 8 || numAlpha > 8)
            throw new InvalidDataException($"Gradient key counts out of range: color={numColor}, alpha={numAlpha} at offset {r.Position - r.byteStart}");

        var colorKeys = new List<float[]>(numColor);
        for (int i = 0; i < numColor; i++)
            colorKeys.Add([ctimes[i] / 65535f, rawColors[i][0], rawColors[i][1], rawColors[i][2]]);
        var alphaKeys = new List<float[]>(numAlpha);
        for (int i = 0; i < numAlpha; i++)
            alphaKeys.Add([atimes[i] / 65535f, rawColors[i][3]]);
        return new { mode = gradMode, colorKeys, alphaKeys };
    }

    private static object ReadMinMaxGradient(ObjectReader r)
    {
        ushort state = r.ReadUInt16();
        r.AlignStream();
        if (state > 4)
            throw new InvalidDataException($"MinMaxGradient minMaxState out of range: {state} at offset {r.Position - r.byteStart}");
        var minColor = ReadColorRGBA(r);
        var maxColor = ReadColorRGBA(r);
        var maxGradient = ReadGradient(r);
        var minGradient = ReadGradient(r);
        return state switch
        {
            0 => new { mode = 0, color = maxColor },
            2 => new { mode = 2, colorMin = minColor, colorMax = maxColor },
            1 => new { mode = 1, gradient = maxGradient },
            3 => new { mode = 3, gradientMin = minGradient, gradientMax = maxGradient },
            4 => new { mode = 4, gradient = maxGradient },
            _ => new { mode = 0, color = maxColor }
        };
    }

    private static object ReadMultiModeParameter(ObjectReader r)
    {
        float value = r.ReadSingle();
        int mode = r.ReadInt32();
        float spread = r.ReadSingle();
        var speed = ReadMinMaxCurve(r);
        return new { value, mode, spread, speed };
    }

    private static object ReadLineParameters(ObjectReader r)
    {
        float widthMultiplier = r.ReadSingle();
        var widthCurve = ReadAnimationCurve(r);
        var colorGradient = ReadGradient(r);
        int numCornerVertices = r.ReadInt32();
        int numCapVertices = r.ReadInt32();
        int alignment = r.ReadInt32();
        int textureMode = r.ReadInt32();
        bool generateLightingData = r.ReadBoolean();
        r.AlignStream();
        return new
        {
            widthMultiplier,
            widthCurve,
            colorGradient,
            numCornerVertices,
            numCapVertices,
            alignment,
            textureMode,
            generateLightingData
        };
    }

    // ==================== Component Parsers ====================

    private static List<string> ExportRendererMaterials(
        RawRenderer raw,
        AssetsManager mgr,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        List<string> errors)
    {
        var names = new List<string>();
        if (raw.m_Materials == null) return names;
        foreach (var mp in raw.m_Materials)
        {
            if (mp == null || mp.m_PathID == 0)
            {
                names.Add(null);
                continue;
            }
            if (mp.TryGet(out var mat))
            {
                exportMaterial(mat, mgr, toonDir, exportedMaterials, exportedTextures, cubemapCount, errors);
                names.Add(mat.Name);
            }
            else
            {
                errors.Add($"特效渲染器缺失材质引用 (file={mp.m_FileID}, id={mp.m_PathID})");
                names.Add(null);
            }
        }
        return names;
    }

    private static object ParseParticleSystemRenderer(
        string nodeName,
        Object comp,
        AssetsManager mgr,
        string outDir,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        ExportStats stats,
        List<string> errors,
        List<string> notes)
    {
        var r = comp.reader;
        long saved = r.Position;
        int afterRendererOff = 0;
        try
        {
            r.Reset();
            long endPos = r.byteStart + r.byteSize;
            var raw = new RawRenderer(r);
            afterRendererOff = (int)(r.Position - r.byteStart);
            var matNames = ExportRendererMaterials(raw, mgr, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors);
            var mainMats = matNames.Count > 0 && matNames[0] != null ? new[] { matNames[0] } : Array.Empty<string>();
            var trailMat = matNames.Count > 1 ? matNames[1] : null;

            ushort renderMode = r.ReadUInt16();
            ushort sortMode = r.ReadUInt16();
            float minParticleSize = r.ReadSingle();
            float maxParticleSize = r.ReadSingle();
            float cameraVelocityScale = r.ReadSingle();
            float velocityScale = r.ReadSingle();
            float lengthScale = r.ReadSingle();
            float sortingFudge = r.ReadSingle();
            float normalDirection = r.ReadSingle();
            int renderAlignment = r.ReadInt32();
            var pivot = ReadVec3(r);
            // GI 7.3.0 custom/backported ParticleSystemRenderer fields before m_VertexStreams:
            //   +0: flags/bool (4B), +4: flags (4B), +8: tight billboard hull vector<Vector2f>,
            //   then 1 int/bool (4B) + Vector3 (12B) + Vector3 (12B) + float (4B).
            bool useCustomVertexStreams = r.ReadBoolean(); r.AlignStream();
            _ = r.ReadInt32(); // GI flags (enableGPUInstancing / allowRoll / etc.)
            int hullCount = r.ReadInt32();
            if (hullCount < 0 || hullCount > 256)
                throw new InvalidDataException($"ParticleSystemRenderer hull count invalid: {hullCount}");
            r.Position += hullCount * 8L;
            _ = r.ReadInt32();
            _ = ReadVec3(r);
            _ = ReadVec3(r);
            _ = r.ReadSingle();

            int streamCount = r.ReadInt32();
            if (streamCount < 0 || streamCount > 64 || r.Position + streamCount > endPos)
                throw new InvalidDataException($"ParticleSystemRenderer vertex stream count invalid: {streamCount} (rem={endPos - r.Position})");
            var vertexStreams = new int[streamCount];
            for (int i = 0; i < streamCount; i++) vertexStreams[i] = r.ReadByte();
            r.AlignStream();

            var meshFiles = new List<string>();
            for (int m = 0; m < 4; m++)
            {
                var meshPtr = new PPtr<Mesh>(r);
                if (meshPtr.m_PathID != 0 && meshPtr.TryGet(out var mesh) && mesh.m_Vertices is { Length: >= 3 })
                    meshFiles.Add(ExportParticleMeshObj(mesh, outDir, stats, errors));
            }
            int maskInteraction = r.ReadInt32();
            // GI 7.3.0 trailing 12 bytes (e.g. m_Flip Vector3 or custom LOD fields)
            if (endPos - r.Position == 12) _ = ReadVec3(r);

            long remaining = endPos - r.Position;
            if (remaining == 0)
            {
                stats.ParticleRenderersExact++;
            }
            else
            {
                notes.Add($"[PSR_DELTA] {nodeName}: remaining={remaining} bytes (total={r.byteSize}, renderMode={renderMode}, streams={streamCount}, meshes={meshFiles.Count})");
            }

            return new
            {
                enabled = ReadRendererEnabled(comp),
                renderMode = (int)renderMode,
                sortMode = (int)sortMode,
                minParticleSize,
                maxParticleSize,
                cameraVelocityScale,
                velocityScale,
                lengthScale,
                sortingFudge,
                normalDirection,
                renderAlignment,
                pivot,
                maskInteraction,
                materials = mainMats,
                trailMaterial = trailMat,
                mesh = meshFiles.Count > 0 ? meshFiles[0] : null,
                meshes = meshFiles.Count > 1 ? meshFiles.ToArray() : null,
                customVertexStreams = useCustomVertexStreams,
                vertexStreams,
                bytesRemaining = remaining
            };
        }
        catch (Exception ex)
        {
            errors.Add($"[PSR_ERR] {nodeName} offset={r.Position - r.byteStart}/{r.byteSize}: {ex.Message}");
            return null;
        }
        finally { r.Position = saved; }
    }

    private static object ParseTrailRenderer(
        Object comp,
        AssetsManager mgr,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        List<string> errors,
        List<string> notes)
    {
        var r = comp.reader;
        long saved = r.Position;
        int afterRendererOff = 0;
        try
        {
            r.Reset();
            long endPos = r.byteStart + r.byteSize;
            var raw = new RawRenderer(r);
            afterRendererOff = (int)(r.Position - r.byteStart);
            var mats = ExportRendererMaterials(raw, mgr, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors)
                .Where(m => !string.IsNullOrEmpty(m)).ToArray();
            float time = r.ReadSingle();
            var parameters = ReadLineParameters(r);
            float minVertexDistance = r.ReadSingle();
            bool autodestruct = r.ReadBoolean();
            r.AlignStream();
            long remaining = endPos - r.Position;
            if (remaining != 0)
                notes.Add($"[TRAIL_DELTA] remaining={remaining} bytes (total={r.byteSize})");
            return new { enabled = ReadRendererEnabled(comp), time, parameters, minVertexDistance, autodestruct, materials = mats, bytesRemaining = remaining };
        }
        finally { r.Position = saved; }
    }

    private static object ParseLineRenderer(
        Object comp,
        AssetsManager mgr,
        string toonDir,
        Action<Material, AssetsManager, string, HashSet<string>, Dictionary<long, (string Name, int Length)>, Box<int>, List<string>> exportMaterial,
        HashSet<string> exportedMaterials,
        Dictionary<long, (string Name, int Length)> exportedTextures,
        Box<int> cubemapCount,
        List<string> errors,
        List<string> notes)
    {
        var r = comp.reader;
        long saved = r.Position;
        int afterRendererOff = 0;
        try
        {
            r.Reset();
            long endPos = r.byteStart + r.byteSize;
            var raw = new RawRenderer(r);
            afterRendererOff = (int)(r.Position - r.byteStart);
            var mats = ExportRendererMaterials(raw, mgr, toonDir, exportMaterial, exportedMaterials, exportedTextures, cubemapCount, errors)
                .Where(m => !string.IsNullOrEmpty(m)).ToArray();
            int count = r.ReadInt32();
            var positions = new List<float[]>(Math.Max(0, count));
            for (int i = 0; i < count; i++) positions.Add(ReadVec3(r));
            var parameters = ReadLineParameters(r);
            bool useWorldSpace = r.ReadBoolean();
            bool loop = r.ReadBoolean();
            r.AlignStream();
            long remaining = endPos - r.Position;
            if (remaining != 0)
                notes.Add($"[LINE_DELTA] remaining={remaining} bytes (total={r.byteSize})");
            return new { enabled = ReadRendererEnabled(comp), useWorldSpace, loop, positions, parameters, materials = mats, bytesRemaining = remaining };
        }
        finally { r.Position = saved; }
    }

    // Preserve object identity, not a name path. Separate CABs can reuse PathIDs.
    private static string ComponentId(Object owner, int fileId, long pathId)
    {
        var file = owner.assetsFile;
        if (fileId < 0 || fileId > file.m_Externals.Count || pathId == 0)
            throw new InvalidDataException($"Invalid effect component reference {fileId}/{pathId}.");
        string cab = fileId == 0 ? file.fileName : file.m_Externals[fileId - 1].fileName;
        return FormattableString.Invariant($"{cab.ToLowerInvariant()}:{pathId}");
    }

    private static object ParseLight(Object comp, ExportStats stats)
    {
        var r = comp.reader;
        long saved = r.Position;
        try
        {
            r.Reset();
            _ = ReadPPtrRaw(r);
            _ = r.ReadBoolean();
            r.AlignStream();
            int type = r.ReadInt32();
            var color = ReadColorRGBA(r);
            float intensity = r.ReadSingle();
            float range = r.ReadSingle();
            float spotAngle = r.ReadSingle();
            string componentId = ComponentId(comp, 0, comp.m_PathID);
            stats.Components.Add(componentId, ClassIDType.Light);
            return new { componentId, type, color, intensity, range, spotAngle };
        }
        finally { r.Position = saved; }
    }

    private static object ParseParticleSystem(
        string nodeName,
        Object comp,
        string outDir,
        ExportStats stats,
        List<string> errors,
        List<string> notes)
    {
        var r = comp.reader;
        long saved = r.Position;
        string stage = "Header";
        try
        {
            r.Reset();
            long endPos = r.byteStart + r.byteSize;
            _ = ReadPPtrRaw(r); // m_GameObject

            // Header
            float lengthInSec = r.ReadSingle();
            float simulationSpeed = r.ReadSingle();
            int stopAction = r.ReadInt32();
            bool looping = r.ReadBoolean();
            bool prewarm = r.ReadBoolean();
            bool playOnAwake = r.ReadBoolean();
            bool useUnscaledTime = r.ReadBoolean();
            bool autoRandomSeed = r.ReadBoolean();
            bool useRigidbodyForVelocity = r.ReadBoolean();
            r.AlignStream();
            _ = r.ReadInt32(); // GI 7.3.0 extra 4B field before startDelay (e.g. cullingMode / ringBuffer)
            var startDelay = ReadMinMaxCurve(r);
            r.AlignStream();
            int moveWithTransform = r.ReadInt32();
            r.AlignStream();
            _ = ReadPPtrRaw(r); // moveWithCustomTransform
            int scalingMode = r.ReadInt32();
            int randomSeed = r.ReadInt32();
            _ = r.ReadInt32(); // GI 7.3.0 extra 4B flag before InitialModule
            _ = r.ReadSingle(); // GI 7.3.0 extra 4B float (LOD/cull distance, typically 20.0)

            // 1. InitialModule
            stage = "InitialModule";
            bool initEnabled = r.ReadBoolean(); r.AlignStream();
            var startLifetime = ReadMinMaxCurve(r);
            var startSpeed = ReadMinMaxCurve(r);
            var startColor = ReadMinMaxGradient(r);
            var startSize = ReadMinMaxCurve(r);
            var startSizeY = ReadMinMaxCurve(r);
            var startSizeZ = ReadMinMaxCurve(r);
            var startRotationX = ReadMinMaxCurve(r);
            var startRotationY = ReadMinMaxCurve(r);
            var startRotation = ReadMinMaxCurve(r);
            float randomizeRotationDirection = r.ReadSingle();
            int maxNumParticles = r.ReadInt32();
            bool size3D = r.ReadBoolean();
            bool rotation3D = r.ReadBoolean(); r.AlignStream();
            var gravityModifier = ReadMinMaxCurve(r);

            // 2. ShapeModule
            stage = "ShapeModule";
            bool shapeEnabled = r.ReadBoolean(); r.AlignStream();
            int shapeType = r.ReadInt32();
            float shapeAngle = r.ReadSingle();
            float shapeLength = r.ReadSingle();
            var boxThickness = ReadVec3(r);
            float radiusThickness = r.ReadSingle();
            float donutRadius = r.ReadSingle();
            var shapePos = ReadVec3(r);
            var shapeRot = ReadVec3(r);
            var shapeScale = ReadVec3(r);
            int placementMode = r.ReadInt32();
            int meshMaterialIndex = r.ReadInt32();
            float meshNormalOffset = r.ReadSingle();
            var shapeMeshPtr = new PPtr<Mesh>(r);
            string shapeMeshFile = shapeMeshPtr.m_PathID != 0 && shapeMeshPtr.TryGet(out var shapeMesh) && shapeMesh.m_Vertices is { Length: >= 3 }
                ? ExportParticleMeshObj(shapeMesh, outDir, stats, errors) : null;
            _ = ReadPPtrRaw(r); // m_MeshRenderer
            _ = ReadPPtrRaw(r); // m_SkinnedMeshRenderer
            bool useMeshMaterialIndex = r.ReadBoolean();
            bool useMeshColors = r.ReadBoolean();
            bool alignToDirection = r.ReadBoolean(); r.AlignStream();
            float randomDirectionAmount = r.ReadSingle();
            float sphericalDirectionAmount = r.ReadSingle();
            float randomPositionAmount = r.ReadSingle();
            var shapeRadius = ReadMultiModeParameter(r);
            var shapeArc = ReadMultiModeParameter(r);
            // GI 7.3.0 ShapeModule tail (68 bytes): Vector3 (1,1,1) + MultiModeParameter (m_MeshSpawn backport)
            var shapeTailVector = ReadVec3(r);
            var meshSpawn = ReadMultiModeParameter(r);

            // 3. EmissionModule
            stage = "EmissionModule";
            bool emissionEnabled = r.ReadBoolean(); r.AlignStream();
            var rateOverTime = ReadMinMaxCurve(r);
            var rateOverDistance = ReadMinMaxCurve(r);
            _ = r.ReadInt32(); // m_BurstCount
            r.AlignStream();
            int burstVecSize = r.ReadInt32();
            if (burstVecSize < 0 || burstVecSize > 1024)
                throw new InvalidDataException($"Burst count invalid: {burstVecSize}");
            var bursts = new List<object>(burstVecSize);
            for (int i = 0; i < burstVecSize; i++)
            {
                float bTime = r.ReadSingle();
                var bCount = ReadMinMaxCurve(r);
                int bCycles = r.ReadInt32();
                float bInterval = r.ReadSingle();
                bursts.Add(new { time = bTime, count = bCount, cycleCount = bCycles, repeatInterval = bInterval });
            }
            // GI 7.3.0 EmissionModule custom LOD block (52 bytes: flags + distances/multipliers)
            r.Position += 52;

            // 4. SizeModule
            stage = "SizeModule";
            bool sizeEnabled = r.ReadBoolean(); r.AlignStream();
            var sizeCurve = ReadMinMaxCurve(r);
            var sizeY = ReadMinMaxCurve(r);
            var sizeZ = ReadMinMaxCurve(r);
            bool sizeSeparateAxes = r.ReadBoolean(); r.AlignStream();

            // 5. RotationModule
            stage = "RotationModule";
            bool rotEnabled = r.ReadBoolean(); r.AlignStream();
            var rotX = ReadMinMaxCurve(r);
            var rotY = ReadMinMaxCurve(r);
            var rotZ = ReadMinMaxCurve(r);
            bool rotSeparateAxes = r.ReadBoolean(); r.AlignStream();

            // 6. ColorModule
            stage = "ColorModule";
            bool colorEnabled = r.ReadBoolean(); r.AlignStream();
            var colorGradient = ReadMinMaxGradient(r);

            // 7. UVModule
            stage = "UVModule";
            bool uvEnabled = r.ReadBoolean(); r.AlignStream();
            int uvMode = r.ReadInt32();
            var frameOverTime = ReadMinMaxCurve(r);
            var startFrame = ReadMinMaxCurve(r);
            int tilesX = r.ReadInt32();
            int tilesY = r.ReadInt32();
            int animationType = r.ReadInt32();
            int rowIndex = r.ReadInt32();
            float cycles = r.ReadSingle();
            int uvChannelMask = r.ReadInt32();
            float flipU = r.ReadSingle();
            float flipV = r.ReadSingle();
            bool randomRow = r.ReadBoolean(); r.AlignStream();
            int spriteCount = r.ReadInt32();
            for (int i = 0; i < spriteCount; i++) _ = ReadPPtrRaw(r);

            // 8. VelocityModule (GI 7.3.0 includes Unity 2018.1 orbitalX/Y/Z, orbitalOffsetX/Y/Z, radial)
            stage = "VelocityModule";
            bool velEnabled = r.ReadBoolean(); r.AlignStream();
            var velX = ReadMinMaxCurve(r);
            var velY = ReadMinMaxCurve(r);
            var velZ = ReadMinMaxCurve(r);
            var orbitalX = ReadMinMaxCurve(r);
            var orbitalY = ReadMinMaxCurve(r);
            var orbitalZ = ReadMinMaxCurve(r);
            var orbitalOffsetX = ReadMinMaxCurve(r);
            var orbitalOffsetY = ReadMinMaxCurve(r);
            var orbitalOffsetZ = ReadMinMaxCurve(r);
            var radial = ReadMinMaxCurve(r);
            var velSpeedMod = ReadMinMaxCurve(r);
            bool velInWorldSpace = r.ReadBoolean(); r.AlignStream();

            // 9. InheritVelocityModule
            stage = "InheritVelocityModule";
            bool inheritVelEnabled = r.ReadBoolean(); r.AlignStream();
            int inheritVelMode = r.ReadInt32();
            var inheritVelCurve = ReadMinMaxCurve(r);

            // 10. ForceModule
            stage = "ForceModule";
            bool forceEnabled = r.ReadBoolean(); r.AlignStream();
            var forceX = ReadMinMaxCurve(r);
            var forceY = ReadMinMaxCurve(r);
            var forceZ = ReadMinMaxCurve(r);
            bool forceInWorldSpace = r.ReadBoolean();
            bool forceRandomize = r.ReadBoolean(); r.AlignStream();

            // 11. ExternalForcesModule
            stage = "ExternalForcesModule";
            bool extForceEnabled = r.ReadBoolean(); r.AlignStream();
            float extForceMult = r.ReadSingle();

            // 12. ClampVelocityModule
            stage = "ClampVelocityModule";
            bool clampVelEnabled = r.ReadBoolean(); r.AlignStream();
            var clampX = ReadMinMaxCurve(r);
            var clampY = ReadMinMaxCurve(r);
            var clampZ = ReadMinMaxCurve(r);
            var clampMag = ReadMinMaxCurve(r);
            bool clampSeparateAxis = r.ReadBoolean();
            bool clampInWorldSpace = r.ReadBoolean();
            bool clampMultSize = r.ReadBoolean();
            bool clampMultVel = r.ReadBoolean(); r.AlignStream();
            float clampDampen = r.ReadSingle();
            var clampDrag = ReadMinMaxCurve(r);

            // 13. NoiseModule
            stage = "NoiseModule";
            bool noiseEnabled = r.ReadBoolean(); r.AlignStream();
            var noiseStr = ReadMinMaxCurve(r);
            var noiseStrY = ReadMinMaxCurve(r);
            var noiseStrZ = ReadMinMaxCurve(r);
            bool noiseSeparate = r.ReadBoolean(); r.AlignStream();
            float noiseFreq = r.ReadSingle();
            bool noiseDamping = r.ReadBoolean(); r.AlignStream();
            int noiseOctaves = r.ReadInt32();
            float noiseOctaveMult = r.ReadSingle();
            float noiseOctaveScale = r.ReadSingle();
            int noiseQuality = r.ReadInt32();
            var noiseScroll = ReadMinMaxCurve(r);
            var noiseRemap = ReadMinMaxCurve(r);
            var noiseRemapY = ReadMinMaxCurve(r);
            var noiseRemapZ = ReadMinMaxCurve(r);
            bool noiseRemapEnabled = r.ReadBoolean(); r.AlignStream();
            var noisePosAmt = ReadMinMaxCurve(r);
            var noiseRotAmt = ReadMinMaxCurve(r);
            var noiseSizeAmt = ReadMinMaxCurve(r);

            // 14. SizeBySpeedModule
            stage = "SizeBySpeedModule";
            bool sizeBySpeedEnabled = r.ReadBoolean(); r.AlignStream();
            var sbsCurve = ReadMinMaxCurve(r);
            var sbsY = ReadMinMaxCurve(r);
            var sbsZ = ReadMinMaxCurve(r);
            var sbsRange = ReadVec2(r);
            bool sbsSeparate = r.ReadBoolean(); r.AlignStream();

            // 15. RotationBySpeedModule
            stage = "RotationBySpeedModule";
            bool rotBySpeedEnabled = r.ReadBoolean(); r.AlignStream();
            var rbsX = ReadMinMaxCurve(r);
            var rbsY = ReadMinMaxCurve(r);
            var rbsZ = ReadMinMaxCurve(r);
            bool rbsSeparate = r.ReadBoolean(); r.AlignStream();
            var rbsRange = ReadVec2(r);

            // 16. ColorBySpeedModule
            stage = "ColorBySpeedModule";
            bool colorBySpeedEnabled = r.ReadBoolean(); r.AlignStream();
            var cbsGradient = ReadMinMaxGradient(r);
            var cbsRange = ReadVec2(r);

            // 17. CollisionModule (GI 7.3.0 adds +4B inside CollisionModule)
            stage = "CollisionModule";
            bool colEnabled = r.ReadBoolean(); r.AlignStream();
            _ = r.ReadInt32(); _ = r.ReadInt32(); _ = r.ReadSingle();
            _ = r.ReadBoolean(); _ = r.ReadBoolean(); _ = r.ReadBoolean(); r.AlignStream();
            for (int i = 0; i < 6; i++) _ = ReadPPtrRaw(r);
            _ = ReadMinMaxCurve(r); _ = ReadMinMaxCurve(r); _ = ReadMinMaxCurve(r);
            _ = r.ReadSingle(); _ = r.ReadSingle(); _ = r.ReadSingle();
            _ = r.ReadUInt32(); _ = r.ReadInt32(); _ = r.ReadInt32(); _ = r.ReadSingle();
            _ = r.ReadBoolean(); _ = r.ReadBoolean(); _ = r.ReadBoolean(); r.AlignStream();
            _ = r.ReadInt32(); // GI 7.3.0 extra 4B in CollisionModule

            // 18. TriggerModule
            stage = "TriggerModule";
            bool trigEnabled = r.ReadBoolean(); r.AlignStream();
            for (int i = 0; i < 6; i++) _ = ReadPPtrRaw(r);
            _ = r.ReadInt32(); _ = r.ReadInt32(); _ = r.ReadInt32(); _ = r.ReadInt32();
            _ = r.ReadSingle();

            // 19. SubModule
            stage = "SubModule";
            bool subEnabled = r.ReadBoolean(); r.AlignStream();
            int subCount = r.ReadInt32();
            var subEmitters = new List<object>();
            for (int i = 0; i < subCount; i++)
            {
                var link = ReadPPtrRaw(r);
                int type = r.ReadInt32();
                int properties = r.ReadInt32();
                if (!subEnabled && link.PathID == 0) continue;
                string target = ComponentId(comp, link.FileID, link.PathID);
                if (subEnabled) stats.Links.Add((target, ClassIDType.ParticleSystem));
                subEmitters.Add(new { target, type, properties });
            }

            // 20. LightsModule
            stage = "LightsModule";
            bool lightsEnabled = r.ReadBoolean(); r.AlignStream();
            float lightRatio = r.ReadSingle();
            var lightPtr = ReadPPtrRaw(r);
            bool randomDistribution = r.ReadBoolean();
            bool useParticleColor = r.ReadBoolean();
            bool sizeAffectsRange = r.ReadBoolean();
            bool alphaAffectsIntensity = r.ReadBoolean();
            var rangeCurve = ReadMinMaxCurve(r);
            var intensityCurve = ReadMinMaxCurve(r);
            int maxLights = r.ReadInt32();
            string lightTarget = null;
            if (lightsEnabled)
            {
                lightTarget = ComponentId(comp, lightPtr.FileID, lightPtr.PathID);
                stats.Links.Add((lightTarget, ClassIDType.Light));
            }

            // 21. TrailModule
            stage = "TrailModule";
            bool trailsEnabled = r.ReadBoolean(); r.AlignStream();
            int trailMode = r.ReadInt32();
            float trailRatio = r.ReadSingle();
            var trailLifetime = ReadMinMaxCurve(r);
            float trailMinVertexDist = r.ReadSingle();
            int trailTexMode = r.ReadInt32();
            int trailRibbonCount = r.ReadInt32();
            bool trailWorldSpace = r.ReadBoolean();
            bool trailDieWithParticles = r.ReadBoolean();
            bool trailSizeAffectsWidth = r.ReadBoolean();
            bool trailSizeAffectsLifetime = r.ReadBoolean();
            bool trailInheritColor = r.ReadBoolean();
            bool trailGenLighting = r.ReadBoolean();
            bool trailSplitSub = r.ReadBoolean(); r.AlignStream();
            var trailColOverLife = ReadMinMaxGradient(r);
            var trailWidthOverTrail = ReadMinMaxCurve(r);
            var trailColOverTrail = ReadMinMaxGradient(r);
            // GI 7.3.0 TrailModule includes one additional MinMaxGradient (372B) + 8B tail flags.
            _ = ReadMinMaxGradient(r);
            _ = r.ReadInt32();
            _ = r.ReadInt32();

            // 22. CustomDataModule
            stage = "CustomDataModule";
            bool customEnabled = r.ReadBoolean(); r.AlignStream();
            int cdMode0 = r.ReadInt32();
            int cdCount0 = r.ReadInt32();
            var cdColor0 = ReadMinMaxGradient(r);
            var cdVec0 = new[] { ReadMinMaxCurve(r), ReadMinMaxCurve(r), ReadMinMaxCurve(r), ReadMinMaxCurve(r) };
            int cdMode1 = r.ReadInt32();
            int cdCount1 = r.ReadInt32();
            var cdColor1 = ReadMinMaxGradient(r);
            var cdVec1 = new[] { ReadMinMaxCurve(r), ReadMinMaxCurve(r), ReadMinMaxCurve(r), ReadMinMaxCurve(r) };

            // GI 7.3.0 fixed 440-byte custom tail module after CustomDataModule
            if (endPos - r.Position == 440)
                r.Position += 440;

            long remaining = endPos - r.Position;
            if (remaining == 0)
            {
                stats.ParticleSystemsExact++;
            }
            else
            {
                notes.Add($"[PS_DELTA] {nodeName}: remaining={remaining} bytes (total={r.byteSize}, maxP={maxNumParticles}, dur={lengthInSec})");
            }

            string componentId = ComponentId(comp, 0, comp.m_PathID);
            stats.Components.Add(componentId, ClassIDType.ParticleSystem);
            return new
            {
                componentId,
                playOnAwake,
                useRigidbodyForVelocity,
                duration = lengthInSec,
                loop = looping,
                prewarm,
                stopAction,
                useUnscaledTime,
                autoRandomSeed,
                randomSeed,
                startDelay,
                startLifetime,
                startSpeed,
                startSize3D = size3D,
                startSize,
                startSizeY = size3D ? startSizeY : null,
                startSizeZ = size3D ? startSizeZ : null,
                startRotation3D = rotation3D,
                startRotationX = rotation3D ? startRotationX : null,
                startRotationY = rotation3D ? startRotationY : null,
                startRotation,
                randomizeRotationDirection,
                startColor,
                gravityModifier,
                simulationSpace = moveWithTransform,
                simulationSpeed,
                scalingMode,
                maxParticles = maxNumParticles,
                emission = new { enabled = emissionEnabled, rateOverTime, rateOverDistance, bursts },
                shape = new
                {
                    enabled = shapeEnabled,
                    shapeType,
                    angle = shapeAngle,
                    length = shapeLength,
                    boxThickness,
                    radiusThickness,
                    donutRadius,
                    position = shapePos,
                    rotation = shapeRot,
                    scale = shapeScale,
                    placementMode,
                    meshMaterialIndex,
                    meshNormalOffset,
                    useMeshMaterialIndex,
                    useMeshColors,
                    meshSpawn,
                    shapeTailVector,
                    mesh = shapeMeshFile,
                    alignToDirection,
                    randomDirectionAmount,
                    sphericalDirectionAmount,
                    randomPositionAmount,
                    radius = shapeRadius,
                    arc = shapeArc
                },
                sizeOverLifetime = sizeEnabled ? new { enabled = true, separateAxes = sizeSeparateAxes, curve = sizeCurve, y = sizeSeparateAxes ? sizeY : null, z = sizeSeparateAxes ? sizeZ : null } : null,
                rotationOverLifetime = rotEnabled ? new { enabled = true, separateAxes = rotSeparateAxes, x = rotSeparateAxes ? rotX : null, y = rotSeparateAxes ? rotY : null, z = rotZ } : null,
                colorOverLifetime = colorEnabled ? new { enabled = true, gradient = colorGradient } : null,
                textureSheet = uvEnabled ? new { enabled = true, mode = uvMode, numTilesX = tilesX, numTilesY = tilesY, animationType, rowIndex, cycles, uvChannelMask, flipU, flipV, randomRow, frameOverTime, startFrame } : null,
                velocityOverLifetime = velEnabled ? new { enabled = true, space = velInWorldSpace ? 1 : 0, x = velX, y = velY, z = velZ, orbitalX, orbitalY, orbitalZ, orbitalOffsetX, orbitalOffsetY, orbitalOffsetZ, radial, speedModifier = velSpeedMod } : null,
                inheritVelocity = inheritVelEnabled ? new { enabled = true, mode = inheritVelMode, curve = inheritVelCurve } : null,
                forceOverLifetime = forceEnabled ? new { enabled = true, space = forceInWorldSpace ? 1 : 0, randomizePerFrame = forceRandomize, x = forceX, y = forceY, z = forceZ } : null,
                limitVelocityOverLifetime = clampVelEnabled ? new { enabled = true, separateAxes = clampSeparateAxis, space = clampInWorldSpace ? 1 : 0, dampen = clampDampen, drag = clampDrag, limit = clampMag, x = clampSeparateAxis ? clampX : null, y = clampSeparateAxis ? clampY : null, z = clampSeparateAxis ? clampZ : null } : null,
                noise = noiseEnabled ? new { enabled = true, separateAxes = noiseSeparate, strength = noiseStr, strengthY = noiseSeparate ? noiseStrY : null, strengthZ = noiseSeparate ? noiseStrZ : null, frequency = noiseFreq, damping = noiseDamping, octaves = noiseOctaves, octaveMultiplier = noiseOctaveMult, octaveScale = noiseOctaveScale, quality = noiseQuality, scrollSpeed = noiseScroll, remapEnabled = noiseRemapEnabled, positionAmount = noisePosAmt, rotationAmount = noiseRotAmt, sizeAmount = noiseSizeAmt } : null,
                sizeBySpeed = sizeBySpeedEnabled ? new { enabled = true, separateAxes = sbsSeparate, range = sbsRange, curve = sbsCurve, y = sbsSeparate ? sbsY : null, z = sbsSeparate ? sbsZ : null } : null,
                rotationBySpeed = rotBySpeedEnabled ? new { enabled = true, separateAxes = rbsSeparate, range = rbsRange, x = rbsSeparate ? rbsX : null, y = rbsSeparate ? rbsY : null, z = rbsZ } : null,
                colorBySpeed = colorBySpeedEnabled ? new { enabled = true, range = cbsRange, gradient = cbsGradient } : null,
                subEmitters = subEnabled || subEmitters.Count > 0 ? new { enabled = subEnabled, systems = subEmitters } : null,
                lights = lightsEnabled ? new
                {
                    enabled = true, target = lightTarget, ratio = lightRatio, randomDistribution,
                    useParticleColor, sizeAffectsRange, alphaAffectsIntensity, range = rangeCurve,
                    intensity = intensityCurve, maxLights
                } : null,
                trails = trailsEnabled ? new { enabled = true, mode = trailMode, ratio = trailRatio, lifetime = trailLifetime, minVertexDistance = trailMinVertexDist, textureMode = trailTexMode, ribbonCount = trailRibbonCount, worldSpace = trailWorldSpace, dieWithParticles = trailDieWithParticles, sizeAffectsWidth = trailSizeAffectsWidth, sizeAffectsLifetime = trailSizeAffectsLifetime, inheritParticleColor = trailInheritColor, generateLightingData = trailGenLighting, splitSubEmitterRibbons = trailSplitSub, colorOverLifetime = trailColOverLife, widthOverTrail = trailWidthOverTrail, colorOverTrail = trailColOverTrail } : null,
                customData = customEnabled ? new
                {
                    enabled = true,
                    stream0 = new { mode = cdMode0, vectorComponentCount = cdCount0, color = cdMode0 == 2 ? cdColor0 : null, vectors = cdMode0 == 1 ? cdVec0.Take(Math.Clamp(cdCount0, 0, 4)).ToArray() : null },
                    stream1 = new { mode = cdMode1, vectorComponentCount = cdCount1, color = cdMode1 == 2 ? cdColor1 : null, vectors = cdMode1 == 1 ? cdVec1.Take(Math.Clamp(cdCount1, 0, 4)).ToArray() : null }
                } : null,
                bytesRemaining = remaining
            };
        }
        catch (Exception ex)
        {
            long errOff = r.Position - r.byteStart;
            errors.Add($"[PS_ERR] {nodeName} stage={stage} offset={errOff}/{r.byteSize}: {ex.Message}");
            return null;
        }
        finally { r.Position = saved; }
    }

    private static float[] CompactChannel(float[] raw, int vertexCount, int targetWidth, out int sourceStride)
    {
        sourceStride = 0;
        if (raw == null || raw.Length == 0 || vertexCount <= 0) return null;
        if (raw.Length % vertexCount != 0) return null;
        sourceStride = raw.Length / vertexCount;
        if (sourceStride < targetWidth) return null;
        if (sourceStride == targetWidth) return raw;
        var dst = new float[vertexCount * targetWidth];
        for (int i = 0; i < vertexCount; i++)
            Array.Copy(raw, i * sourceStride, dst, i * targetWidth, targetWidth);
        return dst;
    }

    private static bool FloatArraysMatch(float[] expected, Newtonsoft.Json.Linq.JToken token, out string reason)
    {
        if (expected == null || expected.Length == 0)
        {
            if (token == null || token.Type == Newtonsoft.Json.Linq.JTokenType.Null ||
                (token is Newtonsoft.Json.Linq.JArray a && a.Count == 0))
            {
                reason = null;
                return true;
            }
            reason = "expected empty/null but found non-empty array";
            return false;
        }
        if (token is not Newtonsoft.Json.Linq.JArray arr)
        {
            reason = $"missing array (expected len={expected.Length})";
            return false;
        }
        if (arr.Count != expected.Length)
        {
            reason = $"length mismatch (expected {expected.Length}, actual {arr.Count})";
            return false;
        }
        for (int i = 0; i < expected.Length; i++)
        {
            float actual = (float)arr[i];
            float exp = expected[i];
            if (float.IsNaN(exp) || float.IsInfinity(exp))
            {
                reason = $"non-finite source value at [{i}]={exp}";
                return false;
            }
            float tol = MathF.Max(1e-5f, MathF.Abs(exp) * 1e-5f);
            if (MathF.Abs(actual - exp) > tol)
            {
                reason = $"value mismatch at [{i}]: expected {exp:R}, actual {actual:R}";
                return false;
            }
        }
        reason = null;
        return true;
    }

    private static string ExportParticleMeshObj(Mesh mesh, string outDir, ExportStats stats, List<string> errors)
    {
        var safeName = string.IsNullOrWhiteSpace(mesh.m_Name) ? $"Mesh_{mesh.m_PathID}" : mesh.m_Name;
        foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
        var fileName = safeName + ".obj";
        if (stats.ExportedMeshPathIds.TryGetValue(fileName, out var existingId))
        {
            if (existingId == mesh.m_PathID) return fileName;
            fileName = $"{safeName}_{mesh.m_PathID}.obj";
            if (stats.ExportedMeshPathIds.TryGetValue(fileName, out var existingDisambig) && existingDisambig == mesh.m_PathID)
                return fileName;
        }

        var fullPath = Path.Combine(outDir, fileName);
        var jsonPath = Path.ChangeExtension(fullPath, ".mesh.json");
        int vc = mesh.m_VertexCount;
        var positions = CompactChannel(mesh.m_Vertices, vc, 3, out int posStride);
        if (positions == null || vc <= 0)
        {
            errors.Add($"特效粒子网格顶点无效：{fileName} (vc={vc}, rawLen={mesh.m_Vertices?.Length ?? 0})");
            return fileName;
        }
        var normals = CompactChannel(mesh.m_Normals, vc, 3, out int normStride);
        var tangents = CompactChannel(mesh.m_Tangents, vc, 4, out int tanStride);
        var colors = CompactChannel(mesh.m_Colors, vc, 4, out int colStride);

        var rawUvs = new[] { mesh.m_UV0, mesh.m_UV1, mesh.m_UV2, mesh.m_UV3, mesh.m_UV4, mesh.m_UV5, mesh.m_UV6, mesh.m_UV7 };
        var uvStrides = new Dictionary<string, int>(StringComparer.Ordinal);
        var uvCompact2 = new float[8][];
        var uvFull = new float[8][];
        for (int ch = 0; ch < 8; ch++)
        {
            var raw = rawUvs[ch];
            if (raw is { Length: > 0 } && raw.Length % vc == 0)
            {
                int st = raw.Length / vc;
                uvStrides[$"uv{ch}"] = st;
                uvFull[ch] = raw;
                uvCompact2[ch] = CompactChannel(raw, vc, 2, out _);
            }
        }

        var indices = mesh.m_Indices?.Select(i => (int)i).ToArray() ?? Array.Empty<int>();
        var subMeshes = mesh.m_SubMeshes?.Select(s => new
        {
            firstByte = s.firstByte,
            indexCount = s.indexCount,
            topology = (int)s.topology,
            triangleCount = s.triangleCount,
            baseVertex = s.baseVertex,
            firstVertex = s.firstVertex,
            vertexCount = s.vertexCount
        }).ToArray() ?? Array.Empty<object>();

        // Preserve exact existing .mesh.json keys (positions, normals, uv0, uv1, colors, indices)
        // for ReadParticleMesh compatibility, while additively retaining tangents, uv2..uv7,
        // full-width UV channels (when stride > 2), uvStrides, vertexCount, and subMeshes.
        var payload = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["vertexCount"] = vc,
            ["positions"] = positions,
            ["normals"] = normals,
            ["tangents"] = tangents,
            ["uv0"] = uvCompact2[0],
            ["uv1"] = uvCompact2[1],
            ["colors"] = colors,
            ["indices"] = indices,
            ["subMeshes"] = subMeshes,
            ["uvStrides"] = uvStrides
        };
        for (int ch = 2; ch < 8; ch++)
            if (uvFull[ch] != null) payload[$"uv{ch}"] = uvFull[ch];
        if (uvFull[0] != null && uvStrides.GetValueOrDefault("uv0") > 2) payload["uv0Full"] = uvFull[0];
        if (uvFull[1] != null && uvStrides.GetValueOrDefault("uv1") > 2) payload["uv1Full"] = uvFull[1];
        if (posStride > 3) payload["positionsFull"] = mesh.m_Vertices;

        File.WriteAllText(jsonPath, JsonConvert.SerializeObject(payload));

        // Write companion OBJ for inspection / fallback tools.
        using (var sw = new StreamWriter(fullPath))
        {
            sw.WriteLine($"# Particle Mesh {safeName}");
            for (int i = 0; i < vc; i++)
                sw.WriteLine(FormattableString.Invariant($"v {-positions[i * 3]:R} {positions[i * 3 + 1]:R} {positions[i * 3 + 2]:R}"));
            if (uvCompact2[0] != null)
                for (int i = 0; i < vc; i++)
                    sw.WriteLine(FormattableString.Invariant($"vt {uvCompact2[0][i * 2]:R} {uvCompact2[0][i * 2 + 1]:R}"));
            if (normals != null)
                for (int i = 0; i < vc; i++)
                    sw.WriteLine(FormattableString.Invariant($"vn {-normals[i * 3]:R} {normals[i * 3 + 1]:R} {normals[i * 3 + 2]:R}"));
            bool hasUv = uvCompact2[0] != null;
            bool hasN = normals != null;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int a = indices[i] + 1;
                int b = indices[i + 1] + 1;
                int c = indices[i + 2] + 1;
                if (hasUv && hasN) sw.WriteLine($"f {a}/{a}/{a} {c}/{c}/{c} {b}/{b}/{b}");
                else if (hasUv) sw.WriteLine($"f {a}/{a} {c}/{c} {b}/{b}");
                else sw.WriteLine($"f {a} {c} {b}");
            }
        }

        // Strict round-trip verification of exported .mesh.json directly against live AnimeStudio.Mesh.
        bool verified = VerifyExportedParticleMesh(
            fileName, jsonPath, fullPath, vc, positions, normals, tangents, colors,
            uvCompact2, uvFull, uvStrides, indices, mesh.m_SubMeshes, errors);

        stats.ExportedMeshPathIds[fileName] = mesh.m_PathID;
        stats.MeshAudits.Add(new MeshAuditRecord
        {
            File = fileName,
            MeshName = mesh.m_Name ?? safeName,
            PathID = mesh.m_PathID,
            VertexCount = vc,
            IndexCount = indices.Length,
            SubMeshCount = mesh.m_SubMeshes?.Count ?? 0,
            PositionStride = posStride,
            NormalStride = normStride,
            HasNormals = normals != null,
            HasTangents = tangents != null,
            HasColors = colors != null,
            UvStrides = uvStrides,
            BlendShapeCount = mesh.m_Shapes?.channels?.Count ?? 0,
            HasSkin = mesh.m_Skin is { Count: > 0 },
            Verified = verified
        });
        return fileName;
    }

    private static bool VerifyExportedParticleMesh(
        string fileName,
        string jsonPath,
        string objPath,
        int vc,
        float[] positions,
        float[] normals,
        float[] tangents,
        float[] colors,
        float[][] uvCompact2,
        float[][] uvFull,
        Dictionary<string, int> uvStrides,
        int[] indices,
        List<SubMesh> subMeshes,
        List<string> errors)
    {
        if (!File.Exists(jsonPath) || !File.Exists(objPath) || new FileInfo(objPath).Length == 0)
        {
            errors.Add($"特效粒子网格导出缺失：{fileName}");
            return false;
        }
        try
        {
            var doc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(jsonPath));
            var fail = new List<string>();
            if ((int?)doc["vertexCount"] != vc) fail.Add($"vertexCount({doc["vertexCount"]}!={vc})");
            if (!FloatArraysMatch(positions, doc["positions"], out var r)) fail.Add("positions:" + r);
            if (!FloatArraysMatch(normals, doc["normals"], out r)) fail.Add("normals:" + r);
            if (!FloatArraysMatch(tangents, doc["tangents"], out r)) fail.Add("tangents:" + r);
            if (!FloatArraysMatch(colors, doc["colors"], out r)) fail.Add("colors:" + r);
            if (!FloatArraysMatch(uvCompact2[0], doc["uv0"], out r)) fail.Add("uv0:" + r);
            if (!FloatArraysMatch(uvCompact2[1], doc["uv1"], out r)) fail.Add("uv1:" + r);
            if (uvFull[0] != null && uvStrides.GetValueOrDefault("uv0") > 2 && !FloatArraysMatch(uvFull[0], doc["uv0Full"], out r))
                fail.Add("uv0Full:" + r);
            if (uvFull[1] != null && uvStrides.GetValueOrDefault("uv1") > 2 && !FloatArraysMatch(uvFull[1], doc["uv1Full"], out r))
                fail.Add("uv1Full:" + r);
            for (int ch = 2; ch < 8; ch++)
            {
                if (!FloatArraysMatch(uvFull[ch], doc[$"uv{ch}"], out r))
                    fail.Add($"uv{ch}:" + r);
            }

            if (doc["indices"] is not Newtonsoft.Json.Linq.JArray idxArr || idxArr.Count != indices.Length)
            {
                fail.Add($"indices count mismatch");
            }
            else
            {
                for (int i = 0; i < indices.Length; i++)
                {
                    int actual = (int)idxArr[i];
                    if (actual != indices[i] || actual < 0 || actual >= vc)
                    {
                        fail.Add($"indices[{i}] mismatch ({actual}!={indices[i]}, vc={vc})");
                        break;
                    }
                }
            }

            int expectedSubCount = subMeshes?.Count ?? 0;
            if (doc["subMeshes"] is not Newtonsoft.Json.Linq.JArray smArr || smArr.Count != expectedSubCount)
            {
                fail.Add($"subMeshes count mismatch");
            }
            else
            {
                for (int i = 0; i < expectedSubCount; i++)
                {
                    var sm = subMeshes[i];
                    var jsm = smArr[i] as Newtonsoft.Json.Linq.JObject;
                    if (jsm == null || (uint)jsm["firstByte"] != sm.firstByte || (uint)jsm["indexCount"] != sm.indexCount ||
                        (int)jsm["topology"] != (int)sm.topology || (uint)jsm["baseVertex"] != sm.baseVertex)
                    {
                        fail.Add($"subMesh[{i}] mismatch");
                        break;
                    }
                }
            }

            if (fail.Count > 0)
            {
                errors.Add($"特效粒子网格校验失败 {fileName}：{string.Join("; ", fail)}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            errors.Add($"特效粒子网格校验异常 {fileName}：{ex.Message}");
            return false;
        }
    }
}
