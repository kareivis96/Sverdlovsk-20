// Настройка проекта и сборка из командной строки или из меню «Свердловск-20».
// Всё, что обычно щёлкают в редакторе, задано здесь: графика, сцена, импорт картинок, параметры сборки.
using System;
using System.IO;
using System.Linq;
using S20.Client;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace S20.EditorTools
{
    /// <summary>Правила импорта картинок и звуков по папкам.</summary>
    public sealed class ImportRules : AssetPostprocessor
    {
        /// <summary>Короткие звуки лежат в памяти готовыми, длинные и петли сжаты и распаковываются на ходу.</summary>
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Sounds/")) return; var a = (AudioImporter)assetImporter; var s = a.defaultSampleSettings; bool big = assetPath.EndsWith(".ogg"); a.forceToMono = false; a.loadInBackground = false;
            s.loadType = big ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad; s.compressionFormat = big ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM; s.quality = .8f; s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = true; a.defaultSampleSettings = s;
        }
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/")) return; var t = (TextureImporter)assetImporter; string dir = assetPath.Split('/')[2]; bool normal = assetPath.EndsWith("_n.png");
            t.textureType = TextureImporterType.Default; t.mipmapEnabled = true; t.maxTextureSize = 2048;
            if (dir == "Surfaces") { t.sRGBTexture = !normal; t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear; t.textureCompression = TextureImporterCompression.CompressedHQ; }
            else if (dir == "Signs") { t.wrapMode = TextureWrapMode.Clamp; t.anisoLevel = 8; t.npotScale = TextureImporterNPOTScale.None; t.textureCompression = TextureImporterCompression.CompressedHQ; }
            else { t.wrapMode = TextureWrapMode.Clamp; t.npotScale = TextureImporterNPOTScale.None; t.alphaIsTransparency = true; t.alphaSource = TextureImporterAlphaSource.FromInput; t.textureCompression = TextureImporterCompression.Uncompressed; t.filterMode = FilterMode.Trilinear; }
        }
    }

    public static class Setup
    {
        const string DIR = "Assets/Settings", PIPE = DIR + "/Pipeline.asset", REND = DIR + "/Renderer.asset", LOOK = "Assets/Resources/Look.asset", SCENE = "Assets/Scenes/Main.unity", URP = "Packages/com.unity.render-pipelines.universal";

        [MenuItem("Свердловск-20/Настроить проект")]
        public static void All()
        {
            foreach (var d in new[] { DIR, "Assets/Scenes", "Assets/Resources/UI" }) Directory.CreateDirectory(d); AssetDatabase.Refresh();
            KeepVariants(); Pipeline(); Look(); Ui(); Player(); Scene(); AssetDatabase.SaveAssets(); Debug.Log("S20: проект настроен");
        }
        static void Set(SerializedObject o, string path, object v)
        {
            var p = o.FindProperty(path); if (p == null) { Debug.LogError("S20: нет поля " + path + " у " + o.targetObject.GetType().Name); return; }
            if (v is Vector2 q) p.vector2Value = q; else if (v is bool b) p.boolValue = b; else if (v is float f) p.floatValue = f; else if (p.propertyType == SerializedPropertyType.Enum) p.enumValueIndex = (int)v; else p.intValue = (int)v;
        }
        /// <summary>Материалы создаются в коде, поэтому Unity не видит, что им нужна массовая отрисовка, и без этого вырезает её из шейдеров.</summary>
        static void KeepVariants() { var o = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]); o.FindProperty("m_InstancingStripping").intValue = 2; o.ApplyModifiedPropertiesWithoutUndo(); }
        static void Pipeline()
        {
            var r = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(REND);
            if (!r)
            {
                r = ScriptableObject.CreateInstance<UniversalRendererData>(); AssetDatabase.CreateAsset(r, REND); r.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(URP + "/Runtime/Data/PostProcessData.asset"); ResourceReloader.ReloadAllNullIn(r, URP);
                var f = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>(); f.name = "Затенение углов"; AssetDatabase.AddObjectToAsset(f, r); r.rendererFeatures.Add(f); AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out _, out long id); var m = new SerializedObject(r); var map = m.FindProperty("m_RendererFeatureMap"); map.arraySize = 1; map.GetArrayElementAtIndex(0).longValue = id; m.ApplyModifiedPropertiesWithoutUndo();
            }
            r.renderingMode = RenderingMode.ForwardPlus; EditorUtility.SetDirty(r);
            var s = new SerializedObject(r.rendererFeatures[0]); Set(s, "m_Settings.Intensity", 1.7f); Set(s, "m_Settings.Radius", .38f); Set(s, "m_Settings.DirectLightingStrength", .3f); Set(s, "m_Settings.Falloff", 70f); Set(s, "m_Settings.Samples", 1); Set(s, "m_Settings.AfterOpaque", false); s.ApplyModifiedPropertiesWithoutUndo();

            var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PIPE); if (!a) { a = UniversalRenderPipelineAsset.Create(r); AssetDatabase.CreateAsset(a, PIPE); }
            var o = new SerializedObject(a); Set(o, "m_SupportsHDR", true); Set(o, "m_RequireDepthTexture", true); Set(o, "m_MSAA", 4); Set(o, "m_MainLightShadowmapResolution", 4096); Set(o, "m_AdditionalLightShadowsSupported", true); Set(o, "m_AdditionalLightsShadowmapResolution", 4096); Set(o, "m_AdditionalLightsShadowResolutionTierHigh", 1024); Set(o, "m_AdditionalLightsShadowResolutionTierMedium", 1024); Set(o, "m_AdditionalLightsShadowResolutionTierLow", 512);
            Set(o, "m_ShadowDistance", 95f); Set(o, "m_ShadowCascadeCount", 3); Set(o, "m_Cascade3Split", new Vector2(.1f, .34f)); Set(o, "m_ShadowDepthBias", .6f); Set(o, "m_ShadowNormalBias", .6f); Set(o, "m_SoftShadowsSupported", true); Set(o, "m_SoftShadowQuality", 3); Set(o, "m_ColorGradingMode", 1); Set(o, "m_SupportsLightCookies", false); Set(o, "m_MixedLightingSupported", false); Set(o, "m_EnableLODCrossFade", false); o.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(a);
            GraphicsSettings.defaultRenderPipeline = a; int cur = QualitySettings.GetQualityLevel(); for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = a; QualitySettings.vSyncCount = 1; QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable; } QualitySettings.SetQualityLevel(cur, false);
        }
        /// <summary>Обработка картинки: тональная кривая, свечение ярких мест, виньетка.</summary>
        static void Look()
        {
            AssetDatabase.DeleteAsset(LOOK); var p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, LOOK); T Add<T>() where T : VolumeComponent { var c = p.Add<T>(true); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, p); return c; }
            Add<Tonemapping>().mode.value = TonemappingMode.ACES; var b = Add<Bloom>(); b.threshold.value = 1.05f; b.intensity.value = .35f; b.scatter.value = .62f; b.highQualityFiltering.value = true; var c = Add<ColorAdjustments>(); c.postExposure.value = .55f; c.contrast.value = 6; c.saturation.value = -10; var v = Add<Vignette>(); v.intensity.value = .24f; v.smoothness.value = .55f; var g = Add<FilmGrain>(); g.type.value = FilmGrainLookup.Thin1; g.intensity.value = .18f; g.response.value = .8f; EditorUtility.SetDirty(p);
        }
        static void Ui()
        {
            const string tss = "Assets/Resources/UI/Theme.tss", pan = "Assets/Resources/UI/Panel.asset"; if (!File.Exists(tss)) { File.WriteAllText(tss, "@import url(\"unity-theme://default\");\n"); AssetDatabase.ImportAsset(tss); }
            var p = AssetDatabase.LoadAssetAtPath<PanelSettings>(pan); if (!p) { p = ScriptableObject.CreateInstance<PanelSettings>(); AssetDatabase.CreateAsset(p, pan); } p.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(tss); p.scaleMode = PanelScaleMode.ScaleWithScreenSize; p.referenceResolution = new Vector2Int(1920, 1080); p.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight; p.match = 1; EditorUtility.SetDirty(p);
        }
        static void Player()
        {
            PlayerSettings.companyName = "Sverdlovsk20"; PlayerSettings.productName = "Sverdlovsk-20"; PlayerSettings.colorSpace = ColorSpace.Linear; PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false); PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 }); PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow; PlayerSettings.defaultIsNativeResolution = true; PlayerSettings.runInBackground = true; PlayerSettings.resizableWindow = true; PlayerSettings.SplashScreen.show = false; PlayerSettings.SplashScreen.showUnityLogo = false; PlayerSettings.bundleVersion = "0.1";
        }
        static void Scene()
        {
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); new GameObject("Игра").AddComponent<Game>(); EditorSceneManager.SaveScene(s, SCENE); EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE, true) };
        }

        [MenuItem("Свердловск-20/Собрать .exe")]
        public static void Build()
        {
            // Папку можно задать ключом -to: так проверочная сборка не мешает запущенной игре
            var args = Environment.GetCommandLineArgs(); int to = Array.IndexOf(args, "-to"); All(); string dir = Path.GetFullPath(to >= 0 && to + 1 < args.Length ? args[to + 1] : "Build/Sverdlovsk-20"); Directory.CreateDirectory(dir);
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { SCENE }, locationPathName = dir + "/Sverdlovsk-20.exe", target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            Debug.Log($"S20: сборка {r.summary.result}, ошибок {r.summary.totalErrors}, {r.summary.totalSize / 1048576} МБ, {r.summary.totalTime.TotalSeconds:0} с"); if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
