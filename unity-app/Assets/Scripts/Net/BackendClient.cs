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

        public string baseUrl = "http://192.168.1.236:8001";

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

        public IEnumerator SpawnRemoteModel(ModelResponse resp, Action<ParametricModel> created = null)
        {
            byte[] glb = null;
            try { glb = Convert.FromBase64String(resp?.glb_b64 ?? ""); }
            catch (FormatException) { glb = null; }
            if (glb == null || glb.Length == 0)
            {
                AppStatus.Set("Backend response had no model data");
                yield break;
            }
            var task = LoadGltf(glb);
            yield return WaitForTask(task);

            if (task.Result == null)
            {
                AppStatus.Set("Failed to load generated mesh");
                yield break;
            }

            // Same clear-spot search as local parts, so new parts never stack.
            var pos = WorkspaceState.SpawnPoint();

            var model = ParametricModel.CreateRemote(resp.model_id, resp.name, ToParameterSet(resp),
                task.Result, pos);
            if (model == null) yield break; // CreateRemote reported the reason
            if (resp.density_kg_m3 > 0) model.DensityKgM3 = resp.density_kg_m3;
            if (!string.IsNullOrEmpty(resp.kind)) model.LibraryKind = resp.kind;
            AppStatus.Set(string.IsNullOrEmpty(resp.notes) ? $"Created: {resp.name}" : $"Created: {resp.name} · {resp.notes}");
            created?.Invoke(model);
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
                if(model==null)yield break; // keep the local part; CreateRemote reported why
                model.transform.rotation=previous.transform.rotation;model.InstanceId=previous.InstanceId;model.GroupId=previous.GroupId;
                model.IsLocked=previous.IsLocked;model.ComponentRole=previous.ComponentRole;model.JointAxis=previous.JointAxis;model.JointPivot=previous.JointPivot;
                model.HardwareId=previous.HardwareId;model.LibraryKind=previous.LibraryKind;model.Provenance=previous.Provenance;model.ScaleCalibrated=previous.ScaleCalibrated;model.DensityKgM3=previous.DensityKgM3;model.CollisionShape=previous.CollisionShape;
                previous.gameObject.SetActive(false);Destroy(previous.gameObject);
                AppStatus.Set("Exact CAD solid ready — parameter edits and STEP export enabled");
            }
            finally{WorkspaceHistory.Restoring=restoring;}
        }

        // ---------- parametric regeneration ----------

        /// <summary>
        /// Rebuild a backend model at the given revision. <paramref name="done"/> receives
        /// (succeeded, retryable): connection and 5xx failures are retryable; 4xx
        /// (invalid dimensions, unknown model) are not.
        /// </summary>
        /// <summary>Set when the last regeneration was refused because the part's code cannot build those values (422):
        /// the reason, else null.</summary>
        public string LastUnbuildable { get; private set; }
        public IEnumerator RegenerateModel(ParametricModel model, int revision, Action<bool, bool> done = null)
        {
            LastUnbuildable = null;
            var values = new StringBuilder("{");
            bool first = true;
            foreach (var p in model.Params.parameters)
            {
                if (!first) values.Append(',');
                values.Append($"\"{EscapeJson(p.name)}\":{p.value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}");
                first = false;
            }
            values.Append('}');
            string body = $"{{\"values\":{values}}}";

            using var req = Post($"{baseUrl}/models/{UnityWebRequest.EscapeURL(model.RemoteId)}/regenerate", body);
            req.timeout = 120;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                bool retryable = req.result == UnityWebRequest.Result.ConnectionError || req.responseCode >= 500;
                if (req.responseCode == 422) { string reason = ReadError(req); int open = reason.LastIndexOf('('); LastUnbuildable = open >= 0 ? reason.Substring(open + 1).TrimEnd(')') : reason; }
                AppStatus.Set($"{model.DisplayName} not rebuilt: {ReadError(req)}" + (retryable ? " — retrying" : ""));
                done?.Invoke(false, retryable);
                yield break;
            }

            ModelResponse resp = null;
            byte[] glb = null;
            try
            {
                resp = JsonUtility.FromJson<ModelResponse>(req.downloadHandler.text);
                if (resp != null && !string.IsNullOrEmpty(resp.glb_b64)) glb = Convert.FromBase64String(resp.glb_b64);
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException) { glb = null; }
            if (glb == null)
            {
                AppStatus.Set($"{model.DisplayName} not rebuilt: malformed backend response");
                done?.Invoke(false, false);
                yield break;
            }

            var task = LoadGltf(glb);
            yield return WaitForTask(task);
            if (model == null)
            {
                if (task.Result != null) Destroy(task.Result);
                done?.Invoke(false, false);
                yield break;
            }
            if (task.Result == null)
            {
                AppStatus.Set($"{model.DisplayName} rebuilt but the preview could not be loaded");
                done?.Invoke(false, true);
                yield break;
            }
            bool accepted = model.AcceptRemote(task.Result, revision);
            if (accepted && model.IsCurrent) AppStatus.Set($"Updated {model.DisplayName}");
            done?.Invoke(accepted, false);
        }

        static string EscapeJson(string value) =>
            (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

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
                AppStatus.Set("Speech not understood: "+ReadError(req));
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

        /// <summary>Human-readable failure: the backend's JSON "detail" when present.</summary>
        public static string ErrorText(UnityWebRequest req) => ReadError(req);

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

        /// <summary>Load a GLB into a hierarchy that frees its glTFast assets when destroyed.</summary>
        public static Task<GameObject> LoadGltf(byte[] glb) => IO.GltfLoading.FromBinary(glb);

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
        /// <summary>Optional (library components): physics density giving the real part's mass, and assumptions to show.</summary>
        public float density_kg_m3;
        public string notes;
        /// <summary>Parts-library family for library components (empty otherwise).</summary>
        public string kind;
    }
}
