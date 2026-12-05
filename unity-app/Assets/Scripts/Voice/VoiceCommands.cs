using System;
using System.Globalization;
using System.Text.RegularExpressions;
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
                case "undo":WorkspaceHistory.Undo();return true;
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
    }
}
