using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Katarune.Avatar.Editor
{
    public static partial class OriginalAvatarBuilder
    {
        internal static void RestoreDetailUV(SkinnedMeshRenderer renderer, string source, string scratch, string meshName = null)
        {
            var name = meshName ?? renderer.name;
            if (string.IsNullOrEmpty(name) || Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid UV target");
            var mesh = Object.Instantiate(renderer.sharedMesh);
            var uv = mesh.uv;
            var detail = new Vector2[mesh.vertexCount];
            var uv1Path = Path.Combine(source, name + ".uv1");
            var uv3Path = Path.Combine(source, name + ".uv3");
            var uv4Path = Path.Combine(source, name + ".uv4");
            var mapPath = Path.Combine(source, name + ".uvmap.bin");

            if (File.Exists(mapPath))
                RestoreDetailUVFromMap(name, mesh, mapPath, uv4Path, detail);
            else if (!File.Exists(uv4Path) && File.Exists(uv1Path) && File.Exists(uv3Path) &&
                new FileInfo(uv1Path).Length == 8L * mesh.vertexCount &&
                new FileInfo(uv3Path).Length == 8L * mesh.vertexCount)
            {
                var half = mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord0)
                    == UnityEngine.Rendering.VertexAttributeFormat.Float16;
                using var primary = new BinaryReader(File.OpenRead(uv1Path));
                using var third = new BinaryReader(File.OpenRead(uv3Path));
                if (uv.Length != mesh.vertexCount) throw new InvalidDataException(name + " UV count");
                float ReadUV()
                {
                    var f = primary.ReadSingle();
                    return half ? Mathf.HalfToFloat(Mathf.FloatToHalf(f)) : f;
                }
                for (var i = 0; i < detail.Length; i++)
                {
                    if (!uv[i].Equals(new Vector2(ReadUV(), ReadUV()))) throw new InvalidDataException(name + " UV order at " + i);
                    detail[i] = new Vector2(third.ReadSingle(), third.ReadSingle());
                    if (!float.IsFinite(detail[i].sqrMagnitude)) throw new InvalidDataException(name + " UV data");
                }
            }
            else
            {
                throw new InvalidDataException(name + " UV count mismatch and missing " + name + ".uvmap.bin");
            }

            mesh.name = renderer.sharedMesh.name;
            mesh.uv3 = detail;
            AssetDatabase.CreateAsset(mesh, scratch + "/" + name + ".asset");
            renderer.sharedMesh = mesh;
        }

        internal static void MapExpressionUV(Vector3[] vertices, Vector2[] uv, Vector3[] source,
            Vector2[] primary, Vector2[] expression, Vector2[] output)
        {
            var byVertex = new Dictionary<(Vector3, Vector2), Vector2>(source.Length);
            for (int i = 0; i < source.Length; i++)
            {
                var key = (source[i], primary[i]);
                if (!float.IsFinite(expression[i].sqrMagnitude) ||
                    byVertex.TryGetValue(key, out var previous) && !previous.Equals(expression[i]))
                    throw new InvalidDataException($"Face_Eye UV3 源顶点 {i} 数据无效或存在歧义。");
                byVertex[key] = expression[i];
            }
            for (int i = 0; i < vertices.Length; i++)
                if (!byVertex.TryGetValue((vertices[i], uv[i]), out output[i]))
                    throw new InvalidDataException($"Face_Eye UV3 无法匹配导入顶点 {i}。");
        }

        private static void RestoreDetailUVFromMap(string name, Mesh mesh, string mapPath, string uv4Path, Vector2[] detail)
        {
            using var reader = new BinaryReader(File.OpenRead(mapPath));
            if (reader.ReadInt32() != 0x5556334D || reader.ReadInt32() != 1)
                throw new InvalidDataException(name + " invalid uvmap header");
            int count = reader.ReadInt32();
            bool hasSecondary = reader.ReadInt32() != 0;
            reader.ReadInt32(); // hasColor
            if (count <= 0 || count > (reader.BaseStream.Length - 20) / (13 * sizeof(float)))
                throw new InvalidDataException(name + " invalid uvmap vertex count");
            using var fourth = File.Exists(uv4Path) ? new BinaryReader(File.OpenRead(uv4Path)) : null;
            if (fourth != null && fourth.BaseStream.Length != 8L * count)
                throw new InvalidDataException(name + " UV4 count mismatch");

            var position = new Vector3[count];
            var primary = new Vector2[count];
            var secondary = new Vector2[count];
            var third = new Vector2[count];
            var extra = fourth != null ? new Vector2[count] : null;
            for (int i = 0; i < count; i++)
            {
                position[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                primary[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                secondary[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                third[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                reader.BaseStream.Position += 4 * sizeof(float); // vertex color
                if (fourth != null) extra[i] = new Vector2(fourth.ReadSingle(), fourth.ReadSingle());
                if (!float.IsFinite(third[i].sqrMagnitude) || extra != null && !float.IsFinite(extra[i].sqrMagnitude))
                    throw new InvalidDataException($"{name} non-finite UV at source vertex {i}");
            }

            var vertices = mesh.vertices;
            var uv = mesh.uv;
            var uv2 = mesh.uv2;
            if (name == "Face_Eye" && extra == null)
            {
                // Older eye meshes may have reordered and split vertices.
                MapExpressionUV(vertices, uv, position, primary, third, detail);
                return;
            }

            // PreserveFbxOrder keeps triangles in source order. The FBX exporter writes
            // (c,b,a) and Unity swaps the last two corners, giving (c,a,b). Position
            // and both UVs alone are ambiguous at seams, even on a single submesh.
            if (reader.ReadInt32() != mesh.subMeshCount || uv.Length != vertices.Length ||
                hasSecondary && uv2.Length != vertices.Length)
                throw new InvalidDataException(name + " UV mesh layout mismatch");
            var sources = new int[vertices.Length];
            Array.Fill(sources, -1);
            var uv4 = extra != null ? new Vector2[vertices.Length] : null;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var triangles = mesh.GetTriangles(s);
                if (reader.ReadInt32() != triangles.Length)
                    throw new InvalidDataException($"{name} UV triangle count mismatch in submesh {s}");
                for (int i = 0; i < triangles.Length; i++)
                {
                    int original = reader.ReadInt32();
                    int vertex = triangles[i % 3 == 2 ? i - 2 : i + 1];
                    if ((uint)original >= count || !vertices[vertex].Equals(position[original]) ||
                        !uv[vertex].Equals(primary[original]) || hasSecondary && !uv2[vertex].Equals(secondary[original]) ||
                        sources[vertex] != -1 && sources[vertex] != original)
                        throw new InvalidDataException($"{name} UV mismatch in submesh {s} at corner {i}");
                    sources[vertex] = original;
                    detail[vertex] = third[original];
                    if (extra != null) uv4[vertex] = extra[original];
                }
            }
            if (Array.IndexOf(sources, -1) >= 0 || reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException(name + " incomplete UV mapping");
            if (uv4 != null) mesh.uv4 = uv4;
        }
    }
}
