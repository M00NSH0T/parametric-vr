using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;
using ParametricVR.UI;

namespace ParametricVR.Voice
{
    public static class VoiceCommands
    {
        public static bool TryExecute(string transcript)
        {
            string command=transcript.Trim().TrimEnd('.','!','?').ToLowerInvariant();
            switch(command)
            {
                case "use inches":case "switch to inches":case "imperial units":DisplayUnits.Set("in");return true;
                case "use metric":case "switch to metric":case "metric units":DisplayUnits.Set("mm");return true;
                case "undo":WorkspaceHistory.Undo();return true;
                case "open library":case "hardware library":HardwareLibraryPanel.Instance?.Show();return true;
                case "make a mount":case "mount selected":HardwareLibraryPanel.Instance?.MountSelected();return true;
                case "show tools":WorkbenchPanel.Instance?.ShowPage("Create");return true;
                case "redo":WorkspaceHistory.Redo();return true;
                case "run physics":case "start simulation":if(!AssemblySystem.IsSimulating)AssemblySystem.StartSimulation();return true;
                case "pause physics":case "stop simulation":AssemblySystem.StopSimulation();return true;
                case "open engineering":case "show engineering":EngineeringPanel.Instance?.Toggle();return true;
                case "open robotics":case "show robotics":RoboticsPanel.Instance?.Toggle();return true;
                case "show camera":AcquisitionPanel.Instance?.Toggle();return true;
                case "capture object":case "capture view":AcquisitionPanel.Instance?.Command("capture");return true;
                case "find this object":AcquisitionPanel.Instance?.Command("search");return true;
                case "new camera acquisition":AcquisitionPanel.Instance?.Command("new");return true;
                case "view one to one":case "actual size":WorkspaceState.ResetView();return true;
                case "save workspace":WorkspaceState.Save();return true;
                case "load workspace":WorkspaceState.Load();return true;
                case "motor demo":RoboticsPanel.CreateDemo();return true;
                case "mate parts":AssemblySystem.BeginMate();return true;
                case "reset simulation":AssemblySystem.ResetSimulation();return true;
                case "record motion":RobotDrives.ToggleRecording();return true;
            }
            if(command.StartsWith("search models for ")){AcquisitionPanel.Instance?.Command("search",command.Substring(18));return true;}
            if(command.StartsWith("search object ")){AcquisitionPanel.Instance?.Command("search",command.Substring(14));return true;}
            if(TryDimension(command))return true;
            var match=Regex.Match(command,@"^set (motor|servo|actuator) to (-?\d+(?:\.\d+)?)\s*(rpm|degrees?|millimeters?|mm|meters?|m)?$");
            if(!match.Success)return false;
            var model=ParametricModel.Selected;var link=AssemblySystem.Driven(model);
            if(link==null){AppStatus.Set("Select a driven rotor or slider first");return true;}
            if(!float.TryParse(match.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float target)||!float.IsFinite(target)){AppStatus.Set("Enter a finite drive target");return true;}
            string kind=match.Groups[1].Value;
            if((kind=="actuator")!=(link.kind=="slider")){AppStatus.Set("Choose a compatible revolute or slider joint");return true;}
            WorkspaceHistory.Record();link.drive=kind=="motor"?"motor":kind=="servo"?"servo":"linear";
            if(kind=="actuator"&&!Regex.IsMatch(match.Groups[3].Value,@"^(meters?|m)$"))target*=.001f;
            link.target=target;AppStatus.Set("Drive command updated");return true;
        }
        static bool TryDimension(string command)
        {
            var match=Regex.Match(command,@"^(?:set|change|make)\s+(?:the\s+)?(.+?)\s+(?:to|=)\s+(.+)$");
            if(!match.Success)match=Regex.Match(command,@"^(?:set|change|make)\s+(?:the\s+)?(width|height|depth|length|diameter|radius|thickness|this dimension|selected dimension)\s+(.+)$");
            if(!match.Success)return false;
            string name=match.Groups[1].Value.Trim();if(name=="motor"||name=="servo"||name=="actuator")return false;
            if(name!="this dimension"&&name!="selected dimension")name=Regex.Replace(name,@"^(?:this|selected|the)\s+","");
            var model=ParametricModel.Selected;string normalized=name.Replace(" ","_");
            if(name=="this dimension"||name=="selected dimension"||name=="dimension")
            {if(DimensionInput.FocusedModel==model)normalized=DimensionInput.FocusedParameter;else normalized=null;}
            var parameter=model==null?null:model.Params.Get(normalized??"");
            if(parameter==null&&model!=null)
            {
                var matches=model.Params.parameters.Where(p=>p.label.Equals(name,StringComparison.OrdinalIgnoreCase)||p.name=="base_"+normalized).ToArray();
                if(matches.Length==1)parameter=matches[0];
                if(parameter==null&&name=="length")parameter=model.Params.Get("depth")??model.Params.Get("base_length");
                if(parameter==null&&name=="diameter")parameter=model.Params.Get("outer_diameter");
            }
            bool dimensionPhrase=parameter!=null||Regex.IsMatch(name,@"^(this dimension|selected dimension|dimension|width|height|depth|length|diameter|radius|thickness|inner diameter|outer diameter)$");
            if(!dimensionPhrase)return false;
            if(parameter==null){AppStatus.Set("Select a part and tap or name an editable dimension first");return true;}
            string value=match.Groups[2].Value;
            var words=new System.Collections.Generic.Dictionary<string,string>{{"zero","0"},{"one","1"},{"two","2"},{"three","3"},{"four","4"},{"five","5"},{"six","6"},{"seven","7"},{"eight","8"},{"nine","9"},{"ten","10"}};
            value=Regex.Replace(value,@"^[a-z]+",m=>words.TryGetValue(m.Value,out var number)?number:m.Value);
            if(!DimensionInput.TryApply(model,parameter.name,value,out string message))AppStatus.Set(message);
            return true;
        }
    }
}
