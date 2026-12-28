using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FlagRush.EditorTools
{
    public static class ProjectSetup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        /// <summary>Base materials in Resources guarantee their shaders ship in player builds.</summary>
        static void EnsureMaterials()
        {
            Directory.CreateDirectory("Assets/Resources");
            if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_Lit.mat") == null)
            {
                var lit = new Material(Shader.Find("Standard"));
                lit.SetFloat("_Glossiness", 0.12f);
                AssetDatabase.CreateAsset(lit, "Assets/Resources/FR_Lit.mat");
            }
            if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_Unlit.mat") == null)
            {
                var unlit = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(unlit, "Assets/Resources/FR_Unlit.mat");
            }
            // Textured PBR base: normal map + metallic/smoothness map variants must be kept in builds.
            var pbr = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_PBR.mat");
            if (pbr == null)
            {
                pbr = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(pbr, "Assets/Resources/FR_PBR.mat");
            }
            pbr.EnableKeyword("_NORMALMAP");
            pbr.EnableKeyword("_METALLICGLOSSMAP");
            pbr.SetTexture("_BumpMap", Texture2D.normalTexture);
            pbr.SetTexture("_MetallicGlossMap", Texture2D.grayTexture);
            EditorUtility.SetDirty(pbr);

            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_Sky.mat");
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, "Assets/Resources/FR_Sky.mat");
            }
            sky.SetFloat("_SunDisk", 2f);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetColor("_SkyTint", new Color(0.46f, 0.6f, 0.82f));
            sky.SetColor("_GroundColor", new Color(0.62f, 0.57f, 0.5f));
            sky.SetFloat("_Exposure", 1.2f);
            EditorUtility.SetDirty(sky);

            var postShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/FRPost.shader");
            if (postShader != null && AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_Post.mat") == null)
                AssetDatabase.CreateAsset(new Material(postShader), "Assets/Resources/FR_Post.mat");
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Flag Rush/Create Main Scene")]
        public static void CreateMainScene()
        {
            EnsureMaterials();
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Fog must be enabled in a built scene, otherwise fog shader variants get stripped.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 300f;
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/FR_Sky.mat");
            PlayerSettings.colorSpace = ColorSpace.Linear;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.gameObject.AddComponent<AudioListener>();
            new GameObject("GameManager").AddComponent<GameManager>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.productName = "Flag Rush";
            PlayerSettings.companyName = "FlagRush";
            AssetDatabase.SaveAssets();
            Debug.Log("[FlagRush] Main scene created at " + ScenePath);
        }

        [MenuItem("Flag Rush/Build Windows Player")]
        public static void BuildWindows()
        {
            CreateMainScene();
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/FlagRush.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[FlagRush] Build result: " + report.summary.result + " -> " + opts.locationPathName);
            if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        /// <summary>Browser build for static hosting (GitHub Pages): gzip with a JS decompression fallback, since Pages can't set Content-Encoding.</summary>
        public static void BuildWebGL()
        {
            CreateMainScene();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.memorySize = 512;
            PlayerSettings.WebGL.template = "PROJECT:FlagRush";
            // Primitives get colliders added at runtime; keep engine classes the code only reaches dynamically.
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/WebGL",
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[FlagRush] Build result: " + report.summary.result + " -> " + opts.locationPathName);
            if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }
    }
}
