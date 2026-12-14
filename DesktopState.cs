using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace LitePing {
 // D: a desktop we own. W: a window to return (never grants desktop ownership).
 // A: one-time explicit adoption by ID. No desktop is selected by its ordinal.
 internal sealed class DesktopState {
  readonly string file;
  readonly Func<IntPtr,int,long> identify;
  readonly Func<IEnumerable<IntPtr>> candidates;
  internal DesktopState(string path,Func<IntPtr,int,long> identity,Func<IEnumerable<IntPtr>> windows){
   file=path;identify=identity;candidates=windows;
  }
  internal static DesktopState Local(){
   return new DesktopState(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "LitePing","desktops-v1.txt"),Stamp,Maximized);
  }
  static long Stamp(IntPtr h,int pid){
   if(pid<=0 || Native.Pid(h)!=pid || !Windows.IsWindow(h))return 0;
   try{using(var p=Process.GetProcessById(pid))return p.StartTime.ToUniversalTime().Ticks;}
   catch(Exception){return 0;}
  }
  internal static IEnumerable<IntPtr> Maximized(){
   int self=Process.GetCurrentProcess().Id;
   return Windows.TopLevel().Where(h=>Native.Pid(h)!=self && Windows.App(h)
     && !Windows.Ghost(h) && Windows.MaximizedOrMinimizedFromMax(h));
  }
  internal bool Exists{get{return File.Exists(file);}}
  internal void Load(DesktopSessions sessions,IWorkspace api,long now,Func<IntPtr,int> pid){
   if(!Exists)return;
   var owners=new Dictionary<Guid,Guid>();
   var adopt=new HashSet<Guid>();
   var pending=new Dictionary<IntPtr,DesktopSessions.Visit>();
   foreach(var line in File.ReadAllLines(file)){
    var f=line.Split(' ');
    Guid temp,home;
    if(f.Length<3 || !Guid.TryParse(f[1],out temp) || !Guid.TryParse(f[2],out home)
      || temp==Guid.Empty || home==Guid.Empty || temp==home)continue;
    if(!api.Exists(temp))continue;
    if(sessions.All || !api.Exists(home)){
     // A live window still has a valid return path when its former home is gone.
     // Never grant ownership from an unverifiable record in the limited mode.
     if(!sessions.All && f[0]!="W")continue;
     home=api.Order()[0];
     if(temp==home)continue;
    }
    if((f[0]=="D" || f[0]=="A") && f.Length==3){
     owners[temp]=home;
     if(f[0]=="A")adopt.Add(temp);
    }else if(f[0]=="W" && f.Length==6){
     long raw,stamp; int process;
     if(!long.TryParse(f[3],out raw) || raw==0 || !int.TryParse(f[4],out process)
        || !long.TryParse(f[5],out stamp) || stamp<=0)continue;
     var h=new IntPtr(raw);
     if(identify(h,process)!=stamp || api.Location(h)!=temp)continue;
     pending[h]=new DesktopSessions.Visit{Window=h,Pid=process,Temp=temp,Home=home,Since=now};
    }
   }
   if(adopt.Count>0){
    foreach(var h in candidates()){
     Guid id;
     try{id=api.Location(h);}catch(Exception){continue;}
     if(!adopt.Contains(id))continue;
     int p=pid(h);
     if(p!=0 && identify(h,p)>0)
      pending[h]=new DesktopSessions.Visit{Window=h,Pid=p,Temp=id,Home=owners[id],Since=now};
    }
   }
   foreach(var entry in owners)sessions.Own(entry.Key,entry.Value,now);
   foreach(var pair in pending)sessions.Active.Add(pair.Key,pair.Value);
  }
  internal void Save(IEnumerable<DesktopSessions.Visit> owners,IEnumerable<DesktopSessions.Visit> active){
   var lines=new List<string>();
   foreach(var v in owners)lines.Add("D "+v.Temp+" "+v.Home);
   foreach(var v in active){
    long stamp=identify(v.Window,v.Pid);
    if(stamp>0)lines.Add("W "+v.Temp+" "+v.Home+" "+v.Window.ToInt64()+" "+v.Pid+" "+stamp);
   }
   Directory.CreateDirectory(Path.GetDirectoryName(file));
   string tmp=file+".tmp";
   File.WriteAllLines(tmp,lines);
   if(File.Exists(file))File.Replace(tmp,file,null);
   else File.Move(tmp,file);
  }
 }
}

