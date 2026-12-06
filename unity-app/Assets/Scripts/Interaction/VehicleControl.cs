using System;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Test-drive mode: maps controller sticks (or AI-bridge input) onto the drives of a
    /// running mechanism. Ground vehicles: motor drives = throttle, servo drives = steering.
    /// Rotorcraft (thrust drives): an attitude / altitude-hold flight controller mixes the
    /// sticks into per-rotor throttle. Drive targets are restored when the mode ends.
    /// Sticks (mode 2): left Y throttle / climb, left X yaw, right X steer / roll, right Y pitch.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class VehicleControl : MonoBehaviour
    {
        public static bool Active{get;private set;}
        public static string Kind{get;private set;}="none";
        public static string Status=>_status;
        class Saved{public MateData mate;public string drive;public float target;public float sign=1;public ParametricModel model;public bool steered;}
        static readonly List<Saved> Saved_=new List<Saved>();
        /// <summary>Wheels turning on the servo-steered part (axle beam or knuckle). Their axle
        /// line meets the fixed axle line at the turn centre.</summary>
        static readonly List<Saved> SteeredWheels_=new List<Saved>();
        static float? _turnRadius;
        /// <summary>Every free body welded or hinged to the frame (battery, motors, rotors).</summary>
        static readonly List<Rigidbody> Craft_=new List<Rigidbody>();
        static float _collective,_thrust;
        static float _throttle,_steer,_yaw,_pitch,_roll,_remoteUntil;
        static Rigidbody _frame;static float _altitudeTarget,_hover;static string _status="";
        public const float SteerLimitDeg=30,TiltLimitDeg=20,ClimbRate=.6f,YawRate=1.5f;

        public static bool Begin()
        {
            if(!AssemblySystem.IsSimulating){AppStatus.Set("Run physics first, then start the test drive");return false;}
            End();
            var links=AssemblySystem.Links.ToList();
            bool rotors=links.Any(m=>m.drive=="thrust");
            if(!rotors&&!links.Any(m=>m.drive=="motor"||m.drive=="servo")){AppStatus.Set("Test drive needs motor/servo drives (vehicle) or thrust drives (rotorcraft)");return false;}
            Kind=rotors?"rotorcraft":"vehicle";
            Vector3? reference=null;
            var all=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
            foreach(var m in links.Where(m=>m.drive=="motor"||m.drive=="servo"||m.drive=="thrust"))
            {
                var s=new Saved{mate=m,drive=m.drive,target=m.target,model=all.FirstOrDefault(p=>p.InstanceId==m.a)};
                if(m.drive=="motor")
                {
                    // Mirror-mounted wheels spin the opposite way about their own axes;
                    // align every wheel to the first so +throttle rolls them all forward.
                    var axis=WorldAxis(m);if(reference==null)reference=axis;
                    s.sign=(Vector3.Dot(axis,reference.Value)<0?-1:1)*(m.target<0?-1:1);
                    if(Mathf.Abs(m.target)<1)s.target=120;
                }
                if(m.drive=="thrust"){s.sign=m.target<0?-1:1;if(Mathf.Abs(m.target)<1)s.target=0;}
                Saved_.Add(s);
            }
            SteeredWheels_.Clear();_turnRadius=null;
            if(!rotors)
            {
                var steeredParts=new HashSet<string>(Saved_.Where(s=>s.drive=="servo").Select(s=>s.mate.a));
                foreach(var m in links.Where(m=>m.kind=="revolute"&&steeredParts.Contains(m.b)))SteeredWheels_.Add(new Saved{mate=m,model=all.FirstOrDefault(p=>p.InstanceId==m.a)});
                foreach(var s in Saved_)s.steered=s.drive=="motor"&&steeredParts.Contains(s.mate.b);
                // Right stick turns right however the servo is mounted (upside down, rear steer):
                // a positive servo angle turns the steered part about its hinge axis.
                var drivers=Saved_.Where(s=>s.drive=="motor"&&s.model!=null).ToList();var fixedWheels=drivers.Where(s=>!s.steered).ToList();
                // +throttle drives toward the steered wheels: the nose of a car.
                if(fixedWheels.Count>0&&SteeredWheels_.Count>0)
                {
                    var steeredAt=SteeredWheels_.Aggregate(Vector3.zero,(sum,w)=>sum+WheelCentre(w))/SteeredWheels_.Count;
                    var fixedAt=fixedWheels.Aggregate(Vector3.zero,(sum,w)=>sum+WheelCentre(w))/fixedWheels.Count;
                    if(Vector3.Dot(steeredAt-fixedAt,Forward(drivers[0]))<0)foreach(var s in drivers)s.sign=-s.sign;
                }
                foreach(var s in Saved_.Where(s=>s.drive=="servo"))
                {
                    float ahead=1;
                    if(fixedWheels.Count>0&&SteeredWheels_.Count>0)
                    {
                        var steeredAt=SteeredWheels_.Aggregate(Vector3.zero,(sum,w)=>sum+WheelCentre(w))/SteeredWheels_.Count;
                        var fixedAt=fixedWheels.Aggregate(Vector3.zero,(sum,w)=>sum+WheelCentre(w))/fixedWheels.Count;
                        ahead=Vector3.Dot(steeredAt-fixedAt,Forward(drivers[0]))<0?-1:1;
                    }
                    s.sign=(Vector3.Dot(WorldAxis(s.mate),Vector3.up)<0?-1:1)*ahead;
                }
            }
            _frame=null;_hover=0;
            if(rotors)
            {
                var frameId=links.Where(m=>m.drive=="thrust").GroupBy(m=>m.b).OrderByDescending(g=>g.Count()).First().Key;
                var frame=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(p=>p.InstanceId==frameId);
                _frame=frame!=null?frame.GetComponent<Rigidbody>():null;
                if(_frame==null||_frame.isKinematic){AppStatus.Set("Rotors must be mated to a free (unanchored) frame");Saved_.Clear();return false;}
                float maxThrust=Saved_.Where(s=>s.drive=="thrust").Sum(s=>s.mate.effort);
                Craft_.Clear();Craft_.AddRange(GroupBodies(_frame));
                float weight=Craft_.Sum(b=>b.mass)*Physics.gravity.magnitude;
                if(maxThrust<=weight*1.05f){AppStatus.Set($"Rotors give {maxThrust:0.0} N in total but the craft weighs {weight:0.0} N: raise max thrust per rotor");Saved_.Clear();Craft_.Clear();return false;}
                _hover=weight/maxThrust;Craft(out var centre0,out _,out _);_altitudeTarget=centre0.y;_collective=_hover;_thrust=0;
                // Yaw control needs counter-rotating rotors. If every rotor was set to
                // spin the same way, alternate them around the frame (CW, CCW, ...).
                var thrusters=Saved_.Where(s=>s.drive=="thrust").ToList();
                if(thrusters.Count>=2&&thrusters.Count%2==0&&thrusters.All(s=>s.sign==thrusters[0].sign))
                {
                    var models=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);var centre=centre0;var fwd=_frame.transform.forward;var up=_frame.transform.up;
                    float Angle(Saved s){var m=models.FirstOrDefault(p=>p.InstanceId==s.mate.a);return m==null?0:Vector3.SignedAngle(fwd,Vector3.ProjectOnPlane(m.transform.position-centre,up),up);}
                    var ordered=thrusters.OrderBy(Angle).ToList();for(int i=0;i<ordered.Count;i++)ordered[i].sign=i%2==0?1:-1;
                }
                if(!AssemblySystem.Gravity)AppStatus.Set("Note: gravity is off; turn it on for a meaningful flight test");
            }
            _throttle=_steer=_yaw=_pitch=_roll=0;_remoteUntil=0;Active=true;
            AppStatus.Set(Kind=="vehicle"?"Test drive: left stick throttle, right stick steer. Pause physics to stop.":$"Flight test: hover at {_hover*100:0}% throttle. Left stick climb / yaw, right stick pitch / roll.");
            return true;
        }
        public static void End()
        {
            foreach(var s in Saved_){s.mate.drive=s.drive;s.mate.target=s.target;}
            Saved_.Clear();Craft_.Clear();SteeredWheels_.Clear();_turnRadius=null;bool was=Active;Active=false;_frame=null;Kind="none";
            if(was)AppStatus.Set("Test drive ended; drive settings restored");
        }
        public static void SetRemoteInput(float throttle,float steer,float yaw,float pitch,float roll,float holdSeconds)
        {
            if(!Active)throw new InvalidOperationException("Start the test drive first");
            _throttle=Mathf.Clamp(throttle,-1,1);_steer=Mathf.Clamp(steer,-1,1);_yaw=Mathf.Clamp(yaw,-1,1);_pitch=Mathf.Clamp(pitch,-1,1);_roll=Mathf.Clamp(roll,-1,1);
            _remoteUntil=Time.time+Mathf.Clamp(holdSeconds,0,30);
        }
        public static object Report()
        {
            var f=_frame;Vector3 centre=Vector3.zero,velocity=Vector3.zero;if(f!=null)Craft(out centre,out velocity,out _);
            return new{active=Active,kind=Kind,status=_status,hover_throttle=_hover,
                collective=f!=null?_collective:(float?)null,thrust_n=f!=null?_thrust:(float?)null,
                weight_n=f!=null?Craft_.Where(b=>b!=null).Sum(b=>b.mass)*Physics.gravity.magnitude:(float?)null,
                altitude_m=f!=null?centre.y:(float?)null,altitude_target_m=f!=null?_altitudeTarget:(float?)null,
                tilt_deg=f!=null?Vector3.Angle(f.transform.up,Vector3.up):(float?)null,
                speed_m_s=f!=null?velocity.magnitude:(float?)null,turn_radius_m=_turnRadius,
                drives=Saved_.Select(s=>new{part=s.mate.a,drive=s.mate.drive,target=s.mate.target}).ToArray()};
        }
        /// <summary>Centre of mass, its velocity and the world inertia tensor (about that
        /// centre) of the whole craft. The frame plate alone is a small part of it: the
        /// battery and motors set where thrust must balance and how hard the craft is to tilt.</summary>
        static void Craft(out Vector3 centre,out Vector3 velocity,out Matrix4x4 inertia)
        {
            float mass=0;centre=velocity=Vector3.zero;
            foreach(var b in Craft_){if(b==null)continue;mass+=b.mass;centre+=b.mass*b.worldCenterOfMass;velocity+=b.mass*b.linearVelocity;}
            if(mass>0){centre/=mass;velocity/=mass;}else if(_frame!=null){centre=_frame.worldCenterOfMass;velocity=_frame.linearVelocity;}
            inertia=Matrix4x4.zero;
            foreach(var b in Craft_)
            {
                if(b==null)continue;
                var R=Matrix4x4.Rotate(b.rotation*b.inertiaTensorRotation);var t=b.inertiaTensor;var d=b.worldCenterOfMass-centre;
                for(int i=0;i<3;i++)for(int j=0;j<3;j++)
                {
                    float sum=0;for(int k=0;k<3;k++)sum+=R[i,k]*t[k]*R[j,k];
                    inertia[i,j]+=sum+b.mass*((i==j?d.sqrMagnitude:0)-d[i]*d[j]);
                }
            }
            inertia[3,3]=1;
        }
        static Vector3 WorldAxis(MateData m)
        {
            var model=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(p=>p.InstanceId==m.a);
            return model!=null?model.transform.TransformDirection(m.axisA).normalized:Vector3.right;
        }
        static List<Rigidbody> GroupBodies(Rigidbody frame)
        {
            var ids=new HashSet<string>();var queue=new Queue<string>();queue.Enqueue(frame.GetComponent<ParametricModel>().InstanceId);
            while(queue.Count>0){var id=queue.Dequeue();if(!ids.Add(id))continue;foreach(var m in AssemblySystem.Links){if(m.a==id)queue.Enqueue(m.b);if(m.b==id)queue.Enqueue(m.a);}}
            return FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(p=>ids.Contains(p.InstanceId)).Select(p=>p.GetComponent<Rigidbody>()).Where(b=>b!=null&&!b.isKinematic).ToList();
        }
        void Update()
        {
            if(!Active)return;
            if(!AssemblySystem.IsSimulating){End();return;}
            if(RigRefs.IsXR&&Time.time>_remoteUntil)
            {
                var l=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.LTouch);var r=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
                _throttle=l.y;_yaw=l.x;_steer=r.x;_roll=r.x;_pitch=r.y;
            }
            else if(!RigRefs.IsXR&&Time.time>_remoteUntil)
            {
                _throttle=(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0);_steer=_roll=(Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0);
                _yaw=(Input.GetKey(KeyCode.E)?1:0)-(Input.GetKey(KeyCode.Q)?1:0);_pitch=(Input.GetKey(KeyCode.UpArrow)?1:0)-(Input.GetKey(KeyCode.DownArrow)?1:0);
            }
        }
        void FixedUpdate()
        {
            if(!Active||!AssemblySystem.IsSimulating)return;
            if(Kind=="vehicle"){Drive();return;}
            Fly();
        }
        static void Drive()
        {
            bool servo=false;
            foreach(var s in Saved_)if(s.drive=="servo"){servo=true;s.mate.target=s.sign*_steer*SteerLimitDeg;}
            Saved first=null,fixedWheel=null;Vector3 mid=Vector3.zero,fixedMid=Vector3.zero;int count=0,fixedCount=0;
            foreach(var s in Saved_)
            {
                if(s.drive!="motor"||s.model==null)continue;
                var c=WheelCentre(s);if(first==null)first=s;mid+=c;count++;
                if(!s.steered){if(fixedWheel==null)fixedWheel=s;fixedMid+=c;fixedCount++;}
            }
            _turnRadius=null;
            if(first==null){_status=$"steer {_steer*SteerLimitDeg:+0;-0}°";return;}
            mid/=count;
            // Electronic differential: with servo steering, every driven wheel turns at its own
            // distance from the turn centre (where the fixed axle line meets the steered axle
            // line), so no wheel scrubs. Equal-speed wheels would act as a locked axle and the
            // car would push straight on.
            bool turning=false;Vector3 centre=Vector3.zero,pr=Vector3.zero;float reference=1;
            if(servo&&SteeredWheels_.Count>0&&fixedWheel!=null)
            {
                pr=Flat(fixedMid/fixedCount);var ar=Flat(WorldAxis(fixedWheel.mate));
                var steeredWheel=SteeredWheels_[0];var af=Flat(WorldAxis(steeredWheel.mate));var d=Flat(WheelCentre(steeredWheel))-pr;
                float det=af.x*ar.z-ar.x*af.z;
                if(Mathf.Abs(det)>.02f*ar.magnitude*af.magnitude) // steered more than about 1 deg
                {
                    centre=pr+ar*((af.x*d.z-d.x*af.z)/det);reference=Vector3.Distance(pr,centre);
                    turning=reference>1e-3f&&reference<1000;if(turning)_turnRadius=reference;
                }
            }
            // Skid steer (no servo): left and right wheels mix throttle and steer.
            var right=Vector3.Cross(Vector3.up,Forward(first));float half=0;
            if(!servo)foreach(var s in Saved_)if(s.drive=="motor"&&s.model!=null)half=Mathf.Max(half,Mathf.Abs(Vector3.Dot(Flat(WheelCentre(s)-mid),right)));
            foreach(var s in Saved_)
            {
                if(s.drive!="motor")continue;
                float command=_throttle;
                if(turning&&s.model!=null)
                {
                    var r=Flat(WheelCentre(s))-centre;
                    command*=r.magnitude/reference*(Vector3.Dot(r,pr-centre)<0?-1:1);
                }
                else if(!servo&&half>1e-4f&&s.model!=null)command=Mathf.Clamp(_throttle-_steer*Vector3.Dot(Flat(WheelCentre(s)-mid),right)/half,-1,1);
                s.mate.drive="motor";s.mate.target=s.sign*Mathf.Abs(s.target)*command;
            }
            _status=$"throttle {_throttle:+0.00;-0.00} steer {_steer*SteerLimitDeg:+0;-0}°"+(_turnRadius.HasValue?$" · turn radius {_turnRadius.Value:0.00} m":servo?"":" · skid steer");
        }
        static Vector3 Flat(Vector3 v)=>new Vector3(v.x,0,v.z);
        /// <summary>Wheel centre: the hinge anchor on the wheel, in world space.</summary>
        static Vector3 WheelCentre(Saved s)
        {
            if(s.model==null)return Vector3.zero;var hinge=s.mate.joint as HingeJoint;
            return hinge!=null?s.model.transform.TransformPoint(hinge.anchor):s.model.transform.position;
        }
        /// <summary>Ground direction a driven wheel rolls for +throttle (v = w x r at the contact).</summary>
        static Vector3 Forward(Saved s){var f=Flat(Vector3.Cross(WorldAxis(s.mate),Vector3.up)*s.sign);return f.sqrMagnitude>1e-8f?f.normalized:Vector3.forward;}
        static void Fly()
        {
            var f=_frame;if(f==null){End();return;}
            float dt=Time.fixedDeltaTime,g=Physics.gravity.magnitude;
            Craft(out var centre,out var velocity,out var inertia);
            // Altitude hold: the throttle stick commands a climb rate.
            _altitudeTarget+=_throttle*ClimbRate*dt;
            float z=centre.y,vz=velocity.y;
            _altitudeTarget=Mathf.Clamp(_altitudeTarget,z-1,z+1);
            float tilt=Mathf.Max(.5f,Vector3.Dot(f.transform.up,Vector3.up));
            float collective=Mathf.Clamp(_hover*(1+(2.5f*(_altitudeTarget-z)-2f*vz)/g)/tilt,0,1);
            // Attitude: stick tilts the craft (yaw-relative), PD on the tilt error.
            var forward=Vector3.ProjectOnPlane(f.transform.forward,Vector3.up).normalized;if(forward.sqrMagnitude<.5f)forward=Vector3.forward;
            var right=Vector3.Cross(Vector3.up,forward);
            var desiredUp=Quaternion.AngleAxis(_pitch*TiltLimitDeg,right)*Quaternion.AngleAxis(-_roll*TiltLimitDeg,forward)*Vector3.up;
            var error=Vector3.Cross(f.transform.up,desiredUp);
            var omega=f.angularVelocity;
            var up=f.transform.up;
            var tiltRate=Vector3.ProjectOnPlane(omega,up);
            const float wn=7f,zeta=.8f;
            var tiltAccel=wn*wn*Vector3.ProjectOnPlane(error,up)-2*zeta*wn*tiltRate;
            float yawAccel=3f*(_yaw*YawRate-Vector3.Dot(omega,up));
            // Rotor arms are measured from the whole craft's centre of mass.
            var rotors=new List<(Saved s,Vector3 r,float yawSign)>();
            foreach(var s in Saved_.Where(s=>s.drive=="thrust"))
            {
                var model=s.model;var hinge=s.mate.joint as HingeJoint;if(model==null||hinge==null)continue;
                var axis=model.transform.TransformDirection(hinge.axis);
                var r=model.transform.TransformPoint(hinge.anchor)-centre;
                rotors.Add((s,r,RobotDrives.RotorYawSign(s.mate.target==0?new MateData{a=s.mate.a,target=s.sign}:s.mate,axis)));
            }
            if(rotors.Count==0){End();return;}
            var tiltTorque=inertia.MultiplyVector(tiltAccel);float yawTorque=yawAccel*Vector3.Dot(up,inertia.MultiplyVector(up));
            // Mixer: least-squares thrust split T = A^T (A A^T)^-1 b, rows: total thrust,
            // torque about two in-plane axes, yaw drag torque.
            int n=rotors.Count;
            var A=new float[4,n];var b=new float[4];
            var ax1=right;var ax2=forward;
            for(int i=0;i<n;i++)
            {
                var t=Vector3.Cross(rotors[i].r,up);
                A[0,i]=1;A[1,i]=Vector3.Dot(t,ax1);A[2,i]=Vector3.Dot(t,ax2);A[3,i]=rotors[i].yawSign*RobotDrives.RotorTorqueArm;
            }
            b[0]=collective*rotors.Sum(x=>x.s.mate.effort);b[1]=Vector3.Dot(tiltTorque,ax1);b[2]=Vector3.Dot(tiltTorque,ax2);b[3]=yawTorque;
            var thrusts=LeastSquares(A,b,n);
            _collective=collective;_thrust=0;
            for(int i=0;i<n;i++)
            {
                var s=rotors[i].s;float limit=s.mate.effort;
                float throttle=Mathf.Clamp(thrusts[i]/Mathf.Max(1e-6f,limit),0,1);
                s.mate.drive="thrust";s.mate.target=s.sign*Mathf.Max(.0001f,throttle*100);
                _thrust+=Mathf.Abs(s.mate.target)/100*limit;
            }
            _status=$"alt {z:0.00}/{_altitudeTarget:0.00} m · tilt {Vector3.Angle(up,Vector3.up):0} deg · collective {collective*100:0}%";
        }
        static float[] LeastSquares(float[,] A,float[] b,int n)
        {
            // Solve (A A^T) y = b with Gaussian elimination (4x4), then T = A^T y.
            var M=new double[4,5];
            for(int r=0;r<4;r++){for(int c=0;c<4;c++){double sum=0;for(int k=0;k<n;k++)sum+=A[r,k]*A[c,k];M[r,c]=sum+(r==c?1e-9:0);}M[r,4]=b[r];}
            for(int col=0;col<4;col++)
            {
                int pivot=col;for(int r=col+1;r<4;r++)if(Math.Abs(M[r,col])>Math.Abs(M[pivot,col]))pivot=r;
                if(Math.Abs(M[pivot,col])<1e-12)continue;
                for(int c=0;c<5;c++){var tmp=M[col,c];M[col,c]=M[pivot,c];M[pivot,c]=tmp;}
                for(int r=0;r<4;r++)if(r!=col){double factor=M[r,col]/M[col,col];for(int c=col;c<5;c++)M[r,c]-=factor*M[col,c];}
            }
            var y=new double[4];for(int r=0;r<4;r++)y[r]=Math.Abs(M[r,r])<1e-12?0:M[r,4]/M[r,r];
            var t=new float[n];for(int k=0;k<n;k++){double sum=0;for(int r=0;r<4;r++)sum+=A[r,k]*y[r];t[k]=(float)sum;}
            return t;
        }
    }
}
