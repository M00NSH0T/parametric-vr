using System.Globalization;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    public class DimensionNumpad : MonoBehaviour
    {
        static DimensionNumpad _instance;
        public static bool IsOpen=>_instance!=null&&_instance.gameObject.activeSelf;
        ParametricModel _model;string _name,_value,_unit;bool _replace=true;TextMesh _display,_status;UIButton _unitButton;
        System.Action<float> _custom;
        public static void Prompt(string title,float initial,string unit,System.Action<float> submit)
        {
            if(_instance!=null){_instance.gameObject.SetActive(false);Destroy(_instance.gameObject);}
            var go=new GameObject("Numeric tool setting");_instance=go.AddComponent<DimensionNumpad>();
            var head=RigRefs.Head;if(head!=null){go.transform.position=head.position+head.forward*.5f-Vector3.up*.1f;go.transform.rotation=Quaternion.LookRotation(go.transform.position-head.position,head.up);}
            _instance._custom=submit;_instance._unit=unit;_instance._value=initial.ToString("0.###",CultureInfo.InvariantCulture);_instance.Build(title);
        }
        public static void Open(ParametricModel model,string name)
        {
            var parameter=model==null?null:model.Params.Get(name);if(parameter==null)return;
            if(_instance!=null){_instance.gameObject.SetActive(false);Destroy(_instance.gameObject);}
            var go=new GameObject("Dimension numpad");_instance=go.AddComponent<DimensionNumpad>();
            var head=RigRefs.Head;if(head!=null){go.transform.position=head.position+head.forward*.5f-Vector3.up*.10f;go.transform.rotation=Quaternion.LookRotation(go.transform.position-head.position,head.up);}
            _instance._model=model;_instance._name=name;_instance._unit=DisplayUnits.For(parameter.unit);_instance._value=DisplayUnits.Convert(parameter.value,parameter.unit,_instance._unit).ToString("0.#########",CultureInfo.InvariantCulture);_instance.Build(parameter.label);
        }
        void Build(string title)
        {
            UI3D.Quad(transform,Vector3.zero,new Vector2(.29f,.40f),UI3D.PanelColor);PanelDragHandle.Create(transform,.205f);
            UI3D.Label(transform,new Vector3(-.125f,.174f,-.003f),title,10);
            _display=UI3D.Label(transform,new Vector3(-.125f,.13f,-.003f),_value+" "+_unit,13);
            string[] keys={"789","456","123",".0-"};
            for(int row=0;row<4;row++)for(int col=0;col<3;col++)
            {string key=keys[row][col].ToString();UI3D.Button(transform,new Vector3(-.09f+col*.09f,.065f-row*.05f,-.005f),new Vector2(.08f,.043f),key,()=>Append(key));}
            UI3D.Button(transform,new Vector3(-.09f,-.133f,-.005f),new Vector2(.08f,.037f),"Back",()=>{_replace=false;if(_value.Length>0)_value=_value.Substring(0,_value.Length-1);Refresh();});
            UI3D.Button(transform,new Vector3(0,-.133f,-.005f),new Vector2(.08f,.037f),"Clear",()=>{_value="";_replace=false;Refresh();});
            _unitButton=UI3D.Button(transform,new Vector3(.09f,-.133f,-.005f),new Vector2(.08f,.037f),_unit,CycleUnit);
            UI3D.Button(transform,new Vector3(-.07f,-.181f,-.005f),new Vector2(.12f,.037f),"Cancel",()=>{gameObject.SetActive(false);Destroy(gameObject);});
            UI3D.Button(transform,new Vector3(.07f,-.181f,-.005f),new Vector2(.12f,.037f),"Apply",Submit);
            _status=UI3D.Label(transform,new Vector3(-.125f,.101f,-.005f),"Type to replace · tap units to change",4);
        }
        public void Append(string key){if(_replace){_value="";_replace=false;}if(_value.Length<16)_value+=key;Refresh();}
        void Refresh(){_display.text=_value+" "+_unit;}
        void CycleUnit(){if(_custom!=null||!DisplayUnits.IsLength(_unit))return;_unit=_unit=="mm"?"cm":_unit=="cm"?"m":_unit=="m"?"in":"mm";if(_replace&&_model!=null){var p=_model.Params.Get(_name);_value=DisplayUnits.Convert(p.value,p.unit,_unit).ToString("0.#########",CultureInfo.InvariantCulture);}_unitButton.Caption=_unit;Refresh();}
        public void Submit()
        {
            if(_custom!=null){if(!float.TryParse(_value,NumberStyles.Float,CultureInfo.InvariantCulture,out float value)||!float.IsFinite(value)){_status.text="Enter a finite number";return;}_custom(value);gameObject.SetActive(false);Destroy(gameObject);return;}
            if(_replace){gameObject.SetActive(false);Destroy(gameObject);return;}
            if(!DimensionInput.TryApply(_model,_name,_value+" "+_unit,out string message)){_status.text=message;AppStatus.Set(message);return;}
            gameObject.SetActive(false);Destroy(gameObject);
        }
    }
}
