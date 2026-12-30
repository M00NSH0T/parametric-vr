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
                case "snap auto":case "auto snap":case "smart snap":case "snap by size":case "dimension snap on":case "grip snap on":DimensionSnap.Set(DimensionSnap.Auto);return true;
                case "dimension snap off":case "grip snap off":case "free drag":case "snap dimensions off":DimensionSnap.Set(DimensionSnap.Off);return true;
                case "snap to an eighth":case "snap to eighth inch":case "snap to an eighth inch":case "snap to eighths":DimensionSnap.SetInches(1d/8);return true;
                case "snap to a quarter":case "snap to quarter inch":case "snap to a quarter inch":case "snap to quarters":DimensionSnap.SetInches(1d/4);return true;
                case "snap to a sixteenth":case "snap to sixteenth inch":case "snap to sixteenths":DimensionSnap.SetInches(1d/16);return true;
                case "snap to half inch":case "snap to a half inch":case "snap to halves":DimensionSnap.SetInches(1d/2);return true;
                case "snap to an inch":case "snap to one inch":case "snap to inches":DimensionSnap.SetInches(1);return true;
                case "snap to a millimeter":case "snap to a millimetre":case "snap to one millimeter":case "snap to millimeters":case "snap to millimetres":DimensionSnap.SetMm(1);return true;
                case "snap to five millimeters":case "snap to 5 millimeters":case "snap to five millimetres":DimensionSnap.SetMm(5);return true;
                case "snap to half a millimeter":case "snap to half a millimetre":DimensionSnap.SetMm(.5);return true;
                case "snap to a tenth":case "snap to tenths":case "snap to a tenth of a millimeter":DimensionSnap.SetMm(.1);return true;
                case "snap to a centimeter":case "snap to a centimetre":DimensionSnap.SetMm(10);return true;
                case "use inches":case "switch to inches":case "imperial units":DisplayUnits.Set("in");return true;
                case "use metric":case "switch to metric":case "metric units":DisplayUnits.Set("mm");return true;
                case "undo":WorkspaceHistory.Undo();return true;
                case "open library":case "parts library":case "show parts":PartsLibraryPanel.Instance?.Show("sections");return true;
                case "hardware library":case "hardware catalog":HardwareLibraryPanel.Instance?.Show();return true;
                case "fasten":case "add screw":ControllerToolbelt.Instance?.Activate(WorkshopTool.Fasten);return true;
                case "sketch":case "cut":ControllerToolbelt.Instance?.Activate(WorkshopTool.Sketch);return true;
                case "gear ratio":case "mesh gears":GearMesh.Begin();return true;
                case "measure":case "ruler":MeasureTool.Begin();return true;
                case "save version":case "save a version":Versions.Save();return true;
                case "versions":case "show versions":PartsLibraryPanel.Instance?.Show("versions");return true;
                case "paint":case "colour":case "color":case "material":PartsLibraryPanel.Instance?.Show("paint");return true;
                case "join parts":case "combine":case "union":CombineTool.Begin("union");return true;
                case "subtract":case "cut away":CombineTool.Begin("cut");return true;
                case "intersect":CombineTool.Begin("intersect");return true;
                case "gizmo":case "move tool":case "show gizmo":Gizmo.Toggle();return true;
                case "select similar":case "select matching":SpatialSelection.SelectSimilar();return true;
                case "fill holes":case "fill all holes":FastenTool.Replicate(ParametricModel.Selected);return true;
                case "snap on":case "magnetic snap":case "snap parts":AssemblySystem.SnapOnRelease=true;AppStatus.Set("Snap on: a pin let go near a matching bore seats and mates itself");return true;
                case "export 3mf":case "export three mf":case "3mf":case "send to bambu":case "send to bambu studio":case "print this":case "export for printing":ParametricVR.IO.ExportManager.ExportSelected3mf();return true;
                case "make a drawing":case "export drawing":case "engineering drawing":case "2d drawing":case "drawing":ParametricVR.IO.ExportManager.ExportSelectedDrawing();return true;
                case "revolve":case "lathe":case "revolve sketch":SketchTool.BeginRevolve();return true;
                case "loft":case "loft sketch":SketchTool.BeginLoft();return true;
                case "through all":case "cut through":case "through":SketchTool.ThroughAll();return true;
                case "show dimensions":case "show sizes":case "dimensions on":DirectEditHandles.SetDimensions(true);return true;
                case "hide dimensions":case "hide sizes":case "dimensions off":DirectEditHandles.SetDimensions(false);return true;
                case "round edges":case "round these edges":case "round it":case "fillet":SelectionBar.FinishEdges("fillet");return true;
                case "bevel edges":case "bevel these edges":case "bevel it":case "chamfer":SelectionBar.FinishEdges("chamfer");return true;
                case "groove":case "cut a groove":case "add a groove":case "ring groove":SelectionBar.GrooveFace();return true;
                case "pull":case "pull face":case "pull the face":case "push pull":SelectionBar.PullFace();return true;
                case "path copy":case "copy along path":case "copy along a path":case "array along path":PathCopy.Begin();return true;
                case "snap off":case "no snap":AssemblySystem.SnapOnRelease=false;AppStatus.Set("Snap off");return true;
                case "show controls":case "show hints":case "hide hints":ControllerHints.Toggle();return true;
                case "clear rulers":MeasureTool.Clear();MeasureTool.Cancel();return true;
                case "section":case "section view":case "cut view":SectionView.On();return true;
                case "flip section":SectionView.Flip();return true;
                case "close section":case "uncut":SectionView.Off();return true;
                case "explode":case "exploded view":ExplodeView.Explode();return true;
                case "collapse":case "put it back together":ExplodeView.Collapse();return true;
                case "check interference":case "check clashes":case "clash check":ClashCheck.Run();return true;
                case "history":case "feature history":case "timeline":PartsLibraryPanel.Instance?.Show("history");return true;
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
                case "view one to one":WorkspaceState.ResetView();return true;
                case "shrink me":case "shrink":case "make me small":if(!WorkspaceState.Shrunk)WorkspaceState.ShrinkTo(10,ParametricModel.Selected);else WorkspaceState.ShrinkStep(1);return true;
                case "shrink me more":case "smaller":WorkspaceState.ShrinkStep(1);return true;
                case "bigger":case "grow me":WorkspaceState.ShrinkStep(-1);return true;
                case "full size":case "normal size":case "actual size":case "back to full size":WorkspaceState.FullSize();return true;
                case "save workspace":case "save project":Projects.SaveQuietly();return true;
                case "save as":case "save project as":Projects.SaveAsPrompt();return true;
                case "new project":Projects.New();return true;
                case "open project":case "projects":case "show projects":PartsLibraryPanel.Instance?.Show("projects");return true;
                case "import parts":case "import parts from a project":case "import from another project":PartsLibraryPanel.Instance?.ShowImport();return true;
                case "load workspace":Projects.Reopen();return true;
                case "motor demo":RoboticsPanel.CreateDemo();return true;
                case "mate parts":AssemblySystem.BeginMate();return true;
                case "reset simulation":AssemblySystem.ResetSimulation();return true;
                case "record motion":RobotDrives.ToggleRecording();return true;
            }
            if(command.StartsWith("search models for ")){AcquisitionPanel.Instance?.Command("search",command.Substring(18));return true;}
            if(command.StartsWith("search object ")){AcquisitionPanel.Instance?.Command("search",command.Substring(14));return true;}
            if(TryVariable(command))return true;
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
        /// <summary>"variable wall 3 mm", "set variable wall to 4", "rename variable v1 to wall", "remove variable wall", "use wall" (links the tapped dimension).</summary>
        static bool TryVariable(string command)
        {
            var rename=Regex.Match(command,@"^rename variable\s+(.+?)\s+(?:to|as)\s+(.+)$");
            if(rename.Success){Variables.Rename(rename.Groups[1].Value,rename.Groups[2].Value,out _);return true;}
            var remove=Regex.Match(command,@"^(?:remove|delete) variable\s+(.+)$");
            if(remove.Success){var name=Variables.Normalize(remove.Groups[1].Value);if(Variables.Get(name)==null)AppStatus.Set("No variable called "+name);else Variables.Remove(name);return true;}
            var use=Regex.Match(command,@"^(?:use|link to|follow)\s+(?:variable\s+)?(.+)$");
            if(use.Success&&Variables.Get(Variables.Normalize(use.Groups[1].Value))!=null){Variables.LinkFocused(Variables.Normalize(use.Groups[1].Value));return true;}
            var set=Regex.Match(command,@"^(?:(?:set|make|change)\s+)?variable\s+([a-z_][a-z0-9_ ]*?)\s+(?:to\s+|=\s*|is\s+|as\s+)?(-?[\d.].*)$");
            if(!set.Success)
            {
                // "set wall to 4" when wall is an existing variable and not a dimension of the selected part
                var existing=Regex.Match(command,@"^(?:set|change|make)\s+([a-z_][a-z0-9_]*)\s+(?:to|=)\s+(-?[\d.].*)$");
                if(!existing.Success||Variables.Get(existing.Groups[1].Value)==null)return false;
                set=existing;
            }
            string variable=Variables.Normalize(set.Groups[1].Value),text=SpokenMath(set.Groups[2].Value.Trim());
            var unitMatch=Regex.Match(text,@"(mm|millimeters?|millimetres?|cm|centimeters?|centimetres?|m|meters?|metres?|in|inch|inches|deg|degrees?)$");
            string unit=!unitMatch.Success?(Variables.Get(variable)?.unit??DisplayUnits.LengthUnit):unitMatch.Value.StartsWith("mm")||unitMatch.Value.StartsWith("milli")?"mm":unitMatch.Value.StartsWith("cm")||unitMatch.Value.StartsWith("centi")?"cm":unitMatch.Value=="m"||unitMatch.Value.StartsWith("met")?"m":unitMatch.Value.StartsWith("in")?"in":"deg";
            string number=(unitMatch.Success?text.Substring(0,unitMatch.Index):text).Trim();
            var probe=new ParameterDef(variable,variable,Variables.Get(variable)?.value??0,unit,-1e9,1e9);
            if(!DimensionInput.Arithmetic(number,probe,out string worked,out string error)){AppStatus.Set(error);return true;}
            if(!double.TryParse(worked,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double value)){AppStatus.Set("Say a number for "+variable);return true;}
            if(DisplayUnits.IsLength(unit)){value=DisplayUnits.Convert(value,unit,"mm");unit="mm";}
            Variables.Set(variable,value,unit,out _);return true;
        }
        static string SpokenMath(string value)
        {
            value=Regex.Replace(value,@"\btimes\b|\bmultiplied by\b","*");value=Regex.Replace(value,@"\bdivided by\b|\bover\b","/");
            value=Regex.Replace(value,@"\bplus\b","+");value=Regex.Replace(value,@"\bminus\b","-");value=Regex.Replace(value,@"\bpoint\b",".");
            return Regex.Replace(value,@"\s*([*/+])\s*","$1");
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
            value=SpokenMath(value);
            if(!DimensionInput.TryApply(model,parameter.name,value,out string message))AppStatus.Set(message);
            return true;
        }
    }
}
