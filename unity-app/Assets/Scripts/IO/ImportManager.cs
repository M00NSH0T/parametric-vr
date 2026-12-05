using System;
using System.Collections;
using System.Globalization;
using System.IO;
using GLTFast;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.IO
{
    /// <summary>
    /// Imports STEP / STL / OBJ / glTF / GLB files from persistentDataPath/imports
    /// (push via adb or SideQuest; on desktop the folder is under AppData).
    /// Shows a small pick-list panel of available files.
    /// </summary>
    public static class ImportManager
    {
        static GameObject _listPanel;

        static string ImportDir
        {
            get
            {
                var dir = Path.Combine(Application.persistentDataPath, "imports");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void ShowImportList(Transform anchor)
        {
            if (_listPanel != null) UnityEngine.Object.Destroy(_listPanel);

            var files = Directory.GetFiles(ImportDir);
            _listPanel = new GameObject("ImportList");
            _listPanel.transform.SetParent(anchor, false);
            _listPanel.transform.localPosition = new Vector3(0, -0.35f, 0);

            float h = 0.05f + Mathf.Max(1, files.Length) * 0.045f;
            UI3D.Quad(_listPanel.transform, Vector3.zero, new Vector2(0.34f, h), UI3D.PanelColor);

            if (files.Length == 0)
            {
                UI3D.Label(_listPanel.transform, new Vector3(-0.15f, 0, -0.002f),
                    $"No files. Put STEP/STL/OBJ/GLB in:\n{ImportDir}", 5.5f);
                AppStatus.Set("Import folder is empty");
                return;
            }

            float y = h / 2f - 0.045f;
            foreach (var file in files)
            {
                var f = file;
                UI3D.Button(_listPanel.transform, new Vector3(0, y, -0.003f),
                    new Vector2(0.30f, 0.036f), Path.GetFileName(f),
                    () => { Import(f); UnityEngine.Object.Destroy(_listPanel); });
                y -= 0.045f;
            }
        }

        public static void Import(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            try
            {
                switch (ext)
                {
                    case ".stl": SpawnMesh(StlImporter.Load(path), Path.GetFileNameWithoutExtension(path)); break;
                    case ".obj": SpawnMesh(ObjImporter.Load(path), Path.GetFileNameWithoutExtension(path)); break;
                    case ".step":
                    case ".stp":
                        Net.BackendClient.Instance.StartCoroutine(ImportStep(path));
                        break;
                    case ".glb":
                    case ".gltf":
                        Net.BackendClient.Instance.StartCoroutine(ImportGltf(path));
                        break;
                    default:
                        AppStatus.Set($"Unsupported format: {ext}");
                        break;
                }
            }
            catch (Exception e)
            {
                AppStatus.Set($"Import failed: {e.Message}");
            }
        }

        static IEnumerator ImportGltf(string path)
        {
            var gltf = new GltfImport();
            var loadTask = gltf.Load(new Uri(Path.GetFullPath(path)));
            while (!loadTask.IsCompleted) yield return null;
            if (loadTask.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || !loadTask.Result)
            {
                AppStatus.Set("glTF load failed");
                yield break;
            }

            yield return SpawnGltf(gltf, path);
        }

        static IEnumerator ImportStep(string path)
        {
            const long maxBytes = 20L * 1024 * 1024;
            if (new FileInfo(path).Length > maxBytes)
            {
                AppStatus.Set("STEP preview files are limited to 20 MiB");
                yield break;
            }

            var backend = Net.BackendClient.Instance;
            AppStatus.Set("Converting STEP on the CAD backend...");
            using var req = new UnityWebRequest($"{backend.baseUrl}/imports/step", "POST");
            req.uploadHandler = new UploadHandlerFile(path) { contentType = "application/step" };
            req.downloadHandler = new DownloadHandlerBuffer();
            req.timeout = 120;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                AppStatus.Set($"STEP import failed: {req.error}");
                yield break;
            }

            var gltf = new GltfImport();
            var loadTask = gltf.LoadGltfBinary(req.downloadHandler.data);
            while (!loadTask.IsCompleted) yield return null;
            if (loadTask.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || !loadTask.Result)
            {
                AppStatus.Set("STEP preview load failed");
                yield break;
            }

            yield return SpawnGltf(gltf, path);
        }

        static IEnumerator SpawnGltf(GltfImport gltf, string path)
        {
            var root = new GameObject("gltf");
            var instTask = gltf.InstantiateMainSceneAsync(root.transform);
            while (!instTask.IsCompleted) yield return null;
            if (instTask.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || !instTask.Result)
            {
                UnityEngine.Object.Destroy(root);
                AppStatus.Set("Could not create imported geometry");
                yield break;
            }

            var go = new GameObject("Imported_" + Path.GetFileNameWithoutExtension(path));
            WorkspaceHistory.Record();
            go.transform.SetParent(WorkspaceState.Models,false);
            go.transform.position = SpawnPosition();
            root.transform.SetParent(go.transform, false);
            var model = go.AddComponent<ParametricModel>();
            model.DisplayName = Path.GetFileNameWithoutExtension(path);
            model.AdoptGltf(root);
            model.Select();
            AppStatus.Set($"Imported {model.DisplayName}");
        }

        static void SpawnMesh(Mesh mesh, string name)
        {
            if (mesh == null) { AppStatus.Set("Import failed: empty mesh"); return; }
            var go = new GameObject("Imported_" + name);
            WorkspaceHistory.Record();
            go.transform.SetParent(WorkspaceState.Models,false);
            go.transform.position = SpawnPosition();
            var model = go.AddComponent<ParametricModel>();
            model.DisplayName = name;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var col = go.GetComponent<MeshCollider>();
            if (col != null) col.sharedMesh = mesh;
            model.Select();
            AppStatus.Set($"Imported {name}");
        }

        static Vector3 SpawnPosition()
        {
            var head = RigRefs.Head;
            if (head == null) return new Vector3(0, 1.1f, 0.8f);
            var pos = head.position + Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized * 0.8f;
            pos.y = Mathf.Max(0.9f, pos.y - 0.3f);
            return pos;
        }
    }

    /// <summary>Binary + ASCII STL reader. Assumes millimeters; converts to meters, Z-up to Y-up.</summary>
    public static class StlImporter
    {
        public static Mesh Load(string path)
        {
            var bytes = File.ReadAllBytes(path);
            bool ascii = bytes.Length > 5 &&
                         System.Text.Encoding.ASCII.GetString(bytes, 0, 5).Equals("solid", StringComparison.OrdinalIgnoreCase) &&
                         !LooksBinary(bytes);
            return ascii ? LoadAscii(File.ReadAllText(path)) : LoadBinary(bytes);
        }

        static bool LooksBinary(byte[] bytes)
        {
            if (bytes.Length < 84) return false;
            uint triCount = BitConverter.ToUInt32(bytes, 80);
            return bytes.Length == 84 + triCount * 50;
        }

        static Mesh LoadBinary(byte[] bytes)
        {
            uint triCount = BitConverter.ToUInt32(bytes, 80);
            var verts = new Vector3[triCount * 3];
            var tris = new int[triCount * 3];
            int offset = 84;
            for (int t = 0; t < triCount; t++)
            {
                offset += 12; // skip normal
                for (int v = 0; v < 3; v++)
                {
                    float x = BitConverter.ToSingle(bytes, offset);
                    float y = BitConverter.ToSingle(bytes, offset + 4);
                    float z = BitConverter.ToSingle(bytes, offset + 8);
                    verts[t * 3 + v] = Convert(x, y, z);
                    offset += 12;
                }
                offset += 2; // attribute byte count
                // swap winding for handedness flip
                tris[t * 3] = t * 3;
                tris[t * 3 + 1] = t * 3 + 2;
                tris[t * 3 + 2] = t * 3 + 1;
            }
            return Build(verts, tris);
        }

        static Mesh LoadAscii(string text)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (!line.StartsWith("vertex", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                verts.Add(Convert(
                    float.Parse(parts[1], CultureInfo.InvariantCulture),
                    float.Parse(parts[2], CultureInfo.InvariantCulture),
                    float.Parse(parts[3], CultureInfo.InvariantCulture)));
            }
            var tris = new int[verts.Count];
            for (int t = 0; t < verts.Count / 3; t++)
            {
                tris[t * 3] = t * 3;
                tris[t * 3 + 1] = t * 3 + 2;
                tris[t * 3 + 2] = t * 3 + 1;
            }
            return Build(verts.ToArray(), tris);
        }

        static Vector3 Convert(float x, float y, float z) =>
            new Vector3(x / 1000f, z / 1000f, y / 1000f);

        static Mesh Build(Vector3[] verts, int[] tris)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Minimal OBJ reader: v/f statements, triangulates fans. Assumes meters.</summary>
    public static class ObjImporter
    {
        public static Mesh Load(string path)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();

            foreach (var rawLine in File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("v "))
                {
                    var p = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    verts.Add(new Vector3(
                        -float.Parse(p[1], CultureInfo.InvariantCulture), // OBJ is right-handed
                        float.Parse(p[2], CultureInfo.InvariantCulture),
                        float.Parse(p[3], CultureInfo.InvariantCulture)));
                }
                else if (line.StartsWith("f "))
                {
                    var p = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var idx = new int[p.Length - 1];
                    for (int i = 1; i < p.Length; i++)
                    {
                        var v = p[i].Split('/')[0];
                        int vi = int.Parse(v, CultureInfo.InvariantCulture);
                        idx[i - 1] = vi > 0 ? vi - 1 : verts.Count + vi;
                    }
                    for (int i = 1; i < idx.Length - 1; i++)
                    {
                        tris.Add(idx[0]); tris.Add(idx[i + 1]); tris.Add(idx[i]);
                    }
                }
            }

            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
