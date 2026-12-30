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
        public string serverUrl = "http://192.168.1.236:8001";

        void Awake()
        {
            Application.targetFrameRate = 72;
            Time.fixedDeltaTime=.01f;
            Time.maximumDeltaTime=.1f;
            Physics.IgnoreLayerCollision(0,5,true); // Spatial controls are selectable UI, not obstacles.
            ResolveServerUrl();

            var backend = gameObject.AddComponent<BackendClient>();
            backend.baseUrl = serverUrl;
            gameObject.AddComponent<WorkshopAIControl>();

            XRRigBuilder.Build(transform);
            WorkspaceState.Initialize();
            gameObject.AddComponent<DirectEditHandles>();
            gameObject.AddComponent<AssemblySystem>();
            gameObject.AddComponent<RobotDrives>();
            gameObject.AddComponent<VehicleControl>();
            gameObject.AddComponent<HolographicWorkspace>();
            gameObject.AddComponent<ControllerToolbelt>();
            gameObject.AddComponent<WristMenu>();
            gameObject.AddComponent<ThumbstickDimensionEditor>();
            BuildLighting();
            BuildWorkspace();
        }

        void ResolveServerUrl()
        {
            var overridePath = Path.Combine(Application.persistentDataPath, "server.txt");
            if (File.Exists(overridePath))
            {
                var text = File.ReadAllText(overridePath).Trim().TrimEnd('/');
                if (System.Uri.TryCreate(text, System.UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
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

            var tools = new GameObject("Spatial workbench").AddComponent<WorkbenchPanel>();
            tools.transform.SetParent(workspace.transform,false);
            tools.transform.position = new Vector3(0,1.9f,.9f);
            var engineering = new GameObject("Engineering").AddComponent<EngineeringPanel>();
            engineering.transform.SetParent(workspace.transform,false);
            engineering.transform.position = new Vector3(.55f,1.15f,.85f);
            engineering.transform.rotation=Quaternion.Euler(0,20,0);
            var acquisition = new GameObject("Camera acquisition").AddComponent<AcquisitionPanel>();
            acquisition.transform.SetParent(workspace.transform,false);
            acquisition.transform.position = new Vector3(.55f,1.15f,.85f);
            acquisition.transform.rotation=Quaternion.Euler(0,20,0);
            var robotics = new GameObject("Robotics").AddComponent<RoboticsPanel>();
            robotics.transform.SetParent(workspace.transform,false);
            robotics.transform.position = new Vector3(.55f,1.15f,.85f);
            robotics.transform.rotation=Quaternion.Euler(0,20,0);
            var parts=new GameObject("Parts library").AddComponent<PartsLibraryPanel>();
            parts.transform.SetParent(workspace.transform,false);parts.transform.position=new Vector3(.5f,1.3f,.8f);parts.transform.rotation=Quaternion.Euler(0,20,0);
            var askAi=new GameObject("Ask AI").AddComponent<AssistantPanel>();
            askAi.transform.SetParent(workspace.transform,false);askAi.transform.position=new Vector3(-.35f,1.4f,.7f);askAi.transform.rotation=Quaternion.Euler(0,-25,0);
            new GameObject("Ask AI microphone").AddComponent<AssistantMicButton>();
            var scan=new GameObject("Scan").AddComponent<ScanPanel>();
            scan.transform.SetParent(workspace.transform,false);scan.transform.position=new Vector3(-.35f,1.35f,.7f);scan.transform.rotation=Quaternion.Euler(0,-25,0);
            var store=new GameObject("Store parts").AddComponent<StorePanel>();
            store.transform.SetParent(workspace.transform,false);store.transform.position=new Vector3(.55f,1.35f,.85f);store.transform.rotation=Quaternion.Euler(0,20,0);
            var library=new GameObject("Hardware library").AddComponent<HardwareLibraryPanel>();
            library.transform.SetParent(workspace.transform,false);library.transform.position=new Vector3(.55f,1.35f,.85f);library.transform.rotation=Quaternion.Euler(0,20,0);
            var printer=new GameObject("Fabrication station").AddComponent<FabricationStation>();
            printer.transform.SetParent(workspace.transform,false);printer.transform.position=new Vector3(1.05f,1.0f,.65f);printer.transform.rotation=Quaternion.Euler(0,58,0);
            var cad=new GameObject("CAD tools").AddComponent<CadToolsPanel>();cad.transform.SetParent(workspace.transform,false);cad.transform.position=new Vector3(.55f,1.35f,.85f);cad.transform.rotation=Quaternion.Euler(0,20,0);
            workspace.AddComponent<WorkspaceLayout>();
        }
    }
}
