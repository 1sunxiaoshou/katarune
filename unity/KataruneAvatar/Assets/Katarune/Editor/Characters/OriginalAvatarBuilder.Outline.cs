using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        // FBX contains the authored outline directions in LayerElementTangent without
        // binormals. Unity's Import option drops both, and MikkTSpace computes UV tangents.
        internal static void PreserveFbxOrder(ModelImporter importer)
        {
            importer.importTangents = ModelImporterTangents.None;
            importer.weldVertices = false;
            importer.optimizeMeshPolygons = false;
            importer.optimizeMeshVertices = false;
        }

        internal static void RestoreFbxAttributes(IEnumerable<Renderer> renderers, string path, string scratch)
        {
            static Mesh SharedMesh(Renderer r) => r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            static bool Outline(Renderer r) => r.sharedMaterials.Any(m => m && m.shader &&
                m.shader.name is NativeToonStudy.ToonShader or NativeToonStudy.NeferShadowShader or NativeToonStudy.NicoleShadowShader);
            var targets = renderers.Where(r => r is SkinnedMeshRenderer || r is MeshRenderer && Outline(r)).ToArray();
            if (targets.Length == 0 || !File.Exists(path) || !path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) return;
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            // A previously generated rig may have already welded distinct control points.
            // Reimport only a build-local copy. Never change its prefab or import settings.
            if (importer.importTangents != ModelImporterTangents.None || importer.weldVertices ||
                importer.optimizeMeshPolygons || importer.optimizeMeshVertices)
                path = ImportPropAsset(Path.GetFullPath(path), scratch, "OutlineModel.fbx", isModel: true);
            var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToLookup(m => m.name);
            int index = 0;
            var repeated = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (var entry in ReadFbxGeometry(path))
            {
                var matches = targets.Where(r => SharedMesh(r)?.name == entry.name).ToArray();
                bool outline = entry.tangents != null && matches.Any(Outline);
                var skin = matches.OfType<SkinnedMeshRenderer>().FirstOrDefault();
                bool weights = skin && entry.clusters.Any(c => c.weights.Any(w => w is > 0 and < 0.001));
                if (!outline && !weights) continue;
                // The same static mesh may be referenced by several nodes with
                // the same name. Keep each node's own UVs, colors and normals.
                bool duplicate = meshes[entry.name].Skip(1).Any();
                if (duplicate && !repeated.TryAdd(entry.name, entry.tangents))
                {
                    if (weights || !repeated[entry.name].SequenceEqual(entry.tangents))
                        throw new InvalidDataException("Ambiguous FBX mesh: " + entry.name);
                    continue;
                }
                foreach (var target in matches)
                {
                    var current = SharedMesh(target);
                    var source = duplicate ? current : meshes[entry.name].SingleOrDefault();
                    if (!source) throw new InvalidDataException("Missing FBX mesh: " + entry.name);
                    var controls = MatchControlPoints(entry.name, source.vertices, source.triangles, entry.vertices, entry.polygons);
                    var mesh = Object.Instantiate(source);
                    if (outline) mesh.tangents = ControlTangents(entry.name, controls, entry.vertices.Length, entry.tangents);
                    if (weights) RestoreSkinWeights(mesh, skin.bones, controls, entry.clusters);
                    // A repeated material may already have been split back into its original ranges.
                    if (mesh.subMeshCount == 1 && current.subMeshCount > 1 && mesh.triangles.SequenceEqual(current.triangles))
                    {
                        mesh.subMeshCount = current.subMeshCount;
                        for (int i = 0; i < mesh.subMeshCount; i++) mesh.SetSubMesh(i, current.GetSubMesh(i));
                    }
                    if (mesh.subMeshCount != current.subMeshCount || !mesh.bindposes.SequenceEqual(current.bindposes) ||
                        mesh.blendShapeCount != current.blendShapeCount)
                        throw new InvalidDataException("FBX import changed mesh layout: " + current.name);
                    if (target is SkinnedMeshRenderer skinned) skinned.sharedMesh = mesh;
                    else target.GetComponent<MeshFilter>().sharedMesh = mesh;
                    AssetDatabase.CreateAsset(mesh, $"{scratch}/Outline-{index++}.asset");
                    // CreateAsset assigns the temporary filename. UV sidecars use the original mesh name.
                    mesh.name = source.name;
                    EditorUtility.SetDirty(mesh);
                }
            }
        }

        // UV seams can share a position and UV but have different directions. Follow
        // polygon corners, accounting for Unity's X reflection and reversed winding.
        internal static Vector4[] MatchOutlineTangents(string name, Vector3[] positions, int[] triangles,
            double[] vertices, int[] polygons, double[] tangents) =>
            ControlTangents(name, MatchControlPoints(name, positions, triangles, vertices, polygons), vertices.Length, tangents);

        private static int[] MatchControlPoints(string name, Vector3[] positions, int[] triangles,
            double[] vertices, int[] polygons)
        {
            if (vertices == null || polygons == null || vertices.Length % 3 != 0 ||
                polygons.Length != triangles.Length || triangles.Length % 3 != 0)
                throw new InvalidDataException("Incomplete FBX geometry: " + name);
            var controls = Enumerable.Repeat(-1, positions.Length).ToArray();
            for (int i = 0; i < triangles.Length; i++)
            {
                int control = i % 3 == 0 ? polygons[i] : i % 3 == 1 ? ~polygons[i + 1] : polygons[i - 1];
                if ((uint)control >= vertices.Length / 3u) throw new InvalidDataException("FBX control point: " + name);
                int j = control * 3, index = triangles[i];
                var position = new Vector3(-(float)vertices[j], (float)vertices[j + 1], (float)vertices[j + 2]);
                if (!positions[index].Equals(position) || controls[index] != -1 && controls[index] != control)
                    throw new InvalidDataException($"FBX vertex mismatch: {name} at polygon corner {i}");
                controls[index] = control;
            }
            if (controls.Contains(-1)) throw new InvalidDataException("Unmatched FBX vertices: " + name);
            return controls;
        }

        private static Vector4[] ControlTangents(string name, int[] controls, int length, double[] tangents)
        {
            if (tangents == null || tangents.Length != length)
                throw new InvalidDataException("Incomplete outline geometry: " + name);
            var output = new Vector4[controls.Length];
            for (int i = 0; i < controls.Length; i++)
            {
                int j = controls[i] * 3;
                output[i] = new Vector4(-(float)tangents[j], (float)tangents[j + 1], (float)tangents[j + 2], 0);
                if (!float.IsFinite(output[i].sqrMagnitude)) throw new InvalidDataException("Invalid outline tangent: " + name);
            }
            return output;
        }

        // ModelImporter clamps minBoneWeight to 0.001. Rebuild only affected
        // control points from the FBX skin clusters, including the larger weights
        // that the importer renormalized when dropping a small influence.
        private static void RestoreSkinWeights(Mesh mesh, Transform[] bones, int[] controls,
            List<(string bone, int[] indices, double[] weights)> clusters)
        {
            var affected = new Dictionary<int, List<(int bone, float weight)>>();
            foreach (var (_, indices, weights) in clusters)
                for (int i = 0; i < weights.Length; i++)
                    if (weights[i] is > 0 and < 0.001)
                        affected.TryAdd(indices[i], new List<(int, float)>(4));
            if (affected.Count == 0) return;

            foreach (var (bone, indices, weights) in clusters)
            {
                int id = Array.FindIndex(bones, t => t && t.name == bone);
                if (id < 0 || Array.FindLastIndex(bones, t => t && t.name == bone) != id)
                    throw new InvalidDataException($"FBX 蒙皮骨骼无法唯一匹配：{mesh.name}/{bone}");
                for (int i = 0; i < weights.Length; i++)
                    if (weights[i] > 0 && affected.TryGetValue(indices[i], out var row))
                        row.Add((id, (float)weights[i]));
            }
            var output = mesh.boneWeights;
            if (output.Length != controls.Length)
                throw new InvalidDataException("FBX 蒙皮顶点数不匹配：" + mesh.name);
            for (int i = 0; i < controls.Length; i++)
            {
                if (!affected.TryGetValue(controls[i], out var row)) continue;
                if (row.Count > 4 || row.Any(v => !float.IsFinite(v.weight)))
                    throw new InvalidDataException("FBX 蒙皮权重无效：" + mesh.name);
                row.Sort((a, b) => b.weight.CompareTo(a.weight));
                var w = new BoneWeight { boneIndex0 = row[0].bone, weight0 = row[0].weight };
                if (row.Count > 1) { w.boneIndex1 = row[1].bone; w.weight1 = row[1].weight; }
                if (row.Count > 2) { w.boneIndex2 = row[2].bone; w.weight2 = row[2].weight; }
                if (row.Count > 3) { w.boneIndex3 = row[3].bone; w.weight3 = row[3].weight; }
                output[i] = w;
            }
            mesh.boneWeights = output;
        }

        // Skin -> geometry, cluster -> skin and bone -> cluster are FBX object connections.
        static IEnumerable<(string name, double[] vertices, int[] polygons, double[] tangents,
            List<(string bone, int[] indices, double[] weights)> clusters)> ReadFbxGeometry(string path)
        {
            using var file = File.OpenRead(path);
            using var reader = new BinaryReader(file);
            if (Encoding.ASCII.GetString(reader.ReadBytes(23)) != "Kaydara FBX Binary  \0\u001a\0") yield break;
            bool wide = reader.ReadUInt32() >= 7500;
            long Size() => wide ? reader.ReadInt64() : reader.ReadUInt32();
            void Expect(char code)
            {
                if (reader.ReadByte() != code) throw new InvalidDataException("Unexpected FBX property type");
            }
            string Text()
            {
                Expect('S');
                int n = reader.ReadInt32();
                if (n is < 0 or > 1048576) throw new InvalidDataException("Invalid FBX string");
                return Encoding.UTF8.GetString(reader.ReadBytes(n)).Split('\0')[0];
            }
            T[] ArrayData<T>(char code, int stride) where T : struct
            {
                Expect(code);
                int count = reader.ReadInt32(), encoding = reader.ReadInt32(), size = reader.ReadInt32();
                if (count is < 0 or > 10000000 || size < 0 || size > file.Length - file.Position ||
                    (encoding == 0 ? size != count * stride : encoding != 1 || size < 6))
                    throw new InvalidDataException("Invalid FBX array");
                var values = new T[count];
                var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan());
                // FBX encoding 1 wraps DEFLATE in zlib (two header bytes and Adler-32).
                using var compressed = encoding == 1 ? new MemoryStream(reader.ReadBytes(size), 2, size - 6) : null;
                using var inflater = compressed != null ? new DeflateStream(compressed, CompressionMode.Decompress) : null;
                Stream stream = inflater != null ? (Stream)inflater : file;
                while (!bytes.IsEmpty)
                {
                    int read = stream.Read(bytes);
                    if (read == 0) throw new EndOfStreamException("Truncated FBX array");
                    bytes = bytes.Slice(read);
                }
                return values;
            }

            IEnumerable<(string key, long children, long end)> Nodes(long limit)
            {
                while (file.Position < limit)
                {
                    long end = Size();
                    if (end == 0) yield break;
                    Size();
                    long length = Size();
                    string key = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
                    if (end > limit || length < 0 || length > end - file.Position)
                        throw new InvalidDataException("Invalid FBX node");
                    yield return (key, file.Position + length, end);
                    file.Position = end;
                }
            }

            var geometry = new List<(long id, string name, double[] vertices, int[] polygons, double[] tangents)>();
            var models = new Dictionary<long, string>();
            var clusters = new Dictionary<long, (int[] indices, double[] weights)>();
            var links = new List<(long child, long parent)>();
            long Id() { Expect('L'); return reader.ReadInt64(); }
            foreach (var section in Nodes(file.Length))
            {
                file.Position = section.children;
                if (section.key == "Connections")
                {
                    foreach (var link in Nodes(section.end))
                        if (link.key == "C" && Text() == "OO") links.Add((Id(), Id()));
                    continue;
                }
                if (section.key != "Objects") continue;
                foreach (var item in Nodes(section.end))
                {
                    if (item.key == "Model") { models.Add(Id(), Text()); continue; }
                    if (item.key is not ("Geometry" or "Deformer")) continue;
                    long id = Id();
                    string name = Text(), type = Text();
                    file.Position = item.children;
                    if (type == "Cluster")
                    {
                        int[] indices = null;
                        double[] weights = null;
                        foreach (var attr in Nodes(item.end))
                        {
                            if (attr.key == "Indexes") indices = ArrayData<int>('i', 4);
                            if (attr.key == "Weights") weights = ArrayData<double>('d', 8);
                        }
                        if (indices?.Length != weights?.Length) throw new InvalidDataException("Invalid skin cluster: " + name);
                        if (indices != null) clusters.Add(id, (indices, weights));
                        continue;
                    }
                    if (type != "Mesh") continue;
                    double[] vertices = null, tangents = null;
                    int[] polygons = null;
                    foreach (var attr in Nodes(item.end))
                    {
                        if (attr.key == "Vertices") vertices = ArrayData<double>('d', 8);
                        if (attr.key == "PolygonVertexIndex") polygons = ArrayData<int>('i', 4);
                        if (attr.key != "LayerElementTangent") continue;
                        file.Position = attr.children;
                        foreach (var field in Nodes(attr.end))
                        {
                            if (field.key == "MappingInformationType" && Text() != "ByVertice" ||
                                field.key == "ReferenceInformationType" && Text() != "Direct")
                                throw new InvalidDataException("Unsupported FBX tangent mapping: " + name);
                            if (field.key == "Tangents") tangents = ArrayData<double>('d', 8);
                        }
                    }
                    geometry.Add((id, name, vertices, polygons, tangents));
                }
            }
            var children = links.ToLookup(link => link.parent, link => link.child);
            foreach (var g in geometry)
            {
                var skin = new List<(string, int[], double[])>();
                foreach (long cluster in children[g.id].SelectMany(id => children[id]))
                {
                    if (!clusters.TryGetValue(cluster, out var c)) continue;
                    long bone = children[cluster].Single(models.ContainsKey);
                    skin.Add((models[bone], c.indices, c.weights));
                }
                yield return (g.name, g.vertices, g.polygons, g.tangents, skin);
            }
        }
    }
}
