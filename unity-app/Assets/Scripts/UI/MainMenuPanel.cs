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
        public static MainMenuPanel Instance;
        void Awake(){Instance=this;}
        TextMesh _status;
        VoiceInput _voice;
        bool _showPromptBox;
        string _typedPrompt = "";

        static readonly Vector3 SpawnPos = new Vector3(0f, 1.1f, 0.8f);

        void Start()
        {
            // Visible controls live in the categorized workbench.
            _voice=gameObject.AddComponent<VoiceInput>();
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

        public void OnPromptButton()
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

        public void PingServer()
        {
            var client = BackendClient.Instance;
            if (client != null) StartCoroutine(client.Ping());
        }
        public void ConfigureServer()
        {
            var client=BackendClient.Instance;if(client==null)return;
            SpatialKeyboard.Open("Athena backend URL",client.baseUrl,text=>
            {
                if(!System.Uri.TryCreate(text.Trim(),System.UriKind.Absolute,out var uri)||(uri.Scheme!="http"&&uri.Scheme!="https"))
                {AppStatus.Set("Enter an HTTP URL including port, such as http://192.168.1.236:8001");return;}
                try{client.baseUrl=text.Trim().TrimEnd('/');System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath,"server.txt"),client.baseUrl);StartCoroutine(client.Ping());}
                catch(System.Exception e){AppStatus.Set("Backend setting failed: "+e.Message);}
            });
        }

        public static void DeleteSelected()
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
