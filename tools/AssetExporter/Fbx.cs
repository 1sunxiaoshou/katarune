using System.IO.Compression;
using System.Text;

// Only read the model/material connections and per-polygon indices of binary FBX.
internal record Fbx(string Model, string[] Materials, int[] Polygons)
{
    public static Fbx[] Read(string path)
    {
        using var file = File.OpenRead(path);
        using var r = new BinaryReader(file);
        if (!r.ReadBytes(23).AsSpan().SequenceEqual("Kaydara FBX Binary  \0\x1a\0"u8))
            throw new InvalidDataException("仅支持二进制 FBX。");
        bool wide = r.ReadUInt32() >= 7500;
        long Size() => wide ? r.ReadInt64() : r.ReadUInt32();
        var models = new Dictionary<long, string>();
        var materials = new Dictionary<long, string>();
        var groups = new Dictionary<long, int[]>();
        var links = new List<(long Child, long Parent)>();

        void Expect(char type)
        {
            if (r.ReadByte() != type) throw new InvalidDataException("FBX 属性类型不支持。");
        }
        long Id() { Expect('L'); return r.ReadInt64(); }
        string Text()
        {
            Expect('S');
            int size = r.ReadInt32();
            if (size is < 0 or > 1048576) throw new InvalidDataException("FBX 字符串长度异常。");
            return Encoding.UTF8.GetString(r.ReadBytes(size)).Split('\0')[0];
        }
        int[] Indices()
        {
            Expect('i');
            int count = r.ReadInt32(), encoding = r.ReadInt32(), size = r.ReadInt32();
            if (count is < 0 or > 10000000 || encoding is < 0 or > 1 || size < 0 || size > file.Length - file.Position)
                throw new InvalidDataException("FBX 材质索引异常。");
            var data = new int[count];
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan());
            if (encoding == 0) file.ReadExactly(bytes);
            else
            {
                using var z = new ZLibStream(file, CompressionMode.Decompress, leaveOpen: true);
                z.ReadExactly(bytes);
            }
            return data;
        }

        void Visit(long limit, string parent, long mesh = 0)
        {
            while (file.Position < limit)
            {
                long end = Size();
                Size();
                long bytes = Size();
                string key = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                if (end == 0) return;
                if (end > limit || end < file.Position || bytes < 0 || bytes > end - file.Position)
                    throw new InvalidDataException("FBX 节点越界。");
                long children = file.Position + bytes;
                if (parent == "" && key is "Objects" or "Connections")
                {
                    file.Position = children;
                    Visit(end, key);
                }
                else if (parent == "Objects" && key is "Material" or "Model")
                    (key == "Material" ? materials : models).Add(Id(), Text());
                else if (parent == "Objects" && key == "Geometry")
                {
                    long id = Id();
                    Text();
                    if (Text() == "Mesh")
                    {
                        groups.Add(id, []);
                        file.Position = children;
                        Visit(end, key, id);
                    }
                }
                else if (parent == "Geometry" && key == "LayerElementMaterial")
                {
                    file.Position = children;
                    Visit(end, key, mesh);
                }
                else if (parent == "LayerElementMaterial" && key == "Materials")
                    groups[mesh] = Indices();
                else if (parent == "Connections" && key == "C" && Text() == "OO")
                    links.Add((Id(), Id()));
                file.Position = end;
            }
        }
        Visit(file.Length, "");
        var byModel = links.ToLookup(x => x.Parent, x => x.Child);
        return [.. links.Where(x => groups.ContainsKey(x.Child) && models.ContainsKey(x.Parent))
            .Select(x => new Fbx(models[x.Parent], byModel[x.Parent].Where(materials.ContainsKey)
                .Select(id => materials[id]).ToArray(), groups[x.Child]))];
    }
}
