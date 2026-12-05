using System;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;
using System.IO;
using System.Globalization;

namespace ParametricVR.Interaction
{
    [Serializable] public class GearData {public string a,b;public float ratio=2,max_torque=.1f;}
    public class RobotDrives : MonoBehaviour
    {
        static readonly List<GearData> Gears=new List<GearData>();
        static readonly Dictionary<string,ParametricModel> Models=new Dictionary<string,ParametricModel>();
        class GearState {public GearData definition;public float lastA,lastB,phase;public float angleA,angleB;public bool initialized;}
        static readonly List<GearState> States=new List<GearState>();
        static readonly Dictionary<string,float> Commanded=new Dictionary<string,float>();
        class ControllerState {public string mode;public float integral;}
        static readonly Dictionary<string,ControllerState> Controllers=new Dictionary<string,ControllerState>();
        static StreamWriter _telemetry;static float _time,_sample;
        public static void ToggleRecording()
        {
            if(_telemetry!=null){EndRecording();return;}
            if(!AssemblySystem.IsSimulating){AppStatus.Set("Start physics, then record robotic motion");return;}
            try
            {
                string directory=Path.Combine(Application.persistentDataPath,"exports");Directory.CreateDirectory(directory);
                string path=Path.Combine(directory,"robot-motion-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".csv");
                _telemetry=new StreamWriter(path,false);_time=_sample=0;
                _telemetry.WriteLine("time_s,part_id,joint,drive,target,effort_cap,position_rad_or_m,velocity_rad_s_or_m_s,command_torque_nm,reaction_fx_n,reaction_fy_n,reaction_fz_n,reaction_tx_nm,reaction_ty_nm,reaction_tz_nm");
                AppStatus.Set("Recording 20 Hz joint motion, drive torque commands and constraint reactions to "+path);
            }catch(Exception e){EndRecording();AppStatus.Set("Recording failed: "+e.Message);}
        }
        public static void EndRecording(){if(_telemetry==null)return;_telemetry.Dispose();_telemetry=null;AppStatus.Set("Robot motion CSV saved in exports");}
        void OnDestroy(){EndRecording();}
        public static float Position(MateData mate)
        {
            if(Models.TryGetValue(mate.a,out var model)&&model!=null&&Models.TryGetValue(mate.b,out var mount)&&mount!=null&&mate.hasReference)
                return RelativePosition(mate,model,mount);
            return mate.angleOffset;
        }
        public static float RelativePosition(MateData mate,ParametricModel model,ParametricModel mount)
        {
            if(!mate.hasReference)return mate.angleOffset;
            var delta=Quaternion.Inverse(mount.transform.rotation)*model.transform.rotation*Quaternion.Inverse(mate.referenceRotation);
            var axis=(mate.referenceRotation*mate.axisA).normalized;
            float twist=Vector3.Dot(new Vector3(delta.x,delta.y,delta.z),axis);
            return Mathf.DeltaAngle(0,2*Mathf.Atan2(twist,delta.w)*Mathf.Rad2Deg);
        }
        public static GearData[] Capture()=>Gears.Select(g=>JsonUtility.FromJson<GearData>(JsonUtility.ToJson(g))).ToArray();
        public static void Restore(GearData[] gears){Gears.Clear();if(gears!=null)Gears.AddRange(gears);}
        public static void Invalidate(string id){Gears.RemoveAll(g=>g.a==id||g.b==id);}
        public static void AddGear(string a,string b,float ratio)
        {WorkspaceHistory.Record();Gears.RemoveAll(g=>g.a==a&&g.b==b);Gears.Add(new GearData{a=a,b=b,ratio=Mathf.Clamp(ratio,.05f,20)});AppStatus.Set("Ideal external gear ratio added; tooth contact is not resolved");}
        public static void Initialize()
        {
            Controllers.Clear();
            Models.Clear();foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))Models[model.InstanceId]=model;
            States.Clear();foreach(var gear in Gears)
            {
                if(!Models.ContainsKey(gear.a)||!Models.ContainsKey(gear.b))continue;
                var a=Models[gear.a].GetComponent<HingeJoint>();var b=Models[gear.b].GetComponent<HingeJoint>();
                if(a==null||b==null)continue;
                // A ratio model replaces tooth contact for this pair. A free joint
                // suppresses body-pair collision without introducing pose locks.
                var pair=Models[gear.a].gameObject.AddComponent<ConfigurableJoint>();pair.connectedBody=Models[gear.b].GetComponent<Rigidbody>();
                pair.xMotion=pair.yMotion=pair.zMotion=ConfigurableJointMotion.Free;
                pair.angularXMotion=pair.angularYMotion=pair.angularZMotion=ConfigurableJointMotion.Free;pair.enableCollision=false;
                States.Add(new GearState{definition=gear,lastA=Position(AssemblySystem.Driven(Models[gear.a])),lastB=Position(AssemblySystem.Driven(Models[gear.b]))});
            }
        }
        void FixedUpdate(){if(AssemblySystem.IsSimulating)StepDrives();}
        public static void StepDrives()
        {
            var commanded=Commanded;commanded.Clear();
            foreach(var mate in AssemblySystem.Links)
            {
                if(!Models.TryGetValue(mate.a,out var model)||model==null)continue;
                var hinge=model.GetComponent<HingeJoint>();
                if(hinge!=null)
                {
                    bool motor=mate.drive=="motor",servo=mate.drive=="servo";
                    // Unity can report a NaN hinge angle for a freshly resting
                    // horizontal joint. Use the saved relative frame for control;
                    // an undefined diagnostic must not deadlock motor startup.
                    var limits=hinge.limits;limits.min=Mathf.Clamp(-90-mate.angleOffset,-180,180);limits.max=Mathf.Clamp(90-mate.angleOffset,-180,180);hinge.limits=limits;hinge.useLimits=servo&&float.IsFinite(hinge.angle)&&Mathf.Abs(Position(mate))<=90;
                    hinge.useMotor=false;
                    if(motor||servo)
                    {
                        var body=model.GetComponent<Rigidbody>();var axis=model.transform.TransformDirection(hinge.axis);
                        float inverse=InverseInertia(body,axis,model.transform.TransformPoint(hinge.anchor));
                        float speed=Vector3.Dot(body.angularVelocity-(hinge.connectedBody!=null?hinge.connectedBody.angularVelocity:Vector3.zero),axis);
                        float target=motor?mate.target*2*Mathf.PI/60:Mathf.Clamp(Mathf.DeltaAngle(Position(mate),Mathf.Clamp(mate.target,-90,90))*5,-180,180)*Mathf.Deg2Rad;
                        if(!Controllers.TryGetValue(mate.a,out var controller)||controller.mode!=mate.drive)
                        {controller=new ControllerState{mode=mate.drive};Controllers[mate.a]=controller;}
                        // Bounded integral effort lets a motor overcome static contact
                        // resistance and hold load instead of accepting a large speed error.
                        controller.integral=motor?Mathf.Clamp(controller.integral+(target-speed)*mate.effort*2*Time.fixedDeltaTime,-mate.effort,mate.effort):0;
                        float torque=inverse>1e-8f?Mathf.Clamp((target-speed)/(inverse*Time.fixedDeltaTime)+controller.integral,-mate.effort,mate.effort):0;
                        commanded[mate.a]=torque;body.AddTorque(axis*torque,ForceMode.Force);
                        if(hinge.connectedBody!=null&&!hinge.connectedBody.isKinematic)hinge.connectedBody.AddTorque(-axis*torque,ForceMode.Force);
                    }
                }
                var slider=model.GetComponent<ConfigurableJoint>();
                if(slider!=null&&mate.kind=="slider")
                {
                    slider.linearLimit=new SoftJointLimit{limit=mate.stroke*.5f};
                    slider.xDrive=new JointDrive{positionSpring=mate.drive=="linear"?200:0,positionDamper=mate.drive=="linear"?20:0,maximumForce=mate.effort};
                    slider.targetPosition=new Vector3(-Mathf.Clamp(mate.target,-mate.stroke*.5f,mate.stroke*.5f),0,0);
                }
            }
            foreach(var state in States)
            {
                var a=Models[state.definition.a];var b=Models[state.definition.b];if(a==null||b==null)continue;
                var ja=a.GetComponent<HingeJoint>();var jb=b.GetComponent<HingeJoint>();if(ja==null||jb==null)continue;
                float positionA=Position(AssemblySystem.Driven(a)),positionB=Position(AssemblySystem.Driven(b));
                if(!state.initialized){state.lastA=positionA;state.lastB=positionB;state.initialized=true;}
                state.angleA+=Mathf.DeltaAngle(state.lastA,positionA)*Mathf.Deg2Rad;state.angleB+=Mathf.DeltaAngle(state.lastB,positionB)*Mathf.Deg2Rad;
                state.lastA=positionA;state.lastB=positionB;
                var ba=a.GetComponent<Rigidbody>();var bb=b.GetComponent<Rigidbody>();
                var axisA=a.transform.TransformDirection(ja.axis);var axisB=b.transform.TransformDirection(jb.axis);
                float ratio=state.definition.ratio;
                float speedA=Vector3.Dot(ba.angularVelocity-(ja.connectedBody!=null?ja.connectedBody.angularVelocity:Vector3.zero),axisA);
                float speedB=Vector3.Dot(bb.angularVelocity-(jb.connectedBody!=null?jb.connectedBody.angularVelocity:Vector3.zero),axisB);
                float error=state.angleA+ratio*state.angleB;
                float invA=InverseInertia(ba,axisA,ja.transform.TransformPoint(ja.anchor)),invB=InverseInertia(bb,axisB,jb.transform.TransformPoint(jb.anchor));
                float inverse=invA+ratio*ratio*invB;
                if(inverse<1e-8f)continue;
                commanded.TryGetValue(a.InstanceId,out float torqueA);commanded.TryGetValue(b.InstanceId,out float torqueB);
                // Include drive impulses queued for this same physics step. Otherwise
                // a fast velocity motor can overwrite the transmission's reaction.
                float predicted=speedA+ratio*speedB+Time.fixedDeltaTime*(torqueA*invA+ratio*torqueB*invB);
                float impulse=-(predicted+.15f*error/Time.fixedDeltaTime)/inverse;
                if(!float.IsFinite(impulse))continue;
                impulse=Mathf.Clamp(impulse,-state.definition.max_torque*Time.fixedDeltaTime,state.definition.max_torque*Time.fixedDeltaTime);
                ba.AddTorque(axisA*impulse,ForceMode.Impulse);bb.AddTorque(axisB*(impulse*ratio),ForceMode.Impulse);
                if(ja.connectedBody!=null&&!ja.connectedBody.isKinematic)ja.connectedBody.AddTorque(-axisA*impulse,ForceMode.Impulse);
                if(jb.connectedBody!=null&&!jb.connectedBody.isKinematic)jb.connectedBody.AddTorque(-axisB*(impulse*ratio),ForceMode.Impulse);
            }
            RecordStep();
        }
        static void RecordStep()
        {
            if(_telemetry==null)return;_time+=Time.fixedDeltaTime;_sample+=Time.fixedDeltaTime;if(_sample<.05f)return;_sample=0;
            try
            {
                foreach(var mate in AssemblySystem.Links)
                {
                    if(!Models.TryGetValue(mate.a,out var model)||model==null||!Models.TryGetValue(mate.b,out var target)||target==null)continue;
                    var hinge=model.GetComponent<HingeJoint>();Joint joint=hinge;
                    float position=Position(mate)*Mathf.Deg2Rad,velocity=hinge!=null?hinge.velocity*Mathf.Deg2Rad:0;
                    if(hinge==null)
                    {
                        joint=model.GetComponent<ConfigurableJoint>();
                        var axis=target.transform.TransformDirection(mate.axisB);
                        position=Vector3.Dot(model.transform.TransformPoint(mate.anchorA)-target.transform.TransformPoint(mate.anchorB),axis);
                        velocity=Vector3.Dot(model.GetComponent<Rigidbody>().linearVelocity-target.GetComponent<Rigidbody>().linearVelocity,axis);
                    }
                    if(joint==null)continue;var force=joint.currentForce;var torque=joint.currentTorque;Commanded.TryGetValue(mate.a,out float command);
                    float[] values={_time,mate.target,mate.effort,position,velocity,command,force.x,force.y,force.z,torque.x,torque.y,torque.z};
                    if(values.Any(v=>!float.IsFinite(v)))continue;
                    string F(float v)=>v.ToString("G9",CultureInfo.InvariantCulture);
                    _telemetry.WriteLine(F(_time)+","+model.InstanceId+","+mate.kind+","+mate.drive+","+string.Join(",",values.Skip(1).Select(F)));
                }
                if(_time>=1800)EndRecording();
            }catch(Exception e){EndRecording();AppStatus.Set("Motion recording stopped: "+e.Message);}
        }
        static float InverseInertia(Rigidbody body,Vector3 axis,Vector3 pivot)
        {
            var visited=new HashSet<string>();var queue=new Queue<string>();var owner=body.GetComponent<ParametricModel>();
            queue.Enqueue(owner.InstanceId);float inertia=0;
            while(queue.Count>0)
            {
                string id=queue.Dequeue();if(!visited.Add(id)||!Models.TryGetValue(id,out var model))continue;
                var rb=model.GetComponent<Rigidbody>();if(rb==null)continue;if(rb.isKinematic)return 0;
                foreach(var weld in model.GetComponents<FixedJoint>())if(weld.connectedBody==null||weld.connectedBody.isKinematic)return 0;
                var local=Quaternion.Inverse(rb.rotation*rb.inertiaTensorRotation)*axis;var i=rb.inertiaTensor;
                var offset=Vector3.ProjectOnPlane(rb.worldCenterOfMass-pivot,axis);
                inertia+=local.x*local.x*i.x+local.y*local.y*i.y+local.z*local.z*i.z+rb.mass*offset.sqrMagnitude;
                foreach(var mate in AssemblySystem.Links)if(mate.kind=="fixed")
                {if(mate.a==id)queue.Enqueue(mate.b);if(mate.b==id)queue.Enqueue(mate.a);}
            }
            return inertia>1e-12f?1/inertia:0;
        }
    }
}
