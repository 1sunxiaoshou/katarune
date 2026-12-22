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

        internal static Dictionary<string, Material> CreateMaterials(string scratch) =>
            CreateMaterials(scratch, DirectorySetting("KATARUNE_TOON_SOURCE"), Roles);

        internal static Dictionary<string, Material> CreateMaterials(string scratch, string source,
            IEnumerable<string> materialKeys, ISet<string> expressionOverlays = null)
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
                bool Has(string slot) => data["tex"].Any(t => (string)t["slot"] == slot && (long)t["ptr"]["id"] != 0);
                // Leave unsupported effect surfaces unconverted instead of shading them as skin.
                if (!Has("_LightMapTex") && !Has("_ParallaxLayer1Tex") &&
                    (Has("_BaseTex") || Has("_MaskTex") || Has("_DissolveTex"))) continue;
                if (!Has("_MainTex") && !Has("_ParallaxLayer1Tex")) continue;
                if (expressionOverlays != null &&
                    data["floats"].Any(f => (string)f["Key"] == "_FacialUVExpressionEnable" && (float)f["Value"] > 0.5f) &&
                    data["tex"].Any(t => (string)t["slot"] == "_FacialExpAtlasTex" && (long)t["ptr"]["id"] != 0))
                    expressionOverlays.Add(key);
                var material = CreateMaterial(key, data, GetTexture, GetCube);
                materials.Add(key, material);
                AssetDatabase.CreateAsset(material, $"{scratch}/{key}.mat");
            }

            return materials;
        }

        private static Texture ReadTexture(string stem, bool cube)
        {
            var meta = JObject.Parse(File.ReadAllText(stem + ".json"));
            var format = (string)meta["format"] switch
            {
                "BC7" => TextureFormat.BC7,
                "RGB24" => TextureFormat.RGB24,
                "RGBA32" => TextureFormat.RGBA32,
                _ => throw new InvalidDataException("Unsupported study texture encoding.")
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
                var graphics = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetGraphicsFormat(format, srgb == 1);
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

        private static Material CreateMaterial(string key, JObject data, Func<long, Texture2D> getTexture, Func<long, Cubemap> getCube)
        {
            var matName = data.Value<string>("Name") ?? key;
            var role = matName.Contains("_Mat_", StringComparison.Ordinal)
                ? matName[(matName.IndexOf("_Mat_", StringComparison.Ordinal) + 5)..]
                : key;
            var slots = data["tex"].ToDictionary(t => (string)t["slot"]);
            bool HasSlot(string slotName) => slots.TryGetValue(slotName, out var s) && (long)s["ptr"]["id"] != 0;

            // These thin overlays have albedo and alpha but no character light mask.
            if (!HasSlot("_LightMapTex") && !HasSlot("_ParallaxLayer1Tex") &&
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
                    overlay.SetFloat("_ZWrite", 0);
                    overlay.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    overlay.SetOverrideTag("RenderType", "Transparent");
                    overlay.renderQueue = (int)RenderQueue.Transparent;
                }
                return overlay;
            }
            bool iris = HasSlot("_ParallaxLayer1Tex") && HasSlot("_SDFGradientMap");
            bool face = !iris && (HasSlot("_FaceSdfMap") || HasSlot("_FaceMapTex"));
            if (!face && !iris && role is "Face" or "Eye" or "Brow")
                throw new InvalidDataException("Missing face shadow texture for " + key);
            var shaderName = iris ? IrisShader : ToonShader;
            var shader = Shader.Find(shaderName);
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Missing or invalid study shader for " + key);
            var material = new Material(shader) { name = key };
            if (role is "Eye" or "Brow") material.SetShaderPassEnabled("SRPDefaultUnlit", false);

            // Whitelist by declared shader type. Do not transfer arbitrary keywords or render state.
            int count = 0;
            foreach (var item in data["floats"])
            {
                var prop = (string)item["Key"];
                int index = shader.FindPropertyIndex(prop);
                if (index < 0 || shader.GetPropertyType(index) != ShaderPropertyType.Float) continue;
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
                if (targetProp != "_StockingsDetailTex" && ((float)scale["X"] != 1 || (float)scale["Y"] != 1 ||
                    (float)offset["X"] != 0 || (float)offset["Y"] != 0))
                    throw new InvalidDataException("Non-identity UV transform for " + key + "." + sourceSlot);
                material.SetTexture(targetProp, getTexture((long)slot["ptr"]["id"]));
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
            if (iris)
            {
                foreach (var prop in new[] { "_MainTex", "_ParallaxLayer1Tex", "_ParallaxLayer2Tex",
                    "_ParallaxLayer3Tex", "_EyeMaskWithMatcap", "_PackedHighlightRampTex",
                    "_PackedParallaxLayerRampTex", "_SDFGradientMap", "_BaseMatcapPackedTex" })
                {
                    bool req = prop is "_MainTex" or "_ParallaxLayer1Tex" or "_SDFGradientMap";
                    BindTexture(prop, prop, req);
                    if (HasSlot(prop)) boundTextures++;
                }
                if (!HasSlot("_PackedParallaxLayerRampTex"))
                {
                    material.SetFloat("_ParallaxLayer1UseRamp", 0);
                    material.SetFloat("_ParallaxLayer2UseRamp", 0);
                }
                // The default black texture has opaque alpha. Missing layers must not cover the iris.
                if (!HasSlot("_ParallaxLayer2Tex")) material.SetFloat("_ParallaxLayer2", 0);
                if (!HasSlot("_ParallaxLayer3Tex")) material.SetFloat("_ParallaxLayer3", 0);
                if (!HasSlot("_BaseMatcapPackedTex")) material.SetFloat("_BaseMatcapIntensity", 0);
            }
            else if (face)
            {
                BindTexture("_MainTex", "_MainTex", required: true);
                BindTexture("_LightMapTex", "_LightMapTex", required: true);
                boundTextures += 2;
                if (HasSlot("_FaceSdfMap"))
                {
                    material.EnableKeyword("_FACE_SDF");
                    BindTexture("_FaceSdfMap", "_FaceSdfMap", required: true);
                    boundTextures++;
                }
                else
                {
                    BindTexture("_FaceSdfMap", "_FaceMapTex", required: true);
                    material.EnableKeyword("_FACE_LEGACY_MAP");
                    boundTextures++;
                }
            }
            else
            {
                BindTexture("_MainTex", "_MainTex", required: true);
                BindTexture("_LightMapTex", "_LightMapTex", required: true);
                BindTexture("_PackedShadowRampTex", "_PackedShadowRampTex", required: false);
                boundTextures += 2 + (HasSlot("_PackedShadowRampTex") ? 1 : 0);

                if (HasSlot("_BumpMap")) { BindTexture("_BumpMap", "_BumpMap", required: false); boundTextures++; }
                else if (HasSlot("_NormalPackageMap")) { BindTexture("_BumpMap", "_NormalPackageMap", required: false); boundTextures++; }
                else if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", 0f);

                if (HasSlot("_MTMap")) { BindTexture("_MTMap", "_MTMap", required: false); boundTextures++; }
                if (HasSlot("_MTSpecularRamp")) { BindTexture("_MTSpecularRamp", "_MTSpecularRamp", required: false); boundTextures++; }
                BindEffect("_EnableMatCap", "_MatCap");
                BindEffect("_UseCharacterShining_V2", "_ShiningCustomIDMask_V2");
                if (material.GetFloat("_UseCharacterShining_V2") > 0.5f && HasSlot("_BumpMap"))
                    BindSparkleLayers(material, data);
                BindEffect("_AnisoSilkUseThreadMapMask", "_AnisoSilkThreadMap");
                BindEffect("_UseCharacterStockings", "_StockingsDetailTex");
                if (material.GetFloat("_UseCharacterStockings") > 0.5f)
                    material.EnableKeyword("_TOON_STOCKINGS");
                if (material.GetFloat("_UseCharacterShining") > 0.5f || material.GetFloat("_UseCharacterShining_V2") > 0.5f)
                    material.EnableKeyword("_TOON_SHINING");
                if (material.GetFloat("_AnisoSilkUseThreadMapMask") > 0.5f)
                    material.EnableKeyword("_TOON_SILK");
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
                if (material.GetFloat("_EnableMatCap") > 0.5f || material.GetFloat("_EnableCubeMap") > 0.5f)
                    material.EnableKeyword("_TOON_REFLECTION");
            }
            Debug.Log($"NativeToonStudy {key}: {boundTextures} textures, {count} matching parameters.");
            return material;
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
