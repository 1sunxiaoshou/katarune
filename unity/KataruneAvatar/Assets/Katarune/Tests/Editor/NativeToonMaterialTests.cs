using System;
using System.IO;
using System.Linq;
using Katarune.Avatar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Katarune.Avatar.Tests
{
    public sealed class NativeToonMaterialTests
    {
        [Test]
        public void RoutesUnknownMaterialsByTexturesAndSwitchesWithoutShaderIds()
        {
            var name = "ToonTest_" + Guid.NewGuid().ToString("N");
            var source = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
            var guid = AssetDatabase.CreateFolder("Assets", name);
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            try
            {
                void Json(string file, string json) =>
                    File.WriteAllText(Path.Combine(source, file + ".json"), json);
                foreach (int id in new[] { 1, 2 })
                {
                    int faces = id == 1 ? 1 : 6;
                    Json(id.ToString(), @"{'Name':'Fixture','format':'RGBA32','m_Width':1,'m_Height':1,
                        'm_MipCount':1,'m_ColorSpace':0,'m_ImageCount':" + faces + @",
                        'm_TextureSettings':{'m_FilterMode':1,'m_WrapMode':0,'m_MipBias':0,'m_Aniso':1}}");
                    File.WriteAllBytes(Path.Combine(source, id + ".tex"),
                        Enumerable.Range(0, faces * 4).Select(i => (byte)i).ToArray());
                }
                void MaterialJson(string key, params string[] extra)
                {
                    var slots = new[] { "_MainTex", "_LightMapTex" }.Concat(extra).Select(slot =>
                        "{'slot':'" + slot + "','ptr':{'id':" + (slot == "_CubeMap" ? 2 : 1) +
                        "},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}");
                    Json(key, "{'tex':[" + string.Join(",", slots) + @"],'colors':[],'floats':[
                        {'Key':'_OutlinePolygonOffsetFactor','Value':4},
                        {'Key':'_AnisoSilkUseThreadMapMask','Value':1},
                        {'Key':'_UseCharacterShining_V2','Value':1},
                        {'Key':'_EnableCubeMap','Value':1}]}");
                }
                MaterialJson("Sheet", "_CubeMap", "_ShiningCustomIDMask_V2");
                MaterialJson("Portrait", "_FaceMapTex");
                var materials = NativeToonStudy.CreateMaterials(scratch, source, new[] { "Sheet", "Portrait" });
                var sheet = materials["Sheet"];
                Assert.That(sheet.shader, Is.EqualTo(materials["Portrait"].shader));
                Assert.That(materials["Portrait"].IsKeywordEnabled("_FACE_LEGACY_MAP"), Is.True);
                Assert.That(sheet.IsKeywordEnabled("_TOON_SHINING"), Is.True);
                Assert.That(sheet.IsKeywordEnabled("_TOON_SILK"), Is.False);
                Assert.That(sheet.IsKeywordEnabled("_TOON_REFLECTION"), Is.True);
                Assert.That(sheet.GetFloat("_OutlinePolygonOffsetFactor"), Is.EqualTo(4));
                var cube = (Cubemap)sheet.GetTexture("_CubeMap");
                Assert.That(cube.GetPixel(CubemapFace.NegativeZ, 0, 0).r, Is.EqualTo(20f / 255).Within(0.001));
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid) && AssetDatabase.AssetPathToGUID(scratch) == guid)
                    AssetDatabase.DeleteAsset(scratch);
                Directory.Delete(source, true);
            }
        }
    }
}
