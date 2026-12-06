using System;
using System.Globalization;
using System.Text.RegularExpressions;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;

namespace ParametricVR.UI
{
    public static class DimensionInput
    {
        public static ParametricModel FocusedModel {get;private set;}
        public static string FocusedParameter {get;private set;}
        public static void Focus(ParametricModel model,string name)
        {if(FocusedModel==model&&FocusedParameter==name)return;FocusedModel=model;FocusedParameter=name;var p=model==null?null:model.Params.Get(name);if(p!=null)AppStatus.Set("Focused "+p.label+" · stick up/down adjusts · left coarse / right fine · left/right cycles dimensions");}
        public static void Open(ParametricModel model,string name){Focus(model,name);DimensionNumpad.Open(model,name);}
        public static bool TryApply(ParametricModel model,string name,string input,out string message,bool recordHistory=true)
        {
            var parameter=model==null?null:model.Params.Get(name);
            if(parameter==null){message="Select an editable dimension first";return false;}
            if(model.IsLocked||AssemblySystem.IsSimulating){message="Pause physics and unlock the part before editing";return false;}
            var match=Regex.Match(input.Trim().ToLowerInvariant(),@"^(-?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?)(?:\s+(\d+)\s*/\s*(\d+)|\s*/\s*(\d+))?\s*(mm|millimeters?|millimetres?|cm|centimeters?|centimetres?|m|meters?|metres?|in|inch|inches|""|deg|degrees?|count)?$");
            if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value))
            {message="Enter a number, optionally with mm, cm, m or in";return false;}
            if(match.Groups[2].Success)
            {double numerator=double.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture),denominator=double.Parse(match.Groups[3].Value,CultureInfo.InvariantCulture);if(denominator==0){message="Fraction denominator must be positive";return false;}value+=Math.Sign(value==0?1:value)*numerator/denominator;}
            if(match.Groups[4].Success){double denominator=double.Parse(match.Groups[4].Value,CultureInfo.InvariantCulture);if(denominator==0){message="Fraction denominator must be positive";return false;}value/=denominator;}
            string unit=match.Groups[5].Value;
            if(unit=="")unit=DisplayUnits.For(parameter.unit);
            else if(unit.StartsWith("mm")||unit.StartsWith("milli"))unit="mm";
            else if(unit.StartsWith("cm")||unit.StartsWith("centi"))unit="cm";
            else if(unit=="m"||unit.StartsWith("meter")||unit.StartsWith("metre"))unit="m";
            else if(unit=="\""||unit.StartsWith("in"))unit="in";
            else if(unit.StartsWith("deg"))unit="deg";
            bool length=parameter.unit=="mm"||parameter.unit=="cm"||parameter.unit=="m"||parameter.unit=="in";
            bool enteredLength=unit=="mm"||unit=="cm"||unit=="m"||unit=="in";
            if(length!=enteredLength||!length&&unit!=parameter.unit){message="Use "+parameter.unit+" for this dimension";return false;}
            // Round off conversion noise (1.5 in arrived as 38.099999999999994 mm);
            // nine decimals keep sub-micrometre precision in any length unit.
            if(length)value=Math.Round(value*MetersPerUnit(unit)/MetersPerUnit(parameter.unit),9);
            if(!double.IsFinite(value)||value<parameter.min-1e-8||value>parameter.max+1e-8||parameter.unit=="count"&&parameter.name!="turns"&&Math.Abs(value-Math.Round(value))>1e-8)
            {message="Allowed: "+UnitsUtil.Format(parameter.min,parameter.unit)+"–"+UnitsUtil.Format(parameter.max,parameter.unit);return false;}
            Focus(model,name);if(recordHistory)WorkspaceHistory.Record();model.SetParameter(name,value);
            message=parameter.label+" · "+UnitsUtil.Format(parameter.value,parameter.unit)+(model.IsCurrent?"":" · rebuilding");AppStatus.Set(message);return true;
        }
        static double MetersPerUnit(string unit)=>unit=="mm"?.001:unit=="cm"?.01:unit=="in"?.0254:1;
    }
}
