using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Katarune.Avatar.Editor
{
    // The local material preview and the character package share this importer.
    public static class NativeToonStudy
    {
        private static readonly string[] Roles =
            { "Hair", "Body", "Body01", "Dress", "Dress01", "Face", "Eye", "Brow", "Pupil" };

        private static string DirectorySetting(string key)
        {
            var value = Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
                throw new ArgumentException("Set " + key + " to an absolute directory.");
            return Path.GetFullPath(value);
        }

        public static void Build()
        {
            var output = DirectorySetting("KATARUNE_TOON_OUTPUT");
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                throw new InvalidOperationException("Native Toon study requires linear color space.");
            Directory.CreateDirectory(output);
            var guid = AssetDatabase.CreateFolder("Assets", "ToonStudy_" + Guid.NewGuid().ToString("N"));
            var scratch = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(scratch)) throw new IOException("Could not create study directory.");
            try
            {
                CreateMaterials(scratch);

                var study = new AssetBundleBuild
                {
                    assetBundleName = "character.study",
                    assetNames = Roles.Select(r => $"{scratch}/{r}.mat").ToArray(),
                    addressableNames = Roles
                };
                var manifest = BuildPipeline.BuildAssetBundles(output, new[] { study },
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                    BuildTarget.StandaloneWindows64);
                if (!manifest) throw new InvalidOperationException("Material study build failed.");
                Debug.Log($"NativeToonStudy built {Roles.Length} materials from the original export.");
            }
            finally
            {
                // Only the unique, disposable AssetDatabase folder created above.
                if (AssetDatabase.AssetPathToGUID(scratch) == guid) AssetDatabase.DeleteAsset(scratch);
            }
        }

        internal const string ToonShader = "miHoYo/Character/Character_Base_Uber";
        internal const string IrisShader = "miHoYo/Avatar/Character_Eye_Uber";
        internal const string EffectShader = "miHoYo/Effect/Katarune_Effect_Uber";

        private const string FacialExpressionShader = "miHoYo/Uber/Character/Character_Uber_FacialUVExpression";
        private const string StockingsShader = "miHoYo/Uber/Character/Character_Uber_Stockings_New";
        private const string CrystalShader = "miHoYo/Avatar/Character_Uber_Crystal";
        private const string MarionetteDress = "miHoYo/Uber/Character/Character_Uber_Marionette_NewShining_Dress_Flattened";
        private const string MarionetteDress01 = "miHoYo/Uber/Character/Character_Uber_Marionette_NewShining_Dress01_Flattened";
        private const string MarionetteHair = "miHoYo/Uber/Character/Character_Uber_Marionette_NewShining_Hair_Flattened";
        private const string OdetteBody = "miHoYo/Avatar/Character_Uber_StockingsShining_Odette_Body_Flattened";
        private const string OdetteBody01 = "miHoYo/Avatar/Character_Uber_StockingShining_Odette_Body01_Flattened";
        private const string OdetteDress01 = "miHoYo/Avatar/Character_Uber_StockingShining_Odette_Dress01_Flattened";
        private const string OdetteDress = "miHoYo/Avatar/Character_Uber_StockingsShining_Odette_Dress_Flattened";
        private const string OdetteHair = "miHoYo/Avatar/Character_Uber_StockingsShining_Odette_Hair_Flattened";
        private const string NbrBase = "miHoYo/Uber/Character/Character_Uber_NbrBase";
        private const string EmissionRampColor = "miHoYo/Uber/Character/Character_Uber_EmissionRampColor";
        private const string OdettePartner = "miHoYo/Uber/Character/Character_Uber_OdettePartner";
        private const string MoonFairyShader = "miHoYo/Uber/Character/Character_Uber_NPC_MoonFairy";
        private const string ColumbinaIrisShader = "miHoYo/Avatar/Character_Eye_Columbina";
        private const string TransparentShader = "miHoYo/Avatar/Character_Uber_Transparent";
        private const string VeilShader = "miHoYo/Avatar/Character_Uber_TransparentVeil";
        private const string VeilShadowShader = "miHoYo/Avatar/Character_Uber_TransparentVeilShadow";
        private const string CrystalIrisShader = "miHoYo/Avatar/Character_Eye_Uber_Crystal";

        private const string CommonBaseShader = "miHoYo/Particles/Common/Common_Base";
        private const string CommonRampShader = "miHoYo/Particles/Common/Common_Ramp";
        private const string CommonBaseDitherShader = "miHoYo/Particles/Common/Common_Base_WithDither";
        private const string CommonRampDitherShader = "miHoYo/Particles/Common/Common_Ramp_WithDither";
        private const string FurinaBubbleShader = "miHoYo/Effects/Furina_Bubble";
        private const string IceShader = "miHoYo/Particles/Ice_New";
        private const string OneChannelShader = "miHoYo/Particles/OneChannel_New";
        private const string DissolveFourShader = "miHoYo/Particles/Dissolve_4Texs_New";
        private const string DissolveRemapShader = "miHoYo/Particles/Dissolve_4Texs_Remap_New";
        private const string UVMoveShader = "miHoYo/Particles/UVmove_New";
        private const string TwoMasksShader = "miHoYo/Particles/UVmove_2Mask_New";
        internal const string TransparentWeaponShader = "miHoYo/Effects/Weapon_Transparent";
        private const string WeaponsDissolve = "miHoYo/Character/WeaponsDissolve";
        private const string WeaponEffectsShader = "miHoYo/Weapon/Weapon_Effects_Uber";
        private const string DissolveVertexShader = "miHoYo/Uber/Character/Character_Uber_Dissolve_VertAnim";
        internal const string PixelateShader = "miHoYo/Particles/Pixelate/Dissolve_4Texs_Pixelate";
        internal const string DistortionShader = "miHoYo/Particles/Distortion_New";
        internal const string DissolveOneShader = "miHoYo/Particles/Dissolve_OneTex";
        internal const string LiquidShader = "miHoYo/Particles/Liquid_Common_New";
        internal const string DecalOneShader = "miHoYo/Particles/Decal_OneTex_New";
        internal const string DecalMaskShader = "miHoYo/Particles/Decal_OneTexMask_New";
        internal const string DecalDetailShader = "miHoYo/Particles/Decal_OneTexWithDetail_New";
        internal const string FreasnalScreenCubeShader = "miHoYo/Particles/Freasnal_Screen_Cube_New";
        internal const string DeferredMonitorShader = "miHoYo/Uber/EffectStages/Effect_Uber_Deferred_Monitor";
        internal const string GhostShader = "miHoYo/Particles/Ghost";
        internal const string DissolveVertexParticleShader = "miHoYo/Particles/Dissolve_4Texs_VertexAni_New";
        internal const string SlantShader = "miHoYo/Particles/UVmove_UVSlant_New";
        internal const string NahidaPalaceShader = "miHoYo/Effects/Nahida_Palace";
        internal const string PreZFresnelShader = "miHoYo/Particles/PreZ_Fresnel";
        internal const string SkirkTransShader = "miHoYo/Avatar/Character_Base_SkirkTrans";
        internal const string EffectUberShader = "miHoYo/Effects/Effect_Uber";
        internal const string NicoleShadowShader = "miHoYo/Effects/Eff_Nicole_Shadow";
        internal const string NeferShadowShader = "miHoYo/Effects/Eff_Nefer_Shadow";
        private const string FireShader = "miHoYo/Uber/Character/Character_Uber_Fire";

        // Older 7.3 ToonSource exports store the shader PPtr without its name.
        // Resolve the complete reference. Neither a role nor a character ID identifies a shader.
        internal static string SourceShaderName(JObject data)
        {
            if (data["shader"] is not JObject shader) return null;
            if (shader.Value<string>("name") is { Length: > 0 } name) return name;
            return (shader.Value<string>("cab"), shader.Value<long?>("id")) switch
            {
                ("cab-6e58d05f096c660999930176fa94e59c", -5030116878936476770L) => ToonShader,
                ("cab-ffd1d107165fb1c43325a61be443ca16", -6972627514005285953L) => FacialExpressionShader,
                ("cab-426f9fd09cff1efe0ab81649a6868a50", 5283390004352472781L) => StockingsShader,
                ("cab-d65f300e23f58d34b4493c924e40610c", -3040257528017379825L) => CrystalShader,
                ("cab-b147a7a72bd59cc20a724faf6cc422e7", -7230375048941814030L) => MarionetteDress,
                ("cab-e553bf556dcc240ebbbb234a1633c5ac", 7630902907397541388L) => MarionetteDress01,
                ("cab-5c752bab6ac1b3a7a64004dc60361bf8", -6938712786630598651L) => MarionetteHair,
                ("cab-fbd0ba0feb0a9cf46d1508dcc5aa1f61", -5914227283477334417L) => IrisShader,
                ("cab-61aa9198c6edadc2ba155958dfab274f", -6568582180475797101L) => CrystalIrisShader,
                ("cab-e9bca04cf57f9db6f5456fc474903755", 5209336738032072646L) => MoonFairyShader,
                ("cab-649cd497c1a00704825a1c7d3f083f1d", 4902380569277436540L) => ColumbinaIrisShader,
                ("cab-d15a32c640ddca35c7096044a903b9fe", 3698497256150792358L) => TransparentShader,
                ("cab-0607e0176874de42427d3e595a25150c", -439464231021153969L) => VeilShader,
                ("cab-0092676cec2c41c3003e3b8f60072f84", -3630823413588236313L) => VeilShadowShader,
                ("cab-5a39bb445a208e56291901a177663662", -2166126464768669222L) => OdetteBody,
                ("cab-ab5b086bc7cdf0ef5aa7abefb11ae141", -9209815599418366950L) => OdetteBody01,
                ("cab-9dc313de8738f230a39d05c3062815f6", -8308158622293165657L) => OdetteDress01,
                ("cab-c54f660fd7cd72c60d8ba934dd6f3b7e", -2010616775392069035L) => OdetteDress,
                ("cab-bd1e7330221c30e118195ddf5ec632b8", 3555544351309267020L) => OdetteHair,
                ("cab-939234814af355031638476ce97a0573", 8313423752200128587L) => NbrBase,
                ("cab-0d69a59fb071b4b1765a51c00712dd52", 5321138158009215563L) => EmissionRampColor,
                ("cab-46cd568cc45ca9d7eda42287d71573f9", 9133989627921416771L) => OdettePartner,
                ("cab-1fe783052f364584f8d005886b548372", 5803263157474592805L) => CommonBaseShader,
                ("cab-4248889ce412cd857c98e71fc7ccdfdc", -4065600610805236052L) => CommonRampShader,
                ("cab-49ffb22ca5ecfcf35b1601117d3cc969", -7788344689191194885L) => CommonBaseDitherShader,
                ("cab-d0948cde6ff803f4c83f5c641d1d90ab", -47141241784067194L) => CommonRampDitherShader,
                ("cab-bb330040fa5d76e5b02e7244fd49017f", 8994619119122294110L) => FurinaBubbleShader,
                ("cab-0a7b3178366dfed20bac04643efd70ab", 4372112673655025236L) => IceShader,
                ("cab-19bae7b902955dbd79a8099888684f6b", 5118947123844575586L) => OneChannelShader,
                ("cab-87c29bb2dff4964c5c0a63d28364dcbd", -3752097085459523188L) => DissolveFourShader,
                ("cab-49cbe8deeb50b979b3691ed941a1093e", -1985971813020196287L) => DissolveRemapShader,
                ("cab-b34d950f44ac90d50cd5a27d83b46d42", -1634633083005179410L) => UVMoveShader,
                ("cab-6b8494042e3913585d9e7768edc460db", 2203369123075748560L) => TwoMasksShader,
                ("cab-9a190b7294f7ef512f0a7644e53182d8", -5339361248155002594L) => TransparentWeaponShader,
                ("cab-934d3180b7ec710479400f6134b79a4f", -1251681451692190785L) => WeaponsDissolve,
                ("cab-75cd6e12d6dc99c8fc1658822fd08259", 1348442701834639045L) => WeaponEffectsShader,
                ("cab-c6f6d2fb2c8d9f8078fdd19914da42f6", 562551041268198795L) => DissolveVertexShader,
                ("cab-e71bffd09515499ed66b38cc25004aeb", 4083411046209702260L) => NeferShadowShader,
                ("cab-4f5b8aafb10481203e9b15dac4a0927f", 4449705434081227882L) => PixelateShader,
                ("cab-55ce33c37b6b65a906f0169b9404ec75", 1133319614474438875L) => DistortionShader,
                ("cab-642386e43ad15e5872e1e8e9d27fea35", -8756577161776202528L) => DissolveOneShader,
                ("cab-ace4797e10212971e5fe64210e934217", -3740663910123925698L) => LiquidShader,
                ("cab-73ab6ba64d5890c6f6a4d4521e4eade1", 1708647938743719141L) => DecalOneShader,
                ("cab-55e0f743856827c1808ec7e7824ef4a5", -3978441386915595629L) => DecalMaskShader,
                ("cab-522d6754ae62d3c9494fbb213e3998c5", -2461380840356167281L) => DecalDetailShader,
                ("cab-5737fb843ef78cf9af16331a64a92d15", -883023282452132795L) => FreasnalScreenCubeShader,
                ("cab-be0069d34a8823c60cb314f111bd8776", -7288675224339326326L) => DeferredMonitorShader,
                ("cab-45c8da5b4030bbcd73ae45266764917b", -8529089182364557600L) => GhostShader,
                ("cab-3e153d4d9fabe6a598e0783ee039ea0e", 8249857926135774554L) => DissolveVertexParticleShader,
                ("cab-f037ee9b0d4a4d6db39bdb8081b901f8", 1034370875248553840L) => SlantShader,
                ("cab-cc89b9e5e74dc6ada4ec248c90bee3da", 5287065235975928627L) => NahidaPalaceShader,
                ("cab-d1b06a4e0bf87d49ef1d17a92458aa4f", -3261606883722463327L) => PreZFresnelShader,
                ("cab-c380dc1fd4f6fcaf9bbeadb65f50b048", 5080817533988121660L) => SkirkTransShader,
                ("cab-3b30a0cc38bd85a533ff20ea14914e71", 8341689606770880678L) => EffectUberShader,
                ("cab-5adc6193d2748f0feff2e6cb2accd5b3", 3962480666126813202L) => NicoleShadowShader,
                ("cab-fabf7320af3508d254dc38695a3c7bf1", -8833280330745369777L) => FireShader,
                _ => null
            };
        }

        // A non-null list (including an empty list) selects the compiled program.
        // In older exports only the serialized inspector switches are available.
        internal static HashSet<string> SourceKeywords(JToken token)
        {
            if (token is JArray keywords)
                return new HashSet<string>(keywords.Values<string>(), StringComparer.Ordinal);
            if (token?.Type == JTokenType.String)
                return new HashSet<string>(((string)token).Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            return null;
        }

        internal static Dictionary<string, Material> CreateMaterials(string scratch) =>
            CreateMaterials(scratch, DirectorySetting("KATARUNE_TOON_SOURCE"), Roles);

        internal static Dictionary<string, Material> CreateMaterials(string scratch, string source,
            IEnumerable<string> materialKeys, ISet<string> expressionOverlays = null, bool allowEffectMaterials = false)
        {
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            var textures = new Dictionary<long, Texture2D>();
            Texture2D GetTexture(long id)
            {
                if (!textures.TryGetValue(id, out var texture))
                {
                    texture = (Texture2D)ReadTexture(Path.Combine(source, id.ToString()), false);
                    textures.Add(id, texture);
                    AssetDatabase.CreateAsset(texture, $"{scratch}/{id}.asset");
                }
                return texture;
            }

            var cubes = new Dictionary<long, Cubemap>();
            Cubemap GetCube(long id)
            {
                if (cubes.TryGetValue(id, out var cube)) return cube;
                var stem = Path.Combine(source, id.ToString());
                if (!File.Exists(stem + ".json") && !File.Exists(stem + ".tex")) return null;
                cube = (Cubemap)ReadTexture(stem, true);
                cubes.Add(id, cube);
                AssetDatabase.CreateAsset(cube, $"{scratch}/{id}.cubemap.asset");
                return cube;
            }

            foreach (var key in materialKeys.Distinct(StringComparer.Ordinal))
            {
                if (string.IsNullOrEmpty(key) || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || key is "." or "..")
                    throw new InvalidDataException("无效的材质名称。");
                var jsonPath = Path.Combine(source, key + ".json");
                if (!File.Exists(jsonPath)) continue;
                var data = JObject.Parse(File.ReadAllText(jsonPath));
                var original = SourceShaderName(data);
                if (allowEffectMaterials && UsesOriginalEffectProperties(original))
                {
                    var sourceMaterial = CreateNativeEffect(key, data, GetTexture, GetCube, original);
                    materials.Add(key, sourceMaterial);
                    AssetDatabase.CreateAsset(sourceMaterial, $"{scratch}/{key}.mat");
                    continue;
                }
                bool Has(string slot) => data["tex"].Any(t => (string)t["slot"] == slot && (long)t["ptr"]["id"] != 0);
                bool isEffect = !Has("_LightMapTex") && !Has("_ParallaxLayer1Tex") &&
                    (Has("_BaseTex") || Has("_MaskTex") || Has("_DissolveTex") || Has("_NoiseTex"));
                if (isEffect)
                {
                    if (!allowEffectMaterials) continue;
                    var effMat = CreateEffectMaterial(key, data, GetTexture);
                    materials.Add(key, effMat);
                    AssetDatabase.CreateAsset(effMat, $"{scratch}/{key}.mat");
                    continue;
                }
                if (!Has("_MainTex") && !Has("_ParallaxLayer1Tex"))
                {
                    // Untextured placeholders on the character are not visible prop surfaces.
                    if (!allowEffectMaterials || expressionOverlays != null) continue;
                    bool hasColor = data["colors"].Any(c => (string)c["Key"] is "_Color" or "_BaseColor" or "_MainColor");
                    if (!hasColor) continue;
                }
                if (expressionOverlays != null &&
                    data["floats"].Any(f => (string)f["Key"] == "_FacialUVExpressionEnable" && (float)f["Value"] > 0.5f) &&
                    data["tex"].Any(t => (string)t["slot"] == "_FacialExpAtlasTex" && (long)t["ptr"]["id"] != 0))
                    expressionOverlays.Add(key);
                var material = CreateMaterial(key, data, GetTexture, GetCube, allowEffectMaterials);
                materials.Add(key, material);
                AssetDatabase.CreateAsset(material, $"{scratch}/{key}.mat");
            }

            return materials;
        }

        internal static Texture ReadTexture(string stem, bool cube)
        {
            var meta = JObject.Parse(File.ReadAllText(stem + ".json"));
            var format = (string)meta["format"] switch
            {
                "BC4" => TextureFormat.BC4,
                "BC5" => TextureFormat.BC5,
                "BC6H" => TextureFormat.BC6H,
                "BC7" => TextureFormat.BC7,
                "DXT1" => TextureFormat.DXT1,
                "DXT5" => TextureFormat.DXT5,
                "R8" => TextureFormat.R8,
                "Alpha8" => TextureFormat.Alpha8,
                "RGB24" => TextureFormat.RGB24,
                "RGBA32" => TextureFormat.RGBA32,
                _ => throw new InvalidDataException("Unsupported study texture encoding: " + (string)meta["format"])
            };
            var w = (int)meta["m_Width"];
            var h = (int)meta["m_Height"];
            var mips = (int)meta["m_MipCount"];
            var srgb = (int)meta["m_ColorSpace"];
            if (w is < 1 or > 4096 || h is < 1 or > 4096 || mips < 1 ||
                mips > 1 + Mathf.FloorToInt(Mathf.Log(Math.Max(w, h), 2)) || srgb is < 0 or > 1)
                throw new InvalidDataException("Invalid study texture dimensions, mip count or color space.");

            if (cube)
            {
                // Unity raw cubemap data stores one complete mip chain per face (+X to -Z).
                if (w != h || (int?)meta["m_ImageCount"] != 6)
                    throw new InvalidDataException("Expected six square environment faces.");
                if (format == TextureFormat.BC6H && srgb != 0)
                    throw new InvalidDataException("BC6H environment maps require linear color space.");
                var graphics = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetGraphicsFormat(format, srgb == 1);
                if (format == TextureFormat.BC6H && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                    !SystemInfo.IsFormatSupported(graphics, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Sample))
                    throw new NotSupportedException("This graphics device cannot sample BC6H environment maps.");
                var sizes = Enumerable.Range(0, mips).Select(level =>
                    (int)UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipmapSize(
                        w >> level, h >> level, graphics)).ToArray();
                if (new FileInfo(stem + ".tex").Length != 6L * sizes.Sum())
                    throw new InvalidDataException("Invalid cubemap payload length.");
                var bytes = File.ReadAllBytes(stem + ".tex");
                var flags = mips > 1 ? UnityEngine.Experimental.Rendering.TextureCreationFlags.MipChain
                    : UnityEngine.Experimental.Rendering.TextureCreationFlags.None;
                var map = new Cubemap(w, graphics, flags, mips) { name = (string)meta["Name"] };
                int offset = 0;
                for (int face = 0; face < 6; face++)
                for (int level = 0; level < mips; level++)
                {
                    map.SetPixelData(bytes, level, (CubemapFace)face, offset);
                    offset += sizes[level];
                }
                map.Apply(false, false);
                return map;
            }
            var settings = meta["m_TextureSettings"];
            var texture = new Texture2D(w, h, format, mips, linear: srgb == 0)
            {
                name = (string)meta["Name"],
                filterMode = (FilterMode)(int)settings["m_FilterMode"],
                wrapMode = (TextureWrapMode)(int)settings["m_WrapMode"],
                mipMapBias = (float)settings["m_MipBias"],
                anisoLevel = (int)settings["m_Aniso"]
            };
            if (new FileInfo(stem + ".tex").Length != texture.GetRawTextureData<byte>().Length ||
                texture.mipmapCount != mips || texture.format != format || texture.isDataSRGB != (srgb == 1))
                throw new InvalidDataException("Invalid texture payload or format for " + texture.name);
            texture.LoadRawTextureData(File.ReadAllBytes(stem + ".tex"));
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return texture;
        }

        private static bool IsCommonParticle(string shaderName) =>
            shaderName is CommonBaseShader or CommonRampShader or CommonBaseDitherShader or CommonRampDitherShader;

        internal static bool UsesVeilProperties(string shaderName) => shaderName is VeilShader or VeilShadowShader;

        internal static bool UsesOriginalEffectProperties(string shaderName) =>
            IsCommonParticle(shaderName) || shaderName is "Katarune/Particles/Common_Base" or TransparentWeaponShader
                or OneChannelShader or DissolveFourShader or DissolveRemapShader or UVMoveShader or TwoMasksShader
                or IceShader or FurinaBubbleShader or PixelateShader
                or DistortionShader or DissolveOneShader
                or LiquidShader
                or DecalOneShader or DecalMaskShader or DecalDetailShader
                or FreasnalScreenCubeShader
                or DeferredMonitorShader
                or GhostShader
                or DissolveVertexParticleShader or SlantShader
                or NahidaPalaceShader
                or PreZFresnelShader
                or SkirkTransShader
                or EffectUberShader
                or NeferShadowShader or NicoleShadowShader;

        private static Material CreateNativeEffect(string key, JObject data, Func<long, Texture2D> getTexture,
            Func<long, Cubemap> getCube, string original)
        {
            var shader = Shader.Find(IsCommonParticle(original) ? "Katarune/Particles/Common_Base" : original);
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException($"Missing or invalid shader {original} for {key}");
            var mat = new Material(shader) { name = key };
            mat.SetOverrideTag("OriginalShader", original);
            foreach (var item in data["floats"])
            {
                var name = (string)item["Key"];
                if (mat.HasFloat(name)) mat.SetFloat(name, (float)item["Value"]);
            }
            var keywords = SourceKeywords(data["keywords"]);
            // A serialized empty list disables every keyword. Older exports with null keep the stored switches.
            void Switch(string property, string keyword)
            {
                if (keywords != null) mat.SetFloat(property, keywords.Contains(keyword) ? 1 : 0);
            }
            if (IsCommonParticle(original))
            {
                Switch("_EnableCustomData", "ENABLE_CUSTOM_DATA");
                Switch("_DissolveTexToggle", "ENABLE_DISSOVE_ON");
                Switch("_NoiseTexToggle", "ENABLE_NOISE_TEX_ON");
                Switch("_MaskTexToggle", "ENABLE_MASK_TEX_ON");
                Switch("_EnableVertexAnime", "ENABLE_VERTEXANI_ON");
                Switch("_CustomLightToggle", "ENABLE_CUSTOM_LIGHT_ON");
                Switch("_EnableFresnel", "ENABLE_FRESNEL_ON");
                Switch("_DepthFadeToggle", "ENABLE_ALPHA_DEPTH_FADE_ON");
                Switch("_EnableAlphaDistanceFade", "ENABLE_ALPHA_DISTANCE_FADE_ON");
                Switch("_EffectedByFog", "EFFECTED_BY_FOG");
            }
            else if (original == PixelateShader)
            {
                Switch("_DetailTexToggle", "ENABLE_DETAIL_TEX_ON");
                Switch("_MaskTexToggle", "_MASKTEXTOGGLE_ON");
                Switch("_EffectedByFog", "EFFECTED_BY_FOG");
            }
            else if (original is DistortionShader or DissolveOneShader)
                Switch("_EffectedByFog", "EFFECTED_BY_FOG");
            else if (original == LiquidShader)
            {
                Switch("_NoiseToggle", "_NOISETOGGLE_ON");
                Switch("_SOFTPARTICLES", "_SOFTPARTICLES_ON");
            }
            else if (original is DecalOneShader or DecalMaskShader or DecalDetailShader)
            {
                Switch("_TurnOnAnnularUV", "ANNULAR_UV_ON");
                if (original == DecalMaskShader) Switch("_2ColorLerpToggle", "_2COLORLERPTOGGLE_ON");
                if (original == DecalDetailShader) Switch("_NoiseTexToggleOnDetail", "_NOISETEXTOGGLEONDETAIL_ON");
            }
            else if (original == GhostShader)
            {
                Switch("_DetailToggle", "ENABLE_DETAIL_ON");
                Switch("_DissolveTexToggle", "ENABLE_DISSOVE_ON");
                Switch("_NoiseTexToggle", "ENABLE_NOISE_TEX_ON");
                Switch("_MaskTexToggle", "ENABLE_MASK_TEX_ON");
                Switch("_EnableFresnel", "ENABLE_FRESNEL_ON");
                Switch("_EffectedByFog", "EFFECTED_BY_FOG");
            }
            else if (original == NahidaPalaceShader)
                Switch("_SOFTPARTICLES", "_SOFTPARTICLES_ON");
            else if (original == IceShader)
                Switch("_GradientColorToggle", "_GRADIENTCOLORTOGGLE_ON");
            else if (original is OneChannelShader or DissolveFourShader or DissolveRemapShader or DissolveVertexParticleShader
                or UVMoveShader or TwoMasksShader or SlantShader or FurinaBubbleShader)
            {
                Switch("_SOFTPARTICLES", "_SOFTPARTICLES_ON");
                Switch("_EffectedByFog", "EFFECTED_BY_FOG");
                bool dissolve = original is DissolveFourShader or DissolveRemapShader or DissolveVertexParticleShader;
                if (dissolve || original is UVMoveShader or TwoMasksShader or SlantShader)
                    Switch("_NoiseTexToggle", "_NOISETEXTOGGLE_ON");
                if (dissolve || original is UVMoveShader or SlantShader)
                    Switch("_MaskTexToggle", "_MASKTEXTOGGLE_ON");
                if (dissolve) Switch("_NoiseTexToggleOnBaseTex", "_NOISETEXTOGGLEONBASETEX_ON");
                if (original == DissolveFourShader) Switch("_AlphaFadeByDistanceToggle", "_ALPHAFADEDISTANCETOGGLE_ON");
                if (original is TwoMasksShader or SlantShader) Switch("_AlphaSoftedgeToggle", "_ALPHASOFTEDGETOGGLE_ON");
            }
            if (mat.FindPass("DISTORTIONVECTORS") >= 0)
            {
                // Some materials override the shader's default, including ordinary dissolve particles.
                var allow = (string)data["stringTagMap"]?["AllowDistortionVectors"] ?? mat.GetTag("AllowDistortionVectors", false);
                bool enabled = string.Equals(allow, "true", StringComparison.OrdinalIgnoreCase);
                mat.SetOverrideTag("AllowDistortionVectors", allow);
                mat.SetShaderPassEnabled("DistortionVectors", enabled);
                if (enabled) mat.SetOverrideTag("DistortionVectors", "Required");
            }
            foreach (var item in data["colors"])
            {
                var name = (string)item["Key"];
                int index = shader.FindPropertyIndex(name);
                if (index < 0) continue;
                var v = item["Value"];
                var value = new Vector4((float)v["R"], (float)v["G"], (float)v["B"], (float)v["A"]);
                if (shader.GetPropertyType(index) == ShaderPropertyType.Color) mat.SetColor(name, value);
                else if (shader.GetPropertyType(index) == ShaderPropertyType.Vector) mat.SetVector(name, value);
            }
            foreach (var item in data["tex"])
            {
                var name = (string)item["slot"];
                if (!mat.HasTexture(name)) continue;
                var id = (long)item["ptr"]["id"];
                if (id != 0) mat.SetTexture(name, name == "_CubeMap" ? (Texture)getCube(id) : getTexture(id));
                if (item["scale"] is JObject scale)
                    mat.SetTextureScale(name, new Vector2((float)scale["X"], (float)scale["Y"]));
                if (item["offset"] is JObject offset)
                    mat.SetTextureOffset(name, new Vector2((float)offset["X"], (float)offset["Y"]));
            }
            if ((int?)data["queue"] is int queue && queue is >= 0 and <= 5000)
                mat.renderQueue = queue;
            Debug.Log($"NativeToonStudy {original} {key}: queue={mat.renderQueue}");
            return mat;
        }

        private static Material CreateEffectMaterial(string key, JObject data, Func<long, Texture2D> getTexture)
        {
            var shader = Shader.Find(EffectShader);
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Missing or invalid effect shader for " + key);
            var mat = new Material(shader) { name = key };
            var slots = data["tex"].ToDictionary(t => (string)t["slot"]);
            var floats = data["floats"].ToDictionary(t => (string)t["Key"], t => (float)t["Value"]);
            var colors = data["colors"].ToDictionary(t => (string)t["Key"], t => t["Value"]);

            bool TryBindTex(string targetProp, params string[] candidates)
            {
                foreach (var name in candidates)
                {
                    if (!slots.TryGetValue(name, out var s) || (long)s["ptr"]["id"] == 0) continue;
                    mat.SetTexture(targetProp, getTexture((long)s["ptr"]["id"]));
                    var scale = s["scale"];
                    var offset = s["offset"];
                    if (scale != null)
                        mat.SetTextureScale(targetProp, new Vector2((float)scale["X"], (float)scale["Y"]));
                    if (offset != null)
                        mat.SetTextureOffset(targetProp, new Vector2((float)offset["X"], (float)offset["Y"]));
                    return true;
                }
                return false;
            }

            float FloatOr(float fallback, params string[] keys)
            {
                foreach (var k in keys)
                    if (floats.TryGetValue(k, out var v) && float.IsFinite(v)) return v;
                return fallback;
            }

            Color ColorOr(Color fallback, params string[] keys)
            {
                foreach (var k in keys)
                    if (colors.TryGetValue(k, out var c))
                    {
                        var col = new Color((float)c["R"], (float)c["G"], (float)c["B"], (float)c["A"]);
                        if (float.IsFinite(col.r + col.g + col.b + col.a)) return col;
                    }
                return fallback;
            }

            TryBindTex("_BaseTex", "_BaseTex", "_MainTex");
            string sourceShader = SourceShaderName(data);
            if (sourceShader != null) mat.SetOverrideTag("OriginalShader", sourceShader);
            float colorChannel = FloatOr(4f, "_BaseTexColorChannelSwitch");
            float alphaChannel = FloatOr(3f, "_BaseTexAlphaChannelSwitch");
            mat.SetVector("_BaseChannels", new Vector4(
                colorChannel, alphaChannel,
                FloatOr(0f, "_BaseTexColorChannelInvert"), FloatOr(0f, "_BaseTexAlphaChannelInvert")));
            mat.SetColor("_BaseTexLerpColorDark", ColorOr(Color.black, "_BaseTexLerpColorDark", "_LerpColorDark"));
            mat.SetColor("_BaseTexLerpColorLight", ColorOr(Color.white, "_BaseTexLerpColorLight", "_LerpColorLight"));
            if (FloatOr(1f, "_MaskTexToggle") > .5f && TryBindTex("_MaskTex", "_MaskTex"))
            {
                mat.EnableKeyword("_EFFECT_MASK");
                mat.SetFloat("_MaskChannel", FloatOr(0f, "_MaskTexChannelSwitch", "_MaskChannel"));
            }
            if (FloatOr(1f, "_NoiseTexToggle") > .5f && TryBindTex("_NoiseTex", "_NoiseTex"))
            {
                mat.EnableKeyword("_EFFECT_NOISE");
                mat.SetVector("_NoiseParams", new Vector4(
                    FloatOr(0f, "_NoiseTex_Uspeed", "_NoiseTexUspeed", "_NoiseSpeedU"),
                    FloatOr(0f, "_NoiseTex_Vspeed", "_NoiseTexVspeed", "_NoiseSpeedV"),
                    FloatOr(0.1f, "_NoiseStrength", "_NoiseIntensity", "_Noise_U_Scale", "_EmissionNoiseScale"), 0f));
            }
            if (FloatOr(1f, "_DissolveTexToggle") > .5f && TryBindTex("_DissolveTex", "_DissolveTex", "_WeaponDissolveTex"))
            {
                mat.EnableKeyword("_EFFECT_DISSOLVE");
                mat.SetFloat("_DissolveProgress", Mathf.Clamp01(FloatOr(0f, "_DirectionDissolveValue", "_DissolveVal", "_ClipDissolveValue", "_DissolveValue")));
                mat.SetFloat("_DissolveEdgeWidth", Mathf.Clamp(FloatOr(0.05f, "_DissolveEdgeWidth", "_DissolveEdgeColorWidth", "_DissolveEdgeFade"), 0f, 0.5f));
                mat.SetFloat("_DissolveDirection", FloatOr(0f, "_DirectionDissolveToggle", "_DissolveDirection_Toggle") > 0.5f ? 1f : 0f);
                mat.SetVector("_DissolveSpeed", new Vector4(
                    FloatOr(0f, "_DissolveTex_Uspeed", "_DissolveTexUspeed"), FloatOr(0f, "_DissolveTex_Vspeed", "_DissolveTexVspeed"),
                    FloatOr(0f, "_DissolveTexChannelSwitch"), 0f));
                mat.SetColor("_DissolveEdgeColor", ColorOr(Color.white, "_DissolveEdgeColor", "_EdgeColor"));
            }
            if (TryBindTex("_MatcapTex", "_MatcapTex", "_MatCap"))
            {
                mat.EnableKeyword("_EFFECT_MATCAP");
                mat.SetFloat("_MatcapIntensity", FloatOr(1f, "_MatCapIntensity", "_MatcapIntensity"));
            }

            var fresnelColor = ColorOr(Color.clear, "_FresnelColor", "_RimColor");
            if (FloatOr(1f, "_EnableFresnel") > .5f && (fresnelColor.maxColorComponent > 0.001f || fresnelColor.a > 0.001f))
            {
                mat.EnableKeyword("_EFFECT_FRESNEL");
                mat.SetColor("_FresnelColor", fresnelColor);
                mat.SetFloat("_FresnelPower", Mathf.Max(0.1f, FloatOr(3f, "_FresnelPower", "_RimPower")));
            }

            mat.SetColor("_Color", ColorOr(Color.white, "_Color", "_TintColor", "_BaseColor", "_MainColor"));
            mat.SetColor("_EmissionColor", ColorOr(Color.white, "_EmissionColor", "_EmissionColor_MHY"));
            mat.SetFloat("_EmissionScaler", Mathf.Max(0f, FloatOr(1f, "_EmissionScaler", "_EmissionIntensity", "_ColorBrightness", "_BloomFactor")));
            mat.SetFloat("_AlphaScale", Mathf.Max(0f, FloatOr(1f, "_Alpha", "_AlphaScale", "_MainAlpha") *
                FloatOr(1f, "_AlphaBrightness") * FloatOr(1f, "_BaseTexAlphaBrightness", "_BaseTexAlphaScaler")));
            mat.SetFloat("_DitherAlpha", Mathf.Clamp01(FloatOr(1f, "_DitherAlpha")));
            mat.SetVector("_BaseSpeed", new Vector4(
                FloatOr(0f, "_BaseTex_Uspeed", "_BaseTexUspeed", "_MainTexUspeed"), FloatOr(0f, "_BaseTex_Vspeed", "_BaseTexVspeed", "_MainTexVspeed"),
                FloatOr(0f, "_MaskTex_Uspeed", "_MaskTexUspeed"), FloatOr(0f, "_MaskTex_Vspeed", "_MaskTexVspeed")));

            var srcBlend = FloatOr((float)BlendMode.SrcAlpha, "_SrcBlendMode", "_SrcBlend");
            var dstBlend = FloatOr((float)BlendMode.OneMinusSrcAlpha, "_DstBlendMode", "_DstBlend");
            mat.SetFloat("_SrcBlend", srcBlend);
            mat.SetFloat("_DstBlend", dstBlend);
            mat.SetFloat("_BlendOp", FloatOr(0f, "_BlendOP", "_BlendOp"));
            mat.SetFloat("_CullMode", FloatOr((float)CullMode.Off, "_CullMode", "_Cull"));
            mat.SetFloat("_ZWrite", FloatOr(0f, "_ZWrite", "_Zwrite"));
            var queue = (int?)data["queue"];
            mat.renderQueue = queue is >= 1000 and <= 5000 ? queue.Value : (int)RenderQueue.Transparent;
            Debug.Log($"NativeToonStudy Effect {key}: blend=({srcBlend},{dstBlend}) queue={mat.renderQueue}");
            return mat;
        }

        private static Material CreateMaterial(string key, JObject data, Func<long, Texture2D> getTexture, Func<long, Cubemap> getCube, bool allowSimpleProp = false)
        {
            var matName = data.Value<string>("Name") ?? key;
            var role = matName.Contains("_Mat_", StringComparison.Ordinal)
                ? matName[(matName.IndexOf("_Mat_", StringComparison.Ordinal) + 5)..]
                : key;
            var slots = data["tex"].ToDictionary(t => (string)t["slot"]);
            bool HasSlot(string slotName) => slots.TryGetValue(slotName, out var s) && (long)s["ptr"]["id"] != 0;

            string sourceShader = SourceShaderName(data);
            bool transparent = sourceShader is TransparentShader or VeilShader or VeilShadowShader;
            // Legacy texture-only exports without a shader reference.
            if (sourceShader == null && !HasSlot("_LightMapTex") && !HasSlot("_ParallaxLayer1Tex") &&
                role is "Pupil" or "VeilShadow" or "Veil" or "Ribbon")
            {
                if (!HasSlot("_MainTex")) throw new InvalidDataException("Missing overlay texture " + key);
                var overlay = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = key };
                overlay.SetTexture("_BaseMap", getTexture((long)slots["_MainTex"]["ptr"]["id"]));
                overlay.SetFloat("_Cull", (float)CullMode.Off);
                var scalars = data["floats"].ToDictionary(t => (string)t["Key"], t => (float)t["Value"]);
                if (scalars.TryGetValue("_MainTexAlphaUse", out var mode) && mode == 1)
                {
                    if (!scalars.TryGetValue("_MainTexAlphaCutoff", out var cutoff) ||
                        !float.IsFinite(cutoff) || cutoff < 0 || cutoff > 1)
                        throw new InvalidDataException("Invalid overlay cutoff for " + key);
                    overlay.SetFloat("_AlphaClip", 1);
                    overlay.SetFloat("_Cutoff", cutoff);
                    overlay.EnableKeyword("_ALPHATEST_ON");
                }
                if (role != "Pupil")
                {
                    overlay.SetFloat("_Surface", 1);
                    overlay.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    overlay.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    // The desktop consumes accumulated coverage separately from the source RGB blend.
                    overlay.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    overlay.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    overlay.SetFloat("_ZWrite", 0);
                    overlay.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    overlay.SetOverrideTag("RenderType", "Transparent");
                    overlay.renderQueue = (int)RenderQueue.Transparent;
                }
                return overlay;
            }
            bool iris = sourceShader is IrisShader or CrystalIrisShader or ColumbinaIrisShader ||
                HasSlot("_ParallaxLayer1Tex") && HasSlot("_SDFGradientMap");
            // A material may retain both textures. Only the source switch selects the face program.
            bool Enabled(string property) => data["floats"].Any(p => (string)p["Key"] == property && (float)p["Value"] > 0);
            var keywords = SourceKeywords(data["keywords"]);
            bool sdf = keywords?.Contains("ENABLE_FACE_SDF_ON") ?? Enabled("_UseFaceSDF");
            bool mapped = keywords?.Contains("FACE_MAP_NEW_ON") ?? Enabled("_UseFaceMapNew");
            if (keywords == null && !sdf && !mapped && !data["floats"].Any(p => (string)p["Key"] is "_UseFaceSDF" or "_UseFaceMapNew"))
            {
                sdf = HasSlot("_FaceSdfMap");
                mapped = HasSlot("_FaceMapTex");
            }
            if (sdf && mapped) throw new InvalidDataException("Ambiguous face program for " + key);
            bool face = !iris && (sdf || mapped);
            if (!face && !iris && role is "Face" or "Eye" or "Brow")
                throw new InvalidDataException("Missing face shadow texture for " + key);
            var shaderName = transparent ? sourceShader : iris ? IrisShader : ToonShader;
            var shader = Shader.Find(shaderName);
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Missing or invalid study shader for " + key);
            var material = new Material(shader) { name = key };
            if (sourceShader != null) material.SetOverrideTag("OriginalShader", sourceShader);
            bool disableOutline = data["disabled"] is JArray disabled
                ? disabled.Values<string>().Contains("HYBRIDDEFERREDOUTLINE", StringComparer.OrdinalIgnoreCase)
                : role == "Brow" || (role == "Eye" && !Enabled("_FacialUVExpressionEnable"));
            if (disableOutline)
                material.SetShaderPassEnabled("SRPDefaultUnlit", false);

            // Whitelist by declared shader type. Do not transfer arbitrary keywords or render state.
            int count = 0;
            foreach (var item in data["floats"])
            {
                var prop = (string)item["Key"];
                int index = shader.FindPropertyIndex(prop);
                if (index < 0 || shader.GetPropertyType(index) is not (ShaderPropertyType.Float or ShaderPropertyType.Range)) continue;
                float value = (float)item["Value"];
                if (!float.IsFinite(value)) throw new InvalidDataException("Invalid scalar " + prop);
                if (prop == "_MainTexAlphaCutoff" && (value < 0 || value > 1))
                    throw new InvalidDataException("Invalid alpha cutoff for " + key);
                material.SetFloat(prop, value);
                count++;
            }
            foreach (var item in data["colors"])
            {
                var prop = (string)item["Key"];
                int index = shader.FindPropertyIndex(prop);
                if (index < 0) continue;
                var c = item["Value"];
                var vector = new Vector4((float)c["R"], (float)c["G"], (float)c["B"], (float)c["A"]);
                if (!float.IsFinite(vector.sqrMagnitude)) throw new InvalidDataException("Invalid vector " + prop);
                switch (shader.GetPropertyType(index))
                {
                    case ShaderPropertyType.Color: material.SetColor(prop, vector); break;
                    case ShaderPropertyType.Vector: material.SetVector(prop, vector); break;
                    default: continue;
                }
                count++;
            }

            // BACK_FACE_ON controls the back-side normal and UV independently of Cull.
            if (keywords != null && material.HasFloat("_DrawBackFace"))
                material.SetFloat("_DrawBackFace", keywords.Contains("BACK_FACE_ON") ? 1 : 0);
            if ((int?)data["queue"] is int queue && queue is >= 0 and <= 5000)
                material.renderQueue = queue;

            void BindTexture(string targetProp, string sourceSlot, bool required)
            {
                if (!material.HasTexture(targetProp)) return;
                if (!slots.TryGetValue(sourceSlot, out var slot) || (long)slot["ptr"]["id"] == 0)
                {
                    if (required) throw new InvalidDataException("Missing texture " + key + "." + sourceSlot);
                    return;
                }
                var scale = slot["scale"];
                var offset = slot["offset"];
                if (targetProp == "_MainTex" && !iris)
                {
                    var tiling = new Vector2((float)scale["X"], (float)scale["Y"]);
                    var shift = new Vector2((float)offset["X"], (float)offset["Y"]);
                    if (!float.IsFinite(tiling.sqrMagnitude) || !float.IsFinite(shift.sqrMagnitude))
                        throw new InvalidDataException("Invalid UV transform for " + key + "." + sourceSlot);
                    material.SetTextureScale(targetProp, tiling);
                    material.SetTextureOffset(targetProp, shift);
                }
                else if (targetProp != "_StockingsDetailTex" && ((float)scale["X"] != 1 || (float)scale["Y"] != 1 ||
                    (float)offset["X"] != 0 || (float)offset["Y"] != 0))
                    throw new InvalidDataException("Non-identity UV transform for " + key + "." + sourceSlot);
                material.SetTexture(targetProp, getTexture((long)slot["ptr"]["id"]));
            }

            if (transparent)
            {
                BindTexture("_MainTex", "_MainTex", required: true);
                BindTexture("_LightMapTex", "_LightMapTex", required: false);
                if (sourceShader != VeilShadowShader)
                {
                    if (keywords?.Contains("BUMP_TEXTURELINE_MAP") ?? Enabled("_UseBumpMap"))
                    {
                        BindTexture("_BumpMap", "_BumpMap", required: true);
                        material.EnableKeyword("BUMP_TEXTURELINE_MAP");
                    }
                    if (keywords?.Contains("ENABLE_CHARACTER_SHINING_ON") ?? Enabled("_UseCharacterShining"))
                        material.EnableKeyword("ENABLE_CHARACTER_SHINING_ON");
                    // TransparentVeil has no Fresnel block even on Wing, whose
                    // serialized keyword list includes ENABLE_FRESNEL_ON.
                    if (sourceShader == TransparentShader && (keywords?.Contains("ENABLE_FRESNEL_ON") ?? Enabled("_EnableFresnel")))
                        material.EnableKeyword("ENABLE_FRESNEL_ON");
                }
                if (sourceShader is VeilShader or VeilShadowShader)
                {
                    BindTexture("_CharacterDirectionDissolveTex", "_CharacterDirectionDissolveTex", Enabled("_EnableCharacterDirectionDissolve"));
                    BindTexture("_CharacterDirectionDissolveEdgeRamp", "_CharacterDirectionDissolveEdgeRamp", false);
                    BindTexture("_CharacterDissolveV2Tex", "_CharacterDissolveV2Tex", Enabled("_EnableCharacterDissolveV2"));
                    BindTexture("_CharacterDissolveV2EdgeColorRampTex", "_CharacterDissolveV2EdgeColorRampTex", false);
                }
                return material;
            }

            int boundTextures = 0;
            void BindEffect(string toggle, string texture)
            {
                if (!material.HasProperty(toggle) || material.GetFloat(toggle) <= 0.5f) return;
                // Some variants serialize the switch even when no map is assigned.
                if (!HasSlot(texture))
                {
                    material.SetFloat(toggle, 0);
                    return;
                }
                BindTexture(texture, texture, required: true);
                boundTextures++;
            }
            if (sourceShader == ColumbinaIrisShader)
            {
                material.EnableKeyword("EYE_COLUMBINA");
                BindTexture("_MainTex", "_MainTex", required: true);
                BindTexture("_LayersTex", "_LayersTex", required: true);
                boundTextures += 2;
            }
            else if (iris)
            {
                foreach (var prop in new[] { "_MainTex", "_ParallaxLayer1Tex", "_ParallaxLayer2Tex",
                    "_ParallaxLayer3Tex", "_EyeMaskWithMatcap", "_PackedHighlightRampTex",
                    "_PackedParallaxLayerRampTex", "_SDFGradientMap", "_BaseMatcapPackedTex", "_NoiseRadialCausticMap" })
                {
                    bool req = prop is "_MainTex" or "_ParallaxLayer1Tex" or "_SDFGradientMap";
                    BindTexture(prop, prop, req);
                    if (HasSlot(prop)) boundTextures++;
                }
                // Keep explicit switches even when a disabled layer still has a texture.
                // Older bundles can omit switches entirely.
                void EyeSwitch(string toggle, string slot)
                {
                    if (!data["floats"].Any(p => (string)p["Key"] == toggle))
                        material.SetFloat(toggle, HasSlot(slot) ? 1 : 0);
                    if (material.GetFloat(toggle) > 0 && !HasSlot(slot))
                        throw new InvalidDataException($"Missing texture {key}.{slot} for {toggle}");
                }
                for (int i = 1; i <= 3; i++)
                {
                    string layer = "_ParallaxLayer" + i;
                    EyeSwitch(layer, layer + "Tex");
                    if (material.GetFloat(layer) > 0 && Enabled(layer + "UseRamp") && !HasSlot("_PackedParallaxLayerRampTex"))
                        throw new InvalidDataException($"Missing eye ramp for {key}.{layer}");
                }
                EyeSwitch("_BaseMatcapSettings", "_BaseMatcapPackedTex");
                EyeSwitch("_HighlightSettings", "_SDFGradientMap");
                EyeSwitch("_MatcapSettings", "_EyeMaskWithMatcap");
                if (Enabled("_UseNoiseRadialCaustic") && !HasSlot("_NoiseRadialCausticMap"))
                    throw new InvalidDataException("Missing noise map for " + key);
                if (Enabled("_UseHighlightRamp") && !HasSlot("_PackedHighlightRampTex"))
                    throw new InvalidDataException("Missing highlight ramp for " + key);
            }
            else if (face)
            {
                BindTexture("_MainTex", "_MainTex", required: true);
                BindTexture("_LightMapTex", "_LightMapTex", required: true);
                boundTextures += 2;
                var faceTexture = sdf ? "_FaceSdfMap" : "_FaceMapTex";
                material.EnableKeyword(sdf ? "ENABLE_FACE_SDF_ON" : "FACE_MAP_NEW_ON");
                BindTexture(faceTexture, faceTexture, required: true);
                boundTextures++;
                if (Enabled("_UseEyeMask"))
                {
                    BindTexture("_EyeMask", "_EyeMask", required: true);
                    boundTextures++;
                }
                if (Enabled("_FacialUVExpressionEnable"))
                {
                    BindTexture("_FacialExpAtlasTex", "_FacialExpAtlasTex", required: true);
                    boundTextures++;
                }
            }
            else
            {
                bool simpleProp = allowSimpleProp && !HasSlot("_LightMapTex");
                BindTexture("_MainTex", "_MainTex", required: !simpleProp);
                if (simpleProp)
                {
                    material.EnableKeyword("_PROP_SIMPLE");
                    if (HasSlot("_MainTex")) boundTextures += 1;
                }
                else
                {
                    BindTexture("_LightMapTex", "_LightMapTex", required: true);
                    BindTexture("_PackedShadowRampTex", "_PackedShadowRampTex", required: false);
                    boundTextures += 2 + (HasSlot("_PackedShadowRampTex") ? 1 : 0);
                }

                if (Enabled("_UseBumpMap"))
                {
                    string slot = Enabled("_PackageNormalMapToggle") ? "_NormalPackageMap" : "_BumpMap";
                    BindTexture(slot, slot, required: true);
                    boundTextures++;
                }

                if (HasSlot("_MTMap")) { BindTexture("_MTMap", "_MTMap", required: false); boundTextures++; }
                if (HasSlot("_MTSpecularRamp")) { BindTexture("_MTSpecularRamp", "_MTSpecularRamp", required: false); boundTextures++; }
                BindEffect("_EnableMatCap", "_MatCap");
                if (Enabled("_UseCharacterStockings"))
                {
                    BindTexture("_StockingsDetailTex", "_StockingsDetailTex", required: true);
                    boundTextures++;
                    if (Enabled("_UseGradientStocking") && Enabled("_UseGradientStockingRampColor"))
                    {
                        BindTexture("_StockingsShadowRamp", "_StockingsShadowRamp", required: true);
                        boundTextures++;
                    }
                    material.EnableKeyword("_TOON_STOCKINGS");
                }
                // The flattened programs bake different grids, masks and tints
                // from the editable V2 CopyID properties retained on the material.
                if (sourceShader is OdetteBody or OdetteBody01 or OdetteDress01)
                {
                    BindTexture("_ShiningCustomIDMask_V2", "_ShiningCustomIDMask_V2", required: true);
                    boundTextures++;
                    if (sourceShader == OdetteBody)
                    {
                        BindTexture("_AnisoSilkThreadMap", "_AnisoSilkThreadMap", required: true);
                        boundTextures++;
                    }
                    material.EnableKeyword(sourceShader switch
                    {
                        OdetteBody => "ODETTE_BODY",
                        OdetteBody01 => "ODETTE_BODY01",
                        _ => "ODETTE_DRESS01"
                    });
                }
                else
                {
                    BindEffect("_UseCharacterShining_V2", "_ShiningCustomIDMask_V2");
                    if (material.GetFloat("_UseCharacterShining_V2") > 0.5f && HasSlot("_BumpMap"))
                        BindSparkleLayers(material, data);
                    BindEffect("_AnisoSilkUseThreadMapMask", "_AnisoSilkThreadMap");
                    if (Enabled("_UseCharacterShining") || material.GetFloat("_UseCharacterShining_V2") > 0.5f)
                        material.EnableKeyword(sourceShader switch
                        {
                            MarionetteDress or MarionetteDress01 or MarionetteHair => "MARIONETTE_NEW_SHINING",
                            StockingsShader => "STOCKINGS_NEW_SHINING",
                            _ => "_TOON_SHINING"
                        });
                    if (material.GetFloat("_AnisoSilkUseThreadMapMask") > 0.5f)
                        material.EnableKeyword("_TOON_SILK");
                }
                if (material.GetFloat("_EnableCubeMap") > 0.5f)
                {
                    var cube = HasSlot("_CubeMap") ? getCube((long)slots["_CubeMap"]["ptr"]["id"]) : null;
                    if (cube)
                    {
                        material.SetTexture("_CubeMap", cube);
                        boundTextures++;
                    }
                    else
                    {
                        Debug.LogWarning("Missing environment map for " + key + ", disabling CubeMap.");
                        material.SetFloat("_EnableCubeMap", 0);
                    }
                }
                if (sourceShader == NbrBase &&
                    (keywords?.Contains("ENABLE_CHARACTER_NBRBASE_ON") ?? Enabled("_UseCharacterNbrBase")))
                {
                    BindTexture("_NbrRefTex", "_NbrRefTex", required: true);
                    boundTextures++;
                    material.EnableKeyword("ENABLE_CHARACTER_NBRBASE_ON");
                }
                if (sourceShader == EmissionRampColor &&
                    (keywords?.Contains("ENABLE_EMISSION_RAMP_COLOR_ON") ?? Enabled("_EnableEmissionRampColor")))
                {
                    BindTexture("_EmissRampColorTex", "_EmissRampColorTex", required: true);
                    boundTextures++;
                    material.EnableKeyword("ENABLE_EMISSION_RAMP_COLOR_ON");
                }
                if (sourceShader == MoonFairyShader)
                {
                    foreach (string slot in new[] { "_BaseOneTexture", "_BaseOneRamp", "_StarTex", "_StarMask",
                                 "_BlockHighlightMask", "_BrightLineTex", "_BrightLineMask",
                                 "_CharacterEmissionTwoColorTex", "_CharacterEmissionTwoColorMask" })
                    {
                        if (!HasSlot(slot)) continue;
                        BindTexture(slot, slot, required: true);
                        boundTextures++;
                    }
                    material.EnableKeyword("NPC_MOON_FAIRY");
                }

                if (sourceShader == OdettePartner)
                {
                    material.EnableKeyword("ODETTE_PARTNER");
                    if (Enabled("_EnableFrostOverlay"))
                    {
                        BindTexture("_FrostNormalTex", "_FrostNormalTex", required: true);
                        BindTexture("_FrostPatternTex", "_FrostPatternTex", required: true);
                        boundTextures += 2;
                        // The unassigned slot uses the original unity_DefaultCube.
                        if (HasSlot("_FrostEnvCube"))
                        {
                            material.SetTexture("_FrostEnvCube", getCube((long)slots["_FrostEnvCube"]["ptr"]["id"]));
                            boundTextures++;
                        }
                    }
                }
                else if (sourceShader is CrystalShader or OdetteDress or OdetteHair)
                {
                    if (Enabled("_EnableFakeDiamondInternalLight") || HasSlot("_NormalTex"))
                    {
                        BindTexture("_NormalTex", "_NormalTex", required: true);
                        boundTextures++;
                    }
                    material.EnableKeyword(sourceShader == CrystalShader ? "CHARACTER_UBER_CRYSTAL" : "ODETTE_CRYSTAL");
                }
                else if (material.GetFloat("_EnableMatCap") > 0.5f || material.GetFloat("_EnableCubeMap") > 0.5f)
                    material.EnableKeyword("_TOON_REFLECTION");

                bool weapon = sourceShader == WeaponEffectsShader &&
                    (keywords?.Contains("ENABLE_CHARACTER_WEAPON_EFFECTS_ON") ?? Enabled("_UseCharacterWeaponEffects"));
                if (weapon || sourceShader == WeaponsDissolve)
                {
                    BindTexture("_WeaponPatternTex", "_WeaponPatternTex", required: true);
                    BindTexture("_WeaponDissolveTex", "_WeaponDissolveTex", required: true);
                    if (sourceShader == WeaponsDissolve)
                    {
                        BindTexture("_ScanPatternTex", "_ScanPatternTex", required: true);
                        boundTextures++;
                        material.EnableKeyword("WEAPONS_DISSOLVE");
                    }
                    else material.EnableKeyword("ENABLE_CHARACTER_WEAPON_EFFECTS_ON");
                    boundTextures += 2;
                }
                bool v2 = sourceShader == DissolveVertexShader && Enabled("_EnableCharacterDissolveV2");
                bool direction = sourceShader == FireShader &&
                    (keywords?.Contains("ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON") ?? Enabled("_EnableCharacterDirectionDissolve"));
                if (v2 || direction)
                {
                    var field = v2 ? "_CharacterDissolveV2Tex" : "_CharacterDirectionDissolveTex";
                    var ramp = v2 ? "_CharacterDissolveV2EdgeColorRampTex" : "_CharacterDirectionDissolveEdgeRamp";
                    BindTexture(field, field, required: true);
                    BindTexture(ramp, ramp, required: false);
                    BindTexture("_NoiseTex", "_NoiseTex", required: Enabled("_EnableNoiseTex"));
                    boundTextures += 1 + (HasSlot(ramp) ? 1 : 0) + (HasSlot("_NoiseTex") ? 1 : 0);
                    material.EnableKeyword(v2 ? "CHARACTER_DISSOLVE_V2" : "ENABLE_CHARACTER_DIRECTION_DISSOLVE_ON");
                }
                string dissolveSlot = sourceShader is WeaponsDissolve or WeaponEffectsShader or DissolveVertexShader or FireShader ? null
                    : HasSlot("_DissolveTex") ? "_DissolveTex"
                    : HasSlot("_WeaponDissolveTex") ? "_WeaponDissolveTex"
                    : allowSimpleProp && HasSlot("_CharacterDirectionDissolveTex") ? "_CharacterDirectionDissolveTex"
                    : HasSlot("_CharacterDissolveV2Tex") ? "_CharacterDissolveV2Tex"
                    : null;
                if (dissolveSlot != null)
                {
                    BindTexture("_DissolveTex", dissolveSlot, required: false);
                    material.EnableKeyword("_TOON_DISSOLVE");
                    if (allowSimpleProp && dissolveSlot is ("_CharacterDirectionDissolveTex" or "_CharacterDissolveV2Tex"))
                        BindPropDissolve(material, data, dissolveSlot);
                    boundTextures++;
                }
            }
            Debug.Log($"NativeToonStudy {key}: {boundTextures} textures, {count} matching parameters.");
            return material;
        }

        private static void BindPropDissolve(Material mat, JObject data, string slot)
        {
            var floats = data["floats"].ToDictionary(t => (string)t["Key"], t => (float)t["Value"]);
            var vectors = data["colors"].ToDictionary(t => (string)t["Key"], t => t["Value"]);
            var baseName = slot[..^3];
            bool directional = slot == "_CharacterDirectionDissolveTex";
            float F(string suffix, float fallback = 0) => floats.GetValueOrDefault(baseName + suffix, fallback);
            Vector4 V(string suffix, Vector4 fallback) =>
                vectors.TryGetValue(baseName + suffix, out var v)
                    ? new Vector4((float)v["R"], (float)v["G"], (float)v["B"], (float)v["A"]) : fallback;
            var st = V("TexST", new Vector4(1, 1, 0, 0));
            mat.SetTextureScale("_DissolveTex", new Vector2(st.x, st.y));
            mat.SetTextureOffset("_DissolveTex", new Vector2(st.z, st.w));
            mat.SetVector("_DissolveSpeed", new Vector4(F("Tex_Uspeed"), F("Tex_Vspeed"), F("TexChannelSwitch"), 0));
            mat.SetVector("_DissolveMap", new Vector4(F(directional ? "Mode" : "TexUVSwitch"),
                F("TexChannelInvert"), F("TexWeight", 1), F("EdgeColorFade")));
            mat.SetVector("_DissolveAxis", V("Dir", new Vector4(0, 1, 0, 0)));
            mat.SetFloat("_DissolveDirection", directional ? 1 : 0);
            mat.SetFloat("_DissolveEdgeWidth", F("EdgeColorWidth", .05f));
            mat.SetVector("_DissolveEdgeColor", V("EdgeColor", Vector4.one));
        }

        // In the packed variant, the B channel selects a set of parameters. The
        // four channels of the shape texture are independent of these region IDs.
        private static void BindSparkleLayers(Material material, JObject data)
        {
            var floats = data["floats"].ToDictionary(t => (string)t["Key"], t => (float)t["Value"]);
            if (floats.GetValueOrDefault("_UseNormalBAsID") <= 0.5f ||
                floats.GetValueOrDefault("_UseShiningIDSampler_V2") <= 0.5f) return;
            var colors = data["colors"].ToDictionary(t => (string)t["Key"], t => t["Value"]);
            var used = new HashSet<int>();
            var rotation = Vector4.zero;
            var saturation = Vector4.one;
            var minSize = Vector4.one;
            var maxSize = Vector4.one;
            var threshold = Vector4.zero;
            var softness = Vector4.zero;
            var strength = Vector4.one;
            for (int layer = 0; layer < 4; layer++)
            {
                var suffix = layer == 0 ? "_V2" : "_V2_CopyID_" + layer;
                float Read(string name)
                {
                    if (!floats.TryGetValue(name + suffix, out var v) || !float.IsFinite(v))
                        throw new InvalidDataException("Invalid sparkle parameter " + name + suffix);
                    return v;
                }
                int Channel(string name)
                {
                    var value = Read(name);
                    if (value < 0 || value > 3 || value != (int)value)
                        throw new InvalidDataException("Invalid sparkle channel " + name + suffix);
                    return (int)value;
                }
                if (!floats.ContainsKey("_UseCharacterShining" + suffix) || Read("_UseCharacterShining") <= 0.5f) continue;
                int id = Channel("_ShiningSampleDataIDChannel");
                if (!used.Add(id)) throw new InvalidDataException("Duplicate sparkle ID " + id);
                if (!colors.TryGetValue("_ShiningColor" + suffix, out var tint))
                    throw new InvalidDataException("Missing sparkle tint " + suffix);
                rotation[id] = Read("_ShiningRandomRotation") * Mathf.PI;
                saturation[id] = Read("_ShiningSaturation");
                if (Read("_ShiningRandomSize") > 0)
                {
                    minSize[id] = Read("_ShiningRandomSizeMin");
                    maxSize[id] = Read("_ShiningRandomSizeMax");
                    if (minSize[id] < 0 || maxSize[id] < minSize[id])
                        throw new InvalidDataException("Invalid sparkle size range " + suffix);
                }
                if (Read("_UseShiningSpect") > 0.5f)
                {
                    threshold[id] = Read("_ShiningSpecularThreshold");
                    softness[id] = Read("_ShiningSpecularSoftness");
                }
                if (Read("_UseShiningHightLight") > 0.5f)
                    strength[id] = Read("_ShiningHighlightStrength");
                var color = new Vector4((float)tint["R"], (float)tint["G"], (float)tint["B"], Read("_ShiningIntensity"));
                if (!float.IsFinite(color.sqrMagnitude)) throw new InvalidDataException("Invalid sparkle tint " + suffix);
                material.SetVector("_SparkTint" + id, color);
                material.SetVector("_SparkGrid" + id, new Vector4(Read("_ShiningTiling"), Read("_ShiningDensity"),
                    Read("_ShiningSize"), Read("_ShiningRotation") * Mathf.Deg2Rad));
                material.SetVector("_SparkMask" + id, new Vector4(Channel("_ShiningUVSwitch"),
                    Read("_UseShiningCustomShape") > 0.5f ? Channel("_ShiningCustomMaskChannel") : -1,
                    Read("_UseShiningVColorMask") > 0.5f ? Channel("_ShiningVColorMaskChannel") : -1,
                    Read("_ShiningHighlightDarkIntensity")));
            }
            material.SetFloat("_PackedSparkles", 1);
            material.SetVector("_SparkRotation", rotation);
            material.SetVector("_SparkSaturation", saturation);
            material.SetVector("_SparkMinSize", minSize);
            material.SetVector("_SparkMaxSize", maxSize);
            material.SetVector("_SparkThreshold", threshold);
            material.SetVector("_SparkSoftness", softness);
            material.SetVector("_SparkStrength", strength);
        }
    }
}
