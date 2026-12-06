using System;
using System.IO;
using System.Linq;
using System.Collections;
using ParametricVR.UI;
using ParametricVR.Net;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ParametricVR.EditorTools
{
    [Serializable] class CutCheckRequest {public MeshData mesh;public BoundaryPlane plane;}
    [Serializable] class CutCheckPart {public string role;public MeshData mesh;}
    [Serializable] class CutCheckResult {public bool can_decouple;public CutCheckPart[] components;}
    [InitializeOnLoad]
    public static class IntegrationChecks
    {
        const string Flag="ParametricVR.IntegrationChecks";
        static IntegrationChecks(){if(SessionState.GetBool(Flag,false))EditorApplication.update+=Check;}
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Flag,true);EditorApplication.EnterPlaymode();
        }
        static void Require(bool value,string description){if(!value)throw new InvalidOperationException(description);}
        static void CheckPrimitiveSurfaces()
        {
            foreach (var template in new[]{"box","cylinder","tube","hex_prism","wine_glass","spur_gear"})
            {
                var generator=LocalTemplates.Create(template);
                var mesh=generator.Generate(generator.CreateDefaultParameters());
                var vertices=mesh.vertices;var triangles=mesh.triangles;double volume=0;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    Require(Vector3.Cross(vertices[triangles[i+1]]-vertices[triangles[i]],vertices[triangles[i+2]]-vertices[triangles[i]]).sqrMagnitude>1e-20f,template+" contains a zero-area triangle");
                    volume+=Vector3.Dot(vertices[triangles[i]],Vector3.Cross(vertices[triangles[i+1]],vertices[triangles[i+2]]))/6.0;
                }
                Require(volume>1e-10,template+" has inverted or zero-volume surface winding");
                var welded=new System.Collections.Generic.Dictionary<Vector3,int>();
                int Id(Vector3 point){if(!welded.TryGetValue(point,out var id)){id=welded.Count;welded.Add(point,id);}return id;}
                var edgeCounts=new System.Collections.Generic.Dictionary<(int,int),int>();
                for(int i=0;i<triangles.Length;i+=3)
                for(int edge=0;edge<3;edge++)
                {
                    int a=Id(vertices[triangles[i+edge]]),b=Id(vertices[triangles[i+(edge+1)%3]]);
                    var key=a<b?(a,b):(b,a);edgeCounts.TryGetValue(key,out int count);edgeCounts[key]=count+1;
                }
                Require(edgeCounts.Values.All(count=>count==2),template+" has an open or nonmanifold surface edge");
                UnityEngine.Object.Destroy(mesh);
                var export=ParametricModel.CreateLocal(template,Vector3.zero);
                ParametricVR.IO.ExportManager.ExportSelectedStl();
                export.gameObject.SetActive(false);UnityEngine.Object.Destroy(export.gameObject);
            }
            var box=ParametricModel.CreateLocal("box",new Vector3(-2,1,.7f));
            box.transform.rotation=Quaternion.Euler(23,51,17);
            Physics.SyncTransforms();
            var collider=box.GetComponent<MeshCollider>();var bounds=box.GeometryMesh().bounds;
            foreach(var direction in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
            {
                var surface=bounds.center+Vector3.Scale(bounds.extents,direction);
                var worldSurface=box.transform.TransformPoint(surface);var normal=box.transform.TransformDirection(direction);
                Require(collider.Raycast(new Ray(worldSurface+normal*.04f,-normal),out var hit,.14f),"Near ray missed box surface "+direction);
                Require(Vector3.Distance(hit.point,worldSurface)<1e-5f&&Vector3.Dot(hit.normal,normal)>.999f,"Near ray hit the opposite box surface "+direction);
            }
            var tube=ParametricModel.CreateLocal("tube",new Vector3(-3,1,.7f));Physics.SyncTransforms();
            var tubeMesh=tube.GeometryMesh();float inner=tube.Params.Meters("inner_diameter")*.5f;
            var origin=tube.transform.TransformPoint(new Vector3(0,tubeMesh.bounds.center.y,0));
            Require(tube.GetComponent<MeshCollider>().Raycast(new Ray(origin,Vector3.right),out var bore,.2f),"Bore ray missed inner tube wall");
            Require(Mathf.Abs(bore.distance-inner)<1e-5f&&bore.normal.x<-.99f,"Tube bore normal or first-hit surface is inverted");
            box.gameObject.SetActive(false);tube.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(box.gameObject);UnityEngine.Object.Destroy(tube.gameObject);
            Debug.Log("PRIMITIVE_SURFACES_PASSED: six positive volumes, six oblique first-surface hits and inner bore normal");
        }
        static void RequireFiniteBodies()
        {
            foreach(var body in UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
                Require(float.IsFinite(body.position.sqrMagnitude)&&float.IsFinite(body.angularVelocity.sqrMagnitude)&&float.IsFinite(body.linearVelocity.sqrMagnitude),"Non-finite physical state in "+body.name);
        }
        static void Check()
        {
            if(!EditorApplication.isPlaying||Time.frameCount<4)return;
            EditorApplication.update-=Check;SessionState.SetBool(Flag,false);
            var app=new GameObject("App").AddComponent<AppBootstrap>();
            app.StartCoroutine(Guard(Suite()));
        }
        static IEnumerator Guard(IEnumerator suite)
        {
            while(true)
            {
                bool next;
                try{next=suite.MoveNext();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);yield break;}
                if(!next)break;yield return suite.Current;
            }
            EditorApplication.Exit(0);
        }
        static IEnumerator Suite()
        {
                CheckPrimitiveSurfaces();
                yield return null;
                ControllerToolbelt.Instance.Activate(WorkshopTool.PushPull);Require(DirectEditHandles.Enabled,"Quick tools did not enter edit mode");
                ControllerToolbelt.Instance.Activate(WorkshopTool.Select);Require(!DirectEditHandles.Enabled&&!AssemblySystem.PickingMate,"Quick tools left a conflicting interaction mode active");
                var station=FabricationStation.Instance;Require(station!=null,"Fabrication station missing");
                var pickup=station.OutputPosition;station.Begin("Validation job");station.Report(50,"Validation job");
                Require(station.Busy&&station.Progress==50,"Fabrication progress did not track the job");
                WorkspaceState.Models.localScale=Vector3.one*3;Require(Vector3.Distance(station.OutputPosition,pickup)<1e-6f,"View magnification moved the room-fixed fabrication station");WorkspaceState.ResetView();
                station.Complete("Validation part");Require(!station.Busy&&station.Progress==100,"Fabrication completion did not become ready");
                var box=ParametricModel.CreateLocal("box",new Vector3(0,1,.7f));
                box.transform.rotation=Quaternion.Euler(23,51,17);
                var parameter=box.Params.Get("width");double before=parameter.value;
                var control=new GameObject("Test grip").AddComponent<DirectDimensionHandle>();
                control.Init(box,parameter,Vector3.right);control.OnDragStart(box.transform.position);
                control.ApplyWorldDisplacement(box.transform.TransformVector(Vector3.right*.01f));control.OnDragEnd();
                Require(Math.Abs(parameter.value-before-10)<.001,"Oblique push/pull must edit millimeters in the model frame");
                var face=box.gameObject.AddComponent<FacePushPull>();
                float previousWidth=box.GeometryMesh().bounds.size.x;
                Require(face.Begin(box.transform.position,box.transform.right),"Planar surface should resolve width");
                face.ApplyDisplacement(box.transform.TransformVector(Vector3.right*.005f));face.OnDragEnd();
                Require(Math.Abs(box.GeometryMesh().bounds.size.x-previousWidth-.005f)<.00001f,"Face push/pull did not edit the real mesh");
                yield return null;
                var panel=UnityEngine.Object.FindFirstObjectByType<ParameterPanel>();
                Require(panel.GetComponentsInChildren<TextMesh>(true).Any(t=>t.text==UnitsUtil.Format(parameter.value,parameter.unit)),"Direct edit left parameter panel labels stale");
                Require(!ParameterPanel.AdvancedVisible,"Legacy parameter box should be optional, not the primary edit UI");
                Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Dimension value width"),"New part did not display its on-part dimension values");
                box.Select();Require(ParametricVR.Voice.VoiceCommands.TryExecute("set width to two inches"),"Voice dimension command was not handled");
                Require(Math.Abs(box.Params.Value("width")-50.8)<.00001,"Spoken dimension did not convert inches to millimeters");
                DimensionInput.Open(box,"height");yield return null;
                var keypad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();
                keypad.Append("4");keypad.Append("2");keypad.Submit();yield return null;
                Require(Math.Abs(box.Params.Value("height")-42)<.00001,"VR dimension numpad did not update the real CAD parameter");
                Require(!DimensionInput.TryApply(box,"width","NaN",out _)&&!DimensionInput.TryApply(box,"width","999999 mm",out _),"Dimension input accepted invalid or out-of-range values");
                string originalUnits=DisplayUnits.LengthUnit;double originalWidth=box.Params.Value("width");float physicalWidth=box.GeometryMesh().bounds.size.x;
                DisplayUnits.Set("imperial");yield return null;
                Require(Math.Abs(box.Params.Value("width")-originalWidth)<1e-10&&Math.Abs(box.GeometryMesh().bounds.size.x-physicalWidth)<1e-8,"Switching unit systems rescaled the part");
                Require(UnitsUtil.Format(25.4,"mm")=="1\"","Imperial annotation did not convert millimeters to inches");
                DimensionInput.Focus(box,"width");Require(ThumbstickDimensionEditor.Nudge(box,"width",1,false),"Fine imperial thumbstick step failed");
                Require(Math.Abs(box.Params.Value("width")-originalWidth-25.4/64)<1e-8,"Fine imperial step did not use 1/64 inch");
                double beforeCoarse=box.Params.Value("width");Require(ThumbstickDimensionEditor.Nudge(box,"width",-1,true),"Coarse imperial thumbstick step failed");
                Require(Math.Abs(box.Params.Value("width")-beforeCoarse+25.4/16)<1e-8,"Coarse imperial step did not use 1/16 inch");
                DisplayUnits.Set("metric");double beforeMetric=box.Params.Value("width");ThumbstickDimensionEditor.Nudge(box,"width",1,false);
                Require(Math.Abs(box.Params.Value("width")-beforeMetric-.1)<1e-8,"Fine metric step was not 0.1 mm");
                ThumbstickDimensionEditor.Cycle(box,1);Require(DimensionInput.FocusedParameter=="depth","Thumbstick horizontal input did not cycle dimension focus");
                DisplayUnits.Set(originalUnits);Debug.Log("DIMENSION_INPUT_PASSED: spatial values, voice, VR numpad, metric/inch invariance, fine/coarse thumbstick steps and focus cycling");
                float width=box.GeometryMesh().bounds.size.x;
                WorkspaceState.Models.localScale=Vector3.one*3;
                Require(Mathf.Abs(box.GeometryMesh().bounds.size.x-width)<1e-6f,"View scaling changed manufacturing geometry");
                WorkspaceState.ResetView();
                var pin=ParametricModel.CreateLocal("cylinder",new Vector3(.1f,1,.7f));pin.SetParameter("diameter",6.35);
                var tube=ParametricModel.CreateLocal("tube",new Vector3(.2f,1,.7f));tube.SetParameter("inner_diameter",6.477);
                tube.transform.rotation=Quaternion.Euler(44,19,38);
                AssemblySystem.BeginMate();AssemblySystem.Pick(pin,pin.transform.position,pin.transform.right);
                AssemblySystem.Pick(tube,tube.transform.position,tube.transform.right);
                Require(AssemblySystem.Capture().Length==1&&AssemblySystem.Capture()[0].kind=="cylindrical","Pin/bore geometry must infer a cylindrical mate");
                Require(Vector3.Cross(pin.transform.up,tube.transform.up).magnitude<.001f,"Mate axes did not align in an oblique assembly");
                var snapshot=WorkspaceState.Capture();
                Require(snapshot.models.Length==3,"Workspace snapshot omitted a part");
                Require(snapshot.mates.Length==1,"Workspace snapshot omitted mates");
                bool rejected=false;
                try{WorkspaceState.Restore(new WorkspaceSnapshot{models=new[]{snapshot.models[0],snapshot.models[0]}});}catch(InvalidDataException){rejected=true;}
                Require(rejected&&UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length==3,"Invalid workspace replaced the active design");
                WorkspaceHistory.Record();pin.SetParameter("height",80);WorkspaceHistory.Undo();
                var restored=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                Require(restored.Length==3,"Undo did not restore the scene");
                Require(AssemblySystem.Capture().Length==1,"Undo did not restore the mate");
                var mesh=MeshData.FromMesh(restored[0].GeometryMesh());
                Require(mesh.vertices.Length>0&&mesh.triangles.Length>0,"Analysis geometry missing");
                var reference=new GameObject("Test unscaled import").AddComponent<ParametricModel>();
                reference.SetImportedMesh(mesh.ToMesh());reference.CalibrateHeight(80);
                Require(reference.ScaleCalibrated&&Mathf.Abs(reference.GeometryMesh().bounds.size.y-.08f)<1e-5f,"Reference calibration did not change physical mesh dimensions");
                reference.gameObject.SetActive(false);UnityEngine.Object.Destroy(reference.gameObject);
                yield return null;
                RoboticsPanel.CreateDemo();yield return null;
                AssemblySystem.StartSimulation();
                Require(AssemblySystem.IsSimulating,"Robot testbed failed to enter physics");
                var motor=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo motor output");
                var gear=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo geared output");
                var hingeA=motor.GetComponent<HingeJoint>();var hingeB=gear.GetComponent<HingeJoint>();
                Require(hingeA!=null&&hingeB!=null,"Rotary joints not built");
                var oldMode=Physics.simulationMode;Physics.simulationMode=SimulationMode.Script;
                RobotDrives.ToggleRecording();
                for(int i=0;i<400;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                RobotDrives.EndRecording();
                string telemetry=Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"robot-motion-*.csv").OrderByDescending(File.GetLastWriteTimeUtc).First();
                var rows=File.ReadAllLines(telemetry);Require(rows.Length>10&&rows[0].Contains("reaction_fx_n")&&rows[1].Split(',').Length==15,"Motion/reaction CSV was not exported correctly");
                Debug.Log($"ROBOT_MEASURE: motor {hingeA.velocity/6} rpm, gear {hingeB.velocity/6} rpm; world {motor.GetComponent<Rigidbody>().angularVelocity}, {gear.GetComponent<Rigidbody>().angularVelocity}; angles {hingeA.angle}, {hingeB.angle}");
                Require(Mathf.Abs(hingeA.velocity)>10,"Motor did not drive its rotor through physics");
                Require(hingeA.velocity*hingeB.velocity<0,"External gear coupling did not transfer counter-rotation");
                Require(Mathf.Abs(hingeB.velocity/hingeA.velocity+.5f)<.2f,"Gear ratio not within preview tolerance");
                var blocked=gear.gameObject.AddComponent<FixedJoint>();blocked.connectedBody=hingeB.connectedBody;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Debug.Log($"STALL_MEASURE: motor {hingeA.velocity/6} rpm, gear {hingeB.velocity/6} rpm");
                Require(Mathf.Abs(hingeA.velocity)<5,"Finite-effort motor did not stall against the blocked gear output");
                UnityEngine.Object.Destroy(blocked);yield return null;
                var drive=AssemblySystem.Driven(motor);drive.drive="servo";drive.target=45;
                for(int i=0;i<500;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Debug.Log($"SERVO_MEASURE: {hingeA.angle} degrees");
                Require(Mathf.Abs(Mathf.DeltaAngle(hingeA.angle,45))<4,"Finite-effort servo did not reach its position target");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<300;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Require(Mathf.Abs(Mathf.DeltaAngle(RobotDrives.Position(drive),45))<4,"Servo zero drifted after pause/resume");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                var mount=ParametricModel.CreateLocal("box",new Vector3(.3f,1,.7f));mount.IsLocked=true;
                var slider=ParametricModel.CreateLocal("box",mount.transform.position);
                AssemblySystem.AddLink(new MateData{a=slider.InstanceId,b=mount.InstanceId,kind="slider",axisA=Vector3.right,axisB=Vector3.right,
                    anchorA=Vector3.zero,anchorB=Vector3.zero,drive="linear",stroke=.04f,target=.01f,effort=2});
                AssemblySystem.StartSimulation();Require(AssemblySystem.IsSimulating,"Linear actuator scene failed to start");
                Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<400;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                float travel=mount.transform.InverseTransformPoint(slider.transform.position).x;
                Debug.Log($"LINEAR_MEASURE: {travel} m");
                Require(Mathf.Abs(travel-.01f)<.003f,"Linear actuator did not reach its target in the joint frame");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                travel=mount.transform.InverseTransformPoint(slider.transform.position).x;
                Require(Mathf.Abs(travel-.01f)<.003f,"Linear actuator zero drifted after pause/resume");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                // A balance-constrained chassis isolates ground traction from steering.
                var carriage=ParametricModel.CreateLocal("box",new Vector3(.6f,.02f,.3f));carriage.SetParameter("width",10);carriage.SetParameter("height",10);carriage.SetParameter("depth",10);
                var wheel=ParametricModel.CreateLocal("cylinder",carriage.transform.position-Vector3.right*.005f);wheel.SetParameter("diameter",40);wheel.SetParameter("height",10);wheel.transform.rotation=Quaternion.Euler(0,0,-90);
                AssemblySystem.AddLink(new MateData{a=wheel.InstanceId,b=carriage.InstanceId,kind="revolute",anchorA=new Vector3(0,.005f,0),anchorB=Vector3.zero,axisA=Vector3.up,axisB=Vector3.right,drive="motor",target=30,effort=.002f});
                AssemblySystem.Gravity=true;AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                carriage.GetComponent<Rigidbody>().constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionX;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                float distance=carriage.transform.position.z-.3f;
                Debug.Log($"TRACTION_MEASURE: chassis moved {distance} m, chassis {carriage.transform.position.ToString("F6")}, wheel {wheel.transform.position.ToString("F6")}, angular velocity {wheel.GetComponent<Rigidbody>().angularVelocity}, hinge {wheel.GetComponent<HingeJoint>().angle} deg, {wheel.GetComponent<HingeJoint>().velocity} deg/s");
                Require(Mathf.Abs(distance)>.002f,"Driven wheel did not transfer ground-contact traction");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;AssemblySystem.Gravity=false;yield return null;
                var robotSnapshot=WorkspaceState.Capture();var encoded=JsonUtility.ToJson(robotSnapshot);
                var decoded=JsonUtility.FromJson<WorkspaceSnapshot>(encoded);
                Require(decoded.mates.Any(m=>m.drive=="servo")&&decoded.mates.Any(m=>m.drive=="linear")&&decoded.gears.Length>0,"Workspace omitted robotic drive/transmission state");
                string backend=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_BACKEND");
                if(!string.IsNullOrEmpty(backend))
                {
                    BackendClient.Instance.baseUrl=backend;
                    HardwareLibraryPanel.Instance.Show();yield return null;
                    var libraryFields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                    var catalogField=typeof(HardwareLibraryPanel).GetField("_parts",libraryFields);
                    for(int i=0;i<300&&((HardwarePart[])catalogField.GetValue(HardwareLibraryPanel.Instance)).Length==0;i++)yield return new WaitForSeconds(.1f);
                    Require(((HardwarePart[])catalogField.GetValue(HardwareLibraryPanel.Instance)).Length>=12,"Hardware library did not load its supplier catalog");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Insert part").OnPointerClick(Vector3.zero);
                    for(int i=0;i<300&&(ParametricModel.Selected==null||string.IsNullOrEmpty(ParametricModel.Selected.HardwareId));i++)yield return new WaitForSeconds(.1f);
                    var hardware=ParametricModel.Selected;Require(hardware!=null&&!string.IsNullOrEmpty(hardware.HardwareId)&&hardware.ScaleCalibrated,"Supplier part insertion lost its identity or physical units");
                    Require(hardware.GetWorldBounds().size.magnitude<.3f,"Supplier part imported at the wrong scale");
                    string hardwareId=hardware.HardwareId;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Make strap mount").OnPointerClick(Vector3.zero);
                    for(int i=0;i<400&&(ParametricModel.Selected==hardware||ParametricModel.Selected==null||!ParametricModel.Selected.DisplayName.Contains("strap mount"));i++)yield return new WaitForSeconds(.1f);
                    Require(ParametricModel.Selected!=hardware&&ParametricModel.Selected.IsRemote&&ParametricModel.Selected.DisplayName.Contains("strap mount"),"Hardware mount UI failed to produce editable CAD");
                    var plate=ParametricModel.Selected;
                    int renderedTriangles=plate.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh!=null).Sum(f=>f.sharedMesh.triangles.Length);
                    Require(plate.GeometryMesh().triangles.Length==renderedTriangles,"Multi-primitive CAD import lost faces in its manufacturing/physics mesh");
                    var hardwareSnapshot=JsonUtility.FromJson<WorkspaceSnapshot>(JsonUtility.ToJson(WorkspaceState.Capture()));
                    Require(hardwareSnapshot.models.Any(m=>m.hardware==hardwareId),"Workspace serialization lost hardware identity");
                    PanelDock.CloseAll();
                    string acquisition=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_ACQUISITION");
                    if(!string.IsNullOrEmpty(acquisition))
                    {
                        AcquisitionState acquisitionState=null;
                        yield return ServiceClient.Call<AcquisitionState>("GET","/acquisition/"+acquisition,null,r=>acquisitionState=r);
                        Require(acquisitionState!=null,"Saved provider test acquisition could not be resumed");
                        typeof(AcquisitionPanel).GetField("_session",libraryFields).SetValue(AcquisitionPanel.Instance,acquisitionState);
                        AcquisitionPanel.Instance.Toggle();yield return null;
                        var existingModels=new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
                        UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Reject matches & generate").OnPointerClick(Vector3.zero);
                        for(int i=0;i<600&&(station.Busy||station.Progress!=100);i++)yield return new WaitForSeconds(.1f);
                        Require(!station.Busy&&station.Progress==100,"Completed Meshy job did not arrive at the fabrication station");
                        // Arriving results no longer steal an existing selection, so find the new part by provenance.
                        var fabricated=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>!existingModels.Contains(m)&&m.Provenance!=null&&m.Provenance.Contains("Meshy"));
                        Require(fabricated!=null&&fabricated.Provenance.Contains("Meshy")&&!fabricated.ScaleCalibrated,"Fabrication pickup lost its provenance or claimed unverified dimensions");
                        var pickupSize=fabricated.GetWorldBounds().size;
                        Require(pickupSize.x<=.2701f&&pickupSize.y<=.1801f&&pickupSize.z<=.2301f,"Fabrication pickup preview does not fit the printer");
                        Require(Vector3.Distance(fabricated.GetWorldBounds().center,station.OutputPosition)<.2f,"Fabricated model spawned away from the printer");
                        var sessionField=typeof(AcquisitionPanel).GetField("_session",libraryFields);
                        sessionField.SetValue(AcquisitionPanel.Instance,null);AcquisitionPanel.Instance.ResumeLastJob();
                        for(int i=0;i<100&&sessionField.GetValue(AcquisitionPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                        Require(((AcquisitionState)sessionField.GetValue(AcquisitionPanel.Instance))?.session_id==acquisition,"Saved acquisition could not be restored after losing client session state");
                        PanelDock.CloseAll();
                        Debug.Log("FABRICATION_STATION_PASSED: resumed real Meshy result, fitted uncalibrated pickup, progress, recovery and completion");
                    }
                    Debug.Log("HARDWARE_LIBRARY_PASSED: catalog, supplier model scale, editable strap mount and persisted identity");
                    yield return BackendClient.Instance.GenerateFromPrompt("washer");
                    var remote=ParametricModel.Selected;
                    Require(remote!=null&&remote.IsRemote,"Unity-to-backend CAD generation did not produce a model");
                    var remoteSize=remote.GeometryMesh().bounds.size;
                    Require(Mathf.Max(remoteSize.x,remoteSize.y,remoteSize.z)<.1f,"Backend GLB arrived at the wrong scale");
                    remote.SetParameter("outer_diameter",25);
                    for(int i=0;i<300&&!remote.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(remote.IsCurrent,"Live parametric regeneration did not complete");
                    remoteSize=remote.GeometryMesh().bounds.size;
                    Require(Mathf.Abs(Mathf.Max(remoteSize.x,remoteSize.y,remoteSize.z)-.025f)<.0001f,"Regenerated mesh did not preserve millimeter dimensions");
                    var analysis=new EngineeringRequest{kind="fea",mesh=MeshData.FromMesh(slider.GeometryMesh()),revision=slider.Revision,resolution=4};
                    EngineeringJob job=null;bool error=false;
                    yield return ServiceClient.Call<EngineeringJob>("POST","/analysis",analysis,r=>job=r,e=>error=true);
                    Require(!error&&job!=null,"Unity analysis submission failed");
                    for(int i=0;i<150;i++)
                    {
                        yield return new WaitForSeconds(.1f);
                        yield return ServiceClient.Call<EngineeringJob>("GET","/jobs/"+job.job_id,null,r=>job=r,e=>error=true);
                        Require(!error,"Unity analysis polling failed");if(job.status=="completed"||job.status=="failed")break;
                    }
                    Require(job.status=="completed"&&job.result.stress.Length>0&&job.result.strain.Length>0,"Unity did not receive stress and strain fields");
                    CutCheckResult cut=null;
                    yield return ServiceClient.Call<CutCheckResult>("POST","/robotics/split",new CutCheckRequest{mesh=MeshData.FromMesh(slider.GeometryMesh()),plane=new BoundaryPlane{point=new[]{0f,.015f,0f},normal=new[]{0f,1f,0f}}},r=>cut=r,e=>error=true);
                    Require(!error&&cut!=null&&cut.can_decouple&&cut.components.Length==2&&cut.components.All(c=>c.mesh.vertices.Length>0),"Live plane-cut workflow failed");
                    slider.Select();EngineeringPanel.Instance.Toggle();yield return null;
                    var runButton=UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Run stress/strain");runButton.OnPointerClick(Vector3.zero);
                    var field=typeof(EngineeringPanel).GetField("_result",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    for(int i=0;i<200&&field.GetValue(EngineeringPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    Require(field.GetValue(EngineeringPanel.Instance)!=null,"Engineering palette did not complete its real UI analysis path");
                    var saveStarted=DateTime.UtcNow.AddSeconds(-1);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Save analysis").OnPointerClick(Vector3.zero);
                    // Files left by earlier runs must not satisfy this check.
                    Require(Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"analysis-*.json").Any(f=>File.GetLastWriteTimeUtc(f)>=saveStarted),"Analysis fields/settings were not exported from the UI");
                    var privateFields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                    var settings=(EngineeringRequest)typeof(EngineeringPanel).GetField("_settings",privateFields).GetValue(EngineeringPanel.Instance);
                    settings.resolution=4;settings.iterations=100;
                    var jobField=typeof(EngineeringPanel).GetField("_jobId",privateFields);
                    string completedJob=(string)jobField.GetValue(EngineeringPanel.Instance);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Run fluid flow").OnPointerClick(Vector3.zero);
                    yield return new WaitForSeconds(.3f);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Save analysis").OnPointerClick(Vector3.zero);
                    var savedPath=Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"analysis-*.json").OrderByDescending(File.GetLastWriteTimeUtc).First();
                    var saved=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(savedPath));
                    Require((string)saved["job_id"]==completedJob&&(string)saved["result"]["kind"]=="fea","Pending analysis relabeled the previous result with its new job ID");
                    for(int i=0;i<300&&((EngineeringResult)field.GetValue(EngineeringPanel.Instance)).kind!="cfd";i++)yield return new WaitForSeconds(.1f);
                    var flow=(EngineeringResult)field.GetValue(EngineeringPanel.Instance);
                    Require(flow.kind=="cfd"&&flow.scalar_unit=="m/s"&&flow.scalars.Length>0&&flow.scalars.All(float.IsFinite)&&flow.pressure_pa.All(float.IsFinite),"Fluid-flow UI did not deliver finite velocity/pressure fields");
                    slider.SetParameter("height",slider.Params.Get("height").value+1);yield return null;
                    Require((GameObject)typeof(EngineeringPanel).GetField("_overlay",privateFields).GetValue(EngineeringPanel.Instance)==null,"Geometry edit left a stale analysis overlay visible");
                    EngineeringPanel.Instance.Toggle();
                    // The actual motor-import UI receives one flattened static mesh,
                    // with no CAD parameters or supplied kinematic metadata.
                    var housingGenerator=LocalTemplates.Create("tube");var housingParameters=housingGenerator.CreateDefaultParameters();
                    var shaftGenerator=LocalTemplates.Create("cylinder");var shaftParameters=shaftGenerator.CreateDefaultParameters();shaftParameters.Get("diameter").value=6;shaftParameters.Get("height").value=70;
                    var staticMesh=new Mesh();staticMesh.CombineMeshes(new[]{new CombineInstance{mesh=housingGenerator.Generate(housingParameters),transform=Matrix4x4.identity},
                        new CombineInstance{mesh=shaftGenerator.Generate(shaftParameters),transform=Matrix4x4.Translate(new Vector3(0,-.01f,0))}},true,true);
                    var imported=new GameObject("Flattened static motor mesh").AddComponent<ParametricModel>();imported.transform.SetParent(WorkspaceState.Models,false);imported.transform.position=new Vector3(-.25f,1.1f,.7f);imported.SetImportedMesh(staticMesh);imported.Select();
                    RoboticsPanel.Instance.Toggle();yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Infer motor parts").OnPointerClick(Vector3.zero);
                    var partsField=typeof(RoboticsPanel).GetField("_parts",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    for(int i=0;i<200&&partsField.GetValue(RoboticsPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    Require(partsField.GetValue(RoboticsPanel.Instance)!=null,"Static motor decomposition UI did not receive a result");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Apply reviewed split").OnPointerClick(Vector3.zero);yield return null;
                    var rotor=ParametricModel.Selected;
                    Require(rotor!=null&&rotor.ComponentRole=="rotor"&&rotor.Params.parameters.Count==0&&AssemblySystem.Driven(rotor)!=null,"Reviewed static motor did not become an articulated rotor");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Rotary motor").OnPointerClick(Vector3.zero);
                    AssemblySystem.StartSimulation();Require(AssemblySystem.IsSimulating,"Static motor physics did not start; inspect the physics status warning");Physics.simulationMode=SimulationMode.Script;
                    for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                    Require(rotor.GetComponent<Rigidbody>().angularVelocity.magnitude>1&&float.IsFinite(RobotDrives.Position(AssemblySystem.Driven(rotor))),"Decoupled imported rotor did not spin through physics");
                    AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;RoboticsPanel.Instance.Toggle();yield return null;
                    Debug.Log("LIVE_BACKEND_INTEGRATION_PASSED: CAD generation/GLB/regeneration, FEA and CFD UI fields, analysis export association/stale-overlay recovery, capped static motor split and actuation");
                    // Native feature palette, not a separate test-only CAD path.
                    var finishPart=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,.7f));
                    CadToolsPanel.Instance.Toggle();yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Round edges").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    Require(CadToolsPanel.Instance.LastSucceeded&&ParametricModel.Selected.IsRemote,"Native rounding palette failed exact-solid conversion/feature application");
                    CadToolsPanel.Instance.Settings.plane="YZ";CadToolsPanel.Instance.Settings.offset_mm=50;CadToolsPanel.Instance.Settings.linked=true;CadToolsPanel.Instance.Apply("mirror");
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    Require(CadToolsPanel.Instance.LastSucceeded,"Linked symmetry UI operation failed");
                    var symmetric=ParametricModel.Selected;symmetric.SetParameter("width",30);
                    for(int i=0;i<1200&&!symmetric.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(symmetric.IsCurrent&&Mathf.Abs(symmetric.GeometryMesh().bounds.center.x-.05f)<.0001f&&Mathf.Abs(symmetric.GeometryMesh().bounds.size.x-.13f)<.0001f,"Source edit broke linked mirror symmetry");
                    CadToolsPanel.Instance.DisableSymmetry();
                    for(int i=0;i<1200&&!symmetric.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(symmetric.IsCurrent&&Mathf.Abs(symmetric.GeometryMesh().bounds.size.x-.03f)<.0001f,"Disabling linked symmetry did not restore the unmirrored source");
                    string aiSnapshot=Newtonsoft.Json.JsonConvert.SerializeObject(UnityEngine.Object.FindFirstObjectByType<WorkshopAIControl>().Snapshot());
                    Require(aiSnapshot.Contains(symmetric.InstanceId)&&aiSnapshot.Contains("printer"),"MCP runtime snapshot omitted models or fabrication state");
                    PanelDock.CloseAll();Debug.Log("CAD_FEATURE_UI_PASSED: exact rounding, linked plane symmetry, source edit, disable, serializable AI snapshot");
                }
                var focus=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo motor output");
                var pivot=focus.transform.position;WorkspaceState.Models.localScale=Vector3.one*3;
                WorkspaceState.Models.position=pivot-pivot*3;focus.Select();yield return null;
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var camera=Camera.main;var texture=new RenderTexture(1440,1000,24);camera.targetTexture=texture;camera.Render();
                    var previous=RenderTexture.active;RenderTexture.active=texture;var image=new Texture2D(1440,1000,TextureFormat.RGB24,false);
                    image.ReadPixels(new Rect(0,0,1440,1000),0,0);image.Apply();
                    File.WriteAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath,"../../workbench-preview.png")),image.EncodeToPNG());
                    camera.targetTexture=null;RenderTexture.active=previous;UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(image);
                }
                var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../unity-check-results.txt"));
                File.WriteAllText(path,"PASS: oblique dimension and face push/pull, view-scale invariance, geometric cylindrical mating, snapshot/undo, invalid workspace recovery, reference scale calibration, analysis mesh, physics motor/gear/crank, blocked-output stall, servo and actuator pause/resume, ground-contact wheel traction, motion/reaction CSV, robotic workspace serialization, live CAD/FEA/capped split, analysis UI/JSON export and static motor review/actuation UI (when backend configured)\n");
                Debug.Log("PARAMETRIC_VR_INTEGRATION_CHECKS_PASSED");
        }
    }
}
