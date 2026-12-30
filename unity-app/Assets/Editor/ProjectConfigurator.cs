using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ParametricVR.EditorTools
{
    /// <summary>
    /// One-click project configuration: Android/Quest player settings, scene
    /// list, and build. XR plugin loaders (OpenXR + Meta features) still need
    /// the Meta Project Setup Tool once (Edit > Project Settings > Meta XR),
    /// which auto-fixes everything it lists.
    /// </summary>
    public static class ProjectConfigurator
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("ParametricVR/1. Configure Project Settings")]
        public static void Configure()
        {
            PlayerSettings.companyName = "ParametricVR";
            PlayerSettings.productName = "Parametric VR";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.parametricvr.app");

            // Quest requirements
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // Meta's project setup tool requires API 32 (Android 12L) for current
            // Horizon OS; configuring 29 here undid that fix on every build.
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel32)
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            // Classic Activity avoids a separate GameActivity native build and
            // remains supported by Unity 6 and the OVR runtime.
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            // Quest's XR compositor owns presentation timing. Do not add the
            // phone-display Swappy native frame-pacing library to this VR player.
            PlayerSettings.Android.optimizedFramePacing = false;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.forceInternetPermission = true;

            // Allow cleartext HTTP to the LAN backend during development.
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            // Meta otherwise injects an NSC policy that denies LAN HTTP even
            // when usesCleartextTraffic and Unity's transport setting allow it.
            var metaConfig=OVRProjectConfig.CachedProjectConfig;
            if(metaConfig!=null)
            {
                metaConfig.enableNSCConfig=true;
                metaConfig.securityXmlPath="Assets/NetworkSecurity/lan_network_security_config.xml";
                // In-hand scanning (HSET-40) tracks the free hand while the other keeps its controller.
                metaConfig.handTrackingSupport=OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
                metaConfig.handTrackingFrequency=OVRProjectConfig.HandTrackingFrequency.HIGH;
                EditorUtility.SetDirty(metaConfig);
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // Runtime-created materials use Shader.Find, so these shaders must
            // survive build-time stripping.
            ForceIncludeShaders("Standard", "Unlit/Color", "Sprites/Default", "Unlit/Texture",
                "ParametricVR/SpatialText", "ParametricVR/SectionCut",
                "glTF/PbrMetallicRoughness", "glTF/PbrSpecularGlossiness", "glTF/Unlit");

            Debug.Log("[ParametricVR] Project configured. Now run the Meta XR " +
                      "Project Setup Tool (Edit > Project Settings > Meta XR) and " +
                      "click 'Fix All' / 'Apply All', then use ParametricVR > 2. Build APK.");
        }

        static void ForceIncludeShaders(params string[] shaderNames)
        {
            var graphicsSettings = AssetDatabase.LoadAssetAtPath<Object>(
                "ProjectSettings/GraphicsSettings.asset");
            var serialized = new SerializedObject(graphicsSettings);
            var included = serialized.FindProperty("m_AlwaysIncludedShaders");

            foreach (var name in shaderNames)
            {
                var shader = Shader.Find(name);
                if (shader == null) throw new System.InvalidOperationException("Required runtime shader missing: "+name);
                bool present = Enumerable.Range(0, included.arraySize).Any(i =>
                    included.GetArrayElementAtIndex(i).objectReferenceValue == shader);
                if (!present)
                {
                    included.InsertArrayElementAtIndex(included.arraySize);
                    included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
                }
            }
            serialized.ApplyModifiedProperties();
        }

        public static void BuildQuestForValidation()
        {
            BuildApk();EditorApplication.Exit(0);
        }

        [MenuItem("ParametricVR/2. Build Quest APK")]
        public static void BuildApk()
        {
            Configure();AssetDatabase.SaveAssets();
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/ParametricVR.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[ParametricVR] Build result: {report.summary.result}, " +
                      $"size {report.summary.totalSize / (1024 * 1024)} MB, " +
                      $"output {report.summary.outputPath}");
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.InvalidOperationException("Quest APK build failed; see the build log");
        }
    }
}
