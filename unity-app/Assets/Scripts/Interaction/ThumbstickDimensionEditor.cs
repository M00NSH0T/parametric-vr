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
        bool _needsNeutral,_gesture;float _nextStep;string _gestureParameter;ParametricModel _gestureModel;
        void EndGesture(){Adjusting=false;_gesture=false;_gestureModel=null;_gestureParameter=null;}
        /// <summary>
        /// Fine tuning only (owner direction, 2026-12-06): the right stick nudges, in fine steps, the
        /// dimension the ray points at (a grip or its value label). Grabbing grips does the coarse
        /// work; a held grip's own stick is handled by <see cref="DirectDimensionHandle"/>.
        /// </summary>
        void Update()
        {
            if(!RigRefs.IsXR)return;
            var right=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            bool busy=ControllerToolbelt.QuickOpen||DimensionNumpad.IsOpen||SpatialKeyboard.IsOpen||AssemblySystem.IsSimulating||DirectDimensionHandle.Dragging||PointerManager.NearDragging||
                OVRInput.Get(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
            if(busy){_needsNeutral=true;EndGesture();return;}
            if(_needsNeutral){if(right.magnitude<.25f)_needsNeutral=false;return;}
            var target=PointerManager.HoverDimension;var model=target!=null?target.Model:null;
            if(model==null||model.IsLocked||model.Params.Get(target.Parameter??"")==null){EndGesture();return;}
            if(Mathf.Abs(right.y)<.55f||Mathf.Abs(right.x)>Mathf.Abs(right.y)){EndGesture();_nextStep=0;return;}
            if(Time.unscaledTime<_nextStep)return;
            bool record=!_gesture||_gestureModel!=model||_gestureParameter!=target.Parameter;
            if(Nudge(model,target.Parameter,right.y>0?1:-1,false,record))
            {Adjusting=true;_gesture=true;_gestureModel=model;_gestureParameter=target.Parameter;}
            _nextStep=Time.unscaledTime+(_nextStep==0?.35f:Mathf.Abs(right.y)>.9f?.08f:.18f);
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
