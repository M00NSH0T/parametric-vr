using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Named workspace versions and autosave (survey: Onshape/Fusion version history, ShapesXR
    /// "everything autosaved"). Save version writes a dated copy of the workspace; the last 20 are
    /// kept. Autosave writes autosave.json every two minutes while there are unsaved changes.
    /// Restoring is itself undoable.
    /// </summary>
    public static class Versions
    {
        public const int KeepCount=20;
        // Owner, 2026-12-14: "I like that there's a version button, but it's unclear how that could work." Versions now
        // belong to the open project (projects/<name>.versions on the headset); with no project open they are the
        // unsaved work's. A version is a dated copy of the parts (and AI chat) with an optional note; restore one, or
        // make a new project from it.
        static string Folder=>FolderFor(Projects.Current);
        static string FolderFor(string project)=>string.IsNullOrEmpty(project)?Path.Combine(Application.persistentDataPath,"versions"):Path.Combine(Projects.Folder,Projects.Clean(project)+".versions");
        public static string Owner=>string.IsNullOrEmpty(Projects.Current)?"unsaved work":"“"+Projects.Current+"”";
        public static string AutosavePath=>Path.Combine(Application.persistentDataPath,"autosave.json");
        public struct Entry{public string path,label;public DateTime time;}

        public static void Save(string label=null)
        {
            try
            {
                Directory.CreateDirectory(Folder);var time=DateTime.Now;
                string name="v"+time.ToString("yyyyMMdd-HHmmss")+(string.IsNullOrEmpty(label)?"":"_"+Clean(label))+".json";
                var snapshot=WorkspaceState.Capture();snapshot.project=Projects.Current;snapshot.chat=Projects.CaptureChat?.Invoke()??new ChatSnapshot();
                File.WriteAllText(Path.Combine(Folder,name),JsonUtility.ToJson(snapshot));
                foreach(var old in List().Skip(KeepCount))File.Delete(old.path);
                AppStatus.Set("Version saved · "+time.ToString("HH:mm")+(string.IsNullOrEmpty(label)?"":" · "+label));
            }
            catch(Exception e){AppStatus.Set("Version not saved: "+e.Message);}
        }
        /// <summary>Keeps a copy of a project file among that project's versions (a headset copy about to be replaced).</summary>
        public static void Keep(string project,string sourcePath,string label)
        {
            try{var folder=FolderFor(project);Directory.CreateDirectory(folder);File.Copy(sourcePath,Path.Combine(folder,"v"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"_"+Clean(label)+".json"),true);}
            catch(Exception e){Debug.LogWarning("Version copy failed: "+e.Message);}
        }
        /// <summary>Restores a version, then asks for a name and saves it as a new project (the original project stays).</summary>
        public static void NewProjectFrom(Entry version)
        {
            string from=Projects.Current;Restore(version.path);
            ParametricVR.UI.SpatialKeyboard.Open("New project name",(string.IsNullOrEmpty(from)?"Project":from)+" from "+version.time.ToString("MMM d HHmm"),name=>{if(!string.IsNullOrWhiteSpace(name))Projects.SaveAs(name);});
        }
        static string Clean(string label)=>new string(label.Where(c=>char.IsLetterOrDigit(c)||c==' '||c=='-').Take(32).ToArray()).Trim().Replace(' ','-');
        /// <summary>Saved versions, newest first; the autosave (if any) comes first.</summary>
        public static List<Entry> List()
        {
            var entries=new List<Entry>();
            try
            {
                if(Directory.Exists(Folder))
                    foreach(var path in Directory.GetFiles(Folder,"v*.json"))
                    {
                        var name=Path.GetFileNameWithoutExtension(path);
                        DateTime time=File.GetLastWriteTime(path);
                        if(name.Length>=16&&DateTime.TryParseExact(name.Substring(1,15),"yyyyMMdd-HHmmss",null,System.Globalization.DateTimeStyles.None,out var parsed))time=parsed;
                        string label=name.Length>17?name.Substring(17).Replace('-',' '):"";
                        entries.Add(new Entry{path=path,time=time,label=label});
                    }
            }
            catch(Exception){}
            return entries.OrderByDescending(e=>e.time).ToList();
        }
        public static void Restore(string path)
        {
            try
            {
                var snapshot=JsonUtility.FromJson<WorkspaceSnapshot>(File.ReadAllText(path));
                if(AssemblySystem.IsSimulating)AssemblySystem.StopSimulation();
                WorkspaceHistory.Record();WorkspaceHistory.Restoring=true;
                WorkspaceState.Restore(snapshot);AppStatus.Set("Restored the version of "+File.GetLastWriteTime(path).ToString("MMM d HH:mm")+" · X undoes the restore · Save keeps it");
            }
            catch(Exception e){AppStatus.Set("Version could not be restored: "+e.Message);}
            finally{WorkspaceHistory.Restoring=false;}
        }
    }

    /// <summary>Writes the autosave while the workspace has changes it has not saved yet.</summary>
    public class Autosave : MonoBehaviour
    {
        const float Interval=120;float _next=Interval;int _savedAt;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create(){if(Application.isBatchMode)return;var go=new GameObject("Autosave");DontDestroyOnLoad(go);go.AddComponent<Autosave>();}
        void Start(){_savedAt=WorkspaceHistory.Changes;}
        void Update()
        {
            if((_next-=Time.unscaledDeltaTime)>0)return;_next=Interval;
            if(WorkspaceHistory.Changes==_savedAt||AssemblySystem.IsSimulating||WorkspaceState.Models==null)return;
            try{File.WriteAllText(Versions.AutosavePath+".tmp",JsonUtility.ToJson(WorkspaceState.Capture()));File.Copy(Versions.AutosavePath+".tmp",Versions.AutosavePath,true);File.Delete(Versions.AutosavePath+".tmp");_savedAt=WorkspaceHistory.Changes;}
            catch(Exception e){Debug.LogWarning("Autosave failed: "+e.Message);}
        }
        void OnApplicationPause(bool paused){if(paused){_next=0;Update();}}
    }

    /// <summary>
    /// Part colour and material (appearance and mass together, as in Fusion/SOLIDWORKS physical
    /// materials). A material sets the part's density, so the parts list and physics follow it.
    /// The colour survives regeneration and is saved with the workspace.
    /// </summary>
    public static class Appearance
    {
        public struct Preset{public string name;public float density;public Color color;public float metallic,smoothness;}
        public static readonly Preset[] Materials=
        {
            new Preset{name="PLA",density=1240,color=new Color(.93f,.93f,.9f),metallic=0,smoothness=.45f},
            new Preset{name="PETG",density=1270,color=new Color(.25f,.55f,.85f),metallic=0,smoothness=.7f},
            new Preset{name="ABS",density=1040,color=new Color(.18f,.18f,.2f),metallic=0,smoothness=.35f},
            new Preset{name="Nylon",density=1140,color=new Color(.9f,.88f,.8f),metallic=0,smoothness=.3f},
            new Preset{name="TPU",density=1210,color=new Color(.95f,.35f,.2f),metallic=0,smoothness=.2f},
            new Preset{name="Resin",density=1180,color=new Color(.6f,.62f,.66f),metallic=0,smoothness=.8f},
            new Preset{name="Aluminium",density=2700,color=new Color(.78f,.8f,.83f),metallic=.9f,smoothness=.6f},
            new Preset{name="Steel",density=7850,color=new Color(.55f,.57f,.6f),metallic=.95f,smoothness=.5f},
            new Preset{name="Stainless",density=8000,color=new Color(.72f,.73f,.75f),metallic=.95f,smoothness=.75f},
            new Preset{name="Brass",density=8500,color=new Color(.85f,.68f,.3f),metallic=.95f,smoothness=.65f},
            new Preset{name="Copper",density=8960,color=new Color(.85f,.48f,.3f),metallic=.95f,smoothness=.6f},
            new Preset{name="Plywood",density=600,color=new Color(.8f,.64f,.42f),metallic=0,smoothness=.15f},
            new Preset{name="Carbon",density=1600,color=new Color(.1f,.1f,.11f),metallic=.2f,smoothness=.75f},
            new Preset{name="Rubber",density=1100,color=new Color(.08f,.08f,.08f),metallic=0,smoothness=.05f},
            new Preset{name="Acrylic",density=1180,color=new Color(.75f,.9f,.95f),metallic=0,smoothness=.95f},
        };
        public static readonly Color[] Colours=
        {
            new Color(.9f,.2f,.2f),new Color(.95f,.5f,.15f),new Color(.95f,.8f,.2f),new Color(.45f,.8f,.25f),new Color(.15f,.65f,.55f),new Color(.2f,.6f,.95f),
            new Color(.25f,.3f,.8f),new Color(.6f,.35f,.85f),new Color(.9f,.4f,.7f),new Color(.95f,.95f,.95f),new Color(.5f,.52f,.55f),new Color(.12f,.12f,.13f),
        };
        public static void SetMaterial(ParametricModel model,Preset preset)
        {
            if(model==null)return;WorkspaceHistory.Record();
            model.DensityKgM3=preset.density;Paint(model,preset.color,preset.metallic,preset.smoothness,preset.name);
            AppStatus.Set(model.DisplayName+" · "+preset.name+" · "+preset.density.ToString("0")+" kg/m³");
        }
        public static void SetColour(ParametricModel model,Color color)
        {
            if(model==null)return;WorkspaceHistory.Record();
            var paint=model.GetComponent<PartPaint>();Paint(model,color,paint!=null?paint.metallic:.1f,paint!=null?paint.smoothness:.5f,paint!=null?paint.material:"");
        }
        public static void Paint(ParametricModel model,Color color,float metallic,float smoothness,string material)
        {
            var paint=model.GetComponent<PartPaint>()??model.gameObject.AddComponent<PartPaint>();
            paint.color=color;paint.metallic=metallic;paint.smoothness=smoothness;paint.material=material;paint.Apply();
        }
        public static string Save(ParametricModel model){var p=model.GetComponent<PartPaint>();return p==null?"":"#"+ColorUtility.ToHtmlStringRGB(p.color)+"|"+p.metallic.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"|"+p.smoothness.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"|"+p.material;}
        public static void Load(ParametricModel model,string saved)
        {
            if(string.IsNullOrEmpty(saved)||model==null)return;var parts=saved.Split('|');
            if(!ColorUtility.TryParseHtmlString(parts[0],out var color))return;
            float F(int i,float d)=>parts.Length>i&&float.TryParse(parts[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var v)?v:d;
            Paint(model,color,F(1,.1f),F(2,.5f),parts.Length>3?parts[3]:"");
        }
    }

    /// <summary>Keeps a part's chosen colour on its renderers, also after the part regenerates.</summary>
    public class PartPaint : MonoBehaviour
    {
        public Color color=Color.white;public float metallic=.1f,smoothness=.5f;public string material="";
        readonly Dictionary<Renderer,Material> _applied=new Dictionary<Renderer,Material>();
        // The materials each renderer had before painting, put back when the paint is removed.
        readonly Dictionary<Renderer,Material[]> _original=new Dictionary<Renderer,Material[]>();
        Material _material;
        public void Apply()
        {
            if(_material==null)_material=new Material(Shader.Find("Standard")){name="Paint"};
            _material.color=color;_material.SetFloat("_Metallic",metallic);_material.SetFloat("_Glossiness",smoothness);
            _applied.Clear();LateUpdate();
        }
        void LateUpdate()
        {
            if(_material==null||SectionView.Active)return;
            foreach(var r in GetComponentsInChildren<MeshRenderer>())
            {
                if(r.GetComponent<TextMesh>()!=null||r.gameObject.layer==2)continue;
                var shared=r.sharedMaterials;if(shared.Length==0)continue;
                if(_applied.TryGetValue(r,out var m)&&m==_material&&shared.All(s=>s==_material))continue;
                if(!shared.All(s=>s!=null&&(s==_material||s.shader.name=="Standard"||s.shader.name.StartsWith("glTF")||s.shader.name.StartsWith("Shader Graphs/glTF"))))continue;
                if(!shared.Contains(_material))_original[r]=shared;
                r.sharedMaterials=Enumerable.Repeat(_material,shared.Length).ToArray();_applied[r]=_material;
            }
        }
        void OnDestroy()
        {
            foreach(var pair in _original)
                if(pair.Key!=null&&pair.Key.sharedMaterials.Contains(_material)&&pair.Value.All(m=>m!=null))pair.Key.sharedMaterials=pair.Value;
            if(_material!=null)Destroy(_material);
        }
    }

    /// <summary>
    /// Controller hints (survey V24: VRED tooltip mode, CADDY gesture overlay): small labels beside
    /// each controller's buttons naming what they do. Toggled from Files → Controls or by voice.
    /// </summary>
    public static class ControllerHints
    {
        static GameObject _left,_right;
        public static bool Visible=>_right!=null&&_right.activeSelf;
        public static void Toggle(){Show(!Visible);}
        public static void Show(bool on)
        {
            if(on&&_right==null)
            {
                _right=Build("Right controller hints",RigRefs.RightHand,new[]{
                    ("Trigger · select, draw, edit",new Vector3(0,-.02f,.05f)),("Grip · grab part or grip",new Vector3(.03f,-.035f,0)),
                    ("A · hold to talk to the AI",new Vector3(.025f,.012f,.01f)),("B · cancel / undo held",new Vector3(.025f,.022f,-.005f)),
                    ("Stick · hold-flick: tools · nudge 0.1 mm",new Vector3(-.03f,.03f,-.01f))});
                _left=Build("Left controller hints",RigRefs.LeftHand,new[]{
                    ("Trigger · hold: sticky snap / precision",new Vector3(0,-.02f,.05f)),("Grip · move and scale the view",new Vector3(-.03f,-.035f,0)),
                    ("X · undo",new Vector3(-.025f,.012f,.01f)),("Y · redo",new Vector3(-.025f,.022f,-.005f)),
                    ("Stick click · palette",new Vector3(.03f,.03f,-.01f))});
            }
            if(_right!=null)_right.SetActive(on);if(_left!=null)_left.SetActive(on);
            AppStatus.Set(on?"Controller hints shown · Controls again to hide":"Controller hints hidden");
        }
        static GameObject Build(string name,Transform hand,(string text,Vector3 offset)[] hints)
        {
            var root=new GameObject(name);if(hand!=null)root.transform.SetParent(hand,false);
            foreach(var (text,offset) in hints)
            {
                var label=UI3D.Label(root.transform,offset,text,4.5f,offset.x<0?TextAnchor.MiddleRight:TextAnchor.MiddleLeft,UI3D.TextColor);
                label.gameObject.AddComponent<FaceHead>();
            }
            return root;
        }
        class FaceHead : MonoBehaviour{void LateUpdate(){if(RigRefs.Head!=null)transform.rotation=Quaternion.LookRotation(transform.position-RigRefs.Head.position,Vector3.up);}}
    }
}
