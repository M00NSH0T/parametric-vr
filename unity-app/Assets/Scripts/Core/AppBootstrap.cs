using System.IO;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Core
{
    /// <summary>
    /// Single scene entry point. Builds the entire MR workspace procedurally at
    /// runtime so the project needs no hand-wired prefabs: XR rig (or desktop
    /// simulator rig), lighting, backend client, spatial UI panels.
    /// </summary>
    public class AppBootstrap : MonoBehaviour
    {
        [Tooltip("Base URL of the Python backend, e.g. http://<pc-lan-ip>:8000. " +
                 "Can be overridden on-device by writing the URL into " +
                 "<persistentDataPath>/server.txt")]
        public string serverUrl = "http://192.168.1.100:8000";

        void Awake()
        {
            Application.targetFrameRate = 72;
            ResolveServerUrl();

            var backend = gameObject.AddComponent<BackendClient>();
            backend.baseUrl = serverUrl;

            XRRigBuilder.Build(transform);
            BuildLighting();
            BuildWorkspace();
        }

        void ResolveServerUrl()
        {
            var overridePath = Path.Combine(Application.persistentDataPath, "server.txt");
            if (File.Exists(overridePath))
            {
                var text = File.ReadAllText(overridePath).Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    serverUrl = text;
                    Debug.Log($"[ParametricVR] Server URL overridden from server.txt: {serverUrl}");
                }
            }
        }

        static void BuildLighting()
        {
            var lightGo = new GameObject("Key Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.35f;
            fill.transform.rotation = Quaternion.Euler(-20f, 140f, 0f);
        }

        static void BuildWorkspace()
        {
            // Workspace sits in front of the user's starting position.
            // Tracking origin is floor level, so y=0 is the real floor.
            var workspace = new GameObject("Workspace");
            workspace.transform.position = Vector3.zero;

            var menu = new GameObject("MainMenuPanel").AddComponent<MainMenuPanel>();
            menu.transform.SetParent(workspace.transform, false);
            menu.transform.position = new Vector3(-0.55f, 1.35f, 0.85f);
            menu.transform.rotation = Quaternion.Euler(0f, -20f, 0f);

            var paramPanel = new GameObject("ParameterPanel").AddComponent<ParameterPanel>();
            paramPanel.transform.SetParent(workspace.transform, false);
            paramPanel.transform.position = new Vector3(0.55f, 1.35f, 0.85f);
            paramPanel.transform.rotation = Quaternion.Euler(0f, 20f, 0f);
        }
    }
}
