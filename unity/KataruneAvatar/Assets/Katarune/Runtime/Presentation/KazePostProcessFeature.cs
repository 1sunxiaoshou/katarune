// Adapted for URP 17 Render Graph from kaze-mio/UnityGenshinPostProcessing.
// Copyright (c) 2023 风澪瑟. MIT, see ThirdParty/UnityGenshinPostProcessing/LICENSE.txt.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Katarune.Avatar
{
    public sealed class KazePostProcessFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        [SerializeField] private BloomMode bloom = BloomMode.Color;
        [SerializeField, Min(0)] private float threshold = .7f, intensity = 1.5f, radius = 2f;
        [SerializeField, Range(.1f, 1f)] private float downsample = .5f;
        [SerializeField] private Color tint = Color.white;
        [SerializeField] private Vector4 weights = new(.1f, .2f, .3f, .4f);
        [SerializeField] private bool tonemapping = true;
        [SerializeField, Min(0)] private float exposure = 1.05f;
        [SerializeField, Range(-100, 100)] private float contrast, saturation;

        private enum BloomMode { None, Color, Brightness }
        private Material _material;
        private KazePass _pass;

        public override void Create()
        {
            Dispose(true);
            _pass = null;
            if (!shader) return;
            _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new KazePass(this)
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing,
                requiresIntermediateTexture = true
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (_pass != null && camera.cameraType == CameraType.Game &&
                camera.TryGetComponent<AvatarSceneRig>(out var rig) &&
                rig.PostProcessingActive)
                renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
        }

        private void ConfigureMaterial(int height)
        {
            CoreUtils.SetKeyword(_material, "_BLOOM_COLOR", bloom == BloomMode.Color);
            CoreUtils.SetKeyword(_material, "_BLOOM_BRIGHTNESS", bloom == BloomMode.Brightness);
            CoreUtils.SetKeyword(_material, "_TONEMAPPING", tonemapping);
            _material.SetFloat("_Exposure", exposure);
            _material.SetFloat("_Contrast", 1f + contrast / 100f);
            _material.SetFloat("_Saturation", 1f + saturation / 100f);
            _material.SetFloat("_BloomThreshold", threshold);
            _material.SetFloat("_BloomIntensity", intensity);
            _material.SetVector("_BloomWeights", weights);
            _material.SetColor("_BloomColor", tint);
            _material.SetFloat("_BlurRadius", radius * downsample * height / 1080f);
        }

        private sealed class KazePass : ScriptableRenderPass
        {
            private enum Stage { Prefilter = 1, Horizontal = 2, Horizontal2x = 3, Vertical = 4, Upsample = 6, Grade = 7 }
            private readonly KazePostProcessFeature _settings;
            private bool _reported;
            private static readonly int Source = Shader.PropertyToID("_BlitTexture");
            private static readonly int ScaleBias = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int A = Shader.PropertyToID("_BloomTextureA");
            private static readonly int B = Shader.PropertyToID("_BloomTextureB");
            private static readonly int C = Shader.PropertyToID("_BloomTextureC");
            private static readonly int D = Shader.PropertyToID("_BloomTextureD");

            private sealed class Draw
            {
                internal TextureHandle source, a, b, c, d;
                internal Material material;
                internal Stage stage;
            }

            internal KazePass(KazePostProcessFeature settings) => _settings = settings;

            private TextureHandle Blit(RenderGraph graph, TextureDesc desc, string label, Stage stage,
                TextureHandle source, TextureHandle a = default, TextureHandle b = default,
                TextureHandle c = default, TextureHandle d = default)
            {
                desc.name = label;
                var output = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass<Draw>(label, out var data);
                data.stage = stage;
                data.material = _settings._material;
                data.source = source;
                builder.UseTexture(source);
                data.a = a;
                if (a.IsValid()) builder.UseTexture(a);
                if (stage == Stage.Upsample)
                {
                    data.b = b;
                    data.c = c;
                    data.d = d;
                    builder.UseTexture(b);
                    builder.UseTexture(c);
                    builder.UseTexture(d);
                }
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Draw draw, RasterGraphContext ctx) =>
                {
                    var props = ctx.renderGraphPool.GetTempMaterialPropertyBlock();
                    props.SetVector(ScaleBias, new Vector4(1, 1, 0, 0));
                    props.SetTexture(Source, draw.source);
                    if (draw.stage == Stage.Upsample)
                    {
                        props.SetTexture(A, draw.source);
                        props.SetTexture(B, draw.b);
                        props.SetTexture(C, draw.c);
                        props.SetTexture(D, draw.d);
                    }
                    else if (draw.a.IsValid()) props.SetTexture(A, draw.a);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, draw.material, (int)draw.stage,
                        MeshTopology.Triangles, 3, 1, props);
                });
                return output;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var source = resources.activeColorTexture;
                var full = source.GetDescriptor(graph);
                if (!_reported)
                {
                    Debug.Log($"AVATAR_HDR format={full.colorFormat} msaa={full.msaaSamples} bloom={_settings.bloom} exposure={_settings.exposure}");
                    _reported = true;
                }
                full.msaaSamples = MSAASamples.None;
                full.bindTextureMS = false;
                full.depthBufferBits = DepthBits.None;
                full.clearBuffer = false;
                full.filterMode = FilterMode.Bilinear;
                _settings.ConfigureMaterial(full.height);
                TextureHandle bloom = default;
                if (_settings.bloom != BloomMode.None)
                {
                    var half = full;
                    half.width = Mathf.Max(1, Mathf.RoundToInt(full.width * _settings.downsample));
                    half.height = Mathf.Max(1, Mathf.RoundToInt(full.height * _settings.downsample));
                    var size = half;
                    System.Span<TextureHandle> levels = stackalloc TextureHandle[4];
                    var previous = Blit(graph, half, "Kaze Prefilter", Stage.Prefilter, source);
                    for (var i = 0; i < levels.Length; i++)
                    {
                        var horizontal = Blit(graph, size, "Kaze Horizontal",
                            i == 0 ? Stage.Horizontal : Stage.Horizontal2x, previous);
                        previous = levels[i] = Blit(graph, size, "Kaze Vertical", Stage.Vertical, horizontal);
                        size.width = Mathf.Max(1, size.width / 2);
                        size.height = Mathf.Max(1, size.height / 2);
                    }
                    bloom = Blit(graph, half, "Kaze Upsample", Stage.Upsample,
                        levels[0], b: levels[1], c: levels[2], d: levels[3]);
                }
                resources.cameraColor = Blit(graph, full, "Kaze Color Grading", Stage.Grade, source, bloom);
            }
        }
    }
}
