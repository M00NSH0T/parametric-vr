using System;
using System.Globalization;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    public class DimensionFocusTarget : MonoBehaviour
    {
        public ParametricModel Model;public string Parameter;
        public void Focus(){if(Model!=null)DimensionInput.Focus(Model,Parameter);}
    }
    public class ThumbstickDimensionEditor : MonoBehaviour
    {
        public static bool Adjusting{get;private set;}
        bool _needsNeutral,_horizontalHeld,_gesture;float _nextStep;string _gestureParameter;ParametricModel _gestureModel;
        void EndGesture(){Adjusting=false;_gesture=false;_gestureModel=null;_gestureParameter=null;}
        void Update()
        {
            if(!RigRefs.IsXR)return;
            var left=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.LTouch);
            var right=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            bool busy=ControllerToolbelt.QuickOpen||DimensionNumpad.IsOpen||SpatialKeyboard.IsOpen||AssemblySystem.IsSimulating||DirectDimensionHandle.Dragging||PointerManager.NearDragging||
                OVRInput.Get(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.LTouch)||
                OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch)||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch)||
                OVRInput.Get(OVRInput.Button.One,OVRInput.Controller.LTouch)||OVRInput.Get(OVRInput.Button.Two,OVRInput.Controller.LTouch);
            if(busy){_needsNeutral=true;EndGesture();return;}
            if(_needsNeutral){if(left.magnitude<.25f&&right.magnitude<.25f)_needsNeutral=false;return;}
            var model=ParametricModel.Selected;if(model==null||model.IsLocked||model.Params.parameters.Count==0){EndGesture();return;}
            if(DimensionInput.FocusedModel!=model||model.Params.Get(DimensionInput.FocusedParameter??"")==null)DimensionInput.Focus(model,model.Params.parameters[0].name);
            bool coarse=right.magnitude<.45f;var axis=coarse?left:right;
            if(axis.magnitude<.45f){EndGesture();_horizontalHeld=false;return;}
            if(Mathf.Abs(axis.x)>Mathf.Abs(axis.y))
            {if(!_horizontalHeld&&Mathf.Abs(axis.x)>.65f){Cycle(model,axis.x>0?1:-1);_horizontalHeld=true;}EndGesture();return;}
            _horizontalHeld=false;
            if(Mathf.Abs(axis.y)<.55f||Time.unscaledTime<_nextStep)return;
            bool record=!_gesture||_gestureModel!=model||_gestureParameter!=DimensionInput.FocusedParameter;
            if(Nudge(model,DimensionInput.FocusedParameter,axis.y>0?1:-1,coarse,record))
            {Adjusting=true;_gesture=true;_gestureModel=model;_gestureParameter=DimensionInput.FocusedParameter;}
            _nextStep=Time.unscaledTime+(Mathf.Abs(axis.y)>.9f?.12f:.25f);
        }
        void OnDisable(){EndGesture();}
        public static void Cycle(ParametricModel model,int direction)
        {
            if(model==null||model.Params.parameters.Count==0)return;
            int index=model.Params.parameters.FindIndex(p=>p.name==DimensionInput.FocusedParameter);
            index=(index+direction+model.Params.parameters.Count)%model.Params.parameters.Count;
            DimensionInput.Focus(model,model.Params.parameters[index].name);
        }
        public static bool Nudge(ParametricModel model,string name,int direction,bool coarse,bool recordHistory=true)
        {
            var p=model==null?null:model.Params.Get(name);if(p==null)return false;
            string unit=DisplayUnits.For(p.unit);
            double step=unit=="in"?(coarse?1d/16:1d/64):unit=="mm"?(coarse?1:.1):unit=="cm"?(coarse?.1:.01):unit=="m"?(coarse?.001:.0001):unit=="deg"?(coarse?5:1):unit=="count"?1:p.EffectiveStep;
            // Rounding drops binary float noise that repeated steps accumulated
            // (60 + 0.1×n reached 80.90000000000012 in the live test).
            double value=Math.Round(DisplayUnits.Convert(p.value,p.unit,unit)+Math.Sign(direction)*step,6);
            bool accepted=DimensionInput.TryApply(model,name,value.ToString("R",CultureInfo.InvariantCulture)+" "+unit,out string message,recordHistory);
            if(!accepted)AppStatus.Set(message);return accepted;
        }
    }
}
