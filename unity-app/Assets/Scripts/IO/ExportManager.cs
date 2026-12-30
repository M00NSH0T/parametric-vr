using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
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

        // Owner, 2026-12-14: "exporting parts with the STL options and others should bring up a menu to name the part."
        // Each export button asks for the file name (the part's name filled in), saves on the headset and copies the file
        // to the PC: the Exports folder of the chosen project location (This PC, OneDrive, Google Drive, a LAN folder),
        // or the backend's exports folder when projects are kept on the headset.
        static void NamePrompt(string kind,string suggested,Action<string> export)
        {
            ParametricVR.UI.SpatialKeyboard.Open(kind+" file name",SafeName(suggested).Replace('_',' ').Trim(),name=>{if(!string.IsNullOrWhiteSpace(name))export(name);});
        }
        public static void ExportSelectedStl()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}
            NamePrompt("STL",model.DisplayName,name=>ExportSelectedStl(name));
        }
        public static void ExportSelectedStl(string name,bool sendToPc=true)
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}

            string path = Path.Combine(ExportDir, SafeName(name) + ".stl");
            try
            {
                int triangles = WriteBinaryStl(path, model.GeometryMesh());
                AppStatus.Set($"STL saved: {Path.GetFileName(path)} ({triangles} triangles)");
                if(sendToPc)SendCopy(path,"STL");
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
            if (!model.IsRemote&&!ParametricVR.Sculpt.SculptBody.IsClay(model)) { AppStatus.Set("STEP needs an AI/backend model (local templates: use STL)"); return; }
            NamePrompt("STEP",model.DisplayName,name=>ExportSelectedStep(name));
        }
        public static void ExportSelectedStep(string name)
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}
            if (ParametricVR.Sculpt.SculptBody.IsClay(model)) { AppStatus.Set("Sculpted clay has no exact solid: export it as STL or 3MF"); return; }
            if (!model.IsRemote)
            {
                AppStatus.Set("STEP needs an AI/backend model (local templates: use STL)");
                return;
            }
            var client = BackendClient.Instance;
            if (client == null) return;

            string path = Path.Combine(ExportDir, SafeName(name) + ".step");
            client.StartCoroutine(client.DownloadExport(model.RemoteId, "step", bytes =>
            {
                try
                {
                    if (bytes == null || bytes.Length == 0) throw new IOException("backend returned an empty file");
                    File.WriteAllBytes(path, bytes);
                    AppStatus.Set($"STEP saved: {Path.GetFileName(path)}");SendCopy(path,"STEP");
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
            NamePrompt("Drawing",model.DisplayName+" drawing",name=>ExportSelectedDrawing(name));
        }
        public static void ExportSelectedDrawing(string name)
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a model first"); return; }
            if(!model.IsCurrent){AppStatus.Set("CAD rebuild pending or failed; retry regeneration before exporting");return;}
            if (ParametricVR.Sculpt.SculptBody.IsClay(model)) { AppStatus.Set("Drawings need an exact CAD solid; sculpted clay exports as STL or 3MF"); return; }
            string localBody = model.IsRemote ? null : LocalCadRequest.For(model);
            if (!model.IsRemote && localBody == null)
            {
                AppStatus.Set("Drawings need an exact CAD solid (reference meshes: remodel as CAD first)");
                return;
            }
            var client = BackendClient.Instance;
            if (client == null) return;

            string path = Path.Combine(ExportDir, SafeName(name) + ".svg");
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
                    AppStatus.Set($"Drawing saved: {Path.GetFileName(path)}");SendCopy(path,"Drawing");
                    Debug.Log($"[ParametricVR] Drawing exported to {path}");
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    AppStatus.Set($"Drawing save failed: {e.Message}");
                }
            }
        }

        /// <summary>
        /// The parts a print export takes: the multi-selection or group of the selected
        /// part, else the selected part, else every part in the workspace.
        /// </summary>
        public static List<ParametricModel> PrintModels()
        {
            var selected=ParametricModel.Selected;
            if(selected!=null)return SpatialSelection.Members(selected).Where(m=>m!=null).ToList();
            var root=WorkspaceState.Models;
            return (root!=null?root.GetComponentsInChildren<ParametricModel>():UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
                .Where(m=>m!=null&&m.gameObject.activeInHierarchy).ToList();
        }

        /// <summary>
        /// Coloured 3MF for a slicer (Bambu Studio, Orca, Prusa): each part is its own
        /// object carrying its paint colour, so the slicer can give each colour a filament.
        /// The file is saved on the headset and sent to the PC's backend, which can open it
        /// in the PC's slicer (Bambu Studio, if it owns .3mf files there).
        /// </summary>
        public static void ExportSelected3mf()
        {
            var models=PrintModels();
            if(models.Count==0){AppStatus.Set("No parts to export");return;}
            NamePrompt("3MF",models.Count==1?models[0].DisplayName:(string.IsNullOrEmpty(ParametricVR.Core.Projects.Current)?"ParametricVR print":ParametricVR.Core.Projects.Current+" print"),name=>Export3mfAndSend(true,name));
        }
        public static void Export3mfAndSend(bool openOnPc,string fileName=null)
        {
            var models=PrintModels();
            if(models.Count==0){AppStatus.Set("No parts to export");return;}
            foreach(var m in models)if(!m.IsCurrent){AppStatus.Set(m.DisplayName+": CAD rebuild pending or failed; retry before exporting");return;}
            string name=!string.IsNullOrWhiteSpace(fileName)?SafeName(fileName):models.Count==1?SafeName(models[0].DisplayName):"ParametricVR_print";
            string path=Path.Combine(ExportDir,name+".3mf");
            try
            {
                var (objects,triangles,colours)=Write3mf(path,models);
                AppStatus.Set($"3MF saved: {Path.GetFileName(path)} ({objects} part{(objects==1?"":"s")}, {colours} colour{(colours==1?"":"s")}, {triangles} triangles)");
                Debug.Log($"[ParametricVR] 3MF exported to {path}");
                var client=BackendClient.Instance;
                if(client!=null)client.StartCoroutine(SendToPc(client,path,openOnPc));
            }
            catch(Exception e){AppStatus.Set("3MF export failed: "+e.Message);}
        }

        static IEnumerator SendToPc(BackendClient client,string path,bool open)
        {
            byte[] bytes;
            try{bytes=File.ReadAllBytes(path);}catch(Exception e){AppStatus.Set("3MF send failed: "+e.Message);yield break;}
            string url=$"{client.baseUrl}/exports/{UnityWebRequest.EscapeURL(Path.GetFileName(path))}?open={(open?"true":"false")}";
            using(var req=new UnityWebRequest(url,"POST"))
            {
                req.uploadHandler=new UploadHandlerRaw(bytes);req.downloadHandler=new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type","application/vnd.ms-package.3dmanufacturing-3dmodel+xml");req.timeout=60;
                yield return req.SendWebRequest();
                if(req.result!=UnityWebRequest.Result.Success){AppStatus.Set($"3MF kept on the headset ({Path.GetFileName(path)}); PC copy failed: "+BackendClient.ErrorText(req));yield break;}
                var reply=JsonUtility.FromJson<ExportReply>(req.downloadHandler.text);
                AppStatus.Set(reply!=null&&reply.opened?$"3MF opened on the PC in {reply.app}: {reply.path}":$"3MF copied to the PC: {reply?.path}");
            }
            if(ParametricVR.Core.Projects.Location!=ParametricVR.Core.Projects.Headset)yield return Copy(client,path,"3MF");
        }
        /// <summary>Copies an export to the PC (see NamePrompt).</summary>
        static void SendCopy(string path,string kind){var client=BackendClient.Instance;if(client!=null)client.StartCoroutine(Copy(client,path,kind));}
        static IEnumerator Copy(BackendClient client,string path,string kind)
        {
            byte[] bytes;
            try{bytes=File.ReadAllBytes(path);}catch(Exception e){AppStatus.Set(kind+" kept on the headset; PC copy failed: "+e.Message);yield break;}
            string location=ParametricVR.Core.Projects.Location,file=UnityWebRequest.EscapeURL(Path.GetFileName(path)).Replace("+","%20");
            bool toLocation=location!=ParametricVR.Core.Projects.Headset;
            string url=toLocation?$"{client.baseUrl}/storage/{UnityWebRequest.EscapeURL(location)}/exports/{file}":$"{client.baseUrl}/exports/{file}";
            using(var req=new UnityWebRequest(url,"POST"))
            {
                req.uploadHandler=new UploadHandlerRaw(bytes);req.downloadHandler=new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type","application/octet-stream");req.timeout=120;
                yield return req.SendWebRequest();
                if(req.result!=UnityWebRequest.Result.Success){AppStatus.Set($"{kind} saved on the headset ({Path.GetFileName(path)}); PC copy failed: "+BackendClient.ErrorText(req));yield break;}
                var reply=JsonUtility.FromJson<ExportReply>(req.downloadHandler.text);
                AppStatus.Set($"{kind} saved: {Path.GetFileName(path)} · on "+(toLocation?ParametricVR.Core.Projects.LocationLabel:"the PC")+$": {reply?.path}");
            }
        }
        [Serializable] class ExportReply{public string path;public bool opened;public string app;}

        /// <summary>
        /// Writes a standard 3MF package (core spec 1.x): one mesh object per part in
        /// millimetres, CAD Z-up, vertices welded so the slicer sees closed shells, and a
        /// base-material colour per part. Parts keep their places relative to one another;
        /// the group stands on z = 0 centred over the plate. Returns (objects, triangles, colours).
        /// </summary>
        public static (int objects,int triangles,int colours) Write3mf(string path,IList<ParametricModel> models)
        {
            var root=WorkspaceState.Models;
            var parts=new List<(string name,List<Vector3> verts,List<int> tris,int colour)>();
            var palette=new List<Color32>();
            Vector3 min=Vector3.positiveInfinity,max=Vector3.negativeInfinity;
            foreach(var model in models)
            {
                var mesh=model!=null?model.GeometryMesh():null;if(mesh==null||!mesh.isReadable)continue;
                var source=mesh.vertices;var triangles=mesh.triangles;if(triangles.Length<3)continue;
                var toRoot=root!=null?root.worldToLocalMatrix*model.transform.localToWorldMatrix:model.transform.localToWorldMatrix;
                var weld=new Dictionary<(long,long,long),int>();var verts=new List<Vector3>();var map=new int[source.Length];
                for(int i=0;i<source.Length;i++)
                {
                    var v=ToStl(toRoot.MultiplyPoint3x4(source[i]));
                    var key=((long)Math.Round(v.x*1e4),(long)Math.Round(v.y*1e4),(long)Math.Round(v.z*1e4));
                    if(!weld.TryGetValue(key,out int index)){index=verts.Count;weld[key]=index;verts.Add(v);min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
                    map[i]=index;
                }
                var tris=new List<int>(triangles.Length);
                for(int i=0;i+2<triangles.Length;i+=3)
                {
                    // Unity (left-handed) to CAD (right-handed): swap winding, as for STL.
                    int a=map[triangles[i]],b=map[triangles[i+2]],c=map[triangles[i+1]];
                    if(a==b||b==c||a==c)continue;tris.Add(a);tris.Add(b);tris.Add(c);
                }
                if(tris.Count==0)continue;
                Color32 colour=PartColour(model);colour.a=255;
                int slot=palette.FindIndex(p=>p.r==colour.r&&p.g==colour.g&&p.b==colour.b);
                if(slot<0){slot=palette.Count;palette.Add(colour);}
                parts.Add((model.DisplayName,verts,tris,slot));
            }
            if(parts.Count==0)throw new InvalidOperationException("the parts have no printable triangles");

            // Stand the group on the plate, centred over a point every Bambu bed reaches.
            var shift=new Vector3(90f-(min.x+max.x)*.5f,90f-(min.y+max.y)*.5f,-min.z);
            var ci=CultureInfo.InvariantCulture;string F(float x)=>x.ToString("0.####",ci);
            var xml=new StringBuilder();int triangleCount=0;
            xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\">\n");
            xml.Append(" <metadata name=\"Application\">ParametricVR</metadata>\n <metadata name=\"Title\">").Append(Escape(Path.GetFileNameWithoutExtension(path))).Append("</metadata>\n <resources>\n  <basematerials id=\"1\">\n");
            for(int i=0;i<palette.Count;i++)
                xml.Append("   <base name=\"Colour ").Append(i+1).Append("\" displaycolor=\"#").Append(ColorUtility.ToHtmlStringRGBA(palette[i])).Append("\"/>\n");
            xml.Append("  </basematerials>\n");
            for(int p=0;p<parts.Count;p++)
            {
                var part=parts[p];
                // Each object keeps its own origin at its centre; the build item places it.
                Vector3 lo=Vector3.positiveInfinity,hi=Vector3.negativeInfinity;foreach(var v in part.verts){lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}
                var centre=(lo+hi)*.5f;
                xml.Append("  <object id=\"").Append(p+2).Append("\" type=\"model\" name=\"").Append(Escape(part.name)).Append("\" pid=\"1\" pindex=\"").Append(part.colour).Append("\">\n   <mesh>\n    <vertices>\n");
                foreach(var v in part.verts){var q=v-centre;xml.Append("     <vertex x=\"").Append(F(q.x)).Append("\" y=\"").Append(F(q.y)).Append("\" z=\"").Append(F(q.z)).Append("\"/>\n");}
                xml.Append("    </vertices>\n    <triangles>\n");
                for(int i=0;i+2<part.tris.Count;i+=3)
                    xml.Append("     <triangle v1=\"").Append(part.tris[i]).Append("\" v2=\"").Append(part.tris[i+1]).Append("\" v3=\"").Append(part.tris[i+2]).Append("\"/>\n");
                triangleCount+=part.tris.Count/3;
                xml.Append("    </triangles>\n   </mesh>\n  </object>\n");
            }
            xml.Append(" </resources>\n <build>\n");
            for(int p=0;p<parts.Count;p++)
            {
                Vector3 lo=Vector3.positiveInfinity,hi=Vector3.negativeInfinity;foreach(var v in parts[p].verts){lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}
                var at=(lo+hi)*.5f+shift;
                xml.Append("  <item objectid=\"").Append(p+2).Append("\" transform=\"1 0 0 0 1 0 0 0 1 ").Append(F(at.x)).Append(' ').Append(F(at.y)).Append(' ').Append(F(at.z)).Append("\"/>\n");
            }
            xml.Append(" </build>\n</model>\n");

            var temporary=path+".tmp";
            using(var file=new FileStream(temporary,FileMode.Create))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create))
            {
                void Entry(string name,string text){var e=zip.CreateEntry(name,System.IO.Compression.CompressionLevel.Optimal);using(var w=new StreamWriter(e.Open(),new UTF8Encoding(false)))w.Write(text);}
                Entry("[Content_Types].xml","<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n <Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/>\n</Types>\n");
                Entry("_rels/.rels","<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n <Relationship Target=\"/3D/3dmodel.model\" Id=\"rel0\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/>\n</Relationships>\n");
                Entry("3D/3dmodel.model",xml.ToString());
            }
            if(File.Exists(path))File.Delete(path);
            File.Move(temporary,path);
            return (parts.Count,triangleCount,palette.Count);
        }

        /// <summary>The colour a part shows: its paint, else its own material colour.</summary>
        public static Color PartColour(ParametricModel model)
        {
            var paint=model.GetComponent<ParametricVR.Interaction.PartPaint>();if(paint!=null)return paint.color;
            foreach(var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.enabled||r.sharedMaterial==null)continue;var m=r.sharedMaterial;
                if(m.HasProperty("_BaseColor"))return m.GetColor("_BaseColor");if(m.HasProperty("_Color"))return m.color;
            }
            return new Color(.8f,.8f,.8f);
        }

        static string Escape(string s)=>System.Security.SecurityElement.Escape(s??"")??"";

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
