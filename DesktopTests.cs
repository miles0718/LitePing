using System;
using System.Linq;
using System.Collections.Generic;
using LitePing;
class Fake : IWorkspace {
 internal readonly HashSet<Guid> ids=new HashSet<Guid>();
 internal readonly Dictionary<IntPtr,Guid> pos=new Dictionary<IntPtr,Guid>();
 internal readonly Guid root=Guid.NewGuid();
 internal readonly IntPtr h=new IntPtr(33),b=new IntPtr(44);
 internal DesktopSessions d;
 internal bool failMove,failSwitch;
 internal int busy,errors,noops;
 public Fake(){ids.Add(root);Current=root;pos[h]=root;d=new DesktopSessions(this);}
 public Guid Current{get;set;}
 public Guid[] Order(){return ids.OrderBy(id=>id==root ? 0 : 1).ToArray();}
 internal Guid vs;
 internal int probes;
 internal bool losePeer;
 public Guid VisualStudioDesktop(IntPtr w,int pid,Guid home){
  probes++;
  return losePeer && probes>1 ? Guid.Empty : vs;
 }
 public Guid Location(IntPtr w){return pos[w];}
 public bool Exists(Guid id){return ids.Contains(id);}
 public Guid Create(){Guid id=Guid.NewGuid();ids.Add(id);return id;}
 public bool Movable(IntPtr w){return true;}
 public void Move(IntPtr w,Guid id){if(failMove)throw new Exception("mock move failure");pos[w]=id;}
 public void Switch(Guid id){if(failSwitch)throw new Exception("mock switch failure");Current=id;}
 public bool EmptyExcept(Guid id,IntPtr except){return !pos.Any(k=>k.Key!=except && k.Value==id);}
 public bool Empty(Guid id){if(busy>0){busy--;return false;}return !pos.ContainsValue(id);}
 public void Remove(Guid id,Guid to){
  if(errors>0){errors--;throw new Exception("temporary failure");}
  if(noops>0){noops--;return;}
  if(id==root || !Empty(id) || !Exists(to) || !ids.Remove(id))throw new Exception("unsafe removal");
  if(Current==id)Current=to;
 }
 static void Check(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);}
 void Start(){d.Start(h,1,0,()=>true);}
 void Close(){pos.Remove(h);d.Changed(d.Active[h],false,false,false,1000);d.Cleanup(2000);}
 void Restore(){d.Changed(d.Active[h],true,false,false,1000);d.Cleanup(2000);}
 void Second(Guid from,Guid first){
  pos[b]=Current=from;vs=first;
  d.Start(b,2,600,()=>true);
 }
 void FinishSecond(bool restore){
  if(!restore)pos.Remove(b);
  d.Changed(d.Active[b],restore,false,false,30000);
  d.Cleanup(31000);
 }
 static void Sharing(){
  var f=new Fake();f.Start();var group=f.Current;
  f.Second(group,group);
  Check(f.ids.Count==2 && f.Current==group && f.pos[f.b]==group,"second VS already on shared desktop");
  f.Close();
  for(int n=0;n<12;n++)f.d.Cleanup(2500+n*2000);
  Check(f.d.Pending==1 && f.ids.Count==2,"wait for last VS without expiring cleanup");
  f.FinishSecond(true);
  Check(f.ids.Count==1 && f.Current==f.root && f.pos[f.b]==f.root,"last VS restores to group origin");
  f=new Fake();f.Start();group=f.Current;var work=f.Create();f.Second(work,group);
  Check(f.ids.Count==3 && f.pos[f.b]==group && f.Current==group,"join VS from different desktop without creating a fourth");
  f.FinishSecond(true);
  Check(f.Current==work && f.pos[f.b]==work && f.pos[f.h]==group && f.d.Pending==0,"second VS restores independently");
  f.Close();Check(f.ids.SetEquals(new[]{work,f.root}),"keep other home after both leave");
  f=new Fake();f.Start();group=f.Current;f.Second(f.root,group);
  f.Restore();f.FinishSecond(false);
  Check(f.ids.Count==1 && f.pos[f.h]==f.root,"restore first then close second");
  f=new Fake();f.Start();group=f.Current;f.Second(group,group);
  f.FinishSecond(false);f.Restore();
  Check(f.ids.Count==1,"close second then restore first");
  f=new Fake();f.Second(f.root,f.root);
  Check(f.ids.Count==1 && f.d.Active.Count==0,"pre-existing VS on manual desktop stays in place");
  f=new Fake();work=f.Create();f.Second(work,f.root);f.pos.Remove(f.h);f.FinishSecond(false);
  Check(f.ids.Count==2 && f.d.Pending==0,"never remove a borrowed desktop");
  f=new Fake();work=f.Create();f.failSwitch=true;
  try{f.Second(work,f.root);}catch{}
  Check(f.pos[f.b]==work && f.ids.Count==2 && f.d.Pending==0,"failed shared switch rolls back");
  f=new Fake();work=f.Create();f.losePeer=true;f.Second(work,f.root);
  Check(f.pos[f.b]==work && f.ids.Count==2 && f.d.Active.Count==0,"VS peer disappeared during decision");
  f=new Fake();f.Start();group=f.Current;f.Second(group,group);f.Close();
  f.pos[new IntPtr(90)]=group;f.FinishSecond(false);
  Check(f.ids.Contains(group),"unrelated occupant prevents cleanup after VS group closes");
  f=new Fake();f.Start();group=f.Current;f.Second(group,group);f.Close();
  var third=new IntPtr(55);f.pos[third]=group;f.d.Start(third,3,4000,()=>true);
  f.FinishSecond(false);f.d.Changed(f.d.Active[third],true,false,false,32000);f.d.Cleanup(33000);
  Check(f.ids.Count==1 && f.pos[third]==f.root,"third VS inherits origin after first closes");
 }
 static void Recovery(){
  string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"LitePing-test-"+Guid.NewGuid()+".txt");
  try{
   var f=new Fake();var max=new List<IntPtr>();
   long stamp=100;
   var state=new DesktopState(path,(w,p)=>stamp,()=>max);
   Func<IntPtr,int> pid=w=>w==f.h?1:2;
   Action restart=delegate{f.d=new DesktopSessions(f,state);f.d.Resume(0,pid);};
   Guid two=f.Create(),three=f.Create(),four=f.Create();
   f.Current=four;f.pos[f.h]=four;f.pos[f.b]=three;
   max.Add(f.h);max.Add(f.b);
   System.IO.File.WriteAllLines(path,new[]{"A "+two+" "+f.root,"A "+four+" "+f.root});
   restart();f.d.Cleanup(1500);
   Check(!f.Exists(two) && f.Exists(three) && f.Exists(four) && f.Current==four,"remove approved 2, leave 3 and occupied 4");
   Check(f.d.Active.Count==1 && !f.d.Active.ContainsKey(f.b) && f.pos[f.b]==three,"do not adopt browser on unrelated desktop");
   restart();f.Restore();
   Check(f.ids.SetEquals(new[]{three,f.root}) && f.pos[f.h]==f.root && f.Current==f.root,"database returns to 1 after renumbering and restart");
   f.Start();var temp=f.Current;restart();f.Restore();
   Check(!f.Exists(temp) && f.Current==f.root && f.ids.Count==2,"new window restores after restart");
   f.Start();temp=f.Current;f.pos[f.h]=three;restart();f.d.Cleanup(1900);
   Check(!f.Exists(temp) && f.pos[f.h]==three && f.d.Active.Count==0,"respect manual move while stopped");
   f.Current=f.pos[f.h]=f.root;f.Start();temp=f.Current;stamp++;restart();f.d.Cleanup(2200);
   Check(f.d.Active.Count==0 && f.Exists(temp),"reject reused process identity");
   f.Start();Check(f.Current==temp && f.d.Active[f.h].Home==f.root && f.ids.Count==3,"reuse sole managed desktop instead of creating 4");
   f.Restore();Check(f.Current==f.root && f.ids.Count==2,"reused desktop still returns to 1");
   f.Current=f.pos[f.h]=three;f.Start();temp=f.Current;restart();f.Restore();
   Check(f.Current==three && f.Exists(three) && !f.Exists(temp),"manually created home remains the destination");
   f.Current=f.pos[f.h]=f.root;f.Start();temp=f.Current;f.Second(temp,temp);restart();
   f.Close();f.FinishSecond(true);
   Check(f.ids.Count==2 && f.pos[f.b]==f.root && !f.Exists(temp),"VS group survives restart");
   System.IO.File.WriteAllLines(path,new[]{"A "+three+" "+three,"A "+Guid.NewGuid()+" "+f.root,"bad input","D "+three+" "+Guid.NewGuid()});
   f.pos.Clear();restart();f.d.Cleanup(4000);
   Check(f.Exists(three) && f.d.Pending==0,"never redirect missing or invalid desktop IDs by number");
  }finally{if(System.IO.File.Exists(path))System.IO.File.Delete(path);}
 }
 static void GlobalMode(){
  var f=new Fake();var t=f.Create();var other=f.Create();
  f.Current=f.pos[f.h]=t;f.pos[f.b]=other;
  f.d.SetAll(true);f.d.Discover(0,()=>new[]{f.h,f.b},w=>3,IntPtr.Zero);
  Check(f.d.Active.Count==2 && f.d.Active.Values.All(v=>v.Home==f.root),"track all pre-existing maximized apps independently");
  f.Restore();Check(f.Current==f.root && f.pos[f.h]==f.root && f.Exists(t),"manual desktop restores to first, delay removal");
  f.d.Cleanup(3300);Check(!f.Exists(t) && f.Exists(other),"remove empty manual desktop only");
  f.Current=other;f.FinishSecond(true);f.d.Cleanup(33000);
  Check(f.ids.Count==1 && f.pos[f.b]==f.root && f.Current==f.root,"second app follows renumbered desktop");
  f=new Fake();f.d.SetAll(true);t=f.Create();f.pos[f.h]=f.Current=t;f.Start();
  Check(f.Current==t && f.ids.Count==2,"do not strand sole app desktop on remaximize");
  f.d.Changed(f.d.Active[f.h],true,true,false,1500);f.d.Cleanup(3000);
  Check(f.Current==t && f.pos[f.h]==t,"minimize is not restore");
  f.Restore();f.d.Cleanup(4500);f.d.Cleanup(6000);
  Check(f.ids.Count==1 && f.Current==f.root,"removing last user desktop preserves first");
  f=new Fake();t=f.Create();f.pos[f.h]=f.pos[f.b]=f.Current=t;f.d.SetAll(true);f.Start();
  Check(f.ids.Count==3 && f.d.Active[f.h].Home==f.root,"new window on occupied secondary always targets first");
  f.Restore();f.d.Cleanup(4000);
  Check(f.Current==f.root && f.pos[f.b]==t && f.Exists(t),"unrelated occupant stays");
  f=new Fake();f.d.SetAll(true);f.Start();t=f.Current;other=f.Create();f.Current=f.pos[f.h]=other;f.Restore();
  Check(f.Current==f.root && f.pos[f.h]==f.root,"restore even after manual move in global mode");
  f=new Fake();f.d.SetAll(true);t=f.Create();f.Current=t;f.d.Cleanup(100);f.d.Cleanup(2800);
  Check(f.Exists(t),"grace period on active empty desktop");
  f.pos[f.b]=t;f.d.Cleanup(6000);Check(f.Exists(t),"new arrival cancels removal");
  f.pos.Remove(f.b);f.d.Cleanup(7000);f.d.Cleanup(13000);Check(f.Current==f.root && !f.Exists(t),"confirmed empty even if manually made");
  f=new Fake();f.d.SetAll(true);t=f.Create();f.d.Cleanup(100);f.d.SetAll(false);f.d.Cleanup(5000);
  Check(f.Exists(t),"disabled global mode cancels manual cleanup");
  f=new Fake();t=f.Create();f.pos[f.h]=f.Current=t;f.Start();f.ids.Remove(t);f.Restore();
  Check(f.pos[f.h]==f.root && f.Current==f.root,"missing source falls back to desktop one");
  f=new Fake();f.d.SetAll(true);f.Start();t=f.Current;f.Second(t,t);f.Close();
  Check(f.Exists(t) && f.d.Active.Count==1,"global VS sharing survives first close");
  f.FinishSecond(true);f.d.Cleanup(34000);Check(f.ids.Count==1 && f.pos[f.b]==f.root,"global VS last restore");
  var file=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".txt");
  try{
   f=new Fake();t=f.Create();other=f.Create();f.pos[f.h]=f.Current=t;f.pos[f.b]=other;
   var lost=Guid.NewGuid();var state=new DesktopState(file,(w,p)=>42,()=>new IntPtr[0]);
   System.IO.File.WriteAllLines(file,new[]{"D "+t+" "+lost,"W "+t+" "+lost+" 33 1 42","W "+other+" "+f.root+" 44 2 42"});
   f.d=new DesktopSessions(f,state);f.d.SetAll(true);f.d.Resume(0,w=>1);
   Check(f.d.Active.Count==2 && f.d.Active[f.h].Home==f.root,"recover saved browser with deleted source alongside database");
   f.Restore();f.d.Cleanup(4000);
   Check(f.pos[f.h]==f.root && !f.Exists(t) && f.Exists(other),"recover and clean browser independently");
  }finally{System.IO.File.Delete(file);}
 }
 static void Main(){
  GlobalMode();
  Recovery();
  Sharing();
  var f=new Fake();f.Start();Guid temp=f.Current;
  Check(temp!=f.root && f.pos[f.h]==temp,"maximize and switch");
  f.Start();f.d.Changed(f.d.Active[f.h],true,true,false,1000);f.d.Changed(f.d.Active[f.h],true,false,true,1500);
  Check(f.ids.Count==2 && f.d.Active.Count==1,"no duplicates after minimizing");
  f.Restore();Check(f.Current==f.root && f.ids.Count==1 && f.pos[f.h]==f.root,"restore to home");
  f=new Fake();f.Start();f.Close();Check(f.Current==f.root && f.ids.Count==1,"close on temporary desktop");
  f=new Fake();f.Start();temp=f.Current;f.pos[f.b]=temp;f.Close();Check(f.ids.Count==2 && f.pos[f.b]==temp,"keep occupied desktop");
  f=new Fake();f.Start();temp=f.Current;f.pos[f.b]=temp;f.Restore();Check(f.ids.Count==2 && f.Current==f.root && f.pos[f.b]==temp,"restore while another app stays");
  f=new Fake();f.Start();var other=f.Create();f.Current=other;f.Close();Check(f.ids.Count==2 && f.Current==other,"no focus steal on background close");
  f=new Fake();f.Start();other=f.Create();f.pos[f.h]=other;f.Current=other;f.Restore();Check(f.ids.Count==2 && f.Current==other && f.pos[f.h]==other,"respect manual move");
  f=new Fake();f.Start();f.ids.Remove(f.root);f.Restore();Check(f.ids.Count==1 && f.Current==f.pos[f.h],"missing home");
  f=new Fake();f.Start();temp=f.Current;f.pos[f.b]=temp;f.d.Start(f.b,2,600,()=>true);f.Close();
  Check(f.ids.Count==3,"preserve nested home");
  f.pos.Remove(f.b);f.d.Changed(f.d.Active[f.b],false,false,false,2100);f.d.Cleanup(3100);f.d.Cleanup(4000);
  Check(f.ids.Count==1 && f.Current==f.root,"nested cleanup");
  f=new Fake();f.failMove=true;try{f.Start();}catch{}f.d.Cleanup(2000);Check(f.ids.Count==1 && f.pos[f.h]==f.root,"move error");
  f=new Fake();f.failSwitch=true;try{f.Start();}catch{}f.d.Cleanup(2000);Check(f.ids.Count==1 && f.pos[f.h]==f.root,"switch rollback");
  f=new Fake();f.d.Start(f.h,1,0,()=>false);Check(f.ids.Count==1,"focus loss cancels move");
  f=new Fake();f.Start();f.pos.Remove(f.h);f.d.Changed(f.d.Active[f.h],false,false,false,1000);f.d.Cleanup(1200);Check(f.ids.Count==2,"cleanup delay");
  f.pos[f.b]=f.Current;f.d.Cleanup(1900);Check(f.ids.Count==2,"recheck before cleanup");
  for(int i=1;i<12;i++)f.d.Cleanup(1900+i*2000);
  Check(f.d.Pending==1 && f.ids.Count==2,"keep ticket and preserve other window");
  f.pos.Remove(f.b);f.d.Cleanup(46000);Check(f.ids.Count==1 && f.d.Pending==0,"cleanup when long-lived occupant leaves");
  f=new Fake();f.Start();f.busy=2;f.Restore();Check(f.d.Pending==1,"transient view retained");
  f.d.Cleanup(2500);f.d.Cleanup(3100);Check(f.ids.Count==1 && f.d.Pending==0,"retry stale occupied state");
  f=new Fake();f.Start();f.errors=1;f.Restore();f.d.Cleanup(2400);Check(f.ids.Count==1,"retry thrown remove");
  f=new Fake();f.Start();f.noops=1;f.Restore();Check(f.d.Pending==1,"removal not acknowledged");
  f.d.Cleanup(2600);Check(f.ids.Count==1,"verify removal before releasing ticket");
  f=new Fake();f.Start();f.noops=1;f.Restore();f.pos[f.b]=f.ids.First(x=>x!=f.root);
  f.d.Cleanup(2600);Check(f.ids.Count==2,"occupied between retries");
  f=new Fake();f.Start();f.pos[f.h]=f.root;f.Restore();Check(f.Current==f.root && f.ids.Count==1,"async move completion");
 }
}



