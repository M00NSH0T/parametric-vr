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
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.forceInternetPermission = true;

            // Allow cleartext HTTP to the LAN backend during development.
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // Runtime-created materials use Shader.Find, so these shaders must
            // survive build-time stripping.
            ForceIncludeShaders("Standard", "Unlit/Color", "Sprites/Default");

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
                if (shader == null) continue;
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

        [MenuItem("ParametricVR/2. Build Quest APK")]
        public static void BuildApk()
        {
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
        }
    }
}
