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
        [SerializeField] private Shader shader, sceneUIShader;
        [SerializeField] private BloomMode bloom = BloomMode.Color;
        [SerializeField, Min(0)] private float threshold = .7f, intensity = 1.5f, radius = 2f;
        [SerializeField, Range(.1f, 1f)] private float downsample = .5f;
        [SerializeField] private Color tint = Color.white;
        [SerializeField] private Vector4 weights = new(.1f, .2f, .3f, .4f);
        [SerializeField] private bool tonemapping = true;
        [SerializeField, Min(0)] private float exposure = 1.05f;
        [SerializeField, Range(-100, 100)] private float contrast, saturation;

        private enum BloomMode { None, Color, Brightness }
        private Material _material, _sceneUI;
        private KazePass _pass;
        private CharacterMaterialIdPass _materialIds;

        public override void Create()
        {
            Dispose(true);
            _pass = null;
            _materialIds = new CharacterMaterialIdPass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
            if (!shader) return;
            _material = CoreUtils.CreateEngineMaterial(shader);
            if (sceneUIShader) _sceneUI = CoreUtils.CreateEngineMaterial(sceneUIShader);
            _pass = new KazePass(this)
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing,
                requiresIntermediateTexture = true
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (camera.cameraType != CameraType.Game || !camera.TryGetComponent<AvatarSceneRig>(out var rig)) return;
            if (rig.NeedsCharacterMaterialID) renderer.EnqueuePass(_materialIds);
            if (_pass != null && (rig.PostProcessingActive || rig.DesktopOutput)) renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            CoreUtils.Destroy(_sceneUI);
            _sceneUI = null;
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

        // TransparentVeil reads the visible opaque material ID at the pixel
        // underneath it. Reuse opaque depth so props in front occlude the mask.
        private sealed class CharacterMaterialIdPass : ScriptableRenderPass
        {
            private static readonly ShaderTagId Tag = new("KataruneMaterialID");
            private static readonly int TextureId = Shader.PropertyToID("_CameraMaterialIDTexture");
            private sealed class Draw { internal RendererListHandle list; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var camera = frameData.Get<UniversalCameraData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var settings = RenderingUtils.CreateDrawingSettings(Tag, rendering, camera,
                    frameData.Get<UniversalLightData>(), camera.defaultOpaqueSortFlags);
                var desc = graph.GetTextureDesc(resources.activeColorTexture);
                desc.name = "_CameraMaterialIDTexture";
                desc.colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm;
                desc.depthBufferBits = DepthBits.None;
                desc.bindTextureMS = false;
                desc.clearBuffer = true;
                desc.clearColor = Color.clear;
                var ids = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass<Draw>("Character material ID", out var draw);
                draw.list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, settings,
                    new FilteringSettings(RenderQueueRange.opaque)));
                builder.UseRendererList(draw.list);
                builder.SetRenderAttachment(ids, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetGlobalTextureAfterPass(ids, TextureId);
                builder.SetRenderFunc(static (Draw data, RasterGraphContext context) =>
                    context.cmd.DrawRendererList(data.list));
            }
        }

        private sealed class KazePass : ScriptableRenderPass
        {
            private enum Stage
            {
                Prefilter = 1, Horizontal = 2, Horizontal2x = 3, Vertical = 4, Upsample = 6, Grade = 7, DesktopResolve = 8,
                SceneDownsample, ScenePrefilter, SceneBlur0, SceneBlur1, SceneBlur2, SceneBlur3, SceneCompose,
                SceneResolve, SceneResolveDistorted
            }
            private readonly KazePostProcessFeature _settings;
            private bool? _reportedSceneUI;
            private static readonly int Scaler = Shader.PropertyToID("_Scaler");
            private static readonly int Source = Shader.PropertyToID("_BlitTexture");
            private static readonly int ScaleBias = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int A = Shader.PropertyToID("_BloomTextureA");
            private static readonly int B = Shader.PropertyToID("_BloomTextureB");
            private static readonly int C = Shader.PropertyToID("_BloomTextureC");
            private static readonly int D = Shader.PropertyToID("_BloomTextureD");

            private static readonly int Desktop = Shader.PropertyToID("_DesktopOutput");
            private static readonly int Vectors = Shader.PropertyToID("_DistortionVectorsTexture");
            private static readonly ShaderTagId VectorTag = new("DistortionVectors");
            private sealed class VectorDraw { internal RendererListHandle list; }

            // Distortion is a separate transparent draw against scene depth. A
            // neutral buffer must leave the source and the bloom in register.
            private static TextureHandle DrawVectors(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var camera = frameData.Get<UniversalCameraData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var settings = RenderingUtils.CreateDrawingSettings(VectorTag, rendering, camera,
                    frameData.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
                var depth = resources.activeDepthTexture;
                var desc = graph.GetTextureDesc(depth);
                desc.name = "_DistortionVectorsTexture";
                desc.depthBufferBits = DepthBits.None;
                desc.colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm;
                desc.bindTextureMS = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.clearBuffer = true;
                desc.clearColor = new Color(0.498f, 0.498f, 0, 0);
                var vectors = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass<VectorDraw>("SceneUI Distortion Vectors", out var draw);
                draw.list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, settings,
                    new FilteringSettings(RenderQueueRange.transparent)));
                builder.UseRendererList(draw.list);
                builder.SetRenderAttachment(vectors, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, AccessFlags.Read);
                builder.SetRenderFunc(static (VectorDraw data, RasterGraphContext context) =>
                    context.cmd.DrawRendererList(data.list));
                return vectors;
            }

            private sealed class Draw
            {
                internal TextureHandle source, a, b, c, d, vectors;
                internal Material material;
                internal int pass;
                internal bool desktop;
                internal Vector2 axis;
            }

            internal KazePass(KazePostProcessFeature settings) => _settings = settings;

            private TextureHandle Blit(RenderGraph graph, TextureDesc desc, string label, Stage stage,
                TextureHandle source, TextureHandle a = default, TextureHandle b = default,
                TextureHandle c = default, TextureHandle d = default, Vector2 axis = default,
                TextureHandle vectors = default, bool desktop = false)
            {
                desc.name = label;
                var output = graph.CreateTexture(desc);
                using var builder = graph.AddRasterRenderPass<Draw>(label, out var data);
                bool scene = stage >= Stage.SceneDownsample;
                data.material = scene ? _settings._sceneUI : _settings._material;
                data.pass = scene ? stage - Stage.SceneDownsample : (int)stage;
                data.axis = axis;
                data.desktop = desktop;
                data.vectors = vectors;
                if (vectors.IsValid()) builder.UseTexture(vectors);
                data.source = source;
                builder.UseTexture(source);
                data.a = a;
                data.b = b;
                if (a.IsValid()) builder.UseTexture(a);
                if (stage is Stage.Upsample or Stage.SceneCompose)
                {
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
                    props.SetFloat(Desktop, draw.desktop ? 1f : 0f);
                    if (draw.vectors.IsValid()) props.SetTexture(Vectors, draw.vectors);
                    if (draw.axis != Vector2.zero) props.SetVector(Scaler, draw.axis);
                    if (draw.b.IsValid())
                    {
                        props.SetTexture(A, draw.source);
                        props.SetTexture(B, draw.b);
                        props.SetTexture(C, draw.c);
                        props.SetTexture(D, draw.d);
                    }
                    else if (draw.a.IsValid()) props.SetTexture(A, draw.a);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, draw.material, draw.pass,
                        MeshTopology.Triangles, 3, 1, props);
                });
                return output;
            }

            // SceneUI uses separate horizontal and vertical draws for each of the four
            // MultipleGaussPassFilterHQ kernels. Keep their offsets in normalized UV.
            private TextureHandle SceneUI(RenderGraph graph, TextureDesc full, TextureHandle source, TextureHandle vectors, bool desktop)
            {
                var size = full;
                size.height = Mathf.Min(512, full.height);
                size.width = Mathf.Max(1, Mathf.RoundToInt(size.height * (float)full.width / full.height));
                var first = size;
                var horizontal = new Vector2((float)full.height / full.width, 0);
                System.Span<TextureHandle> levels = stackalloc TextureHandle[4];
                var filtered = Blit(graph, size, "SceneUI Prefilter", Stage.ScenePrefilter, source);
                for (var i = 0; i < levels.Length; i++)
                {
                    if (i > 0)
                    {
                        size.width = Mathf.Max(1, size.width / 2);
                        size.height = Mathf.Max(1, size.height / 2);
                        filtered = Blit(graph, size, "SceneUI Downsample", Stage.SceneDownsample, filtered);
                    }
                    var stage = Stage.SceneBlur0 + i;
                    var x = Blit(graph, size, "SceneUI Horizontal", stage, filtered, axis: horizontal);
                    levels[i] = Blit(graph, size, "SceneUI Vertical", stage, x, axis: Vector2.up);
                }
                var bloom = Blit(graph, first, "SceneUI Compose", Stage.SceneCompose,
                    levels[0], b: levels[1], c: levels[2], d: levels[3]);
                return Blit(graph, full, "SceneUI Resolve",
                    vectors.IsValid() ? Stage.SceneResolveDistorted : Stage.SceneResolve, source, bloom, vectors: vectors, desktop: desktop);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var source = resources.activeColorTexture;
                var full = source.GetDescriptor(graph);
                var rig = frameData.Get<UniversalCameraData>().camera.GetComponent<AvatarSceneRig>();
                if (!rig) return;
                bool desktop = rig.DesktopOutput;
                bool scene = _settings._sceneUI && rig.PostProcessingActive && rig.OriginalStudioActive;
                if (rig.PostProcessingActive && _reportedSceneUI != scene)
                {
                    var mode = scene ? "SceneUI" : $"bloom={_settings.bloom} exposure={_settings.exposure}";
                    Debug.Log($"AVATAR_HDR format={full.colorFormat} msaa={full.msaaSamples} {mode}");
                    _reportedSceneUI = scene;
                }
                full.msaaSamples = MSAASamples.None;
                full.bindTextureMS = false;
                full.depthBufferBits = DepthBits.None;
                full.clearBuffer = false;
                full.filterMode = FilterMode.Bilinear;
                if (!rig.PostProcessingActive)
                {
                    // The linear render target is already premultiplied. DWM instead expects
                    // the display-encoded color times coverage, even with grading disabled.
                    if (desktop) resources.cameraColor = Blit(graph, full, "Desktop Resolve", Stage.DesktopResolve, source);
                    return;
                }
                if (scene)
                {
                    var vectors = rig.NeedsDistortionVectors ? DrawVectors(graph, frameData) : default;
                    resources.cameraColor = SceneUI(graph, full, source, vectors, desktop);
                    return;
                }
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
                resources.cameraColor = Blit(graph, full, "Kaze Color Grading", Stage.Grade, source, bloom, desktop: desktop);
            }
        }
    }
}
