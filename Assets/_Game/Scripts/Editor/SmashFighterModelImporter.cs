#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FPS.Smash.Editor
{
    /// <summary>
    /// Configures FBX import settings (Generic rig, clean animation clip names & loops)
    /// and creates rich URP Lit PBR materials (with HDR emission) for ALL Blender-authored
    /// Smash fighters under Assets/_Game/Resources/Smash/Fighters/<FighterName>/.
    /// </summary>
    public static class SmashFighterModelImporter
    {
        const string FightersRoot = "Assets/_Game/Resources/Smash/Fighters";
        const string VfxRoot = "Assets/_Game/Resources/Smash/VFX";

        [Serializable]
        class MaterialManifest
        {
            public MaterialEntry[] materials;
        }

        [Serializable]
        class MaterialEntry
        {
            public string name;
            public float[] baseColor;
            public float metallic;
            public float smoothness;
            public float[] emission;
            public string albedoTex;
            public string metallicSmoothnessTex;
            public string normalTex;
            public string emissionTex;
            public float normalScale = 1f;
        }

        struct MatSpec
        {
            public string name;
            public Color baseColor;
            public float metallic;
            public float smoothness;
            public Color emission;
            public string albedoTex;
            public string metallicSmoothnessTex;
            public string normalTex;
            public string emissionTex;
            public float normalScale;
        }

        static readonly MatSpec[] FallbackRoninMats =
        {
            new MatSpec { name = "Ronin_ArmorDark",    baseColor = new Color(0.11f, 0.145f, 0.22f), metallic = 0.78f, smoothness = 0.72f },
            new MatSpec { name = "Ronin_MetalTrim",    baseColor = new Color(0.32f, 0.37f, 0.46f),  metallic = 0.92f, smoothness = 0.76f },
            new MatSpec { name = "Ronin_Undersuit",    baseColor = new Color(0.065f, 0.075f, 0.10f), metallic = 0.10f, smoothness = 0.32f },
            new MatSpec { name = "Ronin_ArmorCrimson", baseColor = new Color(0.70f, 0.07f, 0.11f),  metallic = 0.42f, smoothness = 0.78f },
            new MatSpec { name = "Ronin_ClothCrimson", baseColor = new Color(0.62f, 0.055f, 0.09f), metallic = 0.02f, smoothness = 0.18f },
            new MatSpec { name = "Ronin_ClothDark",    baseColor = new Color(0.085f, 0.10f, 0.14f), metallic = 0.04f, smoothness = 0.20f },
            new MatSpec { name = "Ronin_GoldAccent",   baseColor = new Color(0.90f, 0.68f, 0.24f),  metallic = 0.95f, smoothness = 0.80f },
            new MatSpec { name = "Ronin_BladeSteel",   baseColor = new Color(0.62f, 0.68f, 0.78f),  metallic = 0.98f, smoothness = 0.88f },
            new MatSpec { name = "Ronin_GlowCyan",     baseColor = new Color(0.08f, 0.86f, 1.00f),  metallic = 0.00f, smoothness = 0.90f, emission = new Color(0.08f, 0.86f, 1.00f) * 3.2f },
            new MatSpec { name = "Ronin_PlasmaEdge",   baseColor = new Color(0.12f, 0.92f, 1.00f),  metallic = 0.05f, smoothness = 0.92f, emission = new Color(0.10f, 0.92f, 1.00f) * 4.5f },
        };

        [MenuItem("Tools/Smash/Setup Ronin FBX & URP Materials")]
        public static string SetupRonin() => SetupFighter("Ronin");

        [MenuItem("Tools/Smash/Setup ALL Fighters FBX & URP Materials")]
        public static string SetupAllFighters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (!Directory.Exists(FightersRoot))
                return "ERROR: Fighters root not found at " + FightersRoot;

            var results = new List<string>();
            foreach (string dir in Directory.GetDirectories(FightersRoot))
            {
                string fighterName = Path.GetFileName(dir);
                string fbx = $"{FightersRoot}/{fighterName}/{fighterName}.fbx";
                if (!File.Exists(fbx))
                    continue;
                results.Add(SetupFighter(fighterName));
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string joined = string.Join("\n", results);
            Debug.Log("[SmashFighterModelImporter] SetupAllFighters complete:\n" + joined);
            return joined;
        }

        [MenuItem("Tools/Smash/Setup ALL 3D VFX FBX & URP Materials")]
        public static string SetupAllVFX()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (!Directory.Exists(VfxRoot))
                return "ERROR: VFX root not found at " + VfxRoot;

            string matDir = $"{VfxRoot}/Materials";
            if (!AssetDatabase.IsValidFolder(matDir))
            {
                Directory.CreateDirectory(matDir);
                AssetDatabase.Refresh();
            }

            var matSpecs = LoadMaterialSpecs("VFX", $"{VfxRoot}/materials.json");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var createdMats = new Dictionary<string, Material>();

            foreach (var s in matSpecs)
            {
                string matPath = $"{matDir}/{s.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!mat)
                {
                    mat = new Material(urpLit) { name = s.name };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = urpLit;
                }

                bool translucent = s.name.Equals("VFX_IceCrystal", StringComparison.OrdinalIgnoreCase);
                Color bc = translucent ? new Color(s.baseColor.r, s.baseColor.g, s.baseColor.b, 0.56f) : s.baseColor;
                mat.SetColor("_BaseColor", bc);
                mat.SetColor("_Color", bc);
                mat.SetFloat("_Metallic", s.metallic);
                mat.SetFloat("_Smoothness", s.smoothness);

                if (translucent)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 3000;
                }

                if (s.emission.maxColorComponent > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", s.emission);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                createdMats[s.name] = mat;
            }
            AssetDatabase.SaveAssets();

            var results = new List<string>();
            foreach (string file in Directory.GetFiles(VfxRoot, "*.fbx"))
            {
                string assetPath = file.Replace('\\', '/');
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (!importer) continue;

                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.External;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;

                foreach (var kv in createdMats)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    importer.AddRemap(id, kv.Value);
                }
                importer.SaveAndReimport();
                results.Add(Path.GetFileNameWithoutExtension(assetPath));
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string summary = $"OK: Imported {results.Count} VFX FBX meshes ({string.Join(", ", results)}) | Mats={createdMats.Count}";
            Debug.Log("[SmashFighterModelImporter] " + summary);
            return summary;
        }

        public static string SetupFighter(string fighterName)
        {
            string fighterDir = $"{FightersRoot}/{fighterName}";
            string fbxPath = $"{fighterDir}/{fighterName}.fbx";
            string matDir = $"{fighterDir}/Materials";
            string manifestPath = $"{fighterDir}/materials.json";

            if (!File.Exists(fbxPath))
                return $"ERROR: {fbxPath} not found";

            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);

            if (!AssetDatabase.IsValidFolder(matDir))
            {
                Directory.CreateDirectory(matDir);
                AssetDatabase.Refresh();
            }

            var matSpecs = LoadMaterialSpecs(fighterName, manifestPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var createdMats = new Dictionary<string, Material>();

            foreach (var s in matSpecs)
            {
                string matPath = $"{matDir}/{s.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!mat)
                {
                    mat = new Material(urpLit) { name = s.name };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = urpLit;
                }

                mat.SetColor("_BaseColor", s.baseColor);
                mat.SetColor("_Color", s.baseColor);
                mat.SetFloat("_Metallic", s.metallic);
                mat.SetFloat("_Smoothness", s.smoothness);

                // Optional 2K PBR Texture Map wiring (for high-detail baked models like Titan HQ!)
                if (!string.IsNullOrEmpty(s.albedoTex))
                {
                    var tex = LoadConfiguredTexture($"{fighterDir}/{s.albedoTex}", isNormal: false, sRGB: true);
                    if (tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        mat.SetTexture("_MainTex", tex);
                    }
                }
                if (!string.IsNullOrEmpty(s.metallicSmoothnessTex))
                {
                    var tex = LoadConfiguredTexture($"{fighterDir}/{s.metallicSmoothnessTex}", isNormal: false, sRGB: false);
                    if (tex)
                    {
                        mat.SetTexture("_MetallicGlossMap", tex);
                        mat.SetFloat("_SmoothnessTextureChannel", 0f); // Metallic Alpha
                        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                }
                if (!string.IsNullOrEmpty(s.normalTex))
                {
                    var tex = LoadConfiguredTexture($"{fighterDir}/{s.normalTex}", isNormal: true, sRGB: false);
                    if (tex)
                    {
                        mat.SetTexture("_BumpMap", tex);
                        mat.SetFloat("_BumpScale", s.normalScale > 0.01f ? s.normalScale : 1f);
                        mat.EnableKeyword("_NORMALMAP");
                    }
                }
                if (!string.IsNullOrEmpty(s.emissionTex))
                {
                    var tex = LoadConfiguredTexture($"{fighterDir}/{s.emissionTex}", isNormal: false, sRGB: true);
                    if (tex)
                    {
                        mat.SetTexture("_EmissionMap", tex);
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", s.emission.maxColorComponent > 0.01f ? s.emission : Color.white * 4.5f);
                    }
                }
                else if (s.emission.maxColorComponent > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", s.emission);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                EditorUtility.SetDirty(mat);
                createdMats[s.name] = mat;
            }
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (!importer)
                return $"ERROR: Could not get ModelImporter for {fbxPath}";

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.External;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;

            foreach (var kv in createdMats)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                importer.AddRemap(id, kv.Value);
            }

            var defaultClips = importer.defaultClipAnimations;
            if (defaultClips != null && defaultClips.Length > 0)
            {
                var configured = new List<ModelImporterClipAnimation>(defaultClips.Length);
                foreach (var src in defaultClips)
                {
                    string cleanName = src.name;
                    int bar = cleanName.LastIndexOf('|');
                    if (bar >= 0 && bar + 1 < cleanName.Length)
                        cleanName = cleanName.Substring(bar + 1);

                    src.name = cleanName;
                    bool loop = cleanName.EndsWith("_Idle", StringComparison.OrdinalIgnoreCase)
                             || cleanName.EndsWith("_Run", StringComparison.OrdinalIgnoreCase)
                             || cleanName.EndsWith("_Fall", StringComparison.OrdinalIgnoreCase);
                    src.loopTime = loop;
                    src.loopPose = loop;
                    src.keepOriginalOrientation = true;
                    src.keepOriginalPositionY = true;
                    src.keepOriginalPositionXZ = true;
                    configured.Add(src);
                }
                importer.clipAnimations = configured.ToArray();
            }

            importer.SaveAndReimport();

            var allAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            int clipCount = 0;
            int skinnedCount = 0;
            foreach (var a in allAssets)
            {
                if (a is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    clipCount++;
                if (a is GameObject go && go.GetComponent<SkinnedMeshRenderer>())
                    skinnedCount++;
            }

            string summary = $"OK: {fighterName} | SkinnedMeshes={skinnedCount} | Mats={createdMats.Count} | Clips={clipCount}";
            Debug.Log("[SmashFighterModelImporter] " + summary);
            return summary;
        }

        static List<MatSpec> LoadMaterialSpecs(string fighterName, string manifestPath)
        {
            var list = new List<MatSpec>();
            if (File.Exists(manifestPath))
            {
                string json = File.ReadAllText(manifestPath);
                var manifest = JsonUtility.FromJson<MaterialManifest>(json);
                if (manifest != null && manifest.materials != null)
                {
                    foreach (var e in manifest.materials)
                    {
                        if (string.IsNullOrEmpty(e.name)) continue;
                        var bc = (e.baseColor != null && e.baseColor.Length >= 3)
                            ? new Color(e.baseColor[0], e.baseColor[1], e.baseColor[2], 1f)
                            : Color.gray;
                        var em = (e.emission != null && e.emission.Length >= 3)
                            ? new Color(e.emission[0], e.emission[1], e.emission[2], 1f)
                            : Color.black;
                        list.Add(new MatSpec
                        {
                            name = e.name,
                            baseColor = bc,
                            metallic = e.metallic,
                            smoothness = e.smoothness,
                            emission = em,
                            albedoTex = e.albedoTex,
                            metallicSmoothnessTex = e.metallicSmoothnessTex,
                            normalTex = e.normalTex,
                            emissionTex = e.emissionTex,
                            normalScale = e.normalScale > 0.01f ? e.normalScale : 1f,
                        });
                    }
                    return list;
                }
            }

            if (fighterName.Equals("Ronin", StringComparison.OrdinalIgnoreCase))
                list.AddRange(FallbackRoninMats);

            return list;
        }

        static Texture2D LoadConfiguredTexture(string assetPath, bool isNormal, bool sRGB)
        {
            if (!File.Exists(assetPath))
            {
                Debug.LogWarning("[SmashFighterModelImporter] Texture not found: " + assetPath);
                return null;
            }
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                var targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
                if (ti.sRGBTexture != sRGB) { ti.sRGBTexture = sRGB; dirty = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; dirty = true; }
                if (dirty)
                    ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }
    }
}
#endif
