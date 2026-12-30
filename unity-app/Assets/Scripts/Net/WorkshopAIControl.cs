using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.Net
{
    /// <summary>The product's allowlisted MCP command bridge; no eval/reflection endpoint.</summary>
    public class WorkshopAIControl : MonoBehaviour
    {
        public string RuntimeId{get;private set;}=Guid.NewGuid().ToString("N");
        readonly List<object> _results=new List<object>();bool _executing;
        IEnumerator Start()
        {
            yield return new WaitForSeconds(1);
            while(true)
            {
                var pending=_results.ToArray();
                string json=null;
                // An exception here would end this coroutine and silently disconnect the
                // MCP bridge for the rest of the session; skip one beat instead.
                try{json=JsonConvert.SerializeObject(new{snapshot=Snapshot(),results=pending});}
                catch(Exception e)
                {
                    Debug.LogWarning("Runtime snapshot failed: "+e.Message);json=null;
                    // A result that cannot be serialized would stay queued and fail every
                    // later poll; report it as an error so the command still completes.
                    for(int i=0;i<_results.Count;i++)
                    {
                        try{JsonConvert.SerializeObject(_results[i]);}
                        catch(Exception bad){var id=_results[i].GetType().GetProperty("command_id")?.GetValue(_results[i]) as string;
                            _results[i]=new{command_id=id,result=(object)null,error="Result could not be sent: "+bad.Message};}
                    }
                }
                if(json==null||BackendClient.Instance==null||string.IsNullOrEmpty(BackendClient.Instance.baseUrl)){yield return new WaitForSeconds(2);continue;}
                using(var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+"/runtime/"+RuntimeId+"/poll","POST"))
                {
                    request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));request.downloadHandler=new DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=8;
                    yield return request.SendWebRequest();
                    if(request.result==UnityWebRequest.Result.Success)
                    {
                        foreach(var item in pending)_results.Remove(item);
                        JObject response=null;try{response=JObject.Parse(request.downloadHandler.text);}catch(JsonException){}
                        if(!_executing&&response?["commands"] is JArray commands&&commands.Count>0)StartCoroutine(Guard((JObject)commands[0]));
                    }
                }
                yield return new WaitForSeconds(1);
            }
        }
        static float[] SpaceRotation(Quaternion world){var q=Quaternion.Inverse(WorkspaceState.Models.rotation)*world;return new[]{q.x,q.y,q.z,q.w};}
        public object Snapshot()
        {
            var printer=FabricationStation.Instance;
            return new {focus_areas=FocusArea.Describe(),selected_id=ParametricModel.Selected?.InstanceId,focused_dimension=DimensionInput.FocusedModel==ParametricModel.Selected?DimensionInput.FocusedParameter:null,display_unit=DisplayUnits.LengthUnit,view_scale=WorkspaceState.ViewScale,
                view=new{magnification=WorkspaceState.ViewScale,owner_size=WorkspaceState.OwnerSize,shrunk=WorkspaceState.Shrunk,work_spot_m=V(WorkspaceState.Models.InverseTransformPoint(WorkspaceState.WorkSpot())),
                    note="Positions, rotations and sizes are in the design space at true size; shrinking yourself (view) never changes them"},simulation_time_s=Time.time,physics_running=AssemblySystem.IsSimulating,status=AppStatus.Current,
                models=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Select(m=>new{id=m.InstanceId,name=m.DisplayName,template=m.TemplateId,kind=m.LibraryKind,remote_id=m.RemoteId,hardware_id=m.HardwareId,revision=m.Revision,current=m.IsCurrent,locked=m.IsLocked,calibrated=m.ScaleCalibrated,
                    parameters=m.Params.parameters,position_m=V(WorkspaceState.Models.InverseTransformPoint(m.transform.position)),rotation_xyzw=SpaceRotation(m.transform.rotation),bounds_size_m=V(m.GetWorldBounds().size/Mathf.Max(WorkspaceState.ViewScale,1e-6f)),angular_velocity_rad_s=AngularVelocity(m),role=m.ComponentRole}).ToArray(),
                mates=AssemblySystem.Capture().Select(m=>new{m.a,m.b,m.kind,anchor_a_m=V(m.anchorA),anchor_b_m=V(m.anchorB),axis_a=V(m.axisA),axis_b=V(m.axisB),m.drive,m.target,m.effort,m.stroke,position=m.kind=="slider"?(AssemblySystem.IsSimulating?RobotDrives.SliderPosition(m):0):AssemblySystem.IsSimulating?RobotDrives.Position(m):m.angleOffset}).ToArray(),gears=RobotDrives.Capture(),printer=printer==null?null:new{busy=printer.Busy,progress=printer.Progress,pickup_m=V(printer.OutputPosition)},
                acquisition=AcquisitionPanel.Instance?.State,robotics_review=RoboticsPanel.Instance?.AIReviewState};
        }
        static float[] V(Vector3 v)=>new[]{v.x,v.y,v.z};
        static float[] AngularVelocity(ParametricModel model){var body=model.GetComponent<Rigidbody>();return V(body!=null?body.angularVelocity:Vector3.zero);}
        static Vector3 Vector(JToken token)
        {var v=token?.ToObject<float[]>();if(v==null||v.Length!=3||v.Any(x=>!float.IsFinite(x)))throw new ArgumentException("Expected three finite coordinates");return new Vector3(v[0],v[1],v[2]);}
        static ParametricModel Model(string id)
        {var model=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id);if(model==null)throw new ArgumentException("Model ID is not in this workspace");return model;}
        IEnumerator Guard(JObject command)
        {
            _executing=true;string error=null;object result=null;
            var stack=new Stack<IEnumerator>();stack.Push(Execute((string)command["action"],(JObject)command["payload"],r=>result=r));
            float deadline=Time.realtimeSinceStartup+230;
            while(stack.Count>0)
            {
                bool next=false;object yielded=null;
                try{var iterator=stack.Peek();next=iterator.MoveNext();if(next)yielded=iterator.Current;}catch(Exception e){error=e.Message;}
                if(Time.realtimeSinceStartup>deadline)error="Runtime action exceeded its deadline; inspect before retrying";
                if(error!=null)break;
                if(!next){(stack.Pop() as IDisposable)?.Dispose();continue;}
                if(yielded is IEnumerator nested&&!(yielded is CustomYieldInstruction)){stack.Push(nested);continue;}
                yield return yielded;
            }
            while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();
            _results.Add(new{command_id=(string)command["command_id"],result=result??new{status=AppStatus.Current,selected_id=ParametricModel.Selected?.InstanceId},error});
            _executing=false;
        }
        IEnumerator Execute(string action,JObject data,Action<object> result)
        {
            ParametricModel model=null;
            if(data["model_id"]!=null&&action!="import_model"){model=Model((string)data["model_id"]);model.Select();}
            switch(action)
            {
                case "create_local":ParametricModel.CreateLocal((string)data["template"],WorkspaceState.SpawnPoint());break;
                case "select":break;
                case "delete":MainMenuPanel.DeleteSelected();yield return null;break;
                case "units":DisplayUnits.Set((string)data["system"]);break;
                case "calibrate":
                    if(model.IsRemote||!string.IsNullOrEmpty(model.TemplateId)||AssemblySystem.IsSimulating)throw new InvalidOperationException("Pause physics and select an imported/acquired reference; exact CAD uses its own parameters");
                    double heightMm=DisplayUnits.Convert((double)data["height"],(string)data["unit"],"mm");
                    if(!double.IsFinite(heightMm)||heightMm<=0||heightMm>10000)throw new ArgumentException("Known height must be positive and at most 10 m");
                    model.CalibrateHeight((float)heightMm);if(!model.ScaleCalibrated)throw new InvalidOperationException(AppStatus.Current);break;
                case "nudge":
                    if(!ThumbstickDimensionEditor.Nudge(model,(string)data["parameter"],(int)data["direction"],(bool)data["coarse"]))throw new InvalidOperationException(AppStatus.Current);
                    float nudgeDeadline=Time.realtimeSinceStartup+150;
                    while(model!=null&&!model.IsCurrent&&Time.realtimeSinceStartup<nudgeDeadline)yield return null;
                    if(model==null||!model.IsCurrent)throw new InvalidOperationException("Thumbstick-step rebuild did not complete");break;
                case "import_model":
                    ModelResponse remote=null;string importError=null;
                    yield return ServiceClient.Call<ModelResponse>("GET","/cad/models/"+(string)data["model_id"],null,r=>remote=r,e=>importError=e,180);
                    if(remote==null)throw new InvalidOperationException(importError??"CAD model could not be loaded");
                    ParametricModel imported=null;
                    yield return BackendClient.Instance.SpawnRemoteModel(remote,created=>imported=created);
                    if(imported==null)throw new InvalidOperationException(AppStatus.Current);
                    result(new{model_id=imported.InstanceId,remote_id=imported.RemoteId,name=imported.DisplayName});break;
                case "dimension":
                    if(!DimensionInput.TryApply(model,(string)data["parameter"],((double)data["value"]).ToString("R",CultureInfo.InvariantCulture)+" "+(string)data["unit"],out string message))throw new InvalidOperationException(message);
                    float deadline=Time.realtimeSinceStartup+150;
                    while(model!=null&&!model.IsCurrent&&Time.realtimeSinceStartup<deadline)yield return null;
                    if(model==null||!model.IsCurrent)throw new InvalidOperationException("Dimension rebuild did not complete");break;
                case "pose":
                    if(AssemblySystem.IsSimulating||model.IsLocked)throw new InvalidOperationException("Pause physics and unlock the part first");
                    var position=Vector(data["position_m"]);var q=data["rotation_xyzw"].ToObject<float[]>();
                    if(position.magnitude>1000||q.Length!=4||q.Any(x=>!float.IsFinite(x))||q.Sum(x=>x*x)<.01f)throw new ArgumentException("Invalid pose");
                    // Design-space metres at true size, so a placement means the same whether or not the owner has shrunk.
                    WorkspaceHistory.Record();model.transform.SetPositionAndRotation(WorkspaceState.Models.TransformPoint(position),WorkspaceState.Models.rotation*new Quaternion(q[0],q[1],q[2],q[3]).normalized);break;
                case "view":
                    float ownerSize=(float?)data["owner_size"]??1;
                    if(!float.IsFinite(ownerSize)||ownerSize<=0)throw new ArgumentException("owner_size must be positive (1 = full size, 0.1 = a tenth)");
                    ParametricModel viewFocus=string.IsNullOrEmpty((string)data["focus_model_id"])?ParametricModel.Selected:Model((string)data["focus_model_id"]);
                    if(Mathf.Abs(ownerSize-1)<.001f)WorkspaceState.FullSize();else if(!WorkspaceState.ShrinkTo(1/ownerSize,viewFocus))throw new InvalidOperationException(AppStatus.Current);
                    result(new{owner_size=WorkspaceState.OwnerSize,magnification=WorkspaceState.ViewScale,status=AppStatus.Current});break;
                case "cad_feature":
                    var panel=CadToolsPanel.Instance;if(panel.Busy)throw new InvalidOperationException("A CAD feature is already running");
                    panel.Settings=data["feature"].ToObject<CadOperationRequest>();panel.Settings.internalThread=(bool?)data["feature"]["internal"]??false;
                    string featureOp=(string)data["feature"]["operation"];
                    if(CadToolsPanel.IsPlaced(featureOp)){panel.Settings.hole_diameter_mm=panel.Settings.diameter_mm;panel.Settings.slot_length_mm=panel.Settings.length_mm;}
                    if(data["world_point_m"]!=null&&data["world_point_m"].Type!=JTokenType.Null)
                    {
                        // Same path as the controller: a world-space surface pick on the part.
                        var normal=Vector(data["world_normal"]);if(normal.sqrMagnitude<.1f)throw new ArgumentException("world_normal must be nonzero");
                        panel.PlaceAt(model,featureOp,Vector(data["world_point_m"]),normal.normalized);
                    }
                    else panel.Apply(featureOp);
                    while(panel.Busy)yield return null;
                    if(!panel.LastSucceeded)throw new InvalidOperationException(panel.LastError??AppStatus.Current);break;
                case "hardware":
                    var before=ParametricModel.Selected;HardwareLibraryPanel.Instance.InsertById((string)data["part_id"]);while(HardwareLibraryPanel.Instance.Busy)yield return null;
                    if(ParametricModel.Selected==before||ParametricModel.Selected?.HardwareId!=(string)data["part_id"])throw new InvalidOperationException(AppStatus.Current);break;
                case "mount":
                    HardwareLibraryPanel.Instance.MountSelected();while(HardwareLibraryPanel.Instance.Busy)yield return null;
                    if(ParametricModel.Selected==model)throw new InvalidOperationException(AppStatus.Current);break;
                case "mate":
                    var a=Model((string)data["moving_id"]);var b=Model((string)data["target_id"]);
                    if(a==b)throw new ArgumentException("Mate needs two different parts");
                    var na=Vector(data["moving_normal"]);var nb=Vector(data["target_normal"]);if(na.sqrMagnitude<.1f||nb.sqrMagnitude<.1f)throw new ArgumentException("Mating normals must be nonzero");
                    string mateKind=(string)data["kind"]??"auto";
                    if(Array.IndexOf(new[]{"auto","planar","revolute","slider","cylindrical"},mateKind)<0)throw new ArgumentException("Unsupported mate kind");
                    AssemblySystem.BeginMate(mateKind);AssemblySystem.Pick(a,Vector(data["moving_point_m"]),na);AssemblySystem.Pick(b,Vector(data["target_point_m"]),nb);
                    if(AssemblySystem.PickingMate)throw new InvalidOperationException(AppStatus.Current);break;
                case "drive":
                    string mode=(string)data["mode"];bool sliderMode=mode=="linear"||mode=="pneumatic";
                    // A part may have several joints (piston: wrist pin and slider); the mode picks one.
                    var link=AssemblySystem.Driven(model,mode);
                    if(link==null)throw new InvalidOperationException(mode=="off"?"Part has no revolute/slider joint":sliderMode?"Linear and air drives need a slider mate on this part (piston in a bore)":"Motor, servo and thrust drives need a revolute mate on this part");
                    float effort=(float)data["effort"];if(mode=="pneumatic"&&(effort<=0||effort>.5f))effort=RobotDrives.AutoBore(model);
                    WorkspaceHistory.Record();link.drive=mode;link.target=(float)data["target"];link.effort=effort;
                    result(new{drive=mode,target=link.target,effort=link.effort,piston_force_n=mode=="pneumatic"?link.target*1000*RobotDrives.PneumaticArea(link):(float?)null});break;
                case "focus_area":
                {
                    var areaId=(string)data["area_id"];var area=string.IsNullOrEmpty(areaId)?FocusArea.Current:FocusArea.Find(areaId);
                    float? radius=data["radius_m"]?.Type==JTokenType.Float||data["radius_m"]?.Type==JTokenType.Integer?(float)data["radius_m"]:(float?)null;
                    switch((string)data["action"])
                    {
                        case "place":area=FocusArea.Place(data["centre_m"]?.Type==JTokenType.Array?Vector(data["centre_m"]):WorkspaceState.Models.InverseTransformPoint(WorkspaceState.WorkSpot()),radius??FocusArea.DefaultRadius);break;
                        case "move":if(area==null)throw new ArgumentException("No such area");area.Centre=Vector(data["centre_m"]);if(radius.HasValue)area.Radius=Mathf.Clamp(radius.Value,FocusArea.MinRadius,FocusArea.MaxRadius);area.MakeCurrent();break;
                        case "resize":if(area==null||!radius.HasValue)throw new ArgumentException("Give area_id (or have a current area) and radius_m");area.Radius=Mathf.Clamp(radius.Value,FocusArea.MinRadius,FocusArea.MaxRadius);area.MakeCurrent();break;
                        case "clear":if(string.IsNullOrEmpty(areaId))FocusArea.Clear();else if(area!=null)area.Remove();else throw new ArgumentException("No such area");area=null;break;
                        default:throw new ArgumentException("Unknown focus_area action");
                    }
                    result(new{status=AppStatus.Current,focus_areas=FocusArea.Describe(),area_id=area?.Id});
                    break;
                }
                case "collision":
                    if(data["shape"]!=null&&data["shape"].Type!=JTokenType.Null)AssemblySystem.SetCollisionShape(model,(string)data["shape"]);
                    if(data["mechanism_contacts"]!=null&&data["mechanism_contacts"].Type!=JTokenType.Null){AssemblySystem.StopSimulation();AssemblySystem.MechanismContacts=(bool)data["mechanism_contacts"];}
                    if(data["solid"]!=null&&data["solid"].Type!=JTokenType.Null&&(bool)data["solid"]!=GrabContact.Enabled)GrabContact.SetEnabled((bool)data["solid"]);
                    result(new{shape=model?.CollisionShape,mechanism_contacts=AssemblySystem.MechanismContacts,solid=GrabContact.Enabled,status=AppStatus.Current});break;
                case "vehicle":
                    string vehicleAction=(string)data["action"];
                    if(vehicleAction=="start"){if(!VehicleControl.Begin())throw new InvalidOperationException(AppStatus.Current);}
                    else if(vehicleAction=="stop")VehicleControl.End();
                    else VehicleControl.SetRemoteInput((float)data["throttle"],(float)data["steer"],(float)data["yaw"],(float)data["pitch"],(float)data["roll"],(float)data["hold_s"]);
                    result(VehicleControl.Report());break;
                case "camera":
                    string viewAction=(string)data["action"];
                    if(viewAction=="stop")CameraFeed.Stop();
                    else if(viewAction=="start")
                    {
                        Vector3? direction=null;var d=data["direction"];
                        if(d!=null&&d.Type==JTokenType.Array)direction=new Vector3((float)d[0],(float)d[1],(float)d[2]);
                        CameraFeed.Begin(model??ParametricModel.Selected,direction);
                    }
                    if(viewAction=="capture")result(new{path=CameraFeed.Capture(),view=CameraFeed.Report()});else result(CameraFeed.Report());break;
                case "anchor":
                    if(AssemblySystem.IsSimulating)throw new InvalidOperationException("Pause physics before changing anchoring or density");
                    WorkspaceHistory.Record();model.IsLocked=(bool)data["locked"];if(data["density_kg_m3"]?.Type!=JTokenType.Null&&data["density_kg_m3"]!=null)model.DensityKgM3=(float)data["density_kg_m3"];break;
                case "couple":
                    if(AssemblySystem.IsSimulating)throw new InvalidOperationException("Pause physics before adding a transmission");
                    var first=Model((string)data["first_id"]);var second=Model((string)data["second_id"]);
                    if(first==second||AssemblySystem.Driven(first,"motor")==null||AssemblySystem.Driven(second,"motor")==null)throw new InvalidOperationException("Select two different revolute shafts");
                    WorkspaceHistory.Record();RobotDrives.AddGear(first.InstanceId,second.InstanceId,(float)data["ratio"]);var definitions=RobotDrives.Capture();var gear=definitions.First(g=>g.a==first.InstanceId&&g.b==second.InstanceId);gear.max_torque=(float)data["max_torque_nm"];RobotDrives.Restore(definitions);break;
                case "physics":
                    switch((string)data["action"]){case "run":if(!AssemblySystem.IsSimulating)AssemblySystem.StartSimulation();if(!AssemblySystem.IsSimulating)throw new InvalidOperationException(AppStatus.Current);break;case "pause":AssemblySystem.StopSimulation();break;case "reset":AssemblySystem.ResetSimulation();break;case "demo":RoboticsPanel.CreateDemo();break;case "record":RobotDrives.ToggleRecording();break;case "gravity_on":case "gravity_off":AssemblySystem.StopSimulation();AssemblySystem.Gravity=(string)data["action"]=="gravity_on";break;}
                    result(new{running=AssemblySystem.IsSimulating,gravity=AssemblySystem.Gravity,mechanism_contacts=AssemblySystem.MechanismContacts,status=AppStatus.Current});break;
                case "workspace":
                    switch((string)data["action"]){case "save":Projects.SaveQuietly();break;case "load":Projects.Reopen();break;case "undo":WorkspaceHistory.Undo();break;case "redo":WorkspaceHistory.Redo();break;case "view_1_to_1":WorkspaceState.ResetView();break;}break;
                case "export":
                    if(!model.IsCurrent)throw new InvalidOperationException("CAD rebuild is pending");
                    if((string)data["format"]=="step"&&!model.IsRemote)throw new InvalidOperationException("Materialize this local/reference model as exact CAD before STEP export");
                    // Wait for the download/write rather than acknowledging a button press.
                    string path=System.IO.Path.Combine(Application.persistentDataPath,"exports",model.InstanceId+"."+(string)data["format"]);System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    if(!model.IsRemote)ParametricVR.IO.ExportManager.ExportStl(model,path);
                    else {byte[] bytes=null;yield return BackendClient.Instance.DownloadExport(model.RemoteId,(string)data["format"],r=>bytes=r);if(bytes==null)throw new InvalidOperationException("Manufacturing export failed");System.IO.File.WriteAllBytes(path,bytes);}
                    result(new{path,bytes=new System.IO.FileInfo(path).Length});break;
                case "analysis":
                    if(!model.IsCurrent)throw new InvalidOperationException("CAD rebuild is pending");
                    var settingsJson=(JObject)data["settings"];
                    var settings=settingsJson.ToObject<EngineeringRequest>();settings.mesh=MeshData.FromMesh(model.GeometryMesh());settings.kind=(string)data["kind"];settings.revision=model.Revision;
                    // A named material supplies E and Poisson unless the caller set them explicitly.
                    if(!string.IsNullOrEmpty(settings.material)){if(settingsJson["young_pa"]==null)settings.young_pa=null;if(settingsJson["poisson"]==null)settings.poisson=null;}
                    EngineeringJob job=null;string analysisError=null;yield return ServiceClient.Call<EngineeringJob>("POST","/analysis",settings,r=>job=r,e=>analysisError=e);
                    if(job==null)throw new InvalidOperationException(analysisError??"Analysis submission failed");result(new{job_id=job.job_id,status=job.status});break;
                case "acquisition":
                    var camera=AcquisitionPanel.Instance;if(camera.Busy)throw new InvalidOperationException("Acquisition is already busy");
                    string cameraAction=(string)data["action"];
                    int capturedBefore=camera.State?.captured_angles?.Length??0;
                    if(cameraAction=="resume"&&!string.IsNullOrEmpty((string)data["session_id"]))camera.ResumeJob((string)data["session_id"]);else camera.Command(cameraAction,(string)data["query"]??"");
                    if(cameraAction=="reconstruct")
                    {
                        while(camera.Busy&&!camera.FabricationSubmitted)yield return null;
                        if(!camera.FabricationSubmitted)throw new InvalidOperationException(AppStatus.Current);
                        result(new{session=camera.State,status=camera.Busy?"fabrication_in_progress":"ready_to_collect",note="Inspect printer state for actual completion; this acknowledges job submission/resume."});break;
                    }
                    while(camera.Busy)yield return null;
                    if(cameraAction!="stop"&&camera.State==null)throw new InvalidOperationException(AppStatus.Current);
                    if(cameraAction=="search"&&camera.State?.search_status!="completed")throw new InvalidOperationException(AppStatus.Current);
                    // Capture returns early when the camera is not ready; report that, not success.
                    if(cameraAction=="capture"&&(camera.State?.captured_angles?.Length??0)<=capturedBefore)throw new InvalidOperationException(AppStatus.Current);
                    if(cameraAction=="resume"&&!string.IsNullOrEmpty((string)data["session_id"])&&camera.State?.session_id!=(string)data["session_id"])throw new InvalidOperationException(AppStatus.Current);
                    result(new{session=camera.State,status=AppStatus.Current,printer_progress=FabricationStation.Instance?.Progress});break;
                case "robotics":
                    if(RoboticsPanel.Instance.Busy)throw new InvalidOperationException("Robotics operation already running");
                    RoboticsPanel.Instance.AICommand((string)data["action"]);while(RoboticsPanel.Instance.Busy)yield return null;
                    result(new{review=RoboticsPanel.Instance.AIReviewState,status=AppStatus.Current});break;
                case "review_motor":
                    RoboticsPanel.Instance.ReviewComponent((int)data["component_index"],(string)data["role"],data["axis"]?.Type==JTokenType.Array?Vector(data["axis"]):(Vector3?)null,data["pivot_m"]?.Type==JTokenType.Array?Vector(data["pivot_m"]):(Vector3?)null);break;
                default:throw new ArgumentException("Unsupported runtime action");
            }
            yield return null;
        }
    }
}
