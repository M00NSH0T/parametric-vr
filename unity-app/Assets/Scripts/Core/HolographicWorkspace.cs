using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Core
{
    /// <summary>Procedural holographic cues carry actual selection/geometry state.</summary>
    public class HolographicWorkspace : MonoBehaviour
    {
        LineRenderer[] _edges;
        static readonly int[,] Pairs={{0,1},{1,3},{3,2},{2,0},{4,5},{5,7},{7,6},{6,4},{0,4},{1,5},{2,6},{3,7}};
        static Material _lineMaterial;
        readonly Vector3[] _corners=new Vector3[8];
        void Start()
        {
            // The contact ground lives in the design space with the workbench grid, so
            // after the user moves or turns the space, parts still land on the grid
            // they see (physics itself requires 1:1 and a level space).
            var floor=new GameObject("Physics ground plane");floor.transform.SetParent(WorkspaceState.Models,false);
            var collider=floor.AddComponent<BoxCollider>();collider.size=new Vector3(10,.04f,10);collider.center=new Vector3(0,-.02f,0);
            var grid=new GameObject("Holographic workbench grid");grid.transform.SetParent(WorkspaceState.Models,false);
            for(int i=-10;i<=10;i++)
            {
                float p=i*.1f;
                Line(grid.transform,new Vector3(-1,.001f,p),new Vector3(1,.001f,p),new Color(.1f,.7f,.8f,i==0?.5f:.12f),.0007f);
                Line(grid.transform,new Vector3(p,.001f,-1),new Vector3(p,.001f,1),new Color(.1f,.7f,.8f,i==0?.5f:.12f),.0007f);
            }
            _edges=new LineRenderer[12];for(int i=0;i<12;i++)_edges[i]=Line(transform,Vector3.zero,Vector3.zero,Color.cyan,.0012f);
        }
        static LineRenderer Line(Transform parent,Vector3 start,Vector3 end,Color color,float width)
        {
            var go=new GameObject("Holographic line");go.transform.SetParent(parent,false);var line=go.AddComponent<LineRenderer>();line.useWorldSpace=false;
            line.positionCount=2;line.SetPosition(0,start);line.SetPosition(1,end);line.startWidth=line.endWidth=width;
            if(_lineMaterial==null)_lineMaterial=new Material(Shader.Find("Sprites/Default"));
            line.sharedMaterial=_lineMaterial;line.startColor=line.endColor=color;return line;
        }
        void LateUpdate()
        {
            if(_edges==null)return;var model=ParametricModel.Selected;var mesh=model==null?null:model.GeometryMesh();
            foreach(var line in _edges)line.enabled=mesh!=null;
            if(mesh==null)return;var bounds=mesh.bounds;var points=_corners;
            for(int i=0;i<8;i++)points[i]=model.transform.TransformPoint(bounds.center+Vector3.Scale(bounds.extents+Vector3.one*.001f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
            Color color=model.IsCurrent?new Color(.15f,.9f,1,.8f):new Color(1,.65f,.1f,.9f);
            for(int i=0;i<12;i++){_edges[i].useWorldSpace=true;_edges[i].SetPosition(0,points[Pairs[i,0]]);_edges[i].SetPosition(1,points[Pairs[i,1]]);_edges[i].startColor=_edges[i].endColor=color;}
        }
    }
}
