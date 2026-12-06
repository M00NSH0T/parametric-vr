using System;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Minimal world-space UI toolkit built from quads, TextMesh and colliders,
    /// driven by PointerManager raycasts. Avoids uGUI/EventSystem so the same
    /// code path works for XR laser and desktop mouse with zero setup.
    /// </summary>
    public static class UI3D
    {
        static readonly System.Collections.Generic.Dictionary<Font,Material> FontMaterials=new System.Collections.Generic.Dictionary<Font,Material>();
        static UI3D(){Font.textureRebuilt+=font=>{if(FontMaterials.TryGetValue(font,out var material)&&material!=null)material.mainTexture=font.material.mainTexture;};}
        public static readonly Color PanelColor = new Color(0.025f, 0.038f, 0.065f, 1f);
        public static readonly Color ButtonColor = new Color(0.065f, 0.09f, 0.135f, 1f);
        public static readonly Color ButtonHot = new Color(0.055f, 0.27f, 0.36f, 1f);
        public static readonly Color Accent = new Color(.2f,.83f,.96f,1);
        public static readonly Color TextColor = new Color(0.92f, 0.94f, 0.97f, 1f);

        // Panels are rebuilt often (pages, chips per revision, menus). Share one mesh per
        // panel size and one material per color instead of leaking a new pair per quad.
        static readonly System.Collections.Generic.Dictionary<Vector2Int,Mesh> QuadMeshes=new System.Collections.Generic.Dictionary<Vector2Int,Mesh>();
        static readonly System.Collections.Generic.Dictionary<Color,Material> ColorMaterials=new System.Collections.Generic.Dictionary<Color,Material>();

        /// <summary>Shared unlit material for a UI color. Never edit its color; ask for another.</summary>
        public static Material ColorMaterial(Color color)
        {
            if(!ColorMaterials.TryGetValue(color,out var material)||material==null)
            {
                // Unlit/Color must be in Always Included Shaders (ProjectConfigurator does this).
                material=new Material(Shader.Find("Unlit/Color")){color=color,name="UI "+ColorUtility.ToHtmlStringRGBA(color)};
                ColorMaterials[color]=material;
            }
            return material;
        }

        public static GameObject Quad(Transform parent, Vector3 localPos, Vector2 size, Color color, string name = "Quad")
        {
            var go = new GameObject(name);
            go.layer=5;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale=new Vector3(size.x,size.y,1);
            var key=new Vector2Int(Mathf.RoundToInt(size.x*10000),Mathf.RoundToInt(size.y*10000)); // 0.1 mm
            if(!QuadMeshes.TryGetValue(key,out var mesh)||mesh==null)
            {mesh=RoundedRectangle(size,Mathf.Min(.012f,Mathf.Min(size.x,size.y)*.18f));QuadMeshes[key]=mesh;}
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = ColorMaterial(color);
            return go;
        }

        static Mesh RoundedRectangle(Vector2 size,float radius)
        {
            const int segments=6;var points=new Vector3[4*(segments+1)+1];var faces=new int[(points.Length-1)*3];
            for(int corner=0;corner<4;corner++)
            {
                var center=new Vector2((corner==0||corner==3?1:-1)*(size.x*.5f-radius),(corner<2?1:-1)*(size.y*.5f-radius));
                for(int step=0;step<=segments;step++)
                {float angle=(corner*90+step*90f/segments)*Mathf.Deg2Rad;int i=1+corner*(segments+1)+step;points[i]=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;}
            }
            for(int i=0;i<points.Length-1;i++){faces[i*3]=0;faces[i*3+1]=(i+1)%(points.Length-1)+1;faces[i*3+2]=i+1;}
            for(int i=0;i<points.Length;i++){points[i].x/=Mathf.Max(size.x,.000001f);points[i].y/=Mathf.Max(size.y,.000001f);}
            var mesh=new Mesh{name="Rounded spatial surface"};mesh.vertices=points;mesh.triangles=faces;mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }

        public static TextMesh Label(Transform parent, Vector3 localPos, string text,
            float charSizeMm = 10f, TextAnchor anchor = TextAnchor.MiddleLeft, Color? color = null)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = text;
            tm.anchor = anchor;
            tm.alignment = anchor switch
            {
                TextAnchor.MiddleCenter => TextAlignment.Center,
                TextAnchor.MiddleRight => TextAlignment.Right,
                _ => TextAlignment.Left,
            };
            tm.color = color ?? TextColor;
            tm.fontSize = 64;
            // rendered glyph height ~= characterSize * fontSize / 10, so solve
            // for characterSize given a target height in millimeters
            tm.characterSize = charSizeMm * 0.001f * 15f / 64f;
            var shader=Shader.Find("ParametricVR/SpatialText");
            if(shader!=null)
            {
                if(!FontMaterials.TryGetValue(tm.font,out var material)||material==null)
                {material=new Material(shader){mainTexture=tm.font.material.mainTexture};FontMaterials[tm.font]=material;}
                go.GetComponent<MeshRenderer>().sharedMaterial=material;
            }
            return tm;
        }

        // ---- Icons (owner request: graphical menus, a gear icon for gears, few words) ----
        // Tool glyphs are white alpha shapes in Resources/Icons (backend/tools/draw_glyphs.py), tinted by role
        // so colour carries meaning: blue view, purple create, amber edit, green run, red delete.
        public static readonly Color ViewTint=new Color(.42f,.74f,1f),CreateTint=new Color(.76f,.6f,1f),EditTint=new Color(1f,.74f,.3f),
            RunTint=new Color(.42f,.92f,.55f),DangerTint=new Color(1f,.45f,.45f);
        static readonly System.Collections.Generic.Dictionary<string,Texture2D> Glyphs=new System.Collections.Generic.Dictionary<string,Texture2D>();
        static readonly System.Collections.Generic.Dictionary<(int,Color),Material> IconMaterials=new System.Collections.Generic.Dictionary<(int,Color),Material>();
        static Mesh _iconMesh;
        /// <summary>A tool glyph by name (null when missing; callers fall back to a caption).</summary>
        public static Texture2D Glyph(string name)
        {
            if(string.IsNullOrEmpty(name))return null;
            if(!Glyphs.TryGetValue(name,out var texture)){texture=Resources.Load<Texture2D>("Icons/"+name);if(texture!=null)texture.wrapMode=TextureWrapMode.Clamp;Glyphs[name]=texture;}
            return texture;
        }
        public static Material IconMaterial(Texture texture,Color tint)
        {
            var key=(texture.GetInstanceID(),tint);
            if(!IconMaterials.TryGetValue(key,out var material)||material==null)
            {material=new Material(Shader.Find("Sprites/Default")){mainTexture=texture,color=tint,name="Icon "+texture.name};IconMaterials[key]=material;}
            return material;
        }
        /// <summary>A flat textured square (alpha-blended) facing -Z like the panels.</summary>
        public static MeshRenderer Icon(Transform parent,Vector3 localPos,float size,Texture texture,Color tint)
        {
            if(_iconMesh==null)
            {
                _iconMesh=new Mesh{name="Icon quad"};
                _iconMesh.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(-.5f,.5f),new Vector3(.5f,.5f),new Vector3(.5f,-.5f)};
                _iconMesh.uv=new[]{new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0)};
                _iconMesh.triangles=new[]{0,1,2,0,2,3};_iconMesh.RecalculateNormals();_iconMesh.RecalculateBounds();
            }
            var go=new GameObject("Icon");go.layer=5;go.transform.SetParent(parent,false);go.transform.localPosition=localPos;go.transform.localScale=new Vector3(size,size,1);
            go.AddComponent<MeshFilter>().sharedMesh=_iconMesh;var renderer=go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            if(texture!=null)renderer.sharedMaterial=IconMaterial(texture,tint);else renderer.enabled=false;
            return renderer;
        }
        /// <summary>Icon tile: the picture fills the top, one short word underneath. With no picture
        /// (glyph missing, or a library icon still downloading) the caption sits in the middle.</summary>
        public static UIButton IconButton(Transform parent,Vector3 localPos,Vector2 size,string glyph,string caption,Action onClick,Color? tint=null)
        {
            var button=Button(parent,localPos,size,caption,onClick);
            float picture=Mathf.Min(size.x*.8f,size.y*.62f);
            var icon=Icon(button.transform,new Vector3(0,size.y*.5f-picture*.5f-size.y*.06f,-.0025f),picture,null,Color.white);
            button.AttachIcon(icon,size,tint??TextColor);
            button.SetIcon(Glyph(glyph));
            return button;
        }

        public static UIButton Button(Transform parent, Vector3 localPos, Vector2 size,
            string caption, Action onClick)
        {
            var go = new GameObject("Button_" + caption);
            go.layer=5;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var bg = Quad(go.transform, Vector3.zero, size, ButtonColor, "bg");
            var edge=Quad(go.transform,new Vector3(0,0,.0006f),size+Vector2.one*.0014f,UIButton.DefaultEdgeColor,"edge");
            var label = Label(go.transform, new Vector3(0, 0, -0.002f), caption, 9f, TextAnchor.MiddleCenter);

            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 0.01f);

            var btn = go.AddComponent<UIButton>();
            btn.Init(bg.GetComponent<MeshRenderer>(), label, onClick,edge.GetComponent<MeshRenderer>());
            return btn;
        }
    }

    public class UIButton : MonoBehaviour, IPointerClickable
    {
        MeshRenderer _bg;
        TextMesh _label;
        Action _onClick;
        MeshRenderer _edge;bool _selected,_hovered;

        public void Init(MeshRenderer bg, TextMesh label, Action onClick,MeshRenderer edge=null)
        {
            _bg = bg;
            _label = label;
            _onClick = onClick;
            _edge=edge;
        }

        public string Caption
        {
            get => _label.text;
            set => _label.text = value;
        }
        MeshRenderer _icon;Vector2 _size;Color _tint=Color.white;
        public void AttachIcon(MeshRenderer icon,Vector2 size,Color tint){_icon=icon;_size=size;_tint=tint;}
        /// <summary>Show a picture (a glyph, tinted, or a coloured library icon with tint white), moving
        /// the caption under it; null shows the caption alone, centred.</summary>
        public void SetIcon(Texture texture,Color? tint=null)
        {
            if(_icon==null)return;if(tint.HasValue)_tint=tint.Value;
            bool shown=texture!=null;_icon.enabled=shown;
            if(shown)_icon.sharedMaterial=UI3D.IconMaterial(texture,_tint);
            _label.transform.localPosition=shown?new Vector3(0,-_size.y*.5f+_size.y*.13f,-.002f):new Vector3(0,0,-.002f);
            _label.characterSize=(shown?6f:8f)*.001f*15f/64f;
        }
        public void SetSelected(bool selected){if(_selected==selected)return;_selected=selected;Paint();}
        public void SetHover(bool hovered){_hovered=hovered;Paint();}
        public static readonly Color DefaultEdgeColor=new Color(.15f,.21f,.29f);
        static Color EdgeColor=>DefaultEdgeColor;
        // Swap shared materials; touching .material would clone one per button per hover.
        void Paint(){if(_bg!=null)_bg.sharedMaterial=UI3D.ColorMaterial(_hovered||_selected?UI3D.ButtonHot:UI3D.ButtonColor);if(_edge!=null)_edge.sharedMaterial=UI3D.ColorMaterial(_hovered||_selected?UI3D.Accent:EdgeColor);}

        public void OnPointerClick(Vector3 worldPoint)
        {
            _onClick?.Invoke();
            if(this==null||!isActiveAndEnabled)return;
            StopAllCoroutines();
            StartCoroutine(Flash());
        }

        System.Collections.IEnumerator Flash()
        {
            if(_bg!=null)_bg.sharedMaterial = UI3D.ColorMaterial(UI3D.ButtonHot);
            yield return new WaitForSeconds(0.12f);
            Paint();
        }
    }
}
