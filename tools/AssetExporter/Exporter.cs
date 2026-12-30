using System.Collections;
using System.Text.Json;
using AnimeStudio;
using Asset = AnimeStudio.Object;

public static class Exporter
{
    // Can also be called directly on the files already loaded by an extraction job.
    public static int Run(IReadOnlyList<SerializedFile> files, string output, string fbxPath = null)
    {
        if (File.Exists(output) || Directory.Exists(output)) throw new InvalidDataException("请指定尚不存在的输出目录。");
        var reference = fbxPath == null ? null : Fbx.Read(fbxPath);
        var objects = files.SelectMany(f => f.Objects).ToArray();
        var renderers = objects.OfType<Renderer>().Where(r => r is SkinnedMeshRenderer or MeshRenderer).ToArray();
        if (renderers.Length == 0) throw new InvalidDataException("没有读到模型渲染器，请检查输入资源和依赖。");
        var errors = new List<string>();
        var differences = new List<string>();
        var notes = new List<string>();
        var json = new JsonSerializerOptions {
            IncludeFields = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        foreach (var obj in objects)
            if (obj.type is (ClassIDType.MeshRenderer or ClassIDType.SkinnedMeshRenderer) && obj is not Renderer)
                errors.Add($"无法解析 {obj.type} ({obj.m_PathID})");
        var fileIds = files.Select((f, i) => (f, i)).ToDictionary(x => x.f, x => x.i);
        string Key(Asset o) => $"{fileIds[o.assetsFile]}_{o.m_PathID}";
        var written = new HashSet<string>();
        Directory.CreateDirectory(output);
        void Save(string name, object value, bool pretty = false)
        {
            using var stream = File.Open(Path.Combine(output, name), FileMode.CreateNew);
            JsonSerializer.Serialize(stream, value, pretty ? new(json) { WriteIndented = true } : json);
        }

        // The pair (source file, fileID) identifies an external file. Preserve it
        // even on failed lookups. PathIDs are strings to avoid JS precision loss.
        object Ref<T>(PPtr<T> ptr, string label, bool required = false) where T : Asset
        {
            bool missing = ptr == null || ptr.m_PathID == 0;
            T target = null;
            if (!missing) ptr.TryGet(out target);
            if (target == null && (!missing || required))
                errors.Add($"{label} 引用缺失 (file={ptr?.m_FileID}, id={ptr?.m_PathID})");
            var name = target is Transform t && t.m_GameObject.TryGet(out var node) ? node.m_Name : target?.Name;
            return new { fileID = ptr?.m_FileID, pathID = ptr?.m_PathID.ToString(),
                key = target == null ? null : Key(target), name };
        }

        void SaveMesh(Mesh mesh)
        {
            if (!written.Add(Key(mesh))) return;
            var indices = mesh.m_Indices;
            if (mesh.m_VertexCount <= 0 || mesh.m_Vertices?.Length != mesh.m_VertexCount * 3 ||
                indices == null || indices.Any(i => i >= mesh.m_VertexCount) ||
                mesh.m_SubMeshes.Sum(s => (long)s.indexCount) != indices.Count ||
                mesh.m_SubMeshes.Any(s => s.topology != GfxPrimitiveType.Triangles || s.indexCount % 3 != 0))
                errors.Add($"{mesh.Name} 顶点、三角面索引或子网格范围异常");
            Save(Key(mesh) + ".mesh.json", new {
                mesh.Name, mesh.m_VertexCount, mesh.m_Vertices, mesh.m_Normals, mesh.m_Tangents, mesh.m_Colors,
                mesh.m_UV0, mesh.m_UV1, mesh.m_UV2, mesh.m_UV3, mesh.m_UV4, mesh.m_UV5, mesh.m_UV6, mesh.m_UV7,
                mesh.m_SubMeshes, mesh.m_Indices, mesh.m_BindPose, mesh.m_BoneNameHashes, mesh.m_Skin, mesh.m_Shapes
            });
        }

        void SaveMaterial(Material mat)
        {
            if (!written.Add(Key(mat))) return;
            var props = mat.m_SavedProperties;
            var tree = mat.ToType();
            var textures = props.m_TexEnvs.Select(pair => {
                var env = pair.Value;
                var ptr = env.m_Texture;
                var link = Ref(ptr, $"{mat.Name}.{pair.Key}");
                if (ptr != null && ptr.TryGet(out var asset) && written.Add(Key(asset)))
                {
                    if (asset is Texture2D tex && tex.image_data?.Size > 0)
                    {
                        string id = Key(tex);
                        var info = tex.ToType();
                        var data = tex.image_data.GetData();
                        if (data == null || data.Length != tex.image_data.Size)
                            errors.Add($"{mat.Name}.{pair.Key} 纹理数据不完整");
                        else File.WriteAllBytes(Path.Combine(output, id + ".tex"), data);
                        Save(id + ".texture.json", new {
                            tex.Name, tex.m_Width, tex.m_Height, tex.m_MipCount,
                            format = tex.m_TextureFormat.ToString(), tex.m_TextureSettings, bytes = data?.Length,
                            m_ColorSpace = info?["m_ColorSpace"], m_ImageCount = info?["m_ImageCount"]
                        });
                    }
                    else errors.Add($"{mat.Name}.{pair.Key} 纹理未导出 ({asset.type})");
                }
                return new { slot = pair.Key, texture = link, env.m_Scale, env.m_Offset };
            }).ToArray();
            Save(Key(mat) + ".material.json", new {
                mat.Name, shader = Ref(mat.m_Shader, mat.Name + ".shader", true),
                textures, props.m_Floats, props.m_Ints, props.m_Colors,
                keywords = tree?["m_ValidKeywords"] ?? tree?["m_ShaderKeywords"],
                disabled = tree?["disabledShaderPasses"], queue = tree?["m_CustomRenderQueue"]
            });
        }

        var nodes = objects.OfType<Transform>().Select(t => new {
            key = Key(t), owner = Ref(t.m_GameObject, "Transform.gameObject", true),
            active = t.m_GameObject.TryGet(out var owner) ? owner.ToType()?["m_IsActive"] : null,
            parent = Ref(t.m_Father, Key(t) + ".parent"),
            t.m_LocalPosition, t.m_LocalRotation, t.m_LocalScale
        }).ToArray();
        var rows = new List<object>();
        var names = new HashSet<string>();
        foreach (var r in renderers)
        {
            r.m_GameObject.TryGet(out var go);
            string name = go?.m_Name ?? Key(r);
            names.Add(name);
            if (go?.m_Transform == null) errors.Add($"{name} 缺少所属节点");
            var skin = r as SkinnedMeshRenderer;
            var ptr = skin?.m_Mesh ?? go?.m_MeshFilter?.m_Mesh;
            var link = Ref(ptr, name + ".mesh", true);
            var slots = r.m_Materials.Select((p, i) => Ref(p, $"{name}.materials[{i}]", true)).ToArray();
            foreach (var p in r.m_Materials)
                if (p != null && p.TryGet(out var mat)) SaveMaterial(mat);
            int[] counts = [];
            if (ptr != null && ptr.TryGet(out var mesh))
            {
                SaveMesh(mesh);
                counts = [.. mesh.m_SubMeshes.Select(s => (int)s.indexCount / 3)];
                if (slots.Length < counts.Length) errors.Add($"{name} 有 {counts.Length} 个子网格但仅 {slots.Length} 个材质槽");
                if (slots.Length > counts.Length) notes.Add($"{name} 有额外材质层，已保留全部 {slots.Length} 个槽");
                if (skin?.m_Bones?.Count > 0 && skin.m_Bones.Count != mesh.m_BindPose?.Length)
                    errors.Add($"{name} 骨骼与绑定矩阵数量不符");
                if (reference != null)
                    CheckFbx(name, counts, r.m_Materials.Select(p => p != null && p.TryGet(out var m) ? m.Name : null).ToArray(), reference, differences);
            }
            var tree = r.ToType();
            var root = skin?.m_RootBone;
            // Some reader versions expose rootBone only through the serialized type tree.
            if (skin != null && root == null && tree?["m_RootBone"] is IDictionary bone)
                root = new PPtr<Transform>(Convert.ToInt32(bone["m_FileID"]), Convert.ToInt64(bone["m_PathID"]), r.assetsFile);
            rows.Add(new {
                key = Key(r), name, enabled = tree?["m_Enabled"], transform = go?.m_Transform == null ? null : Key(go.m_Transform),
                mesh = link, triangles = counts, materials = slots, rootBone = Ref(root, name + ".rootBone"),
                bones = skin?.m_Bones?.Select((b, i) => Ref(b, $"{name}.bones[{i}]", true)).ToArray(),
                blendShapeWeights = skin?.m_BlendShapeWeights, bounds = tree?["m_AABB"]
            });
        }

        if (reference != null)
            foreach (var other in reference.Where(f => !names.Contains(f.Model)))
                notes.Add($"仅 FBX 包含网格 {other.Model}");
        Save("scene.json", new {
            files = files.Select((f, i) => new { id = i, name = Path.GetFileName(f.fileName), f.unityVersion,
                externals = f.m_Externals.Select((e, n) => new { fileID = n + 1, name = Path.GetFileName(e.fileName) }) }),
            transforms = nodes, renderers = rows
        }, true);
        Save("report.json", new { renderers = rows.Count, transforms = nodes.Length, checkedFbx = reference != null, errors, differences, notes }, true);
        Console.WriteLine($"导出 {rows.Count} 个渲染器、{nodes.Length} 个变换节点。资源问题 {errors.Count}，FBX 差异 {differences.Count}。");
        foreach (var msg in errors.Concat(differences).Concat(notes).Take(10)) Console.WriteLine(msg);
        return errors.Count + differences.Count == 0 ? 0 : 2;
    }

    internal static void CheckFbx(string name, int[] counts, string[] slots, Fbx[] reference, List<string> errors)
    {
        var matches = reference.Where(f => f.Model == name).ToArray();
        if (matches.Length != 1)
        {
            errors.Add($"{name} 在 FBX 中匹配到 {matches.Length} 个网格，无法唯一比对");
            return;
        }
        var fbx = matches[0];
        var expectedSlots = slots.Length > counts.Length ? slots[..counts.Length] : slots;
        if (!expectedSlots.SequenceEqual(fbx.Materials))
            errors.Add($"{name} 材质槽不一致。源 [{string.Join(", ", expectedSlots)}]，FBX [{string.Join(", ", fbx.Materials)}]");
        if (fbx.Polygons.Length != counts.Sum())
        {
            errors.Add($"{name} 源 {counts.Sum()} 面，FBX 有 {fbx.Polygons.Length} 条逐面材质记录");
            return;
        }
        // Compare by slot when possible, otherwise align by material name.
        var totals = fbx.Polygons.CountBy(slot => slot).ToDictionary();
        for (int i = 0; i < Math.Min(counts.Length, slots.Length); i++)
        {
            int slot = i < fbx.Materials.Length && fbx.Materials[i] == slots[i] ? i : Array.IndexOf(fbx.Materials, slots[i]);
            int actual = slot < 0 ? 0 : totals.GetValueOrDefault(slot);
            if (actual != counts[i]) errors.Add($"{name}[{i}] {slots[i]} 源 {counts[i]} 面，FBX {actual} 面（{actual - counts[i]:+0;-0;0}）");
        }
    }
}
