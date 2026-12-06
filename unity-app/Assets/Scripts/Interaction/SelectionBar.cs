using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Selection action bar (survey V05 ShapesXR inspector with a leader line; D4 contextual
    /// suggestions; V04 buttons that change with what you hold): a short row of picture buttons
    /// floats above the selected part, tied to it by a line, with the verbs that fit that part —
    /// a screw offers Fasten and Fill holes, a gear offers Mesh and Ratios, every part offers Copy,
    /// Paint, History and Delete. It hides while a part is held or another tool is picking.
    /// </summary>
    public class SelectionBar : MonoBehaviour
    {
        public static bool Enabled=true;
        ParametricModel _shown;GameObject _bar;LineRenderer _leader;string _signature;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create(){var go=new GameObject("Selection bar");DontDestroyOnLoad(go);go.AddComponent<SelectionBar>();}

        void Start()
        {
            _leader=gameObject.AddComponent<LineRenderer>();_leader.positionCount=2;_leader.widthMultiplier=.001f;_leader.useWorldSpace=true;
            _leader.sharedMaterial=UI3D.ColorMaterial(new Color(.6f,.75f,.9f,1));_leader.enabled=false;
        }
        static bool Busy=>!Enabled||AssemblySystem.IsSimulating||FastenTool.Picking||GearMesh.Picking||MeasureTool.Picking||CombineTool.Picking||AssemblySystem.PickingMate||SketchTool.Active||SectionView.Held||Gizmo.Active||PathCopy.Active
            ||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch)||DirectDimensionHandle.Dragging;

        void LateUpdate()
        {
            var model=Busy?null:ParametricModel.Selected;
            string signature=model==null?"":model.InstanceId+"|"+model.LibraryKind+"|"+FastenTool.IsScrew(model)+"|"+GearMesh.IsGear(model);
            if(signature!=_signature){_signature=signature;Build(model);}
            if(_bar==null||model==null){_leader.enabled=false;return;}
            var bounds=model.GetWorldBounds();var head=RigRefs.Head!=null?RigRefs.Head.position:bounds.center-Vector3.forward;
            var toHead=head-bounds.center;toHead.y=0;toHead=toHead.sqrMagnitude<1e-6f?Vector3.back:toHead.normalized;
            var top=new Vector3(bounds.center.x,bounds.max.y,bounds.center.z)+toHead*Mathf.Min(bounds.extents.magnitude,.08f);
            _bar.transform.position=top+Vector3.up*.05f;
            _bar.transform.rotation=Quaternion.LookRotation(_bar.transform.position-head,Vector3.up);
            _leader.enabled=true;_leader.SetPosition(0,_bar.transform.position-Vector3.up*.02f);_leader.SetPosition(1,new Vector3(bounds.center.x,bounds.max.y,bounds.center.z));
        }

        void Build(ParametricModel model)
        {
            if(_bar!=null){_bar.SetActive(false);Destroy(_bar);_bar=null;}
            _shown=model;if(model==null)return;
            var verbs=new List<(string glyph,string caption,System.Action action,Color tint)>();
            if(FastenTool.IsScrew(model))
            {
                verbs.Add(("fasten","Fasten",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Fasten),UI3D.EditTint));
                verbs.Add(("array","Fill holes",()=>FastenTool.Replicate(ParametricModel.Selected),UI3D.EditTint));
            }
            if(GearMesh.IsGear(model))
            {
                verbs.Add(("ratio","Mesh",GearMesh.Begin,UI3D.EditTint));
                verbs.Add(("gear","Ratios",()=>PartsLibraryPanel.Instance?.Show("ratio"),UI3D.ViewTint));
            }
            verbs.Add(("select","Move",Gizmo.Show,UI3D.EditTint));
            verbs.Add(("duplicate","Copy",WorkbenchPanel.DuplicateSelected,UI3D.EditTint));
            verbs.Add(("paint","Paint",()=>PartsLibraryPanel.Instance?.Show("paint"),UI3D.EditTint));
            if(PartsLibraryPanel.Features(model).Count>0)verbs.Add(("history","History",()=>PartsLibraryPanel.Instance?.Show("history"),UI3D.EditTint));
            else verbs.Add(("measure","Measure",MeasureTool.Begin,UI3D.ViewTint));
            verbs.Add(("delete","Delete",MainMenuPanel.DeleteSelected,UI3D.DangerTint));
            _bar=new GameObject("Selection actions");_bar.transform.SetParent(transform,false);
            float w=.05f,gap=.006f,x0=-(verbs.Count*w+(verbs.Count-1)*gap)*.5f+w*.5f;
            UI3D.Quad(_bar.transform,new Vector3(0,0,.002f),new Vector2(verbs.Count*(w+gap)+.01f,.058f),UI3D.PanelColor);
            for(int i=0;i<verbs.Count;i++){var v=verbs[i];UI3D.IconButton(_bar.transform,new Vector3(x0+i*(w+gap),0,-.002f),new Vector2(w,.05f),v.glyph,v.caption,v.action,v.tint);}
        }
    }
}
