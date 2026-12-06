using System;
using System.IO;
using System.Text;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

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
        {if(model==null||!model.IsCurrent)throw new InvalidOperationException("Select a current model before export");WriteBinaryStl(path,model.GetComponentsInChildren<MeshFilter>(),model.transform);}

        public static void ExportSelectedStl()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}

            var filters = model.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) { AppStatus.Set("No mesh to export"); return; }

            string path = Path.Combine(ExportDir, SafeName(model.DisplayName) + ".stl");
            try
            {
                WriteBinaryStl(path, filters, model.transform);
                AppStatus.Set($"STL saved: {Path.GetFileName(path)}");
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
                File.WriteAllBytes(path, bytes);
                AppStatus.Set($"STEP saved: {Path.GetFileName(path)}");
            }));
        }

        /// <summary>Binary STL, in millimeters, Y-up converted to Z-up (printer convention).</summary>
        static void WriteBinaryStl(string path, MeshFilter[] filters, Transform root)
        {
            using var fs = new FileStream(path, FileMode.Create);
            using var w = new BinaryWriter(fs);

            w.Write(new byte[80]); // header
            uint triCount = 0;
            foreach (var f in filters)
                if (f.sharedMesh != null)
                    triCount += (uint)(f.sharedMesh.triangles.Length / 3);
            w.Write(triCount);

            foreach (var f in filters)
            {
                var mesh = f.sharedMesh;
                if (mesh == null) continue;
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                var toRoot = root.worldToLocalMatrix * f.transform.localToWorldMatrix;

                for (int i = 0; i < tris.Length; i += 3)
                {
                    var a = ToStl(toRoot.MultiplyPoint3x4(verts[tris[i]]));
                    var b = ToStl(toRoot.MultiplyPoint3x4(verts[tris[i + 1]]));
                    var c = ToStl(toRoot.MultiplyPoint3x4(verts[tris[i + 2]]));
                    // Unity (left-handed) to STL (right-handed): swap winding
                    var n = Vector3.Cross(c - a, b - a).normalized;

                    WriteVec(w, n);
                    WriteVec(w, a);
                    WriteVec(w, c);
                    WriteVec(w, b);
                    w.Write((ushort)0);
                }
            }
        }

        /// <summary>Unity meters Y-up to STL millimeters Z-up.</summary>
        static Vector3 ToStl(Vector3 v) => new Vector3(v.x * 1000f, v.z * 1000f, v.y * 1000f);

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
