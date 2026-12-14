using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using System.Diagnostics;

namespace LitePing {
 // All-desktops mode is an explicit opt-in. Never infer ownership from a W record.
 internal sealed class DesktopSessions {
  internal sealed class Visit {
   internal IntPtr Window;
   internal int Pid;
   internal Guid Home,Temp;
   internal bool Created;
   internal long Since,CheckAfter,HiddenSince;
   internal int Attempts;
  }
  readonly IWorkspace api;
  readonly DesktopState state;
  internal readonly Dictionary<IntPtr,Visit> Active=new Dictionary<IntPtr,Visit>();
  readonly List<Visit> retiring=new List<Visit>();
  internal int Pending {get{return retiring.Count;}}
  internal Action<string> Report;
  internal const string Normal="多个 Visual Studio 窗口共用桌面 · 其他应用独立分桌面";
  internal bool All;
  readonly Dictionary<Guid,long> vacant=new Dictionary<Guid,long>();
  long nextScan;
  internal const string GlobalStatus="所有应用还原回桌面 1 · 空副桌面经复查后清理 · VS 窗口共用桌面";
  internal string Status {get{return All ? GlobalStatus : Normal;}}
  internal void SetAll(bool value){
   if(All==value)return;
   All=value;vacant.Clear();nextScan=0;nextCleanup=0;
   if(All && (Active.Count>0 || retiring.Count>0))try{
    var first=api.Order()[0];
    foreach(var v in Active.Values.Concat(retiring))v.Home=first;
    Save();
   }catch(Exception){if(Report!=null)Report("将在还原时重新核实桌面 1");}
  }
  internal DesktopSessions(IWorkspace api,DesktopState state=null){
   this.api=api;this.state=state;
  }
  internal void Resume(long now,Func<IntPtr,int> pid){
   if(state==null || !state.Exists)return;
   state.Load(this,api,now,pid);
   Save();
  }
  internal void Own(Guid temp,Guid home,long now){
   retiring.Add(new Visit{Created=true,Temp=temp,Home=home,CheckAfter=now+1000});
  }
  IEnumerable<Visit> Owners(){return Active.Values.Concat(retiring).Where(x=>x.Created);}
  internal void Save(){
   if(state==null)return;
   try{state.Save(Owners(),Active.Values);}
   catch(Exception){if(Report!=null)Report("暂时无法保存桌面记录，请检查本地配置目录");}
  }
  // Discover maximized windows even if they predate this run or were created on
  // another desktop. Only remember windows, not ownership of manual desktops.
  internal void Discover(long now,Func<IEnumerable<IntPtr>> windows,Func<IntPtr,int> pid,IntPtr skip){
   if(!All || now<nextScan)return;
   nextScan=now+750;
   var ids=api.Order();
   if(ids.Length<2)return;
   bool changed=false;
   foreach(var h in windows()){
    if(h==skip || Active.ContainsKey(h))continue;
    try{
     var where=api.Location(h);
     if(where==ids[0] || !ids.Contains(where) || !api.Movable(h))continue;
     int p=pid(h);
     if(p<=0)continue;
     Active.Add(h,new Visit{Pid=p,Window=h,Home=ids[0],Temp=where,Since=now});
     changed=true;
    }catch(Exception){continue;}
   }
   if(changed)Save();
  }
  internal bool Start(IntPtr h,int pid,long now,Func<bool> stillActive){
   if(Active.ContainsKey(h))return false;
   var home=api.Current;
   if(home==Guid.Empty || home!=api.Location(h) || !stillActive())return false;
   Guid primary=All ? api.Order()[0] : home;
   Guid temp=api.VisualStudioDesktop(h,pid,home);
   if(!stillActive() || api.Current!=home || api.Location(h)!=home)return false;
   var owner=Owners().FirstOrDefault(x=>x.Temp==home);
   if(temp==home || (temp==Guid.Empty && (All ? home!=primary : owner!=null) && api.EmptyExcept(home,h))){
    // A second solution opened directly on the first one's desktop. If we
    // created it, use the original return destination even after VS #1 closes.
    var destination=All ? primary : (owner==null ? Guid.Empty : owner.Home);
    if(destination!=Guid.Empty && destination!=home && api.Movable(h) && api.Exists(destination) && stillActive() &&
       api.Current==home && api.Location(h)==home){
     Active.Add(h,new Visit{Window=h,Pid=pid,Home=destination,Temp=home,Since=now});
     Save();
    }
    return true;
   }
   if(!api.Movable(h))return false;
   bool created=temp==Guid.Empty;
   if(created)temp=api.Create();
   else if(!api.Exists(temp))return false;
   if(temp==Guid.Empty || temp==home)return false;
   var v=new Visit{Window=h,Pid=pid,Home=primary,Temp=temp,Since=now,Created=created};
   try{
    if((!created && api.VisualStudioDesktop(h,pid,home)!=temp) ||
       !stillActive() || api.Current!=home || api.Location(h)!=home){Retire(v,now);return false;}
    api.Move(h,temp);
    if(api.Location(h)!=temp)throw new InvalidOperationException("窗口未移入新桌面");
    if(All && temp==primary){
     if(api.Current==home)api.Switch(temp);
     return true;
    }
    Active.Add(h,v);
    Save();
    if(api.Current==home)api.Switch(temp);
    return true;
   }catch{
    // If switching failed, try to put the window back. Do not remove occupied desktops.
    try{if(api.Location(h)==temp && api.Exists(home))api.Move(h,home);}catch(Exception){}
    Retire(v,now);
    throw;
   }
  }
  void Retire(Visit v,long now){
   Active.Remove(v.Window);
   if(v.Created){v.CheckAfter=now+400;retiring.Add(v);}
   foreach(var o in retiring.Where(o=>o.Temp==v.Temp)){
    o.CheckAfter=now+400;o.Attempts=0;
   }
   Save();
  }
  internal void Changed(Visit v,bool alive,bool minimized,bool maximized,long now){
   if(!Active.ContainsKey(v.Window))return;
   if(!alive){Retire(v,now);return;}
   if(minimized || maximized)return;
   // The user may have moved this window elsewhere in Task View.
   var location=api.Location(v.Window);
   if(location==Guid.Empty)return;
   if(All || !api.Exists(v.Home)){
    var first=api.Order()[0];
    v.Home=first;
    if(location!=first && All && location!=v.Temp){
     // Keep v.Temp unchanged: a manual move must not transfer ownership.
     bool current=api.Current==location;
     api.Move(v.Window,first);
     if(api.Location(v.Window)!=first)return;
     Retire(v,now);
     if(current && api.Current==location)api.Switch(first);
     return;
    }
   }
   if(location!=v.Temp || v.Temp==v.Home){
    Retire(v,now);
    if(location==v.Home && v.Home!=v.Temp && api.Current==v.Temp)api.Switch(v.Home);
    return;
   }
   bool follow=api.Current==v.Temp;
   api.Move(v.Window,v.Home);
   if(api.Location(v.Window)!=v.Home)return;
   Retire(v,now);
   if(follow && api.Current==v.Temp)api.Switch(v.Home);
  }
  long nextCleanup;
  void CleanupAll(long now){
   if(now<nextCleanup)return;
   nextCleanup=now+450;
   var order=api.Order();var first=order[0];
   if(first==Guid.Empty)return;
   bool changed=retiring.RemoveAll(v=>v.Temp==first || !order.Contains(v.Temp))>0;
   foreach(var id in vacant.Keys.ToArray())if(id==first || !order.Contains(id))vacant.Remove(id);
   foreach(var id in order.Skip(1)){
    try{
     if(id==Guid.Empty || Active.Values.Any(v=>v.Temp==id) || !api.Empty(id)){
      vacant.Remove(id);continue;
     }
     long start;
     if(!vacant.TryGetValue(id,out start)){vacant[id]=now;continue;}
     // Give the user time to launch something on a new empty desktop.
     if(now-start<(api.Current==id ? 5000 : 1000))continue;
     if(api.Order()[0]!=first || !api.Exists(id) || !api.Empty(id)){vacant.Remove(id);continue;}
     api.Remove(id,first);
     vacant.Remove(id);
     if(!api.Exists(id))changed|=retiring.RemoveAll(v=>v.Temp==id)>0;
    }catch(Exception){vacant.Remove(id);}
   }
   if(changed)Save();
  }
  internal void Cleanup(long now){
   if(All){CleanupAll(now);return;}
   foreach(var v in retiring.ToArray()){
    if(now<v.CheckAfter)continue;
    if(Active.Values.Any(x=>x.Home==v.Temp || x.Temp==v.Temp) || retiring.Any(x=>x.Home==v.Temp))continue;
    // A desktop switch and Explorer's view records can finish at different times.
    // Keep the ticket until the desktop has actually disappeared.
    string reason="桌面中仍有窗口或暂时无法确认，为避免误删已保留";
    try {
     if(!api.Exists(v.Temp) || api.Order()[0]==v.Temp){
      retiring.Remove(v);Save();
      if(Report!=null)Report(Normal);
      continue;
     }
     if(!api.Exists(v.Home)){
      retiring.Remove(v);Save();
      if(Report!=null)Report("原桌面已不存在，已保留临时桌面");
      continue;
     }
     if(api.Empty(v.Temp)){
      api.Remove(v.Temp,v.Home);
      if(!api.Exists(v.Temp) || api.Order()[0]==v.Temp){
       retiring.Remove(v);Save();
       if(Report!=null)Report(Normal);
       continue;
      }
      reason="系统尚未移除临时桌面，请用 Win + Tab 检查";
     }
    }catch(Exception ex){reason="清理临时桌面失败 · 0x"+ex.HResult.ToString("X8");}
    if(++v.Attempts>=9){
     // Other apps or temporarily unassigned shell windows may remain for minutes.
     v.CheckAfter=now+5000;
     if(v.Attempts==9 && Report!=null)Report(reason);
    }else v.CheckAfter=now+Math.Min(1500,250*v.Attempts);
   }
  }
 }
 internal sealed class DesktopWatcher {
  readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
  readonly Stopwatch clock=Stopwatch.StartNew();
  readonly Dictionary<IntPtr,int> zoomed=new Dictionary<IntPtr,int>();
  readonly int self=Process.GetCurrentProcess().Id;
  readonly Action<string> status;
  DesktopSessions sessions;
  readonly DesktopState state=DesktopState.Local();
  bool resumePending,all;
  bool enabled,busy;
  long retryAt,pruneAt;
  IntPtr candidate;
  int candidatePid;
  long due;
  internal DesktopWatcher(Action<string> report){
   status=report;
   timer.Interval=TimeSpan.FromMilliseconds(150);
   timer.Tick+=delegate{Poll();};
  }
  internal void Set(bool on,bool global=false){
   all=on && global;
   if(sessions!=null)sessions.SetAll(all);
   enabled=on;
   candidate=IntPtr.Zero;zoomed.Clear();
   if(on){
    try{
     if(!Win10Workspace.Supported){enabled=false;status("仅支持 Windows 10 版本 2004 至 22H2");return;}
     foreach(var h in Windows.TopLevel())
      if(Windows.IsZoomed(h) || Native.IsIconic(h))zoomed[h]=Native.Pid(h);
     status(all ? DesktopSessions.GlobalStatus : DesktopSessions.Normal);
    }catch(Exception){enabled=false;status("系统暂不支持此功能");return;}
   }else status("不再新建桌面，已移出的窗口仍可还原");
   if(on && sessions==null)resumePending=all || state.Exists;
   if(on || sessions!=null)timer.Start();
  }
  internal void Stop(){timer.Stop();if(sessions!=null)sessions.Save();}
  void Connect(long now){
   var next=new DesktopSessions(new Win10Workspace(),state);
   next.Report=delegate(string text){if(enabled)status(text);};
   next.SetAll(all);
   next.Resume(now,Native.Pid);
   sessions=next;
   resumePending=false;
  }
  void Poll(){
   if(busy)return;
   long now=clock.ElapsedMilliseconds;
   if(now<retryAt)return;
   busy=true;
   try{
    if(enabled && resumePending)Connect(now);
    if(sessions!=null){
     foreach(var v in sessions.Active.Values.ToArray()){
      bool alive=Windows.IsWindow(v.Window) && Native.Pid(v.Window)==v.Pid;
      bool minimized=alive && Native.IsIconic(v.Window);
      bool maximized=alive && Windows.IsZoomed(v.Window);
      // Some chat apps close to the tray and keep their HWND. Cross-desktop
      // cloaking alone does not clear WS_VISIBLE. Ignore short hide/show cycles.
      if(alive && !minimized && !Windows.IsWindowVisible(v.Window)){
       if(v.HiddenSince==0)v.HiddenSince=now;
       if(now-v.HiddenSince<1500)continue;
       maximized=false;
      }else v.HiddenSince=0;
      if(alive && (minimized || maximized || now-v.Since<500))continue;
      if(alive && Windows.GetAsyncKeyState(1)<0)continue;
      if(!alive || !maximized)zoomed.Remove(v.Window);
      try{sessions.Changed(v,alive,minimized,maximized,now);}
      catch(Exception ex){
       // One app may have an elevated, hung or closing window. Continue the others.
       v.Since=now+600;
       status("有窗口暂时无法移回，将重试 · 0x"+ex.HResult.ToString("X8"));
      }
     }
     if(all){
      IntPtr fg=Native.GetForegroundWindow();
      int seen;
      bool pending=fg!=IntPtr.Zero && (!zoomed.TryGetValue(fg,out seen) || Native.Pid(fg)!=seen);
      sessions.Discover(now,DesktopState.Maximized,Native.Pid,pending?fg:IntPtr.Zero);
     }
     sessions.Cleanup(now);
    }
    if(!enabled){
     if(sessions==null || (sessions.Active.Count==0 && sessions.Pending==0))timer.Stop();
     return;
    }
    if(now>=pruneAt){
     foreach(var w in zoomed.Keys.ToArray())if(!Windows.IsWindow(w))zoomed.Remove(w);
     pruneAt=now+10000;
    }
    IntPtr h=Native.GetForegroundWindow();
    if(h!=candidate)candidate=IntPtr.Zero;
    if(h==IntPtr.Zero || Native.IsIconic(h))return;
    if(!Windows.IsZoomed(h)){zoomed.Remove(h);candidate=IntPtr.Zero;return;}
    int pid=Native.Pid(h),known;
    if(pid==0 || pid==self || (zoomed.TryGetValue(h,out known) && known==pid))return;
    if(candidate!=h || candidatePid!=pid){
     candidate=h;candidatePid=pid;due=now+150;return;
    }
    if(now<due || Windows.GetAsyncKeyState(1)<0)return;
    zoomed[h]=pid;candidate=IntPtr.Zero;
    if(!Windows.App(h) || Windows.Ghost(h) || Windows.GetShellWindow()==IntPtr.Zero)return;
    if(sessions==null)Connect(now);
    if(sessions.Start(h,pid,now,delegate{
     return enabled && Native.GetForegroundWindow()==h && Native.Pid(h)==pid
      && Windows.IsZoomed(h) && !Native.IsIconic(h);
    }))status(all ? DesktopSessions.GlobalStatus : DesktopSessions.Normal);
    else status("当前窗口不可移动或已固定，已跳过");
   }catch(Exception ex){
    status("桌面操作未完成 · 0x"+ex.HResult.ToString("X8")+"，可还原后再试");
    retryAt=now+1750;
    if(sessions!=null && sessions.Active.Count==0 && sessions.Pending==0){sessions=null;resumePending=all || state.Exists;}
   }finally{busy=false;}
  }
 }
}


