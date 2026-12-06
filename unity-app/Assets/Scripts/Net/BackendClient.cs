using System;
using System.Collections;
using System.Text;
using System.Threading.Tasks;
using GLTFast;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.Net
{
    /// <summary>
    /// Talks to the Python backend: AI prompt-to-model generation, parametric
    /// regeneration, speech transcription and STEP export.
    /// </summary>
    public class BackendClient : MonoBehaviour
    {
        public static BackendClient Instance { get; private set; }

        public string baseUrl = "http://192.168.1.100:8000";

        void Awake() => Instance = this;

        // ---------- health ----------

        public IEnumerator Ping()
        {
            AppStatus.Set("Pinging server...");
            using var req = UnityWebRequest.Get($"{baseUrl}/health");
            req.timeout = 5;
            yield return req.SendWebRequest();
            AppStatus.Set(req.result == UnityWebRequest.Result.Success
                ? $"Server OK: {baseUrl}"
                : $"Server unreachable: {req.error}");
        }

        // ---------- AI generation ----------

        public IEnumerator GenerateFromPrompt(string prompt)
        {
            AppStatus.Set($"Generating \"{Truncate(prompt, 28)}\"...");
            var body = JsonUtility.ToJson(new GenerateRequest { prompt = prompt });
            using var req = Post($"{baseUrl}/generate", body);
            req.timeout = 180;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                AppStatus.Set($"Generate failed: {ReadError(req)}");
                yield break;
            }

            var resp = JsonUtility.FromJson<ModelResponse>(req.downloadHandler.text);
            if (resp == null || string.IsNullOrEmpty(resp.glb_b64))
            {
                AppStatus.Set("Generate failed: bad response");
                yield break;
            }

            yield return SpawnRemoteModel(resp);
        }

        public IEnumerator SpawnRemoteModel(ModelResponse resp)
        {
            var glb = Convert.FromBase64String(resp.glb_b64);
            var task = LoadGltf(glb);
            yield return WaitForTask(task);

            if (task.Result == null)
            {
                AppStatus.Set("Failed to load generated mesh");
                yield break;
            }

            var head = RigRefs.Head;
            var pos = head != null
                ? head.position + Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized * 0.8f
                : new Vector3(0, 1.1f, 0.8f);
            pos.y = Mathf.Max(0.9f, pos.y - 0.3f);

            ParametricModel.CreateRemote(resp.model_id, resp.name, ToParameterSet(resp),
                task.Result, pos);
            AppStatus.Set($"Created: {resp.name}");
        }

        public IEnumerator ReplaceLocalWithCad(ParametricModel previous,ModelResponse response,int revision)
        {
            var task=LoadGltf(Convert.FromBase64String(response.glb_b64));yield return WaitForTask(task);
            if(previous==null||previous.Revision!=revision){if(task.Result!=null)Destroy(task.Result);AppStatus.Set("Part changed during conversion; retry Solid CAD");yield break;}
            if(task.Result==null){AppStatus.Set("CAD solid preview failed to load");yield break;}
            WorkspaceHistory.Record();bool restoring=WorkspaceHistory.Restoring;WorkspaceHistory.Restoring=true;
            try
            {
                var model=ParametricModel.CreateRemote(response.model_id,response.name,ToParameterSet(response),task.Result,previous.transform.position);
                model.transform.rotation=previous.transform.rotation;model.InstanceId=previous.InstanceId;model.GroupId=previous.GroupId;
                model.IsLocked=previous.IsLocked;model.ComponentRole=previous.ComponentRole;model.JointAxis=previous.JointAxis;model.JointPivot=previous.JointPivot;
                model.HardwareId=previous.HardwareId;model.Provenance=previous.Provenance;model.ScaleCalibrated=previous.ScaleCalibrated;model.DensityKgM3=previous.DensityKgM3;
                previous.gameObject.SetActive(false);Destroy(previous.gameObject);
                AppStatus.Set("Exact CAD solid ready — parameter edits and STEP export enabled");
            }
            finally{WorkspaceHistory.Restoring=restoring;}
        }

        // ---------- parametric regeneration ----------

        public IEnumerator RegenerateModel(ParametricModel model, int revision)
        {
            var values = new StringBuilder("{");
            bool first = true;
            foreach (var p in model.Params.parameters)
            {
                if (!first) values.Append(',');
                values.Append($"\"{p.name}\":{p.value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
                first = false;
            }
            values.Append('}');
            string body = $"{{\"values\":{values}}}";

            using var req = Post($"{baseUrl}/models/{model.RemoteId}/regenerate", body);
            req.timeout = 120;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                AppStatus.Set($"Regen failed: {req.error}");
                yield break;
            }

            var resp = JsonUtility.FromJson<ModelResponse>(req.downloadHandler.text);
            var glb = Convert.FromBase64String(resp.glb_b64);
            var task = LoadGltf(glb);
            yield return WaitForTask(task);
            if (task.Result != null && model != null)
            {
                model.AcceptRemote(task.Result, revision);
                if (model.IsCurrent) AppStatus.Set($"Updated {model.DisplayName}");
            }
        }

        // ---------- transcription ----------

        public IEnumerator Transcribe(byte[] wav, Action<string> onText)
        {
            AppStatus.Set("Transcribing...");
            using var req = new UnityWebRequest($"{baseUrl}/transcribe", "POST");
            req.uploadHandler = new UploadHandlerRaw(wav) { contentType = "audio/wav" };
            req.downloadHandler = new DownloadHandlerBuffer();
            req.timeout = 60;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                AppStatus.Set($"Transcribe failed: {req.error}");
                yield break;
            }
            var resp = JsonUtility.FromJson<TranscribeResponse>(req.downloadHandler.text);
            onText?.Invoke(resp?.text);
        }

        // ---------- export ----------

        public IEnumerator DownloadExport(string modelId, string format, Action<byte[]> onBytes)
        {
            using var req = UnityWebRequest.Get($"{baseUrl}/models/{modelId}/export?format={format}");
            req.timeout = 120;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                AppStatus.Set($"Export failed: {req.error}");
                yield break;
            }
            onBytes?.Invoke(req.downloadHandler.data);
        }

        // ---------- helpers ----------

        static string ReadError(UnityWebRequest req)
        {
            string body = req.downloadHandler?.text;
            if (!string.IsNullOrEmpty(body) && body.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    var response = JsonUtility.FromJson<BackendError>(body);
                    if (!string.IsNullOrWhiteSpace(response?.detail))
                        return response.detail;
                }
                catch (ArgumentException)
                {
                    // Fall back to the connection or HTTP error for other response formats.
                }
            }
            return req.error;
        }

        [Serializable]
        sealed class BackendError
        {
            public string detail;
        }

        static UnityWebRequest Post(string url, string jsonBody)
        {
            var req = new UnityWebRequest(url, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody))
            {
                contentType = "application/json"
            };
            req.downloadHandler = new DownloadHandlerBuffer();
            return req;
        }

        public static async Task<GameObject> LoadGltf(byte[] glb)
        {
            try
            {
                var gltf = new GltfImport();
                if (!await gltf.LoadGltfBinary(glb)) return null;
                var root = new GameObject("gltf");
                if (!await gltf.InstantiateMainSceneAsync(root.transform))
                {
                    UnityEngine.Object.Destroy(root);
                    return null;
                }
                return root;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return null;
            }
        }

        static IEnumerator WaitForTask(Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) Debug.LogException(task.Exception);
        }

        static string Truncate(string s, int len) =>
            s.Length <= len ? s : s.Substring(0, len) + "...";

        static ParameterSet ToParameterSet(ModelResponse resp)
        {
            var set = new ParameterSet();
            if (resp.parameters != null)
                set.parameters.AddRange(resp.parameters);
            return set;
        }
    }

    [Serializable] public class GenerateRequest { public string prompt; }
    [Serializable] public class TranscribeResponse { public string text; }

    [Serializable]
    public class ModelResponse
    {
        public string model_id;
        public string name;
        public System.Collections.Generic.List<ParameterDef> parameters;
        public string glb_b64;
    }
}
