using System;
using UnityEngine;

namespace ParametricVR.Core
{
    /// <summary>Display/input preference only; stored CAD units and geometry never change.</summary>
    public static class DisplayUnits
    {
        const string Preference="ParametricVR.DisplayUnits";
        static string _unit;
        public static int Revision{get;private set;}
        public static bool Imperial=>LengthUnit=="in";
        public static string LengthUnit=>_unit??=PlayerPrefs.GetString(Preference,"mm");
        public static bool IsLength(string unit)=>unit=="mm"||unit=="cm"||unit=="m"||unit=="in";
        public static string For(string native)=>IsLength(native)?LengthUnit:native;
        public static double Convert(double value,string from,string to)=>value*Factor(from)/Factor(to);
        static double Factor(string unit)=>unit=="mm"?.001:unit=="cm"?.01:unit=="in"?.0254:1;
        public static void Set(string system)
        {
            system=(system??"").Trim().ToLowerInvariant();string unit=system=="imperial"||system=="inches"||system=="inch"?"in":system=="metric"?"mm":system;
            if(!IsLength(unit))throw new ArgumentException("Choose metric/mm/cm/m or imperial/inches");
            _unit=unit;PlayerPrefs.SetString(Preference,unit);PlayerPrefs.Save();Revision++;AppStatus.Set("Dimensions in "+(unit=="in"?"inches":"metric · "+unit)+" · physical geometry unchanged");
        }
        public static void Toggle()=>Set(Imperial?"metric":"imperial");
    }
}
