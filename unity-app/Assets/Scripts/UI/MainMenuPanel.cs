using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.IO;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.Voice;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Floating main menu: spawn local templates, AI prompt (voice on device,
    /// typed on desktop), import/export, status line.
    /// </summary>
    public class MainMenuPanel : MonoBehaviour
    {
        TextMesh _status;
        VoiceInput _voice;
        bool _showPromptBox;
        string _typedPrompt = "";

        static readonly Vector3 SpawnPos = new Vector3(0f, 1.1f, 0.8f);

        void Start()
        {
            const float w = 0.34f, rowH = 0.045f;
            var panelH = 0.62f;
            PanelDragHandle.Create(transform,panelH/2);
            UI3D.Quad(transform, Vector3.zero, new Vector2(w, panelH), UI3D.PanelColor, "bg");

            float y = panelH / 2f - 0.04f;
            UI3D.Label(transform, new Vector3(-w / 2f + 0.02f, y, -0.002f), "Parametric VR", 13f);
            y -= 0.055f;

            UI3D.Label(transform, new Vector3(-w / 2f + 0.02f, y, -0.002f), "Templates", 8f,
                TextAnchor.MiddleLeft, new Color(0.6f, 0.65f, 0.72f));
            y -= rowH;

            var templates = new List<string>(LocalTemplates.Ids);
            float bx = -w / 2f + 0.06f;
            foreach (var id in templates)
            {
                UI3D.Button(transform, new Vector3(bx, y, -0.003f), new Vector2(0.10f, 0.036f),
                    id.Replace('_', ' '), () => SpawnTemplate(id));
                bx += 0.11f;
                if (bx > w / 2f - 0.06f) { bx = -w / 2f + 0.06f; y -= rowH; }
            }
            y -= rowH * 1.2f;

            UI3D.Label(transform, new Vector3(-w / 2f + 0.02f, y, -0.002f), "AI generate", 8f,
                TextAnchor.MiddleLeft, new Color(0.6f, 0.65f, 0.72f));
            y -= rowH;
            UI3D.Button(transform, new Vector3(-w / 2f + 0.09f, y, -0.003f), new Vector2(0.16f, 0.036f),
                RigRefs.IsXR ? "Type / speak (A)" : "Type prompt", OnPromptButton);
            UI3D.Button(transform, new Vector3(w / 2f - 0.08f, y, -0.003f), new Vector2(0.13f, 0.036f),
                "Ping server", PingServer);
            y -= rowH * 1.2f;

            UI3D.Label(transform, new Vector3(-w / 2f + 0.02f, y, -0.002f), "File", 8f,
                TextAnchor.MiddleLeft, new Color(0.6f, 0.65f, 0.72f));
            y -= rowH;
            UI3D.Button(transform, new Vector3(-w / 2f + 0.075f, y, -0.003f), new Vector2(0.13f, 0.036f),
                "Export STL", () => ExportManager.ExportSelectedStl());
            UI3D.Button(transform, new Vector3(0.07f, y, -0.003f), new Vector2(0.13f, 0.036f),
                "Export STEP", () => ExportManager.ExportSelectedStep());
            y -= rowH;
            UI3D.Button(transform, new Vector3(-w / 2f + 0.075f, y, -0.003f), new Vector2(0.13f, 0.036f),
                "Import file", () => ImportManager.ShowImportList(transform));
            UI3D.Button(transform, new Vector3(0.07f, y, -0.003f), new Vector2(0.13f, 0.036f),
                "Delete model", DeleteSelected);
            y -= rowH * 1.1f;
            UI3D.Button(transform,new Vector3(-.095f,y,-.003f),new Vector2(.13f,.036f),"Backend URL",ConfigureServer);
            UI3D.Button(transform,new Vector3(.07f,y,-.003f),new Vector2(.13f,.036f),"Recenter tools",()=>FindFirstObjectByType<WorkspaceLayout>()?.Recenter());
            y-=rowH;

            _status = UI3D.Label(transform, new Vector3(-w / 2f + 0.02f, y, -0.002f),
                AppStatus.Current, 7f, TextAnchor.MiddleLeft, new Color(0.55f, 0.85f, 0.6f));
            AppStatus.Changed += OnStatus;

            _voice = gameObject.AddComponent<VoiceInput>();
        }

        void OnDestroy() => AppStatus.Changed -= OnStatus;

        void OnStatus(string msg)
        {
            if (_status != null)
                _status.text = msg.Length > 46 ? msg.Substring(0, 46) + "..." : msg;
        }

        static void SpawnTemplate(string id)
        {
            var head = RigRefs.Head;
            var pos = head != null
                ? head.position + Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized * 0.8f
                : SpawnPos;
            pos.y = Mathf.Max(0.9f, pos.y - 0.3f);
            ParametricModel.CreateLocal(id, pos);
            AppStatus.Set($"Spawned {id}");
        }

        void OnPromptButton()
        {
            if (RigRefs.IsXR)
            {
                SpatialKeyboard.Open("Describe a part — or hold A to speak","",text=>
                {if(!string.IsNullOrWhiteSpace(text)&&!VoiceCommands.TryExecute(text))StartCoroutine(BackendClient.Instance.GenerateFromPrompt(text));});
            }
            else
            {
                _showPromptBox = !_showPromptBox;
            }
        }

        void PingServer()
        {
            var client = BackendClient.Instance;
            if (client != null) StartCoroutine(client.Ping());
        }
        void ConfigureServer()
        {
            var client=BackendClient.Instance;if(client==null)return;
            SpatialKeyboard.Open("Athena backend URL",client.baseUrl,text=>
            {
                if(!System.Uri.TryCreate(text.Trim(),System.UriKind.Absolute,out var uri)||(uri.Scheme!="http"&&uri.Scheme!="https"))
                {AppStatus.Set("Enter an HTTP URL including port, such as http://192.168.1.20:8000");return;}
                try{client.baseUrl=text.Trim().TrimEnd('/');System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath,"server.txt"),client.baseUrl);StartCoroutine(client.Ping());}
                catch(System.Exception e){AppStatus.Set("Backend setting failed: "+e.Message);}
            });
        }

        static void DeleteSelected()
        {
            var sel = ParametricModel.Selected;
            if (sel == null) { AppStatus.Set("Nothing selected"); return; }
            ParametricVR.Interaction.AssemblySystem.StopSimulation();
            WorkspaceHistory.Record();
            ParametricVR.Interaction.AssemblySystem.Invalidate(sel);
            Destroy(sel.gameObject);
            AppStatus.Set("Deleted model");
        }

        // Desktop-only typed prompt overlay.
        void OnGUI()
        {
            if (!_showPromptBox || RigRefs.IsXR) return;
            const int boxW = 520, boxH = 110;
            var rect = new Rect((Screen.width - boxW) / 2f, Screen.height - boxH - 30, boxW, boxH);
            GUI.Box(rect, "Describe a part (e.g. 'a 3/4 inch socket wrench')");
            _typedPrompt = GUI.TextField(new Rect(rect.x + 10, rect.y + 30, boxW - 20, 28), _typedPrompt);
            if (GUI.Button(new Rect(rect.x + boxW - 180, rect.y + boxH - 40, 80, 30), "Generate")
                || (Event.current.isKey && Event.current.keyCode == KeyCode.Return && _typedPrompt.Length > 0))
            {
                var client = BackendClient.Instance;
                if (client != null && !string.IsNullOrWhiteSpace(_typedPrompt))
                {
                    if(!VoiceCommands.TryExecute(_typedPrompt.Trim()))StartCoroutine(client.GenerateFromPrompt(_typedPrompt.Trim()));
                    _typedPrompt = "";
                    _showPromptBox = false;
                }
            }
            if (GUI.Button(new Rect(rect.x + boxW - 90, rect.y + boxH - 40, 80, 30), "Cancel"))
                _showPromptBox = false;
        }
    }
}
