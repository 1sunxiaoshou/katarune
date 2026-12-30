using Katarune.Avatar.Editor;
using System.IO;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Katarune.Avatar.Tests
{
    public sealed class CommonBaseTests
    {
        [TestCase(4, false, "0,1,3,4,0,32", ParticleSystemVertexStream.Custom1XY)]
        [TestCase(4, true, "0,1,3,4,0,32", ParticleSystemVertexStream.Custom1XY)]
        [TestCase(0, false, "0,1,3,4,5,0,0", ParticleSystemVertexStream.UV2)]
        public void ParticleDrawHasOnePositionAndPreservesFollowingStreams(
            int mode, bool custom, string source, ParticleSystemVertexStream last)
        {
            var root = new GameObject("ParticleLayout");
            var material = new Material(Shader.Find("Katarune/Particles/Common_Base"));
            var mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.up },
                triangles = new[] { 0, 1, 2 }
            };
            var baked = new Mesh();
            try
            {
                var json = @"{'nodes':[{'name':'Shell','particleSystem':{},'particleRenderer':{
                    'renderMode':" + mode + @",'mesh':'shell.obj','materials':['shell'],
                    'customVertexStreams':" + (custom ? "true" : "false") + @",
                    'vertexStreams':[" + source + @"]
                }}]}";
                var tree = OriginalAvatarBuilder.BuildEffectTreeFromJson(root.transform, json, _ => material, _ => mesh);
                var renderer = tree.GetComponentInChildren<ParticleSystemRenderer>(true);
                var streams = new System.Collections.Generic.List<ParticleSystemVertexStream>();
                renderer.GetActiveVertexStreams(streams);
                Assert.That(streams, Is.EqualTo(new[] {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, last
                }));
                if (renderer.renderMode != ParticleSystemRenderMode.Mesh) return;

                var camera = root.AddComponent<Camera>();
                camera.enabled = false;
                var system = renderer.GetComponent<ParticleSystem>();
                system.Simulate(0f, true, true);
                system.Emit(1);
                system.Simulate(.01f, true, false);
                renderer.BakeMesh(baked, camera, (ParticleSystemBakeMeshOptions)0);
                Assert.That(baked.vertexCount, Is.EqualTo(mesh.vertexCount));
                baked.RecalculateBounds();
                Assert.That(baked.bounds.size.magnitude, Is.GreaterThan(0f).And.LessThan(3f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void MeshParticlesPreserveSeamsVertexAlphaAndSecondUVStream()
        {
            var path = Path.GetTempFileName();
            var root = new GameObject("ParticleTest");
            var mat = new Material(Shader.Find("Katarune/Particles/Common_Base"));
            var baked = new Mesh();
            Mesh mesh = null;
            try
            {
                File.WriteAllText(path, @"{
                    'positions':[0,0,0, 1,0,0, 0,1,0, 0,0,0],
                    'tangents':[1,0,0,-1, 1,0,0,1, 1,0,0,1, 1,0,0,1],
                    'subMeshes':[{'indexCount':3,'topology':0},{'indexCount':3,'topology':0}],
                    'uv0':[0,0, 1,0, 0,1, 0,0], 'uv1':[1,0, 0,0, 0,1, 1,1],
                    'colors':[1,1,1,0, 1,1,1,1, 1,1,1,1, 1,1,1,0.5],
                    'indices':[0,1,2, 3,2,1]
                }");
                mesh = OriginalAvatarBuilder.ReadParticleMesh(path);
                Assert.That(mesh.tangents[0].w, Is.EqualTo(-1f));
                Assert.That(mesh.subMeshCount, Is.EqualTo(2));
                Assert.That(mesh.GetTriangles(1), Is.EqualTo(new[] { 3, 2, 1 }));
                // Emission shapes can have multiple submeshes. Unity only accepts
                // a single submesh for the particle renderer itself.
                mesh.triangles = mesh.triangles;
                Assert.That(mesh.vertices[0], Is.EqualTo(mesh.vertices[3]));
                Assert.That(mesh.uv2[0], Is.EqualTo(Vector2.right));
                Assert.That(mesh.uv2[3], Is.EqualTo(Vector2.one));
                Assert.That(mesh.colors[3].a, Is.EqualTo(.5f).Within(.002f));
                var tree = OriginalAvatarBuilder.BuildEffectTreeFromJson(root.transform, @"{
                    'nodes':[{'name':'Ring','particleSystem':{},'particleRenderer':{
                        'renderMode':4,'mesh':'ring.obj','materials':['ring'],'vertexStreams':[0,1,3,4]
                    }}]
                }", _ => mat, _ => mesh);
                var renderer = tree.GetComponentInChildren<ParticleSystemRenderer>(true);
                var streams = new System.Collections.Generic.List<ParticleSystemVertexStream>();
                renderer.GetActiveVertexStreams(streams);
                Assert.That(streams, Is.EqualTo(new[] {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                    ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
                }));
                var camera = root.AddComponent<Camera>();
                camera.enabled = false;
                var system = renderer.GetComponent<ParticleSystem>();
                system.Simulate(0f, true, true);
                system.Emit(1);
                system.Simulate(.01f, true, false);
                renderer.BakeMesh(baked, camera, (ParticleSystemBakeMeshOptions)0);
                Assert.That(baked.uv2, Is.EqualTo(mesh.uv2));
                Assert.That(baked.tangents.Length, Is.EqualTo(mesh.vertexCount));
            }
            finally
            {
                File.Delete(path);
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(mat);
            }
        }

        [TestCase("miHoYo/Particles/Dissolve_4Texs_New", .5f, .125f, .75f, .125f)]
        [TestCase("miHoYo/Particles/OneChannel_New", 1, .25f, 1.5f, .25f)]
        [TestCase("miHoYo/Particles/UVmove_2Mask_New", .25f, .25f, .25f, .125f)]
        public void EffectVariantsReadGradientStreamsAndUseIndependentOpacityChannels(
            string shaderName, float red, float green, float blue, float alpha)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device for shader readback.");
            var mat = new Material(Shader.Find(shaderName));
            var quad = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, new Vector3(1,1,0), Vector3.up },
                colors = new[] { Color.white, Color.white, Color.white, Color.white },
                triangles = new[] { 0, 1, 2, 2, 3, 0 }
            };
            var dark = new Vector4(0, 0, 1, 1);
            var light = new Vector4(2, .5f, 0, 1);
            quad.SetUVs(0, new Vector4[4]);
            quad.SetUVs(1, new[] { dark, dark, dark, dark });
            quad.SetUVs(2, new[] { light, light, light, light });
            var tex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            try
            {
                tex.SetPixel(0, 0, new Color(.25f, .125f, .5f, .75f));
                tex.Apply();
                mat.SetTexture("_BaseTex", tex);
                mat.SetColor("_MainColor", Color.white);
                mat.SetColor("_DayColor", Color.white);
                mat.SetFloat("_SrcBlendMode", 1);
                mat.SetFloat("_DstBlendMode", 0);
                mat.SetFloat("_Ztest", 8);
                mat.SetFloat("_Cull", 0);
                if (mat.HasFloat("_UseCustom2ColorToggle"))
                {
                    mat.SetFloat("_UseCustom2ColorToggle", 1);
                    mat.SetFloat("_BaseTexColorChannelSwitch", 0);
                    mat.SetFloat("_BaseTexAlphaChannelSwitch", 1);
                }
                else
                {
                    mat.SetFloat("_BaseTexColorChannelToggle", 1);
                    mat.SetFloat("_BaseTexAlphaChannelToggle", 2);
                }
                if (mat.HasFloat("_AlphaEdgeFade")) mat.SetFloat("_AlphaEdgeFade", 1);
                RenderTexture.active = target;
                Color Draw(Color background)
                {
                    GL.Clear(true, true, background);
                    GL.PushMatrix();
                    try
                    {
                        GL.LoadOrtho();
                        Assert.IsTrue(mat.SetPass(mat.FindPass("MAIN")));
                        Graphics.DrawMeshNow(quad, Matrix4x4.identity);
                    }
                    finally { GL.PopMatrix(); }
                    pixel.ReadPixels(new Rect(4, 4, 1, 1), 0, 0);
                    return pixel.GetPixel(0, 0);
                }

                var actual = Draw(Color.clear);
                var expected = new Color(red, green, blue, alpha);
                for (int i = 0; i < 4; i++)
                    Assert.AreEqual(expected[i], actual[i], .002f, shaderName + " channel " + i);

                // On the desktop, the RGB operation must not punch holes in an existing layer.
                mat.SetFloat("_SrcBlendMode", (float)BlendMode.SrcAlpha);
                foreach (var dst in new[] { BlendMode.OneMinusSrcAlpha, BlendMode.One })
                {
                    mat.SetFloat("_DstBlendMode", (float)dst);
                    foreach (float coverage in new[] { 0f, .375f, 1f })
                    {
                        var background = new Color(.125f, .25f, .5f, coverage);
                        var blended = Draw(background);
                        float weight = dst == BlendMode.One ? 1f : 1f - alpha;
                        for (int i = 0; i < 3; i++)
                            Assert.AreEqual(expected[i] * alpha + background[i] * weight, blended[i], .002f,
                                shaderName + " " + dst + " channel " + i);
                        Assert.AreEqual(alpha + coverage * (1 - alpha), blended.a, .002f,
                            shaderName + " " + dst + " coverage " + coverage);
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(quad);
                Object.DestroyImmediate(mat);
            }
        }

        [Test]
        public void ImportedHeadersPreserveSourceSwitchesAndDrawOrder()
        {
            var scratch = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "TestHeader_" + System.Guid.NewGuid().ToString("N")));
            try
            {
                void Write(string key, string data) => File.WriteAllText(Path.Combine(scratch, key + ".json"), data);
                Write("1", @"{'Name':'Fixture','format':'RGBA32','m_Width':1,'m_Height':1,'m_MipCount':1,
                    'm_ColorSpace':0,'m_ImageCount':1,'m_TextureSettings':{'m_FilterMode':1,'m_WrapMode':0,'m_MipBias':0,'m_Aniso':1}}");
                File.WriteAllBytes(Path.Combine(scratch, "1.tex"), new byte[] { 1, 2, 3, 4 });
                const string hair = "miHoYo/Uber/Character/Character_Uber_Marionette_NewShining_Hair_Flattened";
                Write("Hair", "{'shader':{'name':'" + hair + @"'},'keywords':['BACK_FACE_ON'],'queue':0,
                    'disabled':['HYBRIDDEFERREDOUTLINE'],'floats':[{'Key':'_DrawBackFace','Value':0}],'colors':[],
                    'tex':[{'slot':'_MainTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}},
                           {'slot':'_LightMapTex','ptr':{'id':1},'scale':{'X':1,'Y':1},'offset':{'X':0,'Y':0}}]}");
                const string effect = @"{'shader':{'name':'miHoYo/Particles/Common/Common_Base'},
                    'keywords':KEYS,'floats':[{'Key':'_EnableCustomData','Value':CUSTOM}],'colors':[],
                    'textureSlotTailRaw':{'_BaseTex':2},'tex':[{'slot':'_BaseTex','ptr':{'id':1}}]}";
                Write("Aura", effect.Replace("CUSTOM", "0").Replace("KEYS", "['ENABLE_CUSTOM_DATA']"));
                Write("NoKeywords", effect.Replace("KEYS", "[]").Replace("CUSTOM", "1"));
                Write("Legacy", effect.Replace("KEYS", "null").Replace("CUSTOM", "1"));
                Write("Debris", @"{'shader':{'name':'miHoYo/Particles/Dissolve_4Texs_New'},
                    'keywords':['_SOFTPARTICLES_ON'],'queue':3020,'tex':[],'floats':[],'colors':[]}");
                var mats = NativeToonStudy.CreateMaterials(scratch, scratch,
                    new[] { "Hair", "Aura", "NoKeywords", "Legacy", "Debris" }, allowEffectMaterials: true);
                var strand = mats["Hair"];
                Assert.That(strand.GetTag("OriginalShader", false), Is.EqualTo(hair));
                Assert.That(strand.GetFloat("_DrawBackFace"), Is.EqualTo(1f));
                Assert.That(strand.renderQueue, Is.Zero);
                Assert.That(strand.GetShaderPassEnabled("SRPDefaultUnlit"), Is.False);
                Assert.That(strand.FindPass("DepthNormals"), Is.GreaterThanOrEqualTo(0));
                Assert.That(strand.FindPass("DepthOnly"), Is.GreaterThanOrEqualTo(0));
                Assert.That(mats["Aura"].GetFloat("_EnableCustomData"), Is.EqualTo(1f));
                Assert.That(mats["NoKeywords"].GetFloat("_EnableCustomData"), Is.Zero);
                Assert.That(mats["Legacy"].GetFloat("_EnableCustomData"), Is.EqualTo(1f));
                Assert.That(mats["Aura"].GetTexture("_BaseTex"), Is.SameAs(strand.GetTexture("_MainTex")));
                Assert.That(mats["Aura"].GetTextureScale("_BaseTex"), Is.EqualTo(Vector2.one));
                Assert.That(mats["Debris"].renderQueue, Is.EqualTo(3020));
                Assert.That(mats["Debris"].shader.name, Is.EqualTo("miHoYo/Particles/Dissolve_4Texs_New"));
                Assert.That(mats["Debris"].GetFloat("_SOFTPARTICLES"), Is.EqualTo(1f));
            }
            finally
            {
                AssetDatabase.DeleteAsset(scratch);
            }
        }

        [Test]
        public void ImportedMaterialKeepsHdrTintAndIndependentChannelEnums()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device for shader readback.");

            var scratch = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "TestCommon_" + System.Guid.NewGuid().ToString("N")));
            const string data = @"{
                'shader': {'id':5803263157474592805,'cab':'cab-1fe783052f364584f8d005886b548372'},
                'floats': [
                    {'Key':'_Cull','Value':0}, {'Key':'_Ztest','Value':8},
                    {'Key':'_VertexColorRGBToggle','Value':0}, {'Key':'_VertexColorAToggle','Value':0},
                    {'Key':'_BaseTexColorChannelSwitch','Value':4}, {'Key':'_BaseTexAlphaChannelSwitch','Value':4}
                ],
                'colors': [{'Key':'_BaseColor','Value':{'R':2,'G':1,'B':1,'A':0}},
                           {'Key':'_MainColor','Value':{'R':1,'G':1,'B':1,'A':0}}],
                'tex': [{'slot':'_BaseTex','ptr':{'id':0}}]
            }";
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            Material mat = null;
            try
            {
                source.SetPixel(0, 0, new Color(.75f, .25f, .5f, .125f));
                source.Apply();
                File.WriteAllText(Path.Combine(scratch, "test.json"), data.Replace('\'', '"'));
                mat = NativeToonStudy.CreateMaterials(scratch, scratch, new[] { "test" }, allowEffectMaterials: true)["test"];
                mat.SetTexture("_BaseTex", source);
                Assert.That(mat.FindPass("MOTIONVECTORS"), Is.GreaterThanOrEqualTo(0));
                void Check(float r, float g, float b, float alpha)
                {
                    RenderTexture.active = target;
                    GL.Clear(true, true, Color.clear);
                    Graphics.Blit(Texture2D.whiteTexture, target, mat, mat.FindPass("MAIN"));
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect(4, 4, 1, 1), 0, 0);
                    Color actual = pixel.GetPixel(0, 0);
                    Assert.That(actual.r, Is.EqualTo(r).Within(.002));
                    Assert.That(actual.g, Is.EqualTo(g).Within(.002));
                    Assert.That(actual.b, Is.EqualTo(b).Within(.002));
                    Assert.That(actual.a, Is.EqualTo(alpha).Within(.002));
                }
                Check(1.5f, .25f, .5f, 1);
                mat.SetColor("_MainColor", new Color(.5f, 1f, 1f, 0f));
                float tint = QualitySettings.activeColorSpace == ColorSpace.Linear ? Mathf.GammaToLinearSpace(.5f) : .5f;
                Check(1.5f * tint, .25f, .5f, 1);
                mat.SetColor("_MainColor", Color.white);
                var previousScale = Shader.GetGlobalFloat("_AutoExposureScale");
                var previousExposure = Shader.GetGlobalTexture("_PrevExposureTex");
                try
                {
                    Shader.SetGlobalTexture("_PrevExposureTex", source);
                    Shader.SetGlobalFloat("_AutoExposureScale", .5f);
                    Check(.9375f, .15625f, .3125f, 1);
                }
                finally
                {
                    Shader.SetGlobalFloat("_AutoExposureScale", previousScale);
                    Shader.SetGlobalTexture("_PrevExposureTex", previousExposure);
                }
                mat.SetFloat("_BaseTexColorChannelSwitch", 5);
                mat.SetFloat("_BaseTexAlphaChannelSwitch", 3);
                Check(2, 1, 1, .125f);
                mat.SetFloat("_DissolveTexToggle", 1);
                mat.SetTexture("_DissolveTex", source);
                mat.SetFloat("_DissolveVal", .5f);
                mat.SetFloat("_DissolveEdgeFade", .5f);
                mat.SetFloat("_MaskTexToggle", 1);
                mat.SetTexture("_MaskTex", source);
                mat.SetFloat("_MaskTexChannelSwitch", 2);
                Check(2, 1, 1, .03125f);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                AssetDatabase.DeleteAsset(scratch);
                Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(source);
            }
        }
    }
}
