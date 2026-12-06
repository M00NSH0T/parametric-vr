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
        class Saved{public MateData mate;public string drive;public float target;public float sign=1;}
        static readonly List<Saved> Saved_=new List<Saved>();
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
            foreach(var m in links.Where(m=>m.drive=="motor"||m.drive=="servo"||m.drive=="thrust"))
            {
                var s=new Saved{mate=m,drive=m.drive,target=m.target};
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
            _frame=null;_hover=0;
            if(rotors)
            {
                var frameId=links.Where(m=>m.drive=="thrust").GroupBy(m=>m.b).OrderByDescending(g=>g.Count()).First().Key;
                var frame=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(p=>p.InstanceId==frameId);
                _frame=frame!=null?frame.GetComponent<Rigidbody>():null;
                if(_frame==null||_frame.isKinematic){AppStatus.Set("Rotors must be mated to a free (unanchored) frame");Saved_.Clear();return false;}
                float maxThrust=Saved_.Where(s=>s.drive=="thrust").Sum(s=>s.mate.effort);
                float weight=GroupMass(_frame)*Physics.gravity.magnitude;
                if(maxThrust<=weight*1.05f){AppStatus.Set($"Rotors give {maxThrust:0.0} N in total but the craft weighs {weight:0.0} N: raise max thrust per rotor");Saved_.Clear();return false;}
                _hover=weight/maxThrust;_altitudeTarget=_frame.worldCenterOfMass.y;
                // Yaw control needs counter-rotating rotors. If every rotor was set to
                // spin the same way, alternate them around the frame (CW, CCW, ...).
                var thrusters=Saved_.Where(s=>s.drive=="thrust").ToList();
                if(thrusters.Count>=2&&thrusters.Count%2==0&&thrusters.All(s=>s.sign==thrusters[0].sign))
                {
                    var models=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);var centre=_frame.worldCenterOfMass;var fwd=_frame.transform.forward;var up=_frame.transform.up;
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
            Saved_.Clear();bool was=Active;Active=false;_frame=null;Kind="none";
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
            var f=_frame;
            return new{active=Active,kind=Kind,status=_status,hover_throttle=_hover,
                altitude_m=f!=null?f.worldCenterOfMass.y:(float?)null,altitude_target_m=f!=null?_altitudeTarget:(float?)null,
                tilt_deg=f!=null?Vector3.Angle(f.transform.up,Vector3.up):(float?)null,
                speed_m_s=f!=null?f.linearVelocity.magnitude:(float?)null,
                drives=Saved_.Select(s=>new{part=s.mate.a,drive=s.mate.drive,target=s.mate.target}).ToArray()};
        }
        static Vector3 WorldAxis(MateData m)
        {
            var model=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(p=>p.InstanceId==m.a);
            return model!=null?model.transform.TransformDirection(m.axisA).normalized:Vector3.right;
        }
        static float GroupMass(Rigidbody frame)
        {
            var ids=new HashSet<string>();var queue=new Queue<string>();queue.Enqueue(frame.GetComponent<ParametricModel>().InstanceId);
            while(queue.Count>0){var id=queue.Dequeue();if(!ids.Add(id))continue;foreach(var m in AssemblySystem.Links){if(m.a==id)queue.Enqueue(m.b);if(m.b==id)queue.Enqueue(m.a);}}
            return FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(p=>ids.Contains(p.InstanceId)).Select(p=>p.GetComponent<Rigidbody>()).Where(b=>b!=null&&!b.isKinematic).Sum(b=>b.mass);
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
            foreach(var s in Saved_)
            {
                if(s.drive=="motor"){s.mate.drive="motor";s.mate.target=s.sign*Mathf.Abs(s.target)*_throttle;}
                else if(s.drive=="servo")s.mate.target=_steer*SteerLimitDeg;
            }
            _status=$"throttle {_throttle:+0.00;-0.00} steer {_steer*SteerLimitDeg:+0;-0}°";
        }
        static void Fly()
        {
            var f=_frame;if(f==null){End();return;}
            float dt=Time.fixedDeltaTime,g=Physics.gravity.magnitude;
            // Altitude hold: the throttle stick commands a climb rate.
            _altitudeTarget+=_throttle*ClimbRate*dt;
            float z=f.worldCenterOfMass.y,vz=f.linearVelocity.y;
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
            // Inertia of the frame plus rotors (rotor masses at their arm radius).
            var rotors=new List<(Saved s,Rigidbody body,Vector3 r,float yawSign)>();
            float inertiaTilt=0,inertiaYaw=0,mass=f.mass;
            var I=f.inertiaTensor;inertiaTilt=(I.x+I.z)*.5f;inertiaYaw=I.y;
            foreach(var s in Saved_.Where(s=>s.drive=="thrust"))
            {
                var model=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(p=>p.InstanceId==s.mate.a);if(model==null)continue;
                var hinge=model.GetComponent<HingeJoint>();var rb=model.GetComponent<Rigidbody>();if(hinge==null||rb==null)continue;
                var axis=model.transform.TransformDirection(hinge.axis);
                var r=model.transform.TransformPoint(hinge.anchor)-f.worldCenterOfMass;
                rotors.Add((s,rb,r,RobotDrives.RotorYawSign(s.mate.target==0?new MateData{a=s.mate.a,target=s.sign}:s.mate,axis)));
                var rp=Vector3.ProjectOnPlane(r,up);inertiaTilt+=rb.mass*rp.sqrMagnitude*.5f;inertiaYaw+=rb.mass*rp.sqrMagnitude;
            }
            if(rotors.Count==0){End();return;}
            var tiltTorque=tiltAccel*inertiaTilt;float yawTorque=yawAccel*inertiaYaw;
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
            for(int i=0;i<n;i++)
            {
                var s=rotors[i].s;float limit=s.mate.effort;
                float throttle=Mathf.Clamp(thrusts[i]/Mathf.Max(1e-6f,limit),0,1);
                s.mate.drive="thrust";s.mate.target=s.sign*Mathf.Max(.0001f,throttle*100);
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
