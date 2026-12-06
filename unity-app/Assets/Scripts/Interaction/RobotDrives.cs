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
        /// <summary>Motion CSV sample interval (s) and length cap (s).</summary>
        public const float RecordInterval=.004f,RecordLimit=600;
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
                AppStatus.Set("Recording 250 Hz joint motion, drive torque commands and constraint reactions to "+path);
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
        /// <summary>Slider travel (m) of anchor A from anchor B along B's axis; 0 when not simulating.</summary>
        public static float SliderPosition(MateData mate)
        {
            if(!Models.TryGetValue(mate.a,out var model)||model==null||!Models.TryGetValue(mate.b,out var target)||target==null)return 0;
            return Vector3.Dot(model.transform.TransformPoint(mate.anchorA)-target.transform.TransformPoint(mate.anchorB),target.transform.TransformDirection(mate.axisB));
        }
        public static float RelativePosition(MateData mate,ParametricModel model,ParametricModel mount)
        {
            if(!mate.hasReference)return mate.angleOffset;
            var delta=Quaternion.Inverse(mount.transform.rotation)*model.transform.rotation*Quaternion.Inverse(mate.referenceRotation);
            var axis=(mate.referenceRotation*mate.axisA).normalized;
            float twist=Vector3.Dot(new Vector3(delta.x,delta.y,delta.z),axis);
            return Mathf.DeltaAngle(0,2*Mathf.Atan2(twist,delta.w)*Mathf.Rad2Deg);
        }
        public static IEnumerable<GearData> GearLinks=>Gears;
        public static GearData[] Capture()=>Gears.Select(g=>JsonUtility.FromJson<GearData>(JsonUtility.ToJson(g))).ToArray();
        public static void Restore(GearData[] gears){Gears.Clear();if(gears!=null)Gears.AddRange(gears);}
        public static void Invalidate(string id){Gears.RemoveAll(g=>g.a==id||g.b==id);}
        public static void AddGear(string a,string b,float ratio)
        {WorkspaceHistory.Record();Gears.RemoveAll(g=>g.a==a&&g.b==b);Gears.Add(new GearData{a=a,b=b,ratio=Mathf.Clamp(ratio,.05f,20)});AppStatus.Set("Ideal external gear ratio added; tooth contact is not resolved");}
        public static void Initialize()
        {
            Controllers.Clear();ThrustSigns.Clear();PneumaticMean.Clear();
            Models.Clear();foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))Models[model.InstanceId]=model;
            States.Clear();foreach(var gear in Gears)
            {
                if(!Models.ContainsKey(gear.a)||!Models.ContainsKey(gear.b))continue;
                var a=Hinge(Models[gear.a]);var b=Hinge(Models[gear.b]);
                if(a==null||b==null)continue;
                // A ratio model replaces tooth contact for this pair. A free joint
                // suppresses body-pair collision without introducing pose locks.
                var pair=Models[gear.a].gameObject.AddComponent<ConfigurableJoint>();pair.connectedBody=Models[gear.b].GetComponent<Rigidbody>();
                pair.xMotion=pair.yMotion=pair.zMotion=ConfigurableJointMotion.Free;
                pair.angularXMotion=pair.angularYMotion=pair.angularZMotion=ConfigurableJointMotion.Free;pair.enableCollision=false;
                States.Add(new GearState{definition=gear,lastA=Position(AssemblySystem.Driven(Models[gear.a],"motor")),lastB=Position(AssemblySystem.Driven(Models[gear.b],"motor"))});
            }
        }
        /// <summary>The hinge of a part's revolute mate (gears couple shafts, not wrist pins).</summary>
        static HingeJoint Hinge(ParametricModel model)=>AssemblySystem.Driven(model,"motor")?.joint as HingeJoint;
        void FixedUpdate(){if(AssemblySystem.IsSimulating)StepDrives();}
        public static void StepDrives()
        {
            var commanded=Commanded;commanded.Clear();
            foreach(var mate in AssemblySystem.Links)
            {
                if(!Models.TryGetValue(mate.a,out var model)||model==null)continue;
                var hinge=mate.joint as HingeJoint;
                if(hinge!=null)
                {
                    bool motor=mate.drive=="motor",servo=mate.drive=="servo",thrust=mate.drive=="thrust";
                    // Unity can report a NaN hinge angle for a freshly resting
                    // horizontal joint. Use the saved relative frame for control;
                    // an undefined diagnostic must not deadlock motor startup.
                    var limits=hinge.limits;limits.min=Mathf.Clamp(-90-mate.angleOffset,-180,180);limits.max=Mathf.Clamp(90-mate.angleOffset,-180,180);hinge.limits=limits;hinge.useLimits=servo&&float.IsFinite(hinge.angle)&&Mathf.Abs(Position(mate))<=90;
                    hinge.useMotor=false;
                    if(motor||servo||thrust)
                    {
                        var body=model.GetComponent<Rigidbody>();var axis=model.transform.TransformDirection(hinge.axis);
                        float inverse=InverseInertia(body,axis,model.transform.TransformPoint(hinge.anchor));
                        float speed=Vector3.Dot(body.angularVelocity-(hinge.connectedBody!=null?hinge.connectedBody.angularVelocity:Vector3.zero),axis);
                        float throttle=Mathf.Clamp(mate.target/100f,-1,1);
                        // Rotor spin is shown at a capped, visible speed (PhysX caps body spin);
                        // thrust and drag torque below come from the throttle, not the spin.
                        // Servo: proportional position loop, slew-limited to the part's rated speed.
                        float rate=servo?ServoRate(mate):0;
                        float target=motor?mate.target*2*Mathf.PI/60:thrust?throttle*VisibleRotorRpm*2*Mathf.PI/60:Mathf.Clamp(Mathf.DeltaAngle(Position(mate),Mathf.Clamp(mate.target,-90,90))*ServoGain,-rate,rate)*Mathf.Deg2Rad;
                        float cap=thrust?.05f:mate.effort;
                        if(!Controllers.TryGetValue(mate.a,out var controller)||controller.mode!=mate.drive)
                        {controller=new ControllerState{mode=mate.drive};Controllers[mate.a]=controller;}
                        // Bounded integral effort lets a motor overcome static contact
                        // resistance and hold load instead of accepting a large speed error.
                        controller.integral=motor?Mathf.Clamp(controller.integral+(target-speed)*cap*2*Time.fixedDeltaTime,-cap,cap):0;
                        float torque=inverse>1e-8f?Mathf.Clamp((target-speed)/(inverse*Time.fixedDeltaTime)+controller.integral,-cap,cap):0;
                        commanded[mate.a]=torque;body.AddTorque(axis*torque,ForceMode.Force);
                        var frame=hinge.connectedBody;
                        if(frame!=null&&!frame.isKinematic)frame.AddTorque(-axis*torque,ForceMode.Force);
                        if(thrust)
                        {
                            // Lumped rotor: thrust = |throttle| x max thrust along the rotor axis
                            // (pointing up at start), drag torque = thrust x torque arm on the frame.
                            float force=Mathf.Abs(throttle)*mate.effort;var dir=ThrustDirection(mate,axis);
                            body.AddForceAtPosition(dir*force,model.transform.TransformPoint(hinge.anchor),ForceMode.Force);
                            if(frame!=null&&!frame.isKinematic)frame.AddTorque(-Mathf.Sign(mate.target)*axis*force*RotorTorqueArm,ForceMode.Force);
                            commanded[mate.a]=force;
                        }
                    }
                }
                var slider=mate.joint as ConfigurableJoint;
                if(slider!=null&&mate.kind=="slider")
                {
                    slider.linearLimit=new SoftJointLimit{limit=mate.stroke*.5f};
                    slider.xDrive=new JointDrive{positionSpring=mate.drive=="linear"?200:0,positionDamper=mate.drive=="linear"?20:0,maximumForce=mate.effort};
                    slider.targetPosition=new Vector3(-Mathf.Clamp(mate.target,-mate.stroke*.5f,mate.stroke*.5f),0,0);
                    if(mate.drive=="pneumatic"){slider.xDrive=new JointDrive();commanded[mate.a]=Pneumatic(mate,model);}
                }
            }
            foreach(var state in States)
            {
                var a=Models[state.definition.a];var b=Models[state.definition.b];if(a==null||b==null)continue;
                var ja=Hinge(a);var jb=Hinge(b);if(ja==null||jb==null)continue;
                float positionA=Position(AssemblySystem.Driven(a,"motor")),positionB=Position(AssemblySystem.Driven(b,"motor"));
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
            // 250 Hz (whole 2 ms physics steps): a crank at 3000 rpm gets five samples per turn, so angles unwrap.
            if(_telemetry==null)return;_time+=Time.fixedDeltaTime;_sample+=Time.fixedDeltaTime;if(_sample<RecordInterval-1e-5f)return;_sample=0;
            try
            {
                foreach(var mate in AssemblySystem.Links)
                {
                    if(!Models.TryGetValue(mate.a,out var model)||model==null||!Models.TryGetValue(mate.b,out var target)||target==null)continue;
                    var hinge=mate.joint as HingeJoint;Joint joint=mate.joint;
                    float position=Position(mate)*Mathf.Deg2Rad,velocity=hinge!=null?hinge.velocity*Mathf.Deg2Rad:0;
                    if(hinge==null)
                    {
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
                if(_time>=RecordLimit)EndRecording();
            }catch(Exception e){EndRecording();AppStatus.Set("Motion recording stopped: "+e.Message);}
        }
        /// <summary>Servo no-load speed when the servo part carries no rating: 0.12 s per 60 deg,
        /// typical of hobby micro servos at 4.8 V (assumed).</summary>
        public const float DefaultServoSecondsPer60=.12f;
        /// <summary>Servo position-loop gain (1/s): 20 ms time constant near the target, so a
        /// step runs at the rated slew speed until the last few degrees, like a hobby servo.</summary>
        public const float ServoGain=50f;
        /// <summary>Slew limit (deg/s) from whichever side of the mate is a rated servo.</summary>
        public static float ServoRate(MateData mate)
        {
            if(Models.TryGetValue(mate.b,out var b)&&b!=null&&b.OutputType=="servo"&&b.SecondsPer60Deg>0)return 60/b.SecondsPer60Deg;
            if(Models.TryGetValue(mate.a,out var a)&&a!=null&&a.OutputType=="servo"&&a.SecondsPer60Deg>0)return 60/a.SecondsPer60Deg;
            return 60/DefaultServoSecondsPer60;
        }
        /// <summary>Rotor spin shown on screen (thrust comes from throttle, not spin; bodies are capped at AssemblySystem.MaxSpin).</summary>
        public const float VisibleRotorRpm=600;
        /// <summary>Rotor drag torque per newton of thrust (Q/T, m). Assumed for 5-10 inch props.</summary>
        public const float RotorTorqueArm=.01f;
        /// <summary>Average piston speed at which the lumped supply/port model gives zero net pressure.</summary>
        public const float PneumaticFreeSpeed=2f;
        /// <summary>Running-mean window (s) for that speed. A crank's piston passes through zero
        /// speed twice a turn; an instantaneous law then keeps adding energy and the motor runs
        /// away. Averaged over several strokes it has a real no-load speed: mean piston speed
        /// 2 m/s, i.e. rpm = 60 x 2 / (2 x stroke).</summary>
        public const float PneumaticAveraging=.1f;
        static readonly Dictionary<string,float> PneumaticMean=new Dictionary<string,float>();
        static readonly Dictionary<string,float> ThrustSigns=new Dictionary<string,float>();
        public static Vector3 ThrustDirection(MateData mate,Vector3 axis)
        {
            if(!ThrustSigns.TryGetValue(mate.a,out float sign)){sign=Vector3.Dot(axis,Vector3.up)<-.01f?-1:1;ThrustSigns[mate.a]=sign;}
            return axis*sign;
        }
        /// <summary>+1 when the rotor's drag torque on the frame points along its thrust (yaw mixing).</summary>
        public static float RotorYawSign(MateData mate,Vector3 axis)=>-Mathf.Sign(mate.target)*Mathf.Sign(Vector3.Dot(axis,ThrustDirection(mate,axis)));
        /// <summary>Double-acting cylinder with an ideally timed valve: supply pressure
        /// (target, kPa gauge) on the bore area (effort = bore diameter, m) always pushes
        /// in the direction of travel; from rest it pushes toward the farther stroke end.
        /// Net pressure falls linearly to zero as the piston's running-mean speed reaches
        /// PneumaticFreeSpeed (supply/port flow limit).
        /// Rod-side area loss, air compressibility and valve lag are not modelled.</summary>
        static float Pneumatic(MateData mate,ParametricModel model)
        {
            if(!Models.TryGetValue(mate.b,out var cylinder)||cylinder==null)return 0;
            var body=model.GetComponent<Rigidbody>();var other=cylinder.GetComponent<Rigidbody>();if(body==null)return 0;
            var axis=model.transform.TransformDirection(mate.axisA).normalized;
            float speed=Vector3.Dot(body.linearVelocity-(other!=null?other.linearVelocity:Vector3.zero),axis);
            float position=Vector3.Dot(model.transform.TransformPoint(mate.anchorA)-cylinder.transform.TransformPoint(mate.anchorB),axis);
            float direction=Mathf.Abs(speed)>.002f?Mathf.Sign(speed):position>0?-1:1;
            string key=mate.a+"/"+mate.b;PneumaticMean.TryGetValue(key,out float mean);
            mean+=(Mathf.Abs(speed)-mean)*Mathf.Min(1,Time.fixedDeltaTime/PneumaticAveraging);PneumaticMean[key]=mean;
            float pressure=Mathf.Max(0,mate.target)*1000f*Mathf.Max(0,1-mean/PneumaticFreeSpeed);
            float force=pressure*PneumaticArea(mate)*direction;
            body.AddForce(axis*force,ForceMode.Force);
            if(other!=null&&!other.isKinematic)other.AddForce(-axis*force,ForceMode.Force);
            return force;
        }
        /// <summary>Bore for a pneumatic piston: the piston's own diameter parameter, else 20 mm.</summary>
        public static float AutoBore(ParametricModel piston)
        {
            var p=piston!=null?piston.Params:null;var d=p?.Get("diameter")??p?.Get("base_diameter")??p?.Get("outer_diameter");
            float bore=d!=null?UnitsUtil.ToMeters(d.value,d.unit):.02f;return Mathf.Clamp(bore,.002f,.5f);
        }
        public static float PneumaticArea(MateData mate)=>Mathf.PI*mate.effort*mate.effort*.25f;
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
