using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>One piece of a tracked hand as a capsule (world, metres): used to black the hand out of scan photos.</summary>
    public struct HandCapsule{public Vector3 A,B;public float Radius;public HandCapsule(Vector3 a,Vector3 b,float r){A=a;B=b;Radius=r;}}

    /// <summary>What the hand tracker says right now: the hand holding the part (its wrist frame and where between palm
    /// and fingertips the part sits) and every tracked hand as capsules.</summary>
    public class HeldHandSample
    {
        public bool Tracked;
        public Pose Wrist;
        public Vector3 GripCentre;
        public readonly List<HandCapsule> Capsules=new List<HandCapsule>();
    }

    /// <summary>
    /// HSET-40 (owner, 2026-12-13: "yes I want to be able to turn objects in my hand and scan them"). Reads the Quest's
    /// hand tracking (OpenXR hand skeleton, 26 joints) while the other hand keeps its controller. The holding hand's wrist
    /// gives the frame the part is fixed in while one grip lasts; the joints give capsules to mask the fingers out.
    /// </summary>
    public static class HeldHand
    {
        /// <summary>Integration checks replace the tracker with a rendered hand.</summary>
        public static Func<HeldHandSample> Override;
        static OVRPlugin.HandState _state=new OVRPlugin.HandState();
        static Transform _space;
        static readonly Vector3[] Joints=new Vector3[26];

        /// <summary>Hands and controllers together (Quest 3): the free hand is tracked while the other holds its controller.</summary>
        public static bool SetHandsWithControllers(bool on)
        {
            if(!Core.RigRefs.IsXR)return false;
            try{return OVRPlugin.SetSimultaneousHandsAndControllersEnabled(on);}catch(Exception e){Debug.LogWarning("Hands with controllers: "+e.Message);return false;}
        }

        /// <summary>The tracked hand nearest the middle of <paramref name="head"/>'s view is taken as the one holding the part.</summary>
        public static HeldHandSample Sample(Transform head)
        {
            if(Override!=null)return Override();
            var best=new HeldHandSample();
            if(!Core.RigRefs.IsXR)return best;
            if(_space==null){var rig=UnityEngine.Object.FindAnyObjectByType<OVRCameraRig>();_space=rig!=null?rig.trackingSpace:null;}
            float bestScore=float.MaxValue;
            foreach(var hand in new[]{OVRPlugin.Hand.HandLeft,OVRPlugin.Hand.HandRight})
            {
                if(!OVRPlugin.GetHandState(OVRPlugin.Step.Render,hand,ref _state))continue;
                if((_state.Status&OVRPlugin.HandStatus.HandTracked)==0||_state.BonePositions==null||_state.BonePositions.Length<26)continue;
                for(int i=0;i<26;i++)Joints[i]=World(_state.BonePositions[i].FromFlippedZVector3f());
                AddCapsules(Joints,best.Capsules);
                var wrist=new Pose(World(_state.RootPose.Position.FromFlippedZVector3f()),WorldRotation(_state.RootPose.Orientation.FromFlippedZQuatf()));
                // Between the palm and the thumb, index and middle fingertips: where a part held in the fingers sits.
                var grip=(Joints[0]+(Joints[5]+Joints[10]+Joints[15])/3f)*.5f;
                bool confident=_state.HandConfidence==OVRPlugin.TrackingConfidence.High;
                float score=(head!=null?Vector3.Angle(head.forward,grip-head.position):0)+(confident?0:180);
                if(score<bestScore){bestScore=score;best.Tracked=confident;best.Wrist=wrist;best.GripCentre=grip;}
            }
            return best;
        }

        /// <summary>OpenXR hand joints (palm 0, wrist 1, thumb 2–5, index 6–10, middle 11–15, ring 16–20, little 21–25)
        /// as capsules a little fatter than real fingers, so tracking error does not leave a rim of finger in the photo.</summary>
        public static void AddCapsules(Vector3[] j,List<HandCapsule> into)
        {
            for(int i=2;i<5;i++)into.Add(new HandCapsule(j[i],j[i+1],.012f));
            for(int finger=0;finger<4;finger++)
            {
                int b=6+finger*5;
                for(int i=b+1;i<b+4;i++)into.Add(new HandCapsule(j[i],j[i+1],finger<2?.011f:.010f));
                into.Add(new HandCapsule(j[1],j[b+1],.018f));          // the palm, wrist to each knuckle
            }
            into.Add(new HandCapsule(j[1],j[3],.016f));                  // thumb base
        }

        static Vector3 World(Vector3 p)=>_space!=null?_space.TransformPoint(p):p;
        static Quaternion WorldRotation(Quaternion q)=>_space!=null?_space.rotation*q:q;
    }
}
