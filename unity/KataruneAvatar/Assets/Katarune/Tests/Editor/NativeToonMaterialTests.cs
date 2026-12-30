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
                void MaterialJson(string key, string[] extra, string sparkle = "", string colors = "")
                {
                    var slots = new[] { "_MainTex", "_LightMapTex" }.Concat(extra).Select(slot =>
                        "{'slot':'" + slot + "','ptr':{'id':" + (slot == "_CubeMap" ? 2 : 1) +
                        "},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}");
                    Json(key, "{'tex':[" + string.Join(",", slots) + "],'colors':[" + colors + "],'floats':[" + sparkle + @"
                        {'Key':'_OutlinePolygonOffsetFactor','Value':4},
                        {'Key':'_AnisoSilkUseThreadMapMask','Value':1},
                        {'Key':'_UseCharacterShining_V2','Value':1},
                        {'Key':'_EnableCubeMap','Value':1}]}");
                }
                MaterialJson("Sheet", new[] { "_CubeMap", "_ShiningCustomIDMask_V2" });
                MaterialJson("Portrait", new[] { "_FaceMapTex" });
                MaterialJson("Lens", new[] { "_ParallaxLayer1Tex", "_ParallaxLayer3Tex", "_SDFGradientMap", "_BaseMatcapPackedTex" });
                MaterialJson("Gems", new[] { "_BumpMap", "_ShiningCustomIDMask_V2" }, @"
                    {'Key':'_UseNormalBAsID','Value':1},
                    {'Key':'_UseShiningIDSampler_V2','Value':1},
                    {'Key':'_ShiningSampleDataIDChannel_V2','Value':2},
                    {'Key':'_ShiningIntensity_V2','Value':1.5},
                    {'Key':'_ShiningTiling_V2','Value':20},
                    {'Key':'_ShiningDensity_V2','Value':0.4},
                    {'Key':'_ShiningSize_V2','Value':0.3},
                    {'Key':'_ShiningRotation_V2','Value':90},
                    {'Key':'_ShiningRandomRotation_V2','Value':0.25},
                    {'Key':'_ShiningSaturation_V2','Value':2},
                    {'Key':'_ShiningRandomSize_V2','Value':1},
                    {'Key':'_ShiningRandomSizeMin_V2','Value':0.25},
                    {'Key':'_ShiningRandomSizeMax_V2','Value':1.25},
                    {'Key':'_UseShiningSpect_V2','Value':1},
                    {'Key':'_ShiningSpecularThreshold_V2','Value':0.7},
                    {'Key':'_ShiningSpecularSoftness_V2','Value':0.15},
                    {'Key':'_UseShiningHightLight_V2','Value':1},
                    {'Key':'_ShiningHighlightStrength_V2','Value':1.75},
                    {'Key':'_ShiningUVSwitch_V2','Value':2},
                    {'Key':'_UseShiningCustomShape_V2','Value':1},
                    {'Key':'_ShiningCustomMaskChannel_V2','Value':1},
                    {'Key':'_UseShiningVColorMask_V2','Value':0},
                    {'Key':'_ShiningHighlightDarkIntensity_V2','Value':0.5},",
                    @"{'Key':'_ShiningColor_V2','Value':{'R':0.3,'G':0.1,'B':1,'A':1}}");
                Json("Ribbon", @"{'tex':[{'slot':'_MainTex','ptr':{'id':1}}],'floats':[],'colors':[]}");
                var materials = NativeToonStudy.CreateMaterials(scratch, source,
                    new[] { "Sheet", "Portrait", "Lens", "Gems", "Ribbon" });
                var ribbon = materials["Ribbon"];
                Assert.That(ribbon.GetFloat("_SrcBlendAlpha"), Is.EqualTo((float)UnityEngine.Rendering.BlendMode.One));
                Assert.That(ribbon.GetFloat("_DstBlendAlpha"), Is.EqualTo((float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                var gems = materials["Gems"];
                Assert.That(gems.GetFloat("_PackedSparkles"), Is.EqualTo(1f));
                Assert.That(gems.GetVector("_SparkGrid2").w, Is.EqualTo(Mathf.PI / 2).Within(0.0001f));
                Assert.That(gems.GetVector("_SparkTint2"), Is.EqualTo(new Vector4(.3f, .1f, 1, 1.5f)));
                Assert.That(gems.GetVector("_SparkMask2"), Is.EqualTo(new Vector4(2, 1, -1, .5f)));
                Assert.That(gems.GetVector("_SparkTint0"), Is.EqualTo(Vector4.zero));
                Assert.That(gems.GetVector("_SparkMinSize").z, Is.EqualTo(.25f));
                Assert.That(gems.GetVector("_SparkMaxSize").z, Is.EqualTo(1.25f));
                Assert.That(gems.GetVector("_SparkThreshold").z, Is.EqualTo(.7f));
                Assert.That(gems.GetVector("_SparkSoftness").z, Is.EqualTo(.15f));
                Assert.That(gems.GetVector("_SparkStrength").z, Is.EqualTo(1.75f));
                var lens = materials["Lens"];
                Assert.That(lens.GetFloat("_ParallaxLayer1UseRamp"), Is.Zero);
                Assert.That(lens.GetFloat("_ParallaxLayer2"), Is.Zero);
                Assert.That(lens.GetFloat("_ParallaxLayer3"), Is.EqualTo(1f));
                Assert.That(lens.GetTexture("_BaseMatcapPackedTex"), Is.SameAs(lens.GetTexture("_MainTex")));
                var sheet = materials["Sheet"];
                Assert.That(sheet.GetFloat("_PackedSparkles"), Is.Zero);
                Assert.That(sheet.shader, Is.EqualTo(materials["Portrait"].shader));
                Assert.That(materials["Portrait"].IsKeywordEnabled("FACE_MAP_NEW_ON"), Is.True);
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
