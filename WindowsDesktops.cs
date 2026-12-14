using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;

namespace LitePing {
 // COM layout for Windows 10 2004-22H2 only. Never call on other builds.
 // Interface IDs and slot order cross-checked against MScholtes/VirtualDesktop (Win10).
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
 interface IShellServices {
  [return:MarshalAs(UnmanagedType.IUnknown)] object QueryService(ref Guid service,ref Guid iid);
 }
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("1841C6D7-4F9D-42C0-AF41-8747538F10E5")]
 interface IViews {
  void All(); void ZOrder(); void ForApp();
  void ForWindow(IntPtr h,out IntPtr view);
 }
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("FF72FFDD-BE7E-43FC-9C03-AD81681E88E4")]
 interface IDesk {
  [return:MarshalAs(UnmanagedType.Bool)] bool Visible(IntPtr view);
  Guid Id();
 }
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("F31574D6-B682-4CDC-BD56-1827860ABEC6")]
 interface ISpaces {
  int Count();
  void Move(IntPtr view,IDesk desktop);
  [return:MarshalAs(UnmanagedType.Bool)] bool CanMove(IntPtr view);
  IDesk Current();
  void All(out IDesktopList desks); void Adjacent();
  void Switch(IDesk desktop);
  IDesk NewDesktop();
  void Remove(IDesk desktop,IDesk fallback);
  IDesk Find(ref Guid id);
 }
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9")]
 interface IDesktopList {
  void Count(out uint n);
  void At(uint index,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IDesk desk);
 }
 [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
 interface IWindowDesktop {
  [return:MarshalAs(UnmanagedType.Bool)] bool OnCurrent(IntPtr h);
  Guid DesktopOf(IntPtr h);
 }
 internal static class Windows {
  internal delegate bool Visitor(IntPtr hwnd,IntPtr data);
  [DllImport("user32.dll")] static extern bool EnumWindows(Visitor cb,IntPtr data);
  [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr h);
  [StructLayout(LayoutKind.Sequential)]
  struct Placement {
   public int Length,Flags,Show;
   public System.Drawing.Point Min,Max;
   public Native.RectI Normal;
  }
  [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
  internal static bool MaximizedOrMinimizedFromMax(IntPtr h){
   if(!Native.IsIconic(h))return IsZoomed(h);
   var p=new Placement{Length=Marshal.SizeOf(typeof(Placement))};
   return GetWindowPlacement(h,ref p) && (p.Flags&2)!=0; // WPF_RESTORETOMAXIMIZED
  }
  [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr HungWindowFromGhostWindow(IntPtr h);
  internal static bool Ghost(IntPtr h){
   var name=new StringBuilder(64);
   return GetClassName(h,name,name.Capacity)>0 && name.ToString()=="Ghost";
  }
  internal static IntPtr Original(IntPtr ghost){
   try{return HungWindowFromGhostWindow(ghost);}
   catch(EntryPointNotFoundException){return IntPtr.Zero;}
  }
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
  [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out int result,int size);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int len);
  [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
  internal static bool App(IntPtr h) {
   if(h==IntPtr.Zero || !IsWindowVisible(h))return false;
   int style=Native.GetWindowLong(h,-16),ex=Native.GetWindowLong(h,-20);
   if((style&0x40000000)!=0 || (ex&0x08000080)!=0)return false;
   if((ex&0x40000)==0 && GetWindow(h,4)!=IntPtr.Zero)return false;
   return !Shell(h);
  }
  internal static bool Shell(IntPtr h){
   var name=new StringBuilder(256);
   GetClassName(h,name,name.Capacity);
   switch(name.ToString()){
    case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
    case "MultitaskingViewFrame":case "XamlExplorerHostIslandWindow":
    case "TaskListThumbnailWnd":case "tooltips_class32":case "#32768":return true;
    default:return false;
   }
  }
  internal static bool InactiveFrame(IntPtr h){
   if(Native.IsIconic(h))return false;
   var name=new StringBuilder(128);
   GetClassName(h,name,name.Capacity);
   if(name.ToString()!="Windows.UI.Core.CoreWindow" && name.ToString()!="ApplicationFrameWindow")return false;
   int mask;
   return DwmGetWindowAttribute(h,14,out mask,4)==0 && (mask&2)!=0;
  }
  internal static List<IntPtr> TopLevel(){
   var result=new List<IntPtr>();
   if(!EnumWindows(delegate(IntPtr h,IntPtr d){result.Add(h);return true;},IntPtr.Zero))throw new InvalidOperationException("无法枚举桌面窗口");
   return result;
  }
 }
 internal interface IWorkspace {
  Guid Current {get;}
  Guid[] Order();
  Guid VisualStudioDesktop(IntPtr window,int pid,Guid current);
  Guid Location(IntPtr window);
  bool Exists(Guid id);
  Guid Create();
  bool Movable(IntPtr window);
  void Move(IntPtr window,Guid id);
  void Switch(Guid id);
  bool Empty(Guid id);
  bool EmptyExcept(Guid id,IntPtr except);
  void Remove(Guid id,Guid fallback);
 }
 internal sealed class Win10Workspace:IWorkspace {
  readonly ISpaces spaces;
  readonly IWindowDesktop windows;
  readonly IViews views;
  internal static bool Supported {
   get{
    int build;
    return int.TryParse(Convert.ToString(Microsoft.Win32.Registry.GetValue(
     @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuild","")),out build)
     && build>=19041 && build<=19045;
   }
  }
  static object Instance(string id){
   return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(id),true));
  }
  internal Win10Workspace(){
   if(!Supported)throw new PlatformNotSupportedException();
   var services=(IShellServices)Instance("C2F03A33-21F5-47FA-B4BB-156362A2F239");
   Guid cls=new Guid("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B"),iid=typeof(ISpaces).GUID;
   spaces=(ISpaces)services.QueryService(ref cls,ref iid);
   cls=iid=typeof(IViews).GUID;
   views=(IViews)services.QueryService(ref cls,ref iid);
   windows=(IWindowDesktop)Instance("AA509086-5CA9-4C25-8F95-589D3C07B48A");
   if(spaces.Count()<1 || Current==Guid.Empty)throw new InvalidOperationException("桌面服务未就绪");
  }
  public Guid Current {get{return spaces.Current().Id();}}
  internal static bool IsVisualStudio(int pid){
   try{
    using(var p=Process.GetProcessById(pid))
     return String.Equals(p.ProcessName,"devenv",StringComparison.OrdinalIgnoreCase);
   }catch(ArgumentException){return false;}
   catch(InvalidOperationException){return false;}
   catch(System.ComponentModel.Win32Exception){return false;}
  }
  public Guid VisualStudioDesktop(IntPtr window,int pid,Guid current){
   if(!IsVisualStudio(pid))return Guid.Empty;
   // Each VS solution can have its own devenv process. Don't use MainWindowHandle,
   // which can be zero for a window on another virtual desktop.
   var target=Guid.Empty;
   foreach(var h in Windows.TopLevel()){
    if(h==window || !Windows.App(h) || !Windows.MaximizedOrMinimizedFromMax(h))continue;
    int other=Native.Pid(h);
    if(other==pid || !IsVisualStudio(other))continue;
    Guid id;
    try{id=Location(h);}
    catch(COMException){if(!Windows.IsWindow(h))continue;return current;}
    if(id==current || id==Guid.Empty)return current;
    if(target==Guid.Empty)target=id;
   }
   return target;
  }
  public Guid Location(IntPtr h){return windows.DesktopOf(h);}
  IDesk Find(Guid id){
   if(id==Guid.Empty)throw new ArgumentException();
   var desk=spaces.Find(ref id);
   if(desk==null || desk.Id()!=id)throw new InvalidOperationException("桌面已不存在");
   return desk;
  }
  public Guid[] Order(){
   IDesktopList all;spaces.All(out all);
   uint n;all.Count(out n);
   if(n==0)throw new InvalidOperationException("系统桌面列表未就绪");
   Guid iid=typeof(IDesk).GUID;
   var order=new Guid[n];
   for(uint i=0;i<n;i++){
    IDesk d;all.At(i,ref iid,out d);
    order[i]=d.Id();
   }
   return order;
  }
  public bool Exists(Guid id){
   // Distinguish "not found" from a transient COM failure while switching.
   IDesktopList all;spaces.All(out all);
   uint count;all.Count(out count);
   if(count==0)throw new InvalidOperationException("系统桌面列表未就绪");
   Guid iid=typeof(IDesk).GUID;
   for(uint i=0;i<count;i++){
    IDesk d;all.At(i,ref iid,out d);
    if(d.Id()==id)return true;
   }
   return false;
  }
  public Guid Create(){return spaces.NewDesktop().Id();}
  public void Switch(Guid id){spaces.Switch(Find(id));}
  public bool Movable(IntPtr h){
   IntPtr v=IntPtr.Zero;
   try{
    views.ForWindow(h,out v);
    return v!=IntPtr.Zero && spaces.CanMove(v);
   }finally{if(v!=IntPtr.Zero)Marshal.Release(v);}
  }
  public void Move(IntPtr h,Guid id){
   IntPtr v=IntPtr.Zero;
   try{
    views.ForWindow(h,out v);
    if(v==IntPtr.Zero || !spaces.CanMove(v))throw new InvalidOperationException("窗口不支持跨桌面移动");
    spaces.Move(v,Find(id));
   }finally{if(v!=IntPtr.Zero)Marshal.Release(v);}
  }
  internal Action<string,IntPtr> Blocked {get;set;}
  bool Block(string reason,IntPtr h){
   if(Blocked!=null)Blocked(reason,h);
   return false;
  }
  public bool Empty(Guid id){return EmptyExcept(id,IntPtr.Zero);}
  public bool EmptyExcept(Guid id,IntPtr except){
   // Only consider independent app windows. WS_VISIBLE includes minimized
   // windows and windows cloaked by the shell on other virtual desktops.
   if(Windows.GetShellWindow()==IntPtr.Zero)return false;
   foreach(var h in Windows.TopLevel()){
    if(h==except || !Windows.App(h))continue;
    Guid where;
    try{where=Location(h);}catch(Exception){where=Guid.Empty;}
    if(where==id)return Block("occupied",h);
    if(where!=Guid.Empty || !Windows.IsWindow(h))continue;
    // A DWM ghost can have no desktop ID of its own. Count its real window,
    // even when hidden. An unresolved ghost must never imply an empty desktop.
    if(Windows.Ghost(h)){
     var original=Windows.Original(h);
     if(original==IntPtr.Zero || !Windows.IsWindow(original))return Block("unknown/ghost",h);
     try{where=Location(original);}catch(Exception){where=Guid.Empty;}
     if(where==Guid.Empty || where==id)return Block("ghost/original",original);
     continue;
    }
    // An inactive Win10 frame can outlive its shell view. Never ignore a
    // minimized or assigned window just because DWM has cloaked it.
    bool inactive=Windows.InactiveFrame(h);
    IntPtr view=IntPtr.Zero;
    try{
     try{views.ForWindow(h,out view);}
     catch(Exception ex){
      if(inactive && ex.HResult==unchecked((int)0x8002802B))continue;
      throw;
     }
     if(view==IntPtr.Zero)return Block("unknown/no-view",h);
     if(!Find(id).Visible(view))continue;
     if(inactive && VisibleEverywhere(view))continue;
     return Block("unknown/visible",h);
    }catch(Exception){if(Windows.App(h))return Block("unknown/no-view",h);}
    finally{if(view!=IntPtr.Zero)Marshal.Release(view);}
   }
   return true;
  }
  bool VisibleEverywhere(IntPtr view){
   IDesktopList all;spaces.All(out all);
   uint n;all.Count(out n);
   if(n<2)return false;
   Guid iid=typeof(IDesk).GUID;
   for(uint i=0;i<n;i++){
    IDesk d;all.At(i,ref iid,out d);
    if(!d.Visible(view))return false;
   }
   return true;
  }
  public void Remove(Guid id,Guid fallback){
   var desk=Find(id);var home=Find(fallback);
   if(id!=fallback && spaces.Count()>1 && Empty(id) && Order()[0]!=id)spaces.Remove(desk,home);
  }
 }
}


