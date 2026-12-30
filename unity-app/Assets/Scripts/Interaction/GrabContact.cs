using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Solid assembly (owner, 2026-12-04: "I'd like these parts to be collidable"; 2026-12-20:
    /// "make it so I can't move a part through another, unless there's a hole or other geometry
    /// large enough ... I'd like the collision and physics to be on by default. I should be able
    /// to temporarily disable it to put pieces together, and once enabled again, it should
    /// attempt to align everything with minimal disruption"). Collisions are on by default.
    /// While a part or group is held outside the physics run, it travels from where it last was
    /// to where the hand puts it in steps of half its smallest size (1.5 to 10 mm) and is pushed out of every other
    /// part at each step (SolidContact: both parts' real shapes, holes included), so it slides
    /// along surfaces, seats in bores and cannot jump through a thin wall. Parts mated to the
    /// held part, gears meshed with it and its own group are not tested against it. Open meshes
    /// (some imports) fall back to the held part's convex hull. Turning collisions back on runs
    /// Settle: pins near bores snap in, then overlapping parts are separated by the smallest moves.
    /// A held bore on a matching shaft (or a held shaft in a matching bore) rides it (owner, 2026-12-20
    /// headset test: "trying to slide a ball bearing onto a shaft didn't really work. If I got it slid on and
    /// tried moving it, the shaft would just pop out"): while they overlap along the axis the held part keeps
    /// to the shaft's axis, sliding along it and turning about it as the hand moves, and comes off only past an
    /// end. Its own fit surfaces do not count as contact (a 3.175 mm bore on a 3.175 mm rod, faceted, always
    /// "overlaps" by hundredths of a millimetre, and a hand is never tilted exactly right); shoulders and other
    /// parts still stop it. A mate between them follows the slide, and is removed when the part comes off.
    /// </summary>
    public static class GrabContact
    {
        public static bool Enabled=true;
        class Set
        {
            public readonly List<Transform> parts=new List<Transform>();public readonly List<ParametricModel> models=new List<ParametricModel>();
            public readonly List<MeshCollider> probes=new List<MeshCollider>();public readonly HashSet<Collider> own=new HashSet<Collider>();
            public readonly List<Vector3> lastPosition=new List<Vector3>();public readonly List<Quaternion> lastRotation=new List<Quaternion>();
            public Guide guide,misfit;public readonly HashSet<string> engaged=new HashSet<string>();
            /// <summary>Parts mated to the held group (through any chain of mates, gear meshes and groups) that come along.</summary>
            public readonly List<Follower> followers=new List<Follower>();public readonly HashSet<ParametricModel> followerParts=new HashSet<ParametricModel>();
            public readonly Dictionary<ParametricModel,(Vector3 p,Quaternion r)> prev=new Dictionary<ParametricModel,(Vector3,Quaternion)>();
        }
        /// <summary>A part carried by the one it is mated to: rigidly, except along what its mate leaves free
        /// (a turning part does not turn its shaft; a sliding one does not push it along).</summary>
        class Follower{public ParametricModel part,parent;public MateData mate;public Fits.Pair pair;}
        /// <summary>A held part's cylinder riding a matching cylinder of another part (radii in real metres).</summary>
        class Guide
        {
            public ParametricModel held,other;public Vector3 heldCentre,heldAxis,otherCentre,otherAxis;public float pin,bore;
            public Vector3 Axis=>other.transform.TransformDirection(otherAxis).normalized;
            public Vector3 Origin=>other.transform.TransformPoint(otherCentre);
        }
        /// <summary>The part the hand's held group is riding (its shaft or its bore), or null.</summary>
        public static ParametricModel GuideFor(int hand)=>Sets.TryGetValue(hand,out var set)&&set.guide!=null?set.guide.other:null;
        static (ParametricModel held,ParametricModel other) _lastRide,_lastMisfit;
        /// <summary>The shaft (or bore) the last released group rode, once (the fit card).</summary>
        public static (ParametricModel held,ParametricModel other) TakeLastRide(){var r=_lastRide;_lastRide=default;return r;}
        /// <summary>A shaft the last released group was at but did not fit (a bore too small or too loose), once.</summary>
        public static (ParametricModel held,ParametricModel other) TakeLastMisfit(){var r=_lastMisfit;_lastMisfit=default;return r;}
        static readonly Dictionary<int,Set> Sets=new Dictionary<int,Set>();
        static readonly Collider[] Nearby=new Collider[64];
        const int ProbeLayer=2; // Ignore Raycast: probes never take the pointer's hits
        /// <summary>Longest step (real metres) a held part takes between contact checks.</summary>
        public const float SweepStep=.0015f;
        /// <summary>Time spent resolving held-part contact in the last frame (ms), for checks.</summary>
        public static float LastMilliseconds;
        /// <summary>Contact time allowed per frame; past it the part waits where it is and catches up next frame (ms).</summary>
        public static float BudgetMs=4;
        /// <summary>Log every sweep step (checks).</summary>
        public static bool Trace;
        /// <summary>False when the last Resolve stopped short of the hand for time.</summary>
        public static bool LastCaughtUp=true;

        public static void Begin(int hand,IEnumerable<Transform> parts)
        {
            End(hand);var set=new Set();
            foreach(var part in parts)
            {
                if(part==null)continue;var model=part.GetComponent<ParametricModel>();var mesh=model!=null?model.GeometryMesh():null;
                set.parts.Add(part);set.lastPosition.Add(part.position);set.lastRotation.Add(part.rotation);
                foreach(var c in part.GetComponentsInChildren<Collider>())set.own.Add(c);
                if(model!=null)set.models.Add(model);
                if(mesh==null||mesh.vertexCount<4)continue;
                // Closed parts use their exact shape; only open meshes need the hull probe.
                var shell=SolidContact.For(mesh);if(shell!=null&&shell.closed)continue;
                var probe=new GameObject("Contact probe"){layer=ProbeLayer};probe.transform.SetParent(part,false);
                var meshCollider=probe.AddComponent<MeshCollider>();
                try{meshCollider.sharedMesh=mesh;meshCollider.convex=true;meshCollider.isTrigger=true;}
                catch(System.Exception){Object.Destroy(probe);continue;}
                // The probe copies the part's collider transform (the collider sits on the part itself).
                var source=model.GetComponent<MeshCollider>();
                if(source!=null&&source.transform!=part){probe.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);probe.transform.localScale=source.transform.localScale;}
                set.probes.Add(meshCollider);set.own.Add(meshCollider);
            }
            Sets[hand]=set;
            foreach(var s in Sets.Values)Gather(s);
            if(set.followers.Count>0)AppStatus.Set("Moving "+(set.followers.Count+set.models.Count)+" mated parts together · what a mate leaves free (turning, sliding) stays with the part you hold; hold the other part with your other hand to move one along it");
        }
        /// <summary>The assembly that comes along with the held group: everything joined to it through mates, gear meshes or
        /// groups, except parts held by the other hand. None when any of it is locked in place (the held part then rides it).</summary>
        static void Gather(Set set)
        {
            set.followers.Clear();set.followerParts.Clear();set.prev.Clear();
            if(AssemblySystem.IsSimulating)return;
            var held=new HashSet<ParametricModel>();foreach(var other in Sets.Values)foreach(var m in other.models)if(m!=null)held.Add(m);
            var byId=new Dictionary<string,ParametricModel>();
            foreach(var m in Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))if(m!=null&&!string.IsNullOrEmpty(m.InstanceId))byId[m.InstanceId]=m;
            var seen=new HashSet<ParametricModel>(set.models.Where(m=>m!=null));var queue=new Queue<ParametricModel>(seen);
            var list=new List<Follower>();bool pinned=false;
            void Visit(ParametricModel parent,string id,MateData mate)
            {
                if(id==null||!byId.TryGetValue(id,out var child)||child==null||seen.Contains(child)||held.Contains(child)||!child.gameObject.activeInHierarchy)return;
                seen.Add(child);if(child.IsLocked)pinned=true;list.Add(new Follower{part=child,parent=parent,mate=mate});queue.Enqueue(child);
            }
            while(queue.Count>0&&list.Count<400)
            {
                var parent=queue.Dequeue();var id=parent.InstanceId;
                foreach(var mate in AssemblySystem.Links)Visit(parent,mate.a==id?mate.b:mate.b==id?mate.a:null,mate);
                foreach(var g in RobotDrives.GearLinks)Visit(parent,g.a==id?g.b:g.b==id?g.a:null,null);
                foreach(var member in SpatialSelection.Members(parent))if(member!=null&&member!=parent)Visit(parent,member.InstanceId,null);
            }
            if(pinned||list.Count==0)return;
            foreach(var f in list)
            {
                if(f.mate!=null&&(f.mate.kind=="cylindrical"||f.mate.kind=="slider"))f.pair=Fits.Find(f.parent,f.part,true);
                set.followers.Add(f);set.followerParts.Add(f.part);
            }
            foreach(var m in set.models.Concat(set.followerParts))if(m!=null)set.prev[m]=(m.transform.position,m.transform.rotation);
        }
        /// <summary>Carries the followers from their parents' last poses to their new ones.</summary>
        static void Follow(Set set)
        {
            if(set.followers.Count==0)return;
            foreach(var f in set.followers)
            {
                var parent=f.parent;var child=f.part;
                if(parent==null||child==null||!set.prev.TryGetValue(parent,out var before))continue;
                var np=parent.transform.position;var nr=parent.transform.rotation;
                var delta=nr*Quaternion.Inverse(before.r);
                if((np-before.p).sqrMagnitude<1e-14f&&Quaternion.Angle(before.r,nr)<1e-4f)continue;
                var cp=child.transform.position;var cr=child.transform.rotation;
                string kind=f.mate?.kind??"fixed";
                Vector3 anchor=Vector3.zero,axis=Vector3.zero;
                if(f.mate!=null){bool isA=f.mate.a==parent.InstanceId;anchor=isA?f.mate.anchorA:f.mate.anchorB;axis=isA?f.mate.axisA:f.mate.axisB;}
                var scale=parent.transform.lossyScale;
                var oldPivot=before.p+before.r*Vector3.Scale(scale,anchor);var newPivot=np+nr*Vector3.Scale(scale,anchor);
                bool free=axis.sqrMagnitude>1e-8f;
                var swing=delta;
                if(free&&(kind=="revolute"||kind=="cylindrical"))swing=delta*Quaternion.Inverse(Twist(delta,(before.r*axis).normalized));
                var position=newPivot+swing*(cp-oldPivot);var rotation=swing*cr;
                if(free&&(kind=="slider"||kind=="cylindrical"))
                {
                    var along=(nr*axis).normalized;float shift=Vector3.Dot(cp-position,along);
                    if(f.pair!=null&&f.pair.pin!=null&&f.pair.bore!=null)
                    {
                        // Stays on: the bore keeps its whole length on the shaft (or as much as it had).
                        var p=f.pair;bool childIsPin=p.pin==child;
                        Vector3 W(ParametricModel m,Vector3 local,Vector3 at,Quaternion turn)=>at+turn*Vector3.Scale(m.transform.lossyScale,local);
                        var childCentre=childIsPin?W(child,p.pinCentre,position,rotation):W(child,p.boreCentre,position,rotation);
                        var parentCentre=childIsPin?W(parent,p.boreCentre,np,nr):W(parent,p.pinCentre,np,nr);
                        float d=Vector3.Dot(childCentre-parentCentre,along);
                        float limit=Mathf.Abs(Fits.Length(p.pin,p.pinAxis)-Fits.Length(p.bore,p.boreAxis))*.5f;
                        float now=Vector3.Dot(W(child,childIsPin?p.pinCentre:p.boreCentre,cp,cr)-parentCentre,along);
                        float lo=Mathf.Min(-limit,now),hi=Mathf.Max(limit,now);
                        shift=Mathf.Clamp(d+shift,lo,hi)-d;
                    }
                    position+=along*shift;
                }
                child.transform.SetPositionAndRotation(position,rotation);
            }
            Physics.SyncTransforms();
            foreach(var m in set.prev.Keys.ToList())if(m!=null)set.prev[m]=(m.transform.position,m.transform.rotation);
        }
        /// <summary>The part of a rotation about this axis (swing-twist).</summary>
        static Quaternion Twist(Quaternion q,Vector3 axis)
        {
            var v=new Vector3(q.x,q.y,q.z);var p=Vector3.Dot(v,axis)*axis;
            float n=Mathf.Sqrt(p.x*p.x+p.y*p.y+p.z*p.z+q.w*q.w);
            return n<1e-6f?Quaternion.identity:new Quaternion(p.x/n,p.y/n,p.z/n,q.w/n);
        }
        /// <summary>True while a hand holds the part or carries it along.</summary>
        public static bool IsHeld(ParametricModel m)=>m!=null&&Sets.Values.Any(s=>s.models.Contains(m)||s.followerParts.Contains(m));
        /// <summary>The parts carried along with the hand's group (checks).</summary>
        public static ParametricModel[] Carried(int hand)=>Sets.TryGetValue(hand,out var set)?set.followerParts.ToArray():new ParametricModel[0];
        public static void End(int hand)
        {
            if(!Sets.TryGetValue(hand,out var set))return;
            foreach(var probe in set.probes)if(probe!=null)Object.Destroy(probe.gameObject);
            Sets.Remove(hand);
            // A carried part that slid along its shaft keeps its new place there.
            foreach(var f in set.followers)
                if(f.mate!=null&&f.mate.kind=="cylindrical"&&f.part!=null&&f.parent!=null)
                {
                    var a=f.mate.a==f.part.InstanceId?f.part:f.parent;var b=a==f.part?f.parent:f.part;
                    f.mate.anchorB=b.transform.InverseTransformPoint(a.transform.TransformPoint(f.mate.anchorA));
                }
            foreach(var s in Sets.Values)Gather(s);
            _lastRide=set.guide!=null&&set.guide.held!=null&&set.guide.other!=null?(set.guide.held,set.guide.other):default;
            _lastMisfit=set.guide==null&&set.misfit!=null&&set.misfit.held!=null&&set.misfit.other!=null?(set.misfit.held,set.misfit.other):default;
            // A turning, sliding or locked mate with a shaft the part rode keeps its new place along it; off the shaft, it goes.
            var ids=new HashSet<string>(set.models.Where(m=>m!=null).Select(m=>m.InstanceId));
            foreach(var partner in set.engaged)
                foreach(var mate in AssemblySystem.Links.Where(m=>(ids.Contains(m.a)&&m.b==partner)||(ids.Contains(m.b)&&m.a==partner)).ToList())
                {
                    if(mate.kind!="revolute"&&mate.kind!="cylindrical"&&mate.kind!="slider"&&mate.kind!="fixed")continue;
                    var other=set.guide?.other;
                    if(other==null||other.InstanceId!=partner)
                    {
                        AssemblySystem.RemoveMate(mate);
                        AppStatus.Set("Off the shaft: its "+mate.kind+" mate was removed · X undoes");continue;
                    }
                    if(mate.kind=="slider")continue;
                    var a=Model(mate.a,set,other);var b=Model(mate.b,set,other);
                    if(a!=null&&b!=null)mate.anchorB=b.transform.InverseTransformPoint(a.transform.TransformPoint(mate.anchorA));
                }
        }
        static ParametricModel Model(string id,Set set,ParametricModel other)=>other!=null&&other.InstanceId==id?other:set.models.FirstOrDefault(m=>m!=null&&m.InstanceId==id);
        /// <summary>Move the held group from its last pose to where the hand has put it, stopping at
        /// other parts. Returns how far it was pushed in total (world metres).</summary>
        public static float Resolve(int hand)
        {
            if(!Sets.TryGetValue(hand,out var set))return 0;
            LastCaughtUp=true;
            if(AssemblySystem.IsSimulating){Remember(set);return 0;}
            if(!Enabled){Remember(set);Follow(set);return 0;}
            Ride(set,hand);
            var others=Others(set);
            // Point shells are built once per shape; do it before the frame's time budget starts.
            foreach(var m in set.models)if(m!=null)SolidContact.For(m.GeometryMesh());
            foreach(var m in others)SolidContact.For(m.GeometryMesh());
            var watch=System.Diagnostics.Stopwatch.StartNew();
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            int n=set.parts.Count;var targetPosition=new Vector3[n];var targetRotation=new Quaternion[n];
            float travel=0;
            for(int i=0;i<n;i++)
            {
                var part=set.parts[i];if(part==null)continue;targetPosition[i]=part.position;targetRotation[i]=part.rotation;
                float reach=set.models.Count>i&&set.models[i]!=null?set.models[i].GetWorldBounds().extents.magnitude:0;
                travel=Mathf.Max(travel,Vector3.Distance(set.lastPosition[i],part.position)+Quaternion.Angle(set.lastRotation[i],part.rotation)*Mathf.Deg2Rad*reach);
            }
            // A part can only pass right through another in one step if the step is longer than the
            // part itself is thick, so the step is half the held part's smallest size (1.5 to 10 mm).
            float smallest=float.PositiveInfinity;foreach(var m in set.models)if(m!=null){var size=m.GetWorldBounds().size;smallest=Mathf.Min(smallest,Mathf.Min(size.x,Mathf.Min(size.y,size.z)));}
            float step=Mathf.Clamp(float.IsPositiveInfinity(smallest)?0:smallest*.5f,SweepStep*scale,.01f*scale);
            int steps=Mathf.Clamp(Mathf.CeilToInt(travel/step),1,12);
            Vector3 carried=Vector3.zero,total=Vector3.zero;
            for(int k=1;k<=steps;k++)
            {
                // Over the frame budget: stop here; the part catches up with the hand over the next frames
                // (jumping to the hand could carry it through a wall).
                if(k>1&&watch.Elapsed.TotalMilliseconds>BudgetMs){LastCaughtUp=false;break;}
                float f=k/(float)steps;
                for(int i=0;i<n;i++)if(set.parts[i]!=null)set.parts[i].SetPositionAndRotation(Vector3.Lerp(set.lastPosition[i],targetPosition[i],f)+carried,Quaternion.Slerp(set.lastRotation[i],targetRotation[i],f));
                Physics.SyncTransforms();
                var push=Push(set,others,2);carried+=push;total+=push;
                // Blocked: the rest of this frame's motion into the surface is dropped, so the part slides
                // along it instead of sinking in and being pushed back at every step.
                if(push.sqrMagnitude>1e-12f&&k<steps&&set.parts[0]!=null)
                {
                    var normal=push.normalized;var remaining=targetPosition[0]-Vector3.Lerp(set.lastPosition[0],targetPosition[0],f);
                    float into=Vector3.Dot(remaining,normal);if(into<0){carried-=normal*into;total-=normal*into;}
                }
                if(Trace)Debug.Log("[ParametricVR] contact step "+k+"/"+steps+" at "+set.parts[0].position.ToString("0.0000")+" push "+(push*1000).ToString("0.###")+" mm, "+Probes.Count+" points, "+Contacts.Count+" hull contacts, others "+string.Join(",",others.Select(o=>o.DisplayName)));
            }
            Remember(set);Follow(set);
            LastMilliseconds=(float)watch.Elapsed.TotalMilliseconds;
            if(total.sqrMagnitude>1e-10f&&Time.unscaledTime>_nextTick){_nextTick=Time.unscaledTime+.12f;Haptics.Pulse(.25f,.015f,hand==0);}
            return total.magnitude;
        }
        static void Remember(Set set)
        {
            for(int i=0;i<set.parts.Count;i++)if(set.parts[i]!=null){set.lastPosition[i]=set.parts[i].position;set.lastRotation[i]=set.parts[i].rotation;}
        }
        /// <summary>Parts the held group can touch: not its own, not mated to it, not meshed with it.</summary>
        static List<ParametricModel> Others(Set set)
        {
            var mine=new HashSet<ParametricModel>(set.models);var ids=new HashSet<string>(set.models.Select(m=>m.InstanceId));
            var reach=new Bounds();bool any=false;
            foreach(var m in set.models){var b=m.GetWorldBounds();if(!any){reach=b;any=true;}else reach.Encapsulate(b);}
            reach.Expand(.1f*Mathf.Max(WorkspaceState.ViewScale,1e-4f));
            var list=new List<ParametricModel>();if(!any)return list;
            foreach(var other in Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                if(mine.Contains(other)||set.followerParts.Contains(other)||!other.gameObject.activeInHierarchy||!reach.Intersects(other.GetWorldBounds()))continue;
                if(Linked(ids,other.InstanceId))continue;
                list.Add(other);
            }
            return list;
        }
        /// <summary>True when any of the ids is mated to the other part or meshed with it as a gear.</summary>
        public static bool Linked(ICollection<string> ids,string other)
        {
            foreach(var m in AssemblySystem.Links)if((ids.Contains(m.a)&&m.b==other)||(ids.Contains(m.b)&&m.a==other))return true;
            foreach(var g in RobotDrives.GearLinks)if((ids.Contains(g.a)&&g.b==other)||(ids.Contains(g.b)&&g.a==other))return true;
            return false;
        }
        static readonly List<SolidContact.Contact> Contacts=new List<SolidContact.Contact>();
        static readonly List<SolidContact.Probe> Probes=new List<SolidContact.Probe>();
        static readonly List<Vector3> Escape=new List<Vector3>();
        /// <summary>One move for the held group: the exact-shape solve, plus any hull-probe contacts.</summary>
        static Vector3 Combined()
        {
            var push=Probes.Count>0?SolidContact.Solve(Probes,Escape,out _):Vector3.zero;
            if(Contacts.Count>0){var rest=new List<SolidContact.Contact>();foreach(var c in Contacts){float gap=c.depth-Vector3.Dot(push,c.direction);if(gap>0)rest.Add(new SolidContact.Contact{direction=c.direction,depth=gap});}push+=SolidContact.SolveContacts(rest);}
            return push;
        }
        /// <summary>Push the held group out of the other parts; returns the move applied.</summary>
        static Vector3 Push(Set set,List<ParametricModel> others,int iterations)
        {
            Vector3 total=Vector3.zero;
            for(int iteration=0;iteration<iterations;iteration++)
            {
                Contacts.Clear();Probes.Clear();Escape.Clear();
                foreach(var held in set.models)
                {
                    if(held==null)continue;var hb=held.GetWorldBounds();
                    foreach(var other in others)
                    {
                        if(other==null||!hb.Intersects(other.GetWorldBounds()))continue;
                        if(SolidContact.Exact(held,other))
                        {
                            int before=Probes.Count;SolidContact.Collect(held,other,Probes);
                            if(set.guide!=null&&set.guide.held==held&&set.guide.other==other)DropFit(set.guide,before);
                            if(Probes.Count>before){Escape.AddRange(SolidContact.Axes(held.transform));Escape.AddRange(SolidContact.Axes(other.transform));}
                        }
                    }
                }
                // Open meshes: the old convex-hull probe against the other part's exact mesh.
                foreach(var probe in set.probes)
                {
                    if(probe==null)continue;var bounds=probe.bounds;
                    int count=Physics.OverlapBoxNonAlloc(bounds.center,bounds.extents+Vector3.one*.001f,Nearby,Quaternion.identity,~(1<<ProbeLayer),QueryTriggerInteraction.Ignore);
                    for(int i=0;i<count;i++)
                    {
                        var other=Nearby[i];if(other==null||set.own.Contains(other)||!other.enabled)continue;
                        var model=other.GetComponentInParent<ParametricModel>();if(model==null||!others.Contains(model))continue;
                        if(Physics.ComputePenetration(probe,probe.transform.position,probe.transform.rotation,other,other.transform.position,other.transform.rotation,out var direction,out float distance))
                            Contacts.Add(new SolidContact.Contact{direction=direction,depth=distance});
                    }
                }
                // Hull probes on closed parts that touch open ones: the other part has no exact shell.
                foreach(var held in set.models)
                {
                    if(held==null)continue;var hb=held.GetWorldBounds();
                    foreach(var other in others)
                        if(other!=null&&hb.Intersects(other.GetWorldBounds())&&!SolidContact.Exact(held,other)&&SolidContact.For(held.GeometryMesh())?.closed==true)
                            HullPush(other,held,Contacts);
                }
                if(Contacts.Count==0&&Probes.Count==0)break;
                if(Trace)foreach(var p in Probes.OrderByDescending(q=>q.depth).Take(6))Debug.Log("[ParametricVR] contact point "+(p.depth*1000).ToString("0.##")+" mm at "+(set.parts[0].InverseTransformPoint(p.point)*1000).ToString("0.##")+" (held frame), "+(p.sign>0?"held":"other")+" point in "+p.collider.name+", out "+p.suggested.ToString("0.00"));
                var push=Combined();
                // On a shaft, only moves along it (a shoulder or a collar stops the slide).
                if(set.guide!=null){var axis=set.guide.Axis;push=axis*Vector3.Dot(push,axis);}
                if(push.sqrMagnitude<1e-12f)break;
                foreach(var part in set.parts)if(part!=null)part.position+=push;
                total+=push;Physics.SyncTransforms();
            }
            return total;
        }
        // ---------------------------------------------------------------- riding a shaft
        static float Length(ParametricModel m,Vector3 localAxis)
        {var s=Vector3.Scale(m.GeometryMesh().bounds.size,m.transform.lossyScale);return Mathf.Abs(localAxis.x)*s.x+Mathf.Abs(localAxis.y)*s.y+Mathf.Abs(localAxis.z)*s.z;}
        /// <summary>Angle between the axes (degrees), the held cylinder's distance from the other's axis and how far the
        /// two overlap along it (world metres), for the held part's current pose.</summary>
        static void Measure(Guide g,Vector3 centre,Vector3 direction,out float angle,out float off,out float overlap)
        {
            var a=g.Axis;var o=g.Origin;
            angle=Vector3.Angle(direction,a);angle=Mathf.Min(angle,180-angle);
            off=Vector3.ProjectOnPlane(centre-o,a).magnitude;
            overlap=(Length(g.held,g.heldAxis)+Length(g.other,g.otherAxis))*.5f-Mathf.Abs(Vector3.Dot(centre-o,a));
        }
        /// <summary>A held bore around a matching pin of a nearby part (or a held pin in a matching bore): the fit the snap
        /// would mate (pin no larger than the bore, at most 0.6 mm or 10 % smaller), axes within 15 degrees, the held
        /// cylinder within half a bore radius plus 1 mm of the other's axis and the two overlapping along it.</summary>
        static Guide FindGuide(Set set,float scale)
        {
            Guide best=null;float bestScore=float.MaxValue,bestMisfit=float.MaxValue;var mine=new HashSet<ParametricModel>(set.models);set.misfit=null;
            ParametricModel[] all=null;
            foreach(var held in set.models)
            {
                if(held==null||held.GeometryMesh()==null||FastenTool.IsScrew(held))continue;
                var cylinders=AssemblySystem.Cylinders(held);if(cylinders.Count==0)continue;
                // Near where the hand takes it or where it still is (a fast first move).
                var reach=held.GetWorldBounds();int at=set.parts.IndexOf(held.transform);reach.Expand(.005f*scale+(at>=0?2*Vector3.Distance(set.lastPosition[at],held.transform.position):0));
                all??=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                foreach(var other in all)
                {
                    if(other==null||mine.Contains(other)||set.followerParts.Contains(other)||!other.gameObject.activeInHierarchy||other.GeometryMesh()==null||FastenTool.IsScrew(other)||!reach.Intersects(other.GetWorldBounds()))continue;
                    var theirs=AssemblySystem.Cylinders(other);
                    foreach(var (hc,ha,hr,hh) in cylinders)foreach(var (oc,oa,orad,oh) in theirs)
                    {
                        if(hh==oh)continue;
                        float realHeld=hr*held.transform.lossyScale.x/scale,realOther=orad*other.transform.lossyScale.x/scale;
                        float pin=hh?realOther:realHeld,bore=hh?realHeld:realOther;
                        // Sizes that do not fit are remembered when the part is at the shaft (the fit card says why).
                        bool sized=pin<=bore+1e-5f&&bore-pin<=Mathf.Max(.0006f,.1f*bore);
                        if(!sized&&Mathf.Abs(bore-pin)>.5f*Mathf.Max(bore,pin))continue;
                        var g=new Guide{held=held,other=other,heldCentre=hc,heldAxis=ha,otherCentre=oc,otherAxis=oa,pin=pin,bore=bore};
                        float capture=Mathf.Min(bore,.5f*bore+.001f)*scale;
                        // Where the hand is taking it, or where it still is (a part already on its shaft when grabbed).
                        for(int pose=0;pose<2;pose++)
                        {
                            Vector3 centre,direction;
                            if(pose==0){centre=held.transform.TransformPoint(hc);direction=held.transform.TransformDirection(ha).normalized;}
                            else
                            {
                                int index=set.parts.IndexOf(held.transform);if(index<0)continue;
                                centre=set.lastPosition[index]+set.lastRotation[index]*Vector3.Scale(held.transform.lossyScale,hc);direction=(set.lastRotation[index]*ha).normalized;
                            }
                            Measure(g,centre,direction,out float angle,out float off,out float overlap);
                            if(!sized)
                            {
                                if(angle<=15&&off<=Mathf.Max(bore,pin)*scale+.001f*scale&&overlap>-.004f*scale&&off<bestMisfit){bestMisfit=off;set.misfit=g;}
                                continue;
                            }
                            if(angle>15||off>capture||overlap<=0)continue;
                            float score=angle/15+off/capture;
                            if(score<bestScore){bestScore=score;best=g;}
                        }
                    }
                }
            }
            return best;
        }
        /// <summary>Keep the held group on the shaft it rides: its cylinder's axis turned onto the shaft's (the hand's turn
        /// about the axis kept) and its centre moved onto the axis at the hand's place along it. Engages when a matching
        /// fit starts to overlap; lets go once the hand has taken it past an end.</summary>
        static void Ride(Set set,int hand)
        {
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            if(set.guide!=null&&(set.guide.held==null||set.guide.other==null||!set.guide.other.gameObject.activeInHierarchy))set.guide=null;
            if(set.guide!=null)
            {
                var g=set.guide;
                Measure(g,g.held.transform.TransformPoint(g.heldCentre),g.held.transform.TransformDirection(g.heldAxis).normalized,out _,out _,out float overlap);
                if(overlap<-.0002f*scale){AppStatus.Set(g.held.DisplayName+" is off "+g.other.DisplayName);set.guide=null;}
            }
            bool engaging=false;
            if(set.guide==null)
            {
                set.guide=FindGuide(set,scale);if(set.guide==null)return;set.misfit=null;
                engaging=true;set.engaged.Add(set.guide.other.InstanceId);Haptics.Pulse(.4f,.03f,hand==0);
                AppStatus.Set(set.guide.held.DisplayName+" is on "+set.guide.other.DisplayName+" ("+UnitsUtil.Format(set.guide.pin*2000,"mm")+"): it slides along and turns; slide it off an end to take it off");
            }
            var guide=set.guide;int index=set.models.IndexOf(guide.held);
            OnAxis(set,guide,guide.held.transform.TransformPoint(guide.heldCentre),guide.held.transform.TransformDirection(guide.heldAxis).normalized,false);
            // Just engaged: the sweep starts from the last pose put on the axis too (if it was near it), so the part does not
            // scrape the shaft's end on the way in.
            if(engaging&&index>=0&&index<set.parts.Count&&set.parts[index]!=null)
            {
                var scaleVector=guide.held.transform.lossyScale;
                var lastCentre=set.lastPosition[index]+set.lastRotation[index]*Vector3.Scale(scaleVector,guide.heldCentre);
                var lastAxis=(set.lastRotation[index]*guide.heldAxis).normalized;
                if(Vector3.ProjectOnPlane(lastCentre-guide.Origin,guide.Axis).magnitude<=2*Mathf.Min(guide.bore,.5f*guide.bore+.001f)*scale)OnAxis(set,guide,lastCentre,lastAxis,true);
            }
            Physics.SyncTransforms();
        }
        static void OnAxis(Set set,Guide g,Vector3 centre,Vector3 direction,bool last)
        {
            var a=g.Axis;var o=g.Origin;if(Vector3.Dot(direction,a)<0)a=-a;
            var turn=Quaternion.FromToRotation(direction,a);var onAxis=o+a*Vector3.Dot(centre-o,a);
            for(int i=0;i<set.parts.Count;i++)
            {
                if(set.parts[i]==null)continue;
                if(last){set.lastPosition[i]=onAxis+turn*(set.lastPosition[i]-centre);set.lastRotation[i]=turn*set.lastRotation[i];}
                else set.parts[i].SetPositionAndRotation(onAxis+turn*(set.parts[i].position-centre),turn*set.parts[i].rotation);
            }
        }
        /// <summary>Points on the riding fit's own surfaces (between the pin's and the bore's radius, plus facet error) are not contact.</summary>
        static void DropFit(Guide g,int from)
        {
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);var a=g.Axis;var o=g.Origin;
            float band=(.0001f+.03f*g.bore)*scale,lo=g.pin*scale-band,hi=g.bore*scale+band;
            for(int i=Probes.Count-1;i>=from;i--){float r=Vector3.ProjectOnPlane(Probes[i].point-o,a).magnitude;if(r>=lo&&r<=hi)Probes.RemoveAt(i);}
        }
        /// <summary>An open part's hull against a closed part's exact mesh: the push that takes the closed (held) part out.</summary>
        static void HullPush(ParametricModel open,ParametricModel held,List<SolidContact.Contact> contacts)
        {
            var mesh=open.GeometryMesh();var collider=held.GetComponent<MeshCollider>();if(mesh==null||collider==null)return;
            var hull=HullOf(open);if(hull==null)return;
            if(Physics.ComputePenetration(hull,open.transform.position,open.transform.rotation,collider,held.transform.position,held.transform.rotation,out var direction,out float distance))
                contacts.Add(new SolidContact.Contact{direction=-direction,depth=distance});
        }
        static readonly Dictionary<ParametricModel,MeshCollider> Hulls=new Dictionary<ParametricModel,MeshCollider>();
        static MeshCollider HullOf(ParametricModel model)
        {
            if(Hulls.TryGetValue(model,out var hull)&&hull!=null&&hull.sharedMesh==model.GeometryMesh())return hull;
            if(hull!=null)Object.Destroy(hull.gameObject);
            var probe=new GameObject("Contact hull"){layer=ProbeLayer};probe.transform.SetParent(model.transform,false);
            hull=probe.AddComponent<MeshCollider>();
            try{hull.sharedMesh=model.GeometryMesh();hull.convex=true;hull.isTrigger=true;}catch(System.Exception){Object.Destroy(probe);return null;}
            Hulls[model]=hull;return hull;
        }

        /// <summary>Turn collisions on or off. Turning them on settles the assembly.</summary>
        public static void Toggle(){SetEnabled(!Enabled);}
        public static void SetEnabled(bool on)
        {
            Enabled=on;
            if(!on){AppStatus.Set("Collisions off: parts pass through each other. Turn them on again to settle the parts into place");return;}
            AppStatus.Set(Settle());
        }
        /// <summary>Report of the last Settle, for checks.</summary>
        public static int LastSnapped,LastSeparated,LastStuck;
        /// <summary>Collisions back on: snap pins lying near matching bores into them, then separate
        /// overlapping parts by the smallest moves (the smaller or unanchored part moves). One undo step.</summary>
        public static string Settle(ICollection<ParametricModel> scope=null)
        {
            LastSnapped=LastSeparated=LastStuck=0;
            if(AssemblySystem.IsSimulating)return "Collisions on";
            var models=(scope??(ICollection<ParametricModel>)Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)).Where(m=>m!=null&&m.gameObject.activeInHierarchy&&m.GeometryMesh()!=null).ToList();
            if(models.Count<2)return "Collisions on";
            WorkspaceHistory.Record();bool restoring=WorkspaceHistory.Restoring;WorkspaceHistory.Restoring=true;
            var notes=new List<string>();
            try
            {
                // 1. Pins a few millimetres off a matching bore (or a bore off a pin) seat and mate.
                foreach(var m in models.OrderBy(Size).ToList())
                {
                    if(m==null||m.IsLocked||FastenTool.IsScrew(m))continue;
                    int before=AssemblySystem.Links.Count();
                    if(AssemblySystem.TrySnap(m))
                    {
                        LastSnapped++;var mate=AssemblySystem.Links.Last();var target=models.FirstOrDefault(x=>x!=null&&x.InstanceId==mate.b);
                        notes.Add(m.DisplayName+" into "+(target!=null?target.DisplayName:"its bore"));
                    }
                }
                // 2. Overlapping parts move apart, the smaller (or unanchored) group by the least distance.
                var moved=new Dictionary<string,float>();var stuck=new HashSet<string>();
                Physics.SyncTransforms();
                for(int round=0;round<8;round++)
                {
                    bool any=false;
                    for(int i=0;i<models.Count;i++)for(int j=i+1;j<models.Count;j++)
                    {
                        var a=models[i];var b=models[j];if(a==null||b==null)continue;
                        if(!a.GetWorldBounds().Intersects(b.GetWorldBounds()))continue;
                        if(!string.IsNullOrEmpty(a.GroupId)&&a.GroupId==b.GroupId)continue;
                        if(Linked(new[]{a.InstanceId},b.InstanceId))continue;
                        Contacts.Clear();Probes.Clear();Escape.Clear();
                        if(SolidContact.Exact(a,b)){SolidContact.Collect(a,b,Probes);Escape.AddRange(SolidContact.Axes(a.transform));Escape.AddRange(SolidContact.Axes(b.transform));}
                        else if(SolidContact.For(a.GeometryMesh())?.closed==true)HullPush(b,a,Contacts);
                        else if(SolidContact.For(b.GeometryMesh())?.closed==true){var flipped=new List<SolidContact.Contact>();HullPush(a,b,flipped);foreach(var c in flipped)Contacts.Add(new SolidContact.Contact{direction=-c.direction,depth=c.depth});}
                        if(Contacts.Count==0&&Probes.Count==0)continue;
                        var push=Combined();if(push.magnitude<SolidContact.Skin*Mathf.Max(WorkspaceState.ViewScale,1e-4f))continue;
                        var groupA=SpatialSelection.Members(a);var groupB=SpatialSelection.Members(b);
                        bool lockedA=groupA.Any(m=>m.IsLocked),lockedB=groupB.Any(m=>m.IsLocked);
                        if(lockedA&&lockedB){stuck.Add(a.DisplayName+" / "+b.DisplayName);continue;}
                        bool moveA=!lockedA&&(lockedB||groupA.Sum(Size)<=groupB.Sum(Size));
                        var group=moveA?groupA:groupB;var delta=moveA?push:-push;
                        foreach(var member in group)if(member!=null)member.transform.position+=delta;
                        Physics.SyncTransforms();any=true;
                        var name=(moveA?a:b).DisplayName;moved.TryGetValue(name,out float sofar);moved[name]=sofar+delta.magnitude;
                    }
                    if(!any)break;
                }
                LastSeparated=moved.Count;LastStuck=stuck.Count;
                float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
                foreach(var pair in moved)notes.Add(pair.Key+" moved "+(pair.Value/scale*1000).ToString("0.#")+" mm");
                foreach(var pair in stuck)notes.Add(pair+" overlap (both anchored)");
            }
            finally{WorkspaceHistory.Restoring=restoring;}
            if(notes.Count==0)return "Collisions on · nothing overlapped";
            return "Collisions on · "+string.Join(" · ",notes.Take(4))+(notes.Count>4?" · +"+(notes.Count-4)+" more":"")+" · X undoes";
        }
        static float Size(ParametricModel m){if(m==null)return 0;var s=m.GetWorldBounds().size;return s.x*s.y*s.z;}
        static float _nextTick;
    }
}
