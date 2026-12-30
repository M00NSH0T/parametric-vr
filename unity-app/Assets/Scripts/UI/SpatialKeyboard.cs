using System;
using ParametricVR.Core;
using UnityEngine;

namespace ParametricVR.UI
{
    public class SpatialKeyboard : MonoBehaviour
    {
        static SpatialKeyboard _instance;
        public static bool IsOpen=>_instance!=null&&_instance.gameObject.activeSelf;
        string _value;TextMesh _display;Action<string> _submit;
        public static void Open(string title,string initial,Action<string> submit)
        {
            if(_instance!=null){_instance.gameObject.SetActive(false);Destroy(_instance.gameObject);}
            var go=new GameObject("Spatial text input");_instance=go.AddComponent<SpatialKeyboard>();
            var head=RigRefs.Head;if(head!=null){go.transform.position=head.position+head.forward*.6f-Vector3.up*.16f;go.transform.rotation=Quaternion.LookRotation(head.forward,Vector3.up);}
            _instance._value=initial??"";_instance._submit=submit;_instance.Build(title);
        }
        void Build(string title)
        {
            UI3D.Quad(transform,Vector3.zero,new Vector2(.62f,.40f),UI3D.PanelColor);PanelDragHandle.Create(transform,.20f);
            UI3D.Label(transform,new Vector3(-.29f,.173f,-.003f),title,7);
            _display=UI3D.Label(transform,new Vector3(-.29f,.13f,-.003f),_value,6);
            string[] rows={"qwertyuiop","asdfghjkl-","zxcvbnm.,+","1234567890",":/_?=%()\\"};
            for(int r=0;r<rows.Length;r++)for(int c=0;c<rows[r].Length;c++)
            {
                char letter=rows[r][c];UI3D.Button(transform,new Vector3(-.25f+c*.055f,.075f-r*.045f,-.004f),new Vector2(.049f,.036f),letter.ToString(),()=>{if(_value.Length<256)_value+=letter;Refresh();});
            }
            UI3D.Button(transform,new Vector3(-.22f,-.16f,-.004f),new Vector2(.12f,.037f),"Space",()=>{_value+=" ";Refresh();});
            UI3D.Button(transform,new Vector3(-.075f,-.16f,-.004f),new Vector2(.12f,.037f),"Back",()=>{if(_value.Length>0)_value=_value.Substring(0,_value.Length-1);Refresh();});
            UI3D.Button(transform,new Vector3(.075f,-.16f,-.004f),new Vector2(.12f,.037f),"Cancel",()=>Destroy(gameObject));
            UI3D.Button(transform,new Vector3(.22f,-.16f,-.004f),new Vector2(.12f,.037f),"Enter",()=>{var action=_submit;string value=_value;gameObject.SetActive(false);Destroy(gameObject);action?.Invoke(value);});
        }
        void Refresh(){_display.text=_value.Length>70?"…"+_value.Substring(_value.Length-70):_value;}
    }
}
