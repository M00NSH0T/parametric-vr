using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.IO
{
    /// <summary>
    /// Exports the selected model. Local template models are written as binary
    /// STL directly on-device (meters converted to millimeters). Remote models
    /// additionally support true B-rep STEP export via the backend kernel.
    /// Files land in persistentDataPath/exports (pull via adb or SideQuest).
    /// </summary>
    public static class ExportManager
    {
        static string ExportDir
        {
            get
            {
                var dir = Path.Combine(Application.persistentDataPath, "exports");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        public static void ExportStl(ParametricModel model,string path)
        {if(model==null||!model.IsCurrent)throw new InvalidOperationException("Select a current model before export");WriteBinaryStl(path,model.GeometryMesh());}

        public static void ExportSelectedStl()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}

            string path = Path.Combine(ExportDir, SafeName(model.DisplayName) + ".stl");
            try
            {
                int triangles = WriteBinaryStl(path, model.GeometryMesh());
                AppStatus.Set($"STL saved: {Path.GetFileName(path)} ({triangles} triangles)");
                Debug.Log($"[ParametricVR] STL exported to {path}");
            }
            catch (Exception e)
            {
                AppStatus.Set($"STL export failed: {e.Message}");
            }
        }

        public static void ExportSelectedStep()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}
            if (!model.IsRemote)
            {
                AppStatus.Set("STEP needs an AI/backend model (local templates: use STL)");
                return;
            }
            var client = BackendClient.Instance;
            if (client == null) return;

            string path = Path.Combine(ExportDir, SafeName(model.DisplayName) + ".step");
            client.StartCoroutine(client.DownloadExport(model.RemoteId, "step", bytes =>
            {
                try
                {
                    if (bytes == null || bytes.Length == 0) throw new IOException("backend returned an empty file");
                    File.WriteAllBytes(path, bytes);
                    AppStatus.Set($"STEP saved: {Path.GetFileName(path)}");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    AppStatus.Set($"STEP save failed: {e.Message}");
                }
            }));
        }

        /// <summary>
        /// 2-D engineering drawing (A3 SVG: third-angle front/top/right views plus an
        /// isometric, hidden edges dashed, overall dimensions, hole callouts, title block)
        /// projected by the backend kernel from the part's current values. Local templates
        /// with an exact-solid adapter are built on the backend first through /models/local
        /// (the CadToolsPanel conversion); the part in the scene is left as it is.
        /// </summary>
        public static void ExportSelectedDrawing()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}
            string localBody = model.IsRemote ? null : LocalCadRequest.For(model);
            if (!model.IsRemote && localBody == null)
            {
                AppStatus.Set("Drawings need an exact CAD solid (reference meshes: remodel as CAD first)");
                return;
            }
            var client = BackendClient.Instance;
            if (client == null) return;

            string path = Path.Combine(ExportDir, SafeName(model.DisplayName) + ".svg");
            string remoteId = model.IsRemote ? model.RemoteId : null;
            string values = model.IsRemote ? ValuesJson(model) : null;
            client.StartCoroutine(DownloadDrawing(client, remoteId, values, localBody, path));
        }

        static IEnumerator DownloadDrawing(BackendClient client, string remoteId, string values, string localBody, string path)
        {
            if (remoteId == null)
            {
                AppStatus.Set("Building exact CAD solid for the drawing…");
                using (var convert = new UnityWebRequest(client.baseUrl + "/models/local", "POST"))
                {
                    convert.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(localBody));
                    convert.downloadHandler = new DownloadHandlerBuffer();
                    convert.SetRequestHeader("Content-Type", "application/json");
                    convert.timeout = 120;
                    yield return convert.SendWebRequest();
                    if (convert.result != UnityWebRequest.Result.Success)
                    {
                        AppStatus.Set("Drawing failed: " + BackendClient.ErrorText(convert));
                        yield break;
                    }
                    remoteId = JsonUtility.FromJson<ModelResponse>(convert.downloadHandler.text)?.model_id;
                }
                if (string.IsNullOrEmpty(remoteId)) { AppStatus.Set("Drawing failed: backend returned no CAD model"); yield break; }
            }

            string url = $"{client.baseUrl}/cad/models/{UnityWebRequest.EscapeURL(remoteId)}/drawing?format=svg";
            if (!string.IsNullOrEmpty(values)) url += "&values=" + UnityWebRequest.EscapeURL(values);
            AppStatus.Set("Projecting drawing views…");
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 240; // rebuild + hidden-line removal of four views
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    AppStatus.Set("Drawing failed: " + BackendClient.ErrorText(req));
                    yield break;
                }
                try
                {
                    var bytes = req.downloadHandler.data;
                    if (bytes == null || bytes.Length == 0) throw new IOException("backend returned an empty file");
                    File.WriteAllBytes(path, bytes);
                    AppStatus.Set($"Drawing saved: {path}");
                    Debug.Log($"[ParametricVR] Drawing exported to {path}");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    AppStatus.Set($"Drawing save failed: {e.Message}");
                }
            }
        }

        /// <summary>Current parameter values as a JSON object (name to number), finite values only.</summary>
        static string ValuesJson(ParametricModel model)
        {
            var sb = new StringBuilder("{");
            foreach (var p in model.Params.parameters)
            {
                if (p == null || string.IsNullOrEmpty(p.name) || double.IsNaN(p.value) || double.IsInfinity(p.value)) continue;
                if (sb.Length > 1) sb.Append(',');
                sb.Append('"').Append(p.name.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\":")
                  .Append(p.value.ToString("R", CultureInfo.InvariantCulture));
            }
            return sb.Append('}').ToString();
        }

        /// <summary>
        /// Binary STL of the model's exact collision/selection geometry (all glTF
        /// primitives combined, no helper overlays), in millimeters, CAD Z-up.
        /// Returns the triangle count; refuses to write an empty file.
        /// </summary>
        static int WriteBinaryStl(string path, Mesh mesh)
        {
            if (mesh == null) throw new InvalidOperationException("model has no geometry");
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            if (tris.Length < 3) throw new InvalidOperationException("model has no triangles");

            var temporary = path + ".tmp";
            using (var fs = new FileStream(temporary, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                w.Write(new byte[80]); // header
                w.Write((uint)(tris.Length / 3));
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    var a = ToStl(verts[tris[i]]);
                    var b = ToStl(verts[tris[i + 1]]);
                    var c = ToStl(verts[tris[i + 2]]);
                    // Unity (left-handed) to STL (right-handed): swap winding
                    var n = Vector3.Cross(c - a, b - a).normalized;

                    WriteVec(w, n);
                    WriteVec(w, a);
                    WriteVec(w, c);
                    WriteVec(w, b);
                    w.Write((ushort)0);
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
            return tris.Length / 3;
        }

        /// <summary>
        /// Unity meters (Y-up, left-handed) to CAD millimeters (Z-up, right-handed):
        /// the inverse of the backend glTF mapping CAD (x, y, z) -> Unity (-x, z, -y),
        /// so an STL lines up with the same part's backend STEP export.
        /// </summary>
        static Vector3 ToStl(Vector3 v) => new Vector3(-v.x * 1000f, -v.z * 1000f, v.y * 1000f);

        static void WriteVec(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x); w.Write(v.y); w.Write(v.z);
        }

        static string SafeName(string name)
        {
            var sb = new StringBuilder();
            foreach (var c in name)
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return sb.Length == 0 ? "model" : sb.ToString();
        }
    }
}
