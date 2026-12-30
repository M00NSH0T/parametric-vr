using System;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Areas of interest for the AI (owner, 2026-12-20: "a variable sized translucent orb ... place it on an area of
    /// interest so when I say to the AI 'please add X to this area' it will know what I mean"). Area on the wrist menu
    /// puts an orb where the right ray points at a part (else in front of you); grip it to move it, and while holding
    /// it push either stick up or down to grow or shrink it. The orb lives in the design space (it moves and scales with
    /// the view). The AI reads every area (centre, size, the parts it touches and the surface point nearest its centre);
    /// "here" and "this area" mean the area placed or moved last. The × beside its label removes it.
    /// </summary>
    public class FocusArea : MonoBehaviour
    {
        public static readonly List<FocusArea> All=new List<FocusArea>();
        /// <summary>The area placed or moved last: what "this area" means.</summary>
        public static FocusArea Current{get;private set;}
        public static bool Held=>All.Any(a=>a._hand!=null);
        public const float MinRadius=.002f,MaxRadius=1f,DefaultRadius=.02f;
        static int _next=1;
        static readonly Color Fill=new Color(.35f,.85f,1f,.16f),Edge=new Color(.45f,.9f,1f,.9f),CurrentEdge=new Color(1f,.86f,.35f,1f);

        /// <summary>Centre in the design space (the models root's local frame, true size).</summary>
        public Vector3 Centre;
        /// <summary>Radius in true-size metres.</summary>
        public float Radius=DefaultRadius;
        public int Number;
        public string Id=>"area"+Number;
        public string Label=>"Area "+Number;
        Transform _hand;OVRInput.Controller _controller;Vector3 _grabOffset;
        Transform _orb;LineRenderer _rim;TextMesh _label;UIButton _remove;Material _fill;

        public Vector3 WorldCentre=>WorkspaceState.Models!=null?WorkspaceState.Models.TransformPoint(Centre):Centre;
        public float WorldRadius=>Radius*WorkspaceState.ViewScale;

        // ------------------------------------------------------------------ make and remove
        /// <summary>True after Area until the trigger picks a spot on a part.</summary>
        public static bool Placing{get;private set;}
        /// <summary>Wrist menu Area: the next trigger click on a part puts an orb there; pressing Area again puts one in
        /// front of you.</summary>
        public static void BeginPlacing()
        {
            if(Placing){Placing=false;Announce(Place(Design(WorkspaceState.WorkSpot()),DefaultRadius));return;}
            Placing=true;AppStatus.Set("Area: point at a spot on a part and pull the trigger · press Area again to place it in front of you");
        }
        public static void Cancel(){Placing=false;}
        /// <summary>Pointer hook: places the orb on the clicked part while placing.</summary>
        public static bool TryPick(ParametricModel model,Vector3 worldPoint)
        {
            if(!Placing||model==null)return false;
            Placing=false;Announce(AtPart(model,worldPoint));return true;
        }
        /// <summary>An orb on a part, sized to about a quarter of it so it marks a region rather than the whole part.</summary>
        public static FocusArea AtPart(ParametricModel model,Vector3 worldPoint)
            =>Place(Design(worldPoint),Mathf.Clamp(model.GetWorldBounds().size.magnitude/Mathf.Max(WorkspaceState.ViewScale,1e-6f)*.12f,.005f,.15f));
        static Vector3 Design(Vector3 world)=>WorkspaceState.Models!=null?WorkspaceState.Models.InverseTransformPoint(world):world;
        static void Announce(FocusArea area){Haptics.Pulse(.5f,.04f);AppStatus.Set(area.Label+" marked · grip it to move · stick up/down while holding to resize · then ask the AI to add something here");}
        /// <summary>A new area at a design-space point (AI bridge, checks).</summary>
        public static FocusArea Place(Vector3 designCentre,float radius)
        {
            var area=new GameObject("AI area").AddComponent<FocusArea>();
            area.Number=_next++;area.Centre=designCentre;area.Radius=Mathf.Clamp(radius,MinRadius,MaxRadius);
            area.Build();All.Add(area);Current=area;area.Refresh();
            return area;
        }
        public void Remove()
        {
            All.Remove(this);if(Current==this)Current=All.LastOrDefault();
            AppStatus.Set(Label+" removed");Destroy(gameObject);
        }
        public static void Clear(){foreach(var area in All.ToArray()){All.Remove(area);Destroy(area.gameObject);}Current=null;_next=1;}
        public static FocusArea Find(string id)=>All.FirstOrDefault(a=>string.Equals(a.Id,id,StringComparison.OrdinalIgnoreCase)||a.Number.ToString()==id);
        public void MakeCurrent(){Current=this;foreach(var a in All)a.Refresh();}

        void Build()
        {
            name=Label;
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);Destroy(sphere.GetComponent<Collider>());
            sphere.name="Orb";sphere.transform.SetParent(transform,false);_orb=sphere.transform;
            _fill=new Material(Shader.Find("Sprites/Default")){color=Fill,renderQueue=3100};
            sphere.GetComponent<Renderer>().sharedMaterial=_fill;
            _rim=new GameObject("Rim").AddComponent<LineRenderer>();_rim.transform.SetParent(transform,false);_rim.useWorldSpace=true;_rim.loop=true;
            _rim.positionCount=48;_rim.widthMultiplier=.0015f;
            _label=UI3D.Label(transform,Vector3.zero,Label,6,TextAnchor.LowerCenter,Edge);
            _remove=UI3D.IconButton(transform,Vector3.zero,new Vector2(.03f,.03f),"cancel","",Remove,UI3D.EditTint);
        }

        // ------------------------------------------------------------------ hold, move and resize
        public static bool TryGrab(OVRInput.Controller controller,Transform hand)
        {
            if(hand==null)return false;
            FocusArea best=null;float bestScore=float.MaxValue;
            foreach(var area in All)
            {
                float d=Vector3.Distance(hand.position,area.WorldCentre),r=area.WorldRadius;
                // A small orb takes the grip anywhere inside or within 3 cm; a big one (over 12 cm) only near its skin,
                // so parts inside it can still be picked up.
                bool reach=r<=.12f?d<=r+.03f:Mathf.Abs(d-r)<=.03f;
                if(reach&&r<bestScore){best=area;bestScore=r;}
            }
            if(best==null)return false;
            best._hand=hand;best._controller=controller;best._grabOffset=best.WorldCentre-hand.position;best.MakeCurrent();
            Haptics.Pulse(.4f,.03f,controller==OVRInput.Controller.LTouch);
            AppStatus.Set(best.Label+" · move it · stick up/down to resize");return true;
        }
        public static void Release(OVRInput.Controller controller)
        {
            foreach(var area in All)if(area._hand!=null&&area._controller==controller){area._hand=null;AppStatus.Set(area.Label+" · Ø"+UnitsUtil.Format(area.Radius*2000,"mm"));}
        }
        /// <summary>Grow or shrink by a factor (the held stick; tests).</summary>
        public void Resize(float factor){Radius=Mathf.Clamp(Radius*factor,MinRadius,MaxRadius);Refresh();}

        void Update()
        {
            if(_hand!=null)
            {
                var world=_hand.position+_grabOffset;
                Centre=WorkspaceState.Models!=null?WorkspaceState.Models.InverseTransformPoint(world):world;
                if(RigRefs.IsXR)
                {
                    float y=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,_controller).y;
                    if(Mathf.Abs(y)>.2f){Resize(Mathf.Exp((Mathf.Abs(y)-.2f)/.8f*Mathf.Sign(y)*1.4f*Time.deltaTime));AppStatus.Set(Label+" · Ø"+UnitsUtil.Format(Radius*2000,"mm"));}
                }
            }
            Refresh();
        }
        /// <summary>Keeps the orb, its rim (a circle facing you), its label and × in place.</summary>
        public void Refresh()
        {
            if(_orb==null)return;
            var c=WorldCentre;float r=WorldRadius;
            transform.position=c;_orb.localScale=Vector3.one*r*2;
            var head=RigRefs.Head!=null?RigRefs.Head.position:Camera.main!=null?Camera.main.transform.position:c-Vector3.forward;
            var toHead=(head-c).sqrMagnitude>1e-8f?(head-c).normalized:Vector3.back;
            var right=Vector3.Cross(Vector3.up,toHead);if(right.sqrMagnitude<1e-6f)right=Vector3.right;right.Normalize();var up=Vector3.Cross(toHead,right);
            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;_rim.SetPosition(i,c+(right*Mathf.Cos(a)+up*Mathf.Sin(a))*r);}
            var edge=Current==this?CurrentEdge:Edge;_rim.sharedMaterial=UI3D.ColorMaterial(edge);_label.color=edge;
            var facing=Quaternion.LookRotation(-toHead,Vector3.up);
            _label.transform.SetPositionAndRotation(c+up*(r+.012f),facing);
            _label.text=Label+(Current==this?" · here":"")+" · Ø"+UnitsUtil.Format(Radius*2000,"mm");
            _remove.transform.SetPositionAndRotation(c+up*(r+.02f)+right*(-.012f-Mathf.Max(.035f,_label.GetComponent<Renderer>().bounds.extents.magnitude*.9f)),facing);
        }
        void OnDestroy(){All.Remove(this);if(Current==this)Current=All.LastOrDefault();if(_fill!=null)Destroy(_fill);}

        // ------------------------------------------------------------------ what the AI reads
        static float[] V(Vector3 v)=>new[]{(float)Math.Round(v.x,5),(float)Math.Round(v.y,5),(float)Math.Round(v.z,5)};
        /// <summary>Every area for the AI: centre and radius in design-space metres, the parts it touches and, for each,
        /// the surface point nearest the centre (design space, and the part's own CAD frame in mm) with its outward normal.</summary>
        public static object[] Describe()=>All.Select(a=>a.Description()).ToArray();
        public object Description()
        {
            var models=WorkspaceState.Models;var centre=WorldCentre;float r=WorldRadius,scale=Mathf.Max(WorkspaceState.ViewScale,1e-6f);
            var touching=new List<(float distance,object part)>();
            foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                var bounds=model.GetWorldBounds();if(bounds.SqrDistance(centre)>r*r)continue;
                if(!Nearest(model,centre,out var point,out var normal,out bool inside))continue;
                float distance=Vector3.Distance(point,centre);if(!inside&&distance>r)continue;
                var local=model.transform.InverseTransformPoint(point);
                touching.Add((distance,new{id=model.InstanceId,name=model.DisplayName,centre_inside_part=inside,distance_mm=(float)Math.Round(distance/scale*1000,2),
                    surface_point_m=V(models!=null?models.InverseTransformPoint(point):point),surface_normal=V(models!=null?models.InverseTransformDirection(normal).normalized:normal),
                    surface_point_cad_mm=V(new Vector3(-local.x,-local.z,local.y)*1000)}));
            }
            return new{id=Id,label=Label,current=Current==this,centre_m=V(Centre),radius_m=(float)Math.Round(Radius,5),diameter_mm=(float)Math.Round(Radius*2000,1),
                parts=touching.OrderBy(t=>t.distance).Take(8).Select(t=>t.part).ToArray()};
        }
        /// <summary>Nearest point of the part's surface to a world point, from its contact point shell (closed parts) or
        /// its colliders; inside is true when the point lies within the part.</summary>
        static bool Nearest(ParametricModel model,Vector3 world,out Vector3 point,out Vector3 normal,out bool inside)
        {
            point=default;normal=Vector3.up;inside=false;
            var mesh=model.GeometryMesh();
            if(mesh!=null&&mesh.vertexCount>0)
            {
                var shell=SolidContact.For(mesh);var tr=model.transform;
                if(shell!=null&&shell.points!=null&&shell.points.Length>0)
                {
                    var local=tr.InverseTransformPoint(world);int best=-1;float bestD=float.MaxValue;
                    for(int i=0;i<shell.points.Length;i++){float d=(shell.points[i]-local).sqrMagnitude;if(d<bestD){bestD=d;best=i;}}
                    point=tr.TransformPoint(shell.points[best]);normal=tr.TransformDirection(shell.normals[best]).normalized;
                    inside=shell.closed&&Vector3.Dot(world-point,normal)<0;
                    return true;
                }
            }
            float nearest=float.MaxValue;
            foreach(var collider in model.GetComponentsInChildren<Collider>())
            {
                if(collider is MeshCollider mc&&!mc.convex)continue;
                var p=collider.ClosestPoint(world);float d=(p-world).sqrMagnitude;
                if(d<nearest){nearest=d;point=p;}
            }
            if(nearest==float.MaxValue)return false;
            inside=nearest<1e-10f;normal=inside?Vector3.up:(world-point).normalized;return true;
        }
    }
}
