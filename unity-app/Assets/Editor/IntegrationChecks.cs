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
        static Bounds ShrinkBounds(Bounds b,float by){b.Expand(-2*by);return b;}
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
                float half=(float)(before*.0005);var leftFace=box.transform.TransformPoint(Vector3.left*half);
                control.Init(box,parameter,Vector3.right,-half,half,true,true,false,false);
                control.DragTo(box.transform.TransformPoint(Vector3.right*half),box.transform.TransformPoint(Vector3.right*(half+.01f)));
                Require(Math.Abs(parameter.value-before-10)<.001,"Oblique push/pull must edit millimeters in the model frame");
                Require(Vector3.Distance(box.transform.TransformPoint(Vector3.left*(float)(parameter.value*.0005)),leftFace)<1e-5f,"Pulling one end grip must leave the opposite face in place");
                UnityEngine.Object.DestroyImmediate(control.gameObject);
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
                Require(AssemblySystem.Capture().Length==1&&(AssemblySystem.Capture()[0].kind=="revolute"||AssemblySystem.Capture()[0].kind=="slider"),"Pin/bore geometry must infer a turning or sliding mate (got "+(AssemblySystem.Capture().Length>0?AssemblySystem.Capture()[0].kind:"none")+")");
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
                // ---- Inspect tools (no backend): measure with face gap and corner snap, clash check, exploded view.
                {
                    float viewScale=WorkspaceState.ViewScale;
                    var near=ParametricModel.CreateLocal("box",new Vector3(3.2f,1,.7f));var far=ParametricModel.CreateLocal("box",new Vector3(3.4f,1,.7f));Physics.SyncTransforms();
                    var nb=near.GetWorldBounds();var fb=far.GetWorldBounds();
                    MeasureTool.Begin();
                    MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.center.y,nb.center.z),Vector3.right);MeasureTool.TryPick(far,new Vector3(fb.min.x,fb.center.y,fb.center.z),Vector3.left);
                    float gap=(fb.min.x-nb.max.x)/viewScale*1000;
                    Require(MeasureTool.Last!=null&&Mathf.Abs(MeasureTool.Last.DistanceMm-gap)<.05f&&MeasureTool.Last.Describe().Contains("apart"),"Measure between parallel faces is wrong");
                    float off=.002f*viewScale;
                    MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.max.y-off,nb.max.z-off),Vector3.right);MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.min.y+off,nb.max.z-off),Vector3.right);
                    Require(MeasureTool.RulerCount==2&&Mathf.Abs(MeasureTool.Last.DistanceMm-nb.size.y/viewScale*1000)<.05f,"Measure did not snap to the box corners (got "+MeasureTool.Last.DistanceMm+" mm)");
                    MeasureTool.Clear();MeasureTool.Cancel();Require(MeasureTool.RulerCount==0,"Rulers did not clear");
                    var pair=new[]{near,far};
                    far.transform.position+=Vector3.right*(nb.max.x-fb.min.x);Physics.SyncTransforms();
                    yield return ClashCheck.Check(pair);Require(ClashCheck.Last.Count==0,"Flush contact was reported as a clash");
                    far.transform.position-=Vector3.right*.01f*viewScale;Physics.SyncTransforms();
                    yield return ClashCheck.Check(pair);
                    Require(ClashCheck.Last.Count==1&&!ClashCheck.Last[0].expected&&ClashCheck.Last[0].depthMm>1,"A 10 mm overlap was not reported as a clash");
                    far.transform.position+=Vector3.right*.05f*viewScale;Physics.SyncTransforms();
                    var homeNear=near.transform.position;var homeFar=far.transform.position;
                    ExplodeView.Explode();Require(ExplodeView.Exploded,"Exploded view did not start");
                    yield return new WaitForSecondsRealtime(.7f);
                    Require(Vector3.Distance(near.transform.position,far.transform.position)>Vector3.Distance(homeNear,homeFar)+.01f,"Exploded view did not move parts apart");
                    ExplodeView.Collapse();yield return new WaitForSecondsRealtime(.7f);
                    Require(!ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f&&Vector3.Distance(far.transform.position,homeFar)<1e-4f,"Collapsing the exploded view did not restore positions");
                    // Two-hand explode (V14): the gesture's amount moves parts in proportion, is kept when let go wide, and snaps shut when let go nearly closed.
                    Require(ExplodeView.BeginGesture()&&ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f,"The explode gesture moved parts before the hands spread");
                    ExplodeView.SetAmount(1);var fullSpread=Vector3.Distance(near.transform.position,far.transform.position);ExplodeView.SetAmount(.5f);
                    float halfSpread=Vector3.Distance(near.transform.position,far.transform.position),homeSpread=Vector3.Distance(homeNear,homeFar);
                    Require(Mathf.Abs(halfSpread-(homeSpread+fullSpread)*.5f)<.002f*viewScale&&fullSpread>homeSpread+.01f,"Explode gesture spread was not proportional to the hands");
                    ExplodeView.EndGesture();Require(ExplodeView.Exploded&&Mathf.Abs(ExplodeView.Amount-.5f)<1e-4f,"Letting go of a wide explode gesture did not keep it");
                    Require(ExplodeView.BeginGesture()&&Mathf.Abs(ExplodeView.Amount-.5f)<1e-4f,"A second explode gesture did not continue from the current spread");
                    ExplodeView.SetAmount(.05f);ExplodeView.EndGesture();
                    Require(!ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f&&Vector3.Distance(far.transform.position,homeFar)<1e-4f,"Letting go of a nearly closed explode gesture did not snap it shut");
                    // Arithmetic and relative entry, ruler that drives geometry, material saved with the workspace, select similar.
                    var widthDef=near.Params.Get("width");
                    Require(DimensionInput.Arithmetic("+5 mm",widthDef,out var sum,out _)&&sum=="65 mm","Relative entry +5 mm gave "+sum);
                    Require(DimensionInput.Arithmetic("(20+5)*2",widthDef,out var product,out _)&&product=="50","Arithmetic (20+5)*2 gave "+product);
                    Require(DimensionInput.Arithmetic("3 1/2 in",widthDef,out var mixed,out _)&&mixed=="3 1/2 in","Mixed fractions must pass through unchanged");
                    Require(!DimensionInput.Arithmetic("4/0+",widthDef,out _,out _),"A broken expression was accepted");
                    nb=near.GetWorldBounds();fb=far.GetWorldBounds();
                    MeasureTool.Begin();MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.center.y,nb.center.z),Vector3.right);MeasureTool.TryPick(far,new Vector3(fb.min.x,fb.center.y,fb.center.z),Vector3.left);
                    Require(MeasureTool.Last.SetDistance(25)&&Mathf.Abs(MeasureTool.Last.DistanceMm-25)<.01f,"Typing a ruler distance did not move the part to it");
                    Require(Mathf.Abs((far.GetWorldBounds().min.x-near.GetWorldBounds().max.x)/viewScale*1000-25)<.05f,"Ruler-driven move left the faces at the wrong gap");
                    MeasureTool.Clear();MeasureTool.Cancel();
                    var steel=Appearance.Materials.First(m=>m.name=="Steel");Appearance.SetMaterial(near,steel);
                    Require(Mathf.Approximately(near.DensityKgM3,7850),"Material did not set the density");
                    var paintedSnapshot=JsonUtility.FromJson<WorkspaceSnapshot>(JsonUtility.ToJson(WorkspaceState.Capture()));
                    Require(paintedSnapshot.models.Any(m=>m.id==near.InstanceId&&m.paint!=null&&m.paint.EndsWith("|Steel")),"Part material was not saved with the workspace");
                    near.Select();SpatialSelection.SelectSimilar();Require(SpatialSelection.Contains(far),"Select similar missed an identical part");SpatialSelection.Multi=false;
                    UnityEngine.Object.Destroy(near.GetComponent<PartPaint>());yield return null;
                    // Gizmo: an arrow taken with grip slides the part along its axis in 1 mm steps.
                    near.Select();Gizmo.Show();yield return null;
                    var gizmoBounds=near.GetWorldBounds();var xAxis=Gizmo.Axis(0);var gizmoStart=near.transform.position;
                    var testHand=new GameObject("Test hand").transform;testHand.position=gizmoBounds.center+xAxis*(Mathf.Max(gizmoBounds.extents.magnitude,.03f)+.055f);
                    Require(Gizmo.TryGrab(OVRInput.Controller.RTouch,testHand),"Gizmo arrow could not be taken");
                    testHand.position+=xAxis*.0123f*viewScale;yield return null;yield return null;
                    Gizmo.Release(OVRInput.Controller.RTouch);Gizmo.Hide();UnityEngine.Object.Destroy(testHand.gameObject);
                    Require(Vector3.Distance(near.transform.position,gizmoStart+xAxis*.012f*viewScale)<1e-4f,"Gizmo slide did not snap to 12 mm (moved "+(Vector3.Distance(near.transform.position,gizmoStart)/viewScale*1000).ToString("0.###")+" mm)");
                    var nearMaterial=near.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                    near.Select();SectionView.On(near.GetWorldBounds().center,Vector3.right);yield return null;
                    Require(SectionView.Active&&near.GetComponentInChildren<MeshRenderer>().sharedMaterial.shader.name=="ParametricVR/SectionCut","Section view did not put the cut material on the part");
                    Require(Mathf.Abs(Vector3.Dot((Vector3)SectionView.Plane,Vector3.right)-1)<1e-4f&&Mathf.Abs(SectionView.Plane.w+near.GetWorldBounds().center.x)<1e-4f,"Section plane is not where it was put");
                    SectionView.Off();Require(!SectionView.Active&&near.GetComponentInChildren<MeshRenderer>().sharedMaterial==nearMaterial,"Closing the section view did not restore the part material");
                    UnityEngine.Object.Destroy(near.gameObject);UnityEngine.Object.Destroy(far.gameObject);yield return null;
                    // Magnetic snap: a pin let go 2 mm off and 7° tilted near a matching bore seats coaxially and mates.
                    var bore=ParametricModel.CreateLocal("tube",new Vector3(4.2f,1,.7f));bore.SetParameter("inner_diameter",6.477);bore.transform.rotation=Quaternion.Euler(0,0,8);
                    var snapPin=ParametricModel.CreateLocal("cylinder",bore.transform.position);snapPin.SetParameter("diameter",6.35);
                    snapPin.transform.rotation=bore.transform.rotation*Quaternion.Euler(7,0,0);snapPin.transform.position=bore.transform.position+bore.transform.right*.002f*viewScale+bore.transform.up*.004f*viewScale;
                    var loosePin=ParametricModel.CreateLocal("cylinder",bore.transform.position+Vector3.forward*.004f*viewScale);loosePin.SetParameter("diameter",5);Physics.SyncTransforms();
                    Require(!AssemblySystem.TrySnap(loosePin),"A 5 mm pin snapped into a 6.5 mm bore");
                    UnityEngine.Object.Destroy(loosePin.gameObject);yield return null;Physics.SyncTransforms();
                    int matesBefore=AssemblySystem.Capture().Length;
                    Require(AssemblySystem.TrySnap(snapPin),"Pin near a matching bore did not snap");
                    Require(AssemblySystem.Capture().Length==matesBefore+1&&AssemblySystem.Capture().Any(m=>m.a==snapPin.InstanceId&&m.b==bore.InstanceId),"Snap did not add the pin-in-bore mate");
                    Require(Vector3.Cross(snapPin.transform.up,bore.transform.up).magnitude<.001f,"Snapped pin is not parallel to the bore");
                    Require(Vector3.ProjectOnPlane(snapPin.GetWorldBounds().center-bore.GetWorldBounds().center,bore.transform.up).magnitude<1e-4f*viewScale,"Snapped pin is not on the bore axis");
                    AssemblySystem.Invalidate(snapPin);UnityEngine.Object.Destroy(snapPin.gameObject);UnityEngine.Object.Destroy(bore.gameObject);yield return null;
                    // Live clearance and flush snap: a box 2 mm above another reads 2 mm; tilted 3°, letting go squares it and closes the gap.
                    var floorBox=ParametricModel.CreateLocal("box",new Vector3(4.6f,1,.7f));var floorBounds=floorBox.GetWorldBounds();
                    var topBox=ParametricModel.CreateLocal("box",floorBox.transform.position+Vector3.up*(floorBounds.size.y+.002f*viewScale));Physics.SyncTransforms();
                    Require(Clearance.Nearest(new[]{topBox},Clearance.ShowMm,out var liveGap)&&Mathf.Abs(liveGap.mm-2)<.05f&&liveGap.other==floorBox,"Live clearance did not read the 2 mm gap ("+liveGap.mm.ToString("0.###")+" mm)");
                    topBox.transform.rotation=Quaternion.Euler(0,0,3);Physics.SyncTransforms();
                    Require(Clearance.TryFlush(topBox),"A box let go 2 mm above another at 3° did not snap flush");
                    Physics.SyncTransforms();
                    Require(Vector3.Cross(topBox.transform.up,floorBox.transform.up).magnitude<1e-3f,"Flush snap did not square the faces");
                    Require(Clearance.Nearest(new[]{topBox},Clearance.ShowMm,out var flushGap)&&flushGap.mm<.05f,"Flush snap left a gap of "+flushGap.mm.ToString("0.###")+" mm");
                    UnityEngine.Object.Destroy(topBox.gameObject);UnityEngine.Object.Destroy(floorBox.gameObject);yield return null;
                    // Variables: "wall = 12 mm" makes a variable and links the dimension; wall*2 links another; a dimension can use the part's own dimensions; changing wall updates both; a typed number unlinks.
                    Variables.Restore(null,null);
                    var varBox=ParametricModel.CreateLocal("box",new Vector3(5f,1,.7f));var varBox2=ParametricModel.CreateLocal("box",new Vector3(5.2f,1,.7f));
                    Require(DimensionInput.TryApply(varBox,"width","wall = 12 mm",out string varMessage)&&Math.Abs(varBox.Params.Get("width").value-12)<1e-6&&Variables.Get("wall")!=null,"Defining a variable failed: "+varMessage);
                    Require(DimensionInput.TryApply(varBox2,"height","wall*2 mm",out varMessage)&&Math.Abs(varBox2.Params.Get("height").value-24)<1e-6,"wall*2 did not work out: "+varMessage);
                    Require(DimensionInput.TryApply(varBox2,"depth","height/2+1 mm",out varMessage)&&Math.Abs(varBox2.Params.Get("depth").value-13)<1e-6,"Using another dimension of the part failed: "+varMessage);
                    Require(!DimensionInput.TryApply(varBox2,"depth","nothing*2",out varMessage)&&varMessage.Contains("nothing"),"An unknown name was not refused");
                    Variables.Set("wall",15,"mm",out _);
                    Require(Math.Abs(varBox.Params.Get("width").value-15)<1e-6&&Math.Abs(varBox2.Params.Get("height").value-30)<1e-6,"Changing a variable did not update its linked dimensions");
                    DimensionInput.TryApply(varBox,"width","20 mm",out varMessage);Variables.Set("wall",16,"mm",out _);
                    Require(Math.Abs(varBox.Params.Get("width").value-20)<1e-6&&Math.Abs(varBox2.Params.Get("height").value-32)<1e-6,"A typed number did not unlink the dimension");
                    var varSnapshot=WorkspaceState.Capture();
                    Require(varSnapshot.variables.Length==1&&varSnapshot.bindings.Length==1&&varSnapshot.bindings[0].expression=="wall*2 mm","Variables were not saved with the workspace");
                    Variables.Restore(null,null);UnityEngine.Object.Destroy(varBox.gameObject);UnityEngine.Object.Destroy(varBox2.gameObject);yield return null;
                    // Copy along a path: three copies spaced evenly to the end of a straight path; on a quarter circle the last copy turns 90°; placing them is one undo step.
                    var pathPart=ParametricModel.CreateLocal("box",new Vector3(5.5f,1,.7f));var pathStart=pathPart.GetWorldBounds().center;
                    var straight=new System.Collections.Generic.List<Vector3>();for(int k=0;k<=30;k++)straight.Add(pathStart+Vector3.right*.01f*k);
                    var rowPoses=PathCopy.Poses(pathPart,straight,3,true);
                    Require(rowPoses.Count==3&&Vector3.Distance(rowPoses[2].position,pathPart.transform.position+Vector3.right*.3f)<1e-4f&&Vector3.Distance(rowPoses[0].position,pathPart.transform.position+Vector3.right*.1f)<1e-4f&&Quaternion.Angle(rowPoses[1].rotation,pathPart.transform.rotation)<.1f,"Path copy did not space copies evenly along a straight path");
                    var arc=new System.Collections.Generic.List<Vector3>();for(int k=0;k<=90;k++){float t=k*Mathf.Deg2Rad;arc.Add(pathStart+new Vector3(Mathf.Sin(t),0,1-Mathf.Cos(t))*.2f);}
                    var arcPoses=PathCopy.Poses(pathPart,arc,2,true);
                    Require(Mathf.Abs(Quaternion.Angle(arcPoses[1].rotation,pathPart.transform.rotation)-90)<3,"Copies did not turn with the path ("+Quaternion.Angle(arcPoses[1].rotation,pathPart.transform.rotation).ToString("0.#")+"°)");
                    // (No Undo here: a restore rebuilds every part and would break references later checks hold.)
                    var partsBefore=new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));int changesBefore=WorkspaceHistory.Changes;
                    yield return WorkbenchPanel.CopyTo(pathPart,rowPoses);
                    var pathCopies=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>!partsBefore.Contains(m)).ToArray();
                    Require(pathCopies.Length==3&&pathCopies.All(c=>rowPoses.Any(q=>Vector3.Distance(q.position,c.transform.position)<1e-4f)),"Path copy did not place three copies at the path poses");
                    Require(WorkspaceHistory.Changes==changesBefore+1,"Placing path copies took "+(WorkspaceHistory.Changes-changesBefore)+" undo steps, not one");
                    foreach(var copy in pathCopies)UnityEngine.Object.Destroy(copy.gameObject);UnityEngine.Object.Destroy(pathPart.gameObject);yield return null;
                    // Up To (survey S7): sketching on a box's top face, its bottom face is "through" at -30 mm and a box standing 20 mm above is "up to" at +20 mm.
                    var upBox=ParametricModel.CreateLocal("box",new Vector3(6.5f,1,.7f));var upBlock=ParametricModel.CreateLocal("box",new Vector3(6.5f,1,.7f));yield return null;
                    float upScale=WorkspaceState.ViewScale;
                    upBlock.transform.SetPositionAndRotation(upBox.transform.position+upBox.transform.up*(.05f*upScale),upBox.transform.rotation);Physics.SyncTransforms();
                    var upFrame=new GameObject("Up-to test frame").transform;upFrame.SetParent(WorkspaceState.Models,false);
                    upFrame.SetPositionAndRotation(upBox.transform.position+upBox.transform.up*(.03f*upScale),upBox.transform.rotation);
                    var upCircle=new System.Collections.Generic.List<Vector2>();for(int k=0;k<16;k++){float t=k*Mathf.PI/8;upCircle.Add(new Vector2(Mathf.Cos(t),Mathf.Sin(t))*5);}
                    var upTo=SketchTool.UpToDepths(upFrame,upBox,upCircle,Vector2.zero);string upList=string.Join(", ",upTo.Select(u=>u.mm.ToString("0.##")+" "+u.label));
                    Require(upTo.Any(u=>u.label=="through"&&Mathf.Abs(u.mm+30)<.05f)&&upTo.Any(u=>u.label=="up to "+upBlock.DisplayName&&Mathf.Abs(u.mm-20)<.05f)&&upTo.All(u=>Mathf.Abs(u.mm)>=.05f),"Up To depths wrong: "+upList);
                    UnityEngine.Object.Destroy(upFrame.gameObject);UnityEngine.Object.Destroy(upBox.gameObject);UnityEngine.Object.Destroy(upBlock.gameObject);yield return null;
                    // Wrist quick menu (V01): opens with the left controller rolled palm-up (90°) or turned over in front of the head; not upright,
                    // palm-down or out of reach; 50° opens nothing but keeps an open ring open; 30° closes it.
                    var wristHead=new Vector3(0,1.6f,0);var wristHand=new Vector3(0,1.25f,.35f);
                    bool Wrist(float roll,bool open,Vector3 at)=>WristMenu.PalmUp(at,Quaternion.AngleAxis(roll,Vector3.forward),wristHead,Quaternion.identity,open);
                    Require(!Wrist(0,false,wristHand)&&Wrist(90,false,wristHand)&&Wrist(180,false,wristHand)&&!Wrist(-90,false,wristHand)&&!Wrist(90,false,wristHand+Vector3.forward)
                        &&!Wrist(50,false,wristHand)&&Wrist(50,true,wristHand)&&!Wrist(30,true,wristHand),"Wrist menu palm-up test is wrong");
                    Debug.Log("INSPECT_TOOLS_PASSED: wrist menu pose, up-to and through-all depths, two-hand explode amount, copy along a path, variables and linked dimensions, live clearance, flush snap, magnetic pin-in-bore snap, face-gap and corner-snapped rulers, flush contact vs 10 mm clash, explode and collapse, arithmetic entry, ruler-driven move, saved material, select similar, gizmo 1 mm slide, section material and plane");
                }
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
                    // ---- Parts library: picture menus, part icons, gear meshing, fasten, solid held parts.
                    PartsLibraryPanel.Instance.Show("sections");
                    var listingField=typeof(PartsLibraryPanel).GetField("_listing",libraryFields);
                    for(int i=0;i<600&&listingField.GetValue(PartsLibraryPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    var listing=(Newtonsoft.Json.Linq.JObject)listingField.GetValue(PartsLibraryPanel.Instance);
                    Require(listing!=null&&((Newtonsoft.Json.Linq.JArray)listing["components"]).Count>=200&&((Newtonsoft.Json.Linq.JObject)listing["sections"]).Count>=5,"Parts library listing is missing or too small");
                    Texture2D gearIcon=null;LibraryIcons.Get("gear_spur",t=>gearIcon=t);
                    for(int i=0;i<600&&gearIcon==null;i++)yield return new WaitForSeconds(.1f);
                    Require(gearIcon!=null&&gearIcon.width==128,"Library part icon did not load");
                    ParametricModel NewPart(System.Collections.Generic.HashSet<ParametricModel> before)=>UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>!before.Contains(m));
                    System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
                    var beforeGears=Parts();
                    yield return PartsLibraryPanel.AddValues("gear_spur",new System.Collections.Generic.Dictionary<string,float>{{"module",1},{"teeth",20}});
                    var gearA=NewPart(beforeGears);beforeGears=Parts();
                    yield return PartsLibraryPanel.AddValues("gear_spur",new System.Collections.Generic.Dictionary<string,float>{{"module",1},{"teeth",40}});
                    var gearB=NewPart(beforeGears);
                    Require(gearA!=null&&gearB!=null&&GearMesh.IsGear(gearA)&&GearMesh.IsGear(gearB),"Library gears did not spawn as gears");
                    gearA.transform.position=new Vector3(1.2f,1,.7f);gearB.transform.position=new Vector3(1.4f,1.1f,.8f);
                    ParametricModel.ClearSelection();GearMesh.Begin();GearMesh.TryPick(gearA);GearMesh.TryPick(gearB);
                    for(int i=0;i<600&&!RobotDrives.GearLinks.Any(g=>g.a==gearA.InstanceId&&g.b==gearB.InstanceId);i++)yield return new WaitForSeconds(.1f);
                    var gearLink=RobotDrives.GearLinks.FirstOrDefault(g=>g.a==gearA.InstanceId&&g.b==gearB.InstanceId);
                    Require(gearLink!=null&&Mathf.Abs(Mathf.Abs(gearLink.ratio)-2)<.01f,"Meshing a 20 T and a 40 T gear did not give a 2:1 link");
                    float centreMm=Vector3.ProjectOnPlane(gearB.transform.position-gearA.transform.position,gearA.transform.up).magnitude/WorkspaceState.ViewScale*1000;
                    Require(Mathf.Abs(centreMm-30)<.2f,"Meshed gears sit at "+centreMm.ToString("0.00")+" mm, not the 30 mm centre distance");
                    Require(Vector3.Angle(gearA.transform.up,gearB.transform.up)<.5f,"Meshed gear axes are not parallel");
                    Require(GearMesh.Describe(gearA).Contains("rpm"),"Gear train readout is empty");
                    // Fasten: an M3 × 40 cap screw through a 30 mm plate into a 30 mm block.
                    var lower=ParametricModel.CreateLocal("box",new Vector3(1.8f,1,.7f));Physics.SyncTransforms();
                    var lowerBounds=lower.GetWorldBounds();
                    var upper=ParametricModel.CreateLocal("box",lower.transform.position+Vector3.up*lowerBounds.size.y);Physics.SyncTransforms();
                    var beforeScrew=Parts();
                    yield return PartsLibraryPanel.AddValues("std_socket_head_cap_screw",new System.Collections.Generic.Dictionary<string,float>{{"thread_diameter",3},{"height",40}});
                    var screw=NewPart(beforeScrew);
                    Require(screw!=null&&FastenTool.IsScrew(screw),"Library cap screw is not recognised as a screw");
                    screw.transform.position=new Vector3(2.1f,1.2f,.7f);screw.Select();Physics.SyncTransforms();
                    string upperId=upper.InstanceId,lowerId=lower.InstanceId;
                    var upperBounds=upper.GetWorldBounds();
                    FastenTool.Begin();Require(FastenTool.Picking,"Fasten tool did not take the selected screw");
                    FastenTool.TryPlace(upper,new Vector3(upperBounds.center.x,upperBounds.max.y,upperBounds.center.z),Vector3.up);
                    for(int i=0;i<10&&!FastenTool.Busy;i++)yield return null;
                    for(int i=0;i<1800&&FastenTool.Busy;i++)yield return new WaitForSeconds(.1f);
                    ParametricModel Find(string id)=>UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id);
                    double HoleValue(ParametricModel m,string field)=>m.Params.parameters.Where(q=>q.name.StartsWith("op")&&q.name.EndsWith("_hole_"+field)).Select(q=>q.value).DefaultIfEmpty(-1).Last();
                    upper=Find(upperId);lower=Find(lowerId);
                    Require(upper!=null&&upper.IsRemote&&Mathf.Abs((float)HoleValue(upper,"diameter")-3.4f)<.05f&&HoleValue(upper,"depth")<=.01,"Fasten did not drill a 3.4 mm clearance hole through the plate");
                    Require(lower!=null&&lower.IsRemote&&Mathf.Abs((float)HoleValue(lower,"diameter")-2.5f)<.05f&&Mathf.Abs((float)HoleValue(lower,"depth")-11)<.6f,"Fasten did not tap a 2.5 mm × 11 mm hole in the block (got "+HoleValue(lower,"diameter")+" × "+HoleValue(lower,"depth")+")");
                    Require(!string.IsNullOrEmpty(screw.GroupId)&&upper.GroupId==screw.GroupId&&lower.GroupId==screw.GroupId,"Fastened parts were not grouped");
                    Require(AssemblySystem.Links.Count(m=>m.kind=="fixed"&&m.a==screw.InstanceId&&(m.b==upperId||m.b==lowerId))==2,"Fasten did not fix the screw to both parts");
                    Require(Vector3.Angle(screw.transform.up,Vector3.up)<1,"Fastened screw is not on the hole axis");
                    Require(PartsLibraryPanel.Features(upper).Any(f=>f.operation=="hole"&&f.enabled),"Feature history does not list the drilled hole");
                    upper.Select();PartsLibraryPanel.Instance.Show("history");yield return null;
                    // Combine: a cylinder cut out of a box becomes a boolean feature of the box and is used up.
                    var keepBox=ParametricModel.CreateLocal("box",new Vector3(3.6f,1,.7f));
                    var cutter=ParametricModel.CreateLocal("cylinder",keepBox.transform.position);cutter.SetParameter("diameter",10);cutter.SetParameter("height",100);
                    Physics.SyncTransforms();string keepId=keepBox.InstanceId;
                    yield return CombineTool.Run(keepBox,cutter,"cut");
                    var combined=Find(keepId);
                    Require(combined!=null&&combined.IsRemote&&combined.Params.parameters.Any(q=>q.name.EndsWith("_combine_mode")&&Math.Abs(q.value-1)<.01)&&(cutter==null||!cutter.gameObject.activeSelf),"Cut did not turn the cylinder into a boolean feature of the box");
                    // Solid held parts: a held box pushed into another is pushed back out.
                    var still=ParametricModel.CreateLocal("box",new Vector3(2.6f,1,.7f));
                    var stillTop=still.GetWorldBounds().max.y;float solidScale=WorkspaceState.ViewScale;
                    // One frame of hand motion: the held box comes down 3 mm into the other, offset 20 mm sideways.
                    var held=ParametricModel.CreateLocal("box",still.transform.position+Vector3.right*.02f*solidScale+Vector3.up*(still.GetWorldBounds().size.y-.003f*solidScale));Physics.SyncTransforms();
                    GrabContact.Enabled=true;GrabContact.Begin(2,new[]{held.transform});
                    float pushed=GrabContact.Resolve(2);Physics.SyncTransforms();GrabContact.End(2);
                    Require(pushed>.0025f*solidScale&&held.GetWorldBounds().min.y>stillTop-.0003f*solidScale,"Held part passed into another part (solid grab): pushed "+(pushed/solidScale*1000).ToString("0.##")+" mm, still "+((stillTop-held.GetWorldBounds().min.y)/solidScale*1000).ToString("0.##")+" mm in");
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
                    Debug.Log("PARTS_LIBRARY_PASSED: picture listing, part icon, 20/40 T gear mesh at 30 mm with 2:1 train, M3 fasten (3.4 clearance + 2.5 tapped, grouped, fixed), history lists the hole, boolean cut, solid held part");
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
                    RoboticsPanel.Instance.Show("Motor import");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Infer motor parts").OnPointerClick(Vector3.zero);
                    var partsField=typeof(RoboticsPanel).GetField("_parts",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    for(int i=0;i<200&&partsField.GetValue(RoboticsPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    Require(partsField.GetValue(RoboticsPanel.Instance)!=null,"Static motor decomposition UI did not receive a result");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Apply reviewed split").OnPointerClick(Vector3.zero);yield return null;
                    var rotor=ParametricModel.Selected;
                    Require(rotor!=null&&rotor.ComponentRole=="rotor"&&rotor.Params.parameters.Count==0&&AssemblySystem.Driven(rotor)!=null,"Reviewed static motor did not become an articulated rotor");
                    RoboticsPanel.Instance.ShowPage("Drives");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Rotary motor").OnPointerClick(Vector3.zero);
                    AssemblySystem.StartSimulation();Require(AssemblySystem.IsSimulating,"Static motor physics did not start; inspect the physics status warning");Physics.simulationMode=SimulationMode.Script;
                    for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                    Require(rotor.GetComponent<Rigidbody>().angularVelocity.magnitude>1&&float.IsFinite(RobotDrives.Position(AssemblySystem.Driven(rotor))),"Decoupled imported rotor did not spin through physics");
                    AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;RoboticsPanel.Instance.Toggle();yield return null;
                    Debug.Log("LIVE_BACKEND_INTEGRATION_PASSED: CAD generation/GLB/regeneration, FEA and CFD UI fields, analysis export association/stale-overlay recovery, capped static motor split and actuation");
                    // Native feature palette, not a separate test-only CAD path.
                    var finishPart=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,.7f));
                    CadToolsPanel.Instance.Show("Finish");yield return null;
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
                File.WriteAllText(path,"PASS: oblique dimension and face push/pull, view-scale invariance, geometric cylindrical mating, snapshot/undo, invalid workspace recovery, reference scale calibration, analysis mesh, physics motor/gear/crank, blocked-output stall, servo and actuator pause/resume, ground-contact wheel traction, motion/reaction CSV, robotic workspace serialization, live CAD/FEA/capped split, analysis UI/JSON export and static motor review/actuation UI, measure/clash/explode/section tools, parts library icons, gear meshing, fasten tool, part booleans and solid held parts (when backend configured)\n");
                Debug.Log("PARAMETRIC_VR_INTEGRATION_CHECKS_PASSED");
        }
    }
}
