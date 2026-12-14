using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace LitePing {
 internal static class Native {
  internal const int HSHELL_FLASH = 0x8006;
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
  [DllImport("user32.dll")] internal static extern bool RegisterShellHookWindow(IntPtr hwnd);
  [DllImport("user32.dll")] internal static extern bool DeregisterShellHookWindow(IntPtr hwnd);
  [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
  [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
  [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd,int show);
  [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
  [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point pt);
  [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr hwnd,int index);
  [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr hwnd,int index,int value);
  [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
  [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd,out RectI rect);
  [StructLayout(LayoutKind.Sequential)] internal struct RectI {public int L,T,R,B;}
  internal static int Pid(IntPtr hwnd) {
   uint p; GetWindowThreadProcessId(hwnd,out p);return (int)p;
  }
  internal static void Activate(IntPtr hwnd,int pid) {
   if(hwnd==IntPtr.Zero || pid<=0 || Pid(hwnd)!=pid)return;
   if(IsIconic(hwnd))ShowWindowAsync(hwnd,9);
   SetForegroundWindow(hwnd);
  }
  internal static ImageSource IconFor(string path) {
   try {
    if(!String.IsNullOrEmpty(path) && File.Exists(path)){
     using(var i=Icon.ExtractAssociatedIcon(path)){
      var src=Imaging.CreateBitmapSourceFromHIcon(i.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
      src.Freeze();return src;
     }
    }
   }catch(Exception){}
   return null;
  }
  internal static string ExePath(Process p) {
   try {return p.MainModule.FileName;}catch(Exception){return null;}
  }
 }
 internal class Options {
  public bool AutoDesktop=true,AllDesktops=false;
  public int Seconds=4, Place=1, X, Y;
  public readonly System.Collections.Generic.HashSet<string> Enabled=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
  public readonly System.Collections.Generic.HashSet<string> Added=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
  internal string PathName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LitePing","settings.txt");
  internal void Load() {
   if(!File.Exists(PathName))return;
   foreach(string line in File.ReadAllLines(PathName)){
    int split=line.IndexOf('=');
    if(split<=0)continue;
    string k=line.Substring(0,split), v=line.Substring(split+1); int n;
    if(k=="on" && v.Length>0)Enabled.Add(v);
    if(k=="add" && v.Length>0)Added.Add(v);
    if(k=="allDesktops")AllDesktops=v=="1";
    if(k=="autoDesktop")AutoDesktop=v=="1";
    if(!int.TryParse(v,out n))continue;
    if(k=="seconds" && n>=3 && n<=5)Seconds=n;
    if(k=="place" && n>=-1 && n<=8)Place=n;
    if(k=="x")X=n;
    if(k=="y")Y=n;
   }
  }
  internal void Save(){
   Directory.CreateDirectory(Path.GetDirectoryName(PathName));
   var data=new System.Collections.Generic.List<string>{"seconds="+Seconds,"place="+Place,"x="+X,"y="+Y};
   data.Add("allDesktops="+(AllDesktops?"1":"0"));
   data.Add("autoDesktop="+(AutoDesktop?"1":"0"));
   foreach(string a in Added)data.Add("add="+a);
   foreach(string a in Enabled)data.Add("on="+a);
   var temp=PathName+".tmp";
   File.WriteAllLines(temp,data);
   if(File.Exists(PathName))File.Replace(temp,PathName,null);
   else File.Move(temp,PathName);
  }
 }
}

