using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using Forms=System.Windows.Forms;
[assembly: AssemblyTitle("轻提醒")]
[assembly: AssemblyDescription("任务栏闪烁时显示简短桌面提醒")]
[assembly: AssemblyVersion("1.2.4.0")]
namespace LitePing {
 internal class MainApp {
  readonly Options opts=new Options();
  DesktopWatcher desktops;
  readonly Dictionary<string,string> preset=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
   {"Weixin","微信"},{"WXWork","企业微信"},{"DingTalk","钉钉"},{"Feishu","飞书"},{"QQ","QQ"},
   {"TIM","TIM"},{"Lark","Lark"},{"Telegram","Telegram"},{"Teams","Microsoft Teams"},{"OUTLOOK","Outlook"},
   {"Slack","Slack"},{"WeLink","华为 WeLink"},{"Discord","Discord"}};
  readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string,long> flashes=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
  readonly Stopwatch clock=Stopwatch.StartNew();
  readonly List<CheckBox> boxes=new List<CheckBox>();
  readonly string[] places={"左上角","顶部居中","右上角","左侧居中","屏幕中央","右侧居中","左下角","底部居中","右下角"};
  readonly int self=Process.GetCurrentProcess().Id;
  readonly int session=Process.GetCurrentProcess().SessionId;
  Window win; Popups tips; Forms.NotifyIcon tray;
  IntPtr hwnd; int shell,taskbar; HwndSource src;
  bool paused,exiting,ready,saveError;
  string recent="";
  System.Drawing.Icon logo;
  T Find<T>(string name)where T:class{return (T)win.FindName(name);}
  static string Canonical(string k){
   switch(k.ToLowerInvariant()){
    case "wechat":case "weixin":return "Weixin";
    case "ms-teams":return "Teams";
    default:return k;
   }
  }
  string Display(string key){return preset.ContainsKey(key)?preset[key]:key;}
  string Exes(string key){
   if(key=="Weixin")return "Weixin.exe / WeChat.exe";
   if(key=="Teams")return "Teams.exe / ms-teams.exe";
   return key+".exe";
  }
  void Save(){
   try{opts.Save();saveError=false;}catch(Exception){saveError=true;}
   Status();
  }
  void Status(){
   Find<TextBlock>("Count").Text="已选 "+opts.Enabled.Count;
   Find<TextBlock>("Position").Text=opts.Place<0?"自定义":places[opts.Place];
   Find<Button>("Pause").Content=paused?"继续提醒":"暂停提醒";
   string text=!ready?"监听未启动，请退出后重试":paused?"已暂停提醒":opts.Enabled.Count==0?"请先勾选需要提醒的应用":"正在监听任务栏闪烁";
   if(ready && !paused && recent.Length>0)text+="   ·   最近闪烁  "+recent;
   var label=Find<TextBlock>("Status");
   label.MaxWidth=400;label.TextTrimming=TextTrimming.CharacterEllipsis;
   label.Text=saveError?"设置未能保存，请检查本地文件权限":text;
   if(tray!=null)tray.Text="轻提醒 · "+(paused?"已暂停":!ready?"监听未启动":"已选 "+opts.Enabled.Count+" 个应用");
  }
  void Positions(){
   var panel=Find<UniformGrid>("Places");
   for(int i=0;i<9;i++){
    int index=i;
    var radio=new RadioButton{Content="●",FontSize=12,GroupName="pos",Margin=new Thickness(2),ToolTip=places[i],IsChecked=i==opts.Place};
    System.Windows.Automation.AutomationProperties.SetName(radio,places[i]);
    radio.Checked+=delegate{opts.Place=index;Save();tips.Arrange();};
    panel.Children.Add(radio);
   }
   for(int i=3;i<=5;i++){
    int duration=i;
    var radio=new RadioButton{GroupName="time",Content=i+" 秒",IsChecked=i==opts.Seconds};
    radio.Checked+=delegate{opts.Seconds=duration;Save();};
    Find<UniformGrid>("Seconds").Children.Add(radio);
   }
  }
  void Filter(){
   string s=Find<TextBox>("Search").Text.Trim();int matching=0;
   Find<TextBlock>("Hint").Visibility=s.Length==0?Visibility.Visible:Visibility.Hidden;
   foreach(var cb in boxes){
    string k=(string)cb.Tag;
    bool show=(Display(k)+" "+Exes(k)).IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0;
    cb.Visibility=show?Visibility.Visible:Visibility.Collapsed;
    if(show)matching++;
   }
   Find<TextBlock>("Empty").Visibility=matching==0?Visibility.Visible:Visibility.Collapsed;
  }
  void Refresh(){
   var apps=new HashSet<string>(opts.Added,StringComparer.OrdinalIgnoreCase);
   apps.UnionWith(opts.Enabled);apps.UnionWith(preset.Keys);
   var running=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var p in Process.GetProcesses())using(p){
    try{
     if(p.Id==self || p.SessionId!=session)continue;
     string key=Canonical(p.ProcessName);
     if(p.MainWindowHandle==IntPtr.Zero && !apps.Contains(key))continue;
     running.Add(key);apps.Add(key);
     if(!icons.ContainsKey(key)){
      var icon=Native.IconFor(Native.ExePath(p));if(icon!=null)icons[key]=icon;
     }
    }catch(Exception){}
   }
   var rows=Find<StackPanel>("Rows");rows.Children.Clear();boxes.Clear();
   foreach(string app in apps.OrderByDescending(x=>opts.Enabled.Contains(x)).ThenByDescending(x=>running.Contains(x)).ThenByDescending(x=>opts.Added.Contains(x)).ThenBy(x=>preset.ContainsKey(x)?preset.Keys.ToList().FindIndex(z=>z.Equals(x,StringComparison.OrdinalIgnoreCase)):999).ThenBy(x=>x)){
    string k=app;
    var cb=new CheckBox{Tag=k,IsChecked=opts.Enabled.Contains(k),VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch,
     Padding=new Thickness(9,0,0,0),Margin=new Thickness(1,0,7,0),Height=43,Cursor=System.Windows.Input.Cursors.Hand,ToolTip=Exes(k)};
    var grid=new Grid();
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(34)});
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    var badge=new Border{Width=26,Height=26,HorizontalAlignment=HorizontalAlignment.Left,Background=Popup.Brush("#E2F3F0"),CornerRadius=new CornerRadius(7)};
    if(icons.ContainsKey(k))badge.Child=new Image{Source=icons[k],Width=21,Height=21};
    else badge.Child=new TextBlock{Text=System.Globalization.StringInfo.GetNextTextElement(Display(k)),FontWeight=FontWeights.SemiBold,Foreground=Popup.Brush("#00766D"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    grid.Children.Add(badge);
    var name=new TextBlock{Text=Display(k),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Popup.Brush("#1C3345")};
    Grid.SetColumn(name,1);grid.Children.Add(name);
    var exe=new TextBlock{Text=Exes(k),Foreground=Popup.Brush("#637787"),FontSize=11,MaxWidth=151,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    Grid.SetColumn(exe,2);grid.Children.Add(exe);
    cb.Content=grid;
    System.Windows.Automation.AutomationProperties.SetName(cb,Display(k));
    cb.Checked+=delegate{opts.Enabled.Add(k);Save();};
    cb.Unchecked+=delegate{opts.Enabled.Remove(k);flashes.Remove(k);Save();};
    rows.Children.Add(cb);boxes.Add(cb);
   }
   Filter();Status();
  }
  void Add(){
   var dialog=new Microsoft.Win32.OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",Title="选择要提醒的应用",CheckFileExists=true};
   if(dialog.ShowDialog(win)!=true)return;
   string key=Canonical(Path.GetFileNameWithoutExtension(dialog.FileName));
   if(String.IsNullOrWhiteSpace(key))return;
   opts.Enabled.Add(key);opts.Added.Add(key);
   var icon=Native.IconFor(dialog.FileName);if(icon!=null)icons[key]=icon;
   Find<TextBox>("Search").Clear();Save();Refresh();
   var row=boxes.FirstOrDefault(x=>key.Equals((string)x.Tag,StringComparison.OrdinalIgnoreCase));
   if(row!=null)row.BringIntoView();
  }
  void Flash(IntPtr target){
   if(paused || target==IntPtr.Zero)return;
   var pid=Native.Pid(target);
   if(pid==0||pid==self)return;
   string key;
   try{using(var p=Process.GetProcessById(pid))key=Canonical(p.ProcessName);}catch(Exception){return;}
   if(win.IsVisible){
    recent=Exes(key);Status();
   }
   if(!opts.Enabled.Contains(key))return;
   long last,now=clock.ElapsedMilliseconds;
   bool repeat=flashes.TryGetValue(key,out last) && now-last<opts.Seconds*1000;
   flashes[key]=now;
   if(repeat)return;
   if(!icons.ContainsKey(key)){
    try{using(var p=Process.GetProcessById(pid)){
     var icon=Native.IconFor(Native.ExePath(p));if(icon!=null)icons[key]=icon;
    }}catch(Exception){}
   }
   tips.Show(key,Display(key),icons.ContainsKey(key)?icons[key]:null,target,pid);
  }
  IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
   if(shell!=0 && msg==shell && ((long)w & 0xffff)==Native.HSHELL_FLASH) {
    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(()=>Flash(l)));
   }else if(msg==taskbar && taskbar!=0){
    Native.DeregisterShellHookWindow(hwnd);ready=Native.RegisterShellHookWindow(hwnd);Status();
   }
   return IntPtr.Zero;
  }
  void Preview(){
   var cb=boxes.FirstOrDefault(x=>x.IsChecked==true);
   string key=cb==null?"":(string)cb.Tag;
   tips.Show(":preview",cb==null?"轻提醒 · 测试":Display(key),icons.ContainsKey(key)?icons[key]:null,IntPtr.Zero,0);
  }
  void Open(){
   win.Show();win.WindowState=WindowState.Normal;win.Activate();Refresh();
  }
  void Toggle(){paused=!paused;flashes.Clear();tips.Clear();Status();}
  void Exit(){
   exiting=true;
   if(desktops!=null)desktops.Stop();
   if(ready)Native.DeregisterShellHookWindow(hwnd);
   if(src!=null)src.RemoveHook(Hook);
   if(tray!=null){tray.Visible=false;tray.Dispose();}
   if(logo!=null)logo.Dispose();
   tips.Clear();win.Close();Application.Current.Shutdown();
  }
  void Init(){
   try{opts.Load();}catch(Exception){saveError=true;}
   using(var st=Assembly.GetExecutingAssembly().GetManifestResourceStream("Settings.xaml"))win=(Window)XamlReader.Load(st);
   logo=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
   win.Icon=Native.IconFor(Assembly.GetExecutingAssembly().Location);
   tips=new Popups(opts,delegate{
    foreach(RadioButton radio in Find<UniformGrid>("Places").Children)radio.IsChecked=false;
    Save();
   });
   Positions();
   var autoDesk=Find<CheckBox>("AutoDesktop");
   desktops=new DesktopWatcher(delegate(string text){
    Find<TextBlock>("DesktopStatus").Text=text;
   });
   autoDesk.IsChecked=opts.AutoDesktop;
   var all=Find<CheckBox>("AllDesktops");
   all.IsChecked=opts.AllDesktops;all.IsEnabled=opts.AutoDesktop;
   all.Click+=delegate{
    opts.AllDesktops=all.IsChecked==true;
    desktops.Set(opts.AutoDesktop,opts.AllDesktops);Save();
   };
   autoDesk.Click+=delegate{
    all.IsEnabled=autoDesk.IsChecked==true;
    opts.AutoDesktop=autoDesk.IsChecked==true;
    desktops.Set(opts.AutoDesktop,opts.AllDesktops);Save();
   };
   desktops.Set(opts.AutoDesktop,opts.AllDesktops);
   Find<Button>("Pause").Click+=delegate{Toggle();};
   Find<Button>("Refresh").Click+=delegate{Refresh();};
   Find<Button>("Add").Click+=delegate{Add();};
   Find<Button>("Preview").Click+=delegate{Preview();};
   Find<TextBox>("Search").TextChanged+=delegate{Filter();};
   win.Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){ if(!exiting){ e.Cancel=true;win.Hide();recent=""; } };
   win.StateChanged+=delegate{if(win.WindowState==WindowState.Minimized)win.Hide();};
   hwnd=new WindowInteropHelper(win).EnsureHandle();
   src=HwndSource.FromHwnd(hwnd);src.AddHook(Hook);
   shell=Native.RegisterWindowMessage("SHELLHOOK");
   taskbar=Native.RegisterWindowMessage("TaskbarCreated");
   ready=shell!=0 && Native.RegisterShellHookWindow(hwnd);
   var menu=new Forms.ContextMenuStrip();
   menu.Items.Add("打开设置",null,delegate{Open();});
   menu.Items.Add("预览提醒",null,delegate{Preview();});
   var pauseItem=menu.Items.Add("暂停提醒",null,delegate{Toggle();});
   menu.Opening+=delegate{pauseItem.Text=paused?"继续提醒":"暂停提醒";};
   menu.Items.Add(new Forms.ToolStripSeparator());
   menu.Items.Add("退出",null,delegate{Exit();});
   tray=new Forms.NotifyIcon{Icon=logo,Text="轻提醒",ContextMenuStrip=menu,Visible=true};
   tray.MouseClick+=delegate(object o,Forms.MouseEventArgs a){if(a.Button==Forms.MouseButtons.Left)Open();};
   Refresh();
  }
  [STAThread] public static void Main(){
   bool first;
   using(var mutex=new System.Threading.Mutex(true,@"Local\LitePing_0417_Setting",out first)){
    if(!first){MessageBox.Show("轻提醒已在运行。单击任务栏右侧的铃铛图标打开设置。","轻提醒");return;}
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    var main=new MainApp();
    try{main.Init();main.win.Show();app.Run();}
    catch(Exception e){MessageBox.Show("无法启动轻提醒。\n"+e.GetBaseException().Message,"轻提醒");}
    finally{if(main.tray!=null)main.tray.Dispose();mutex.ReleaseMutex();}
   }
  }
 }
}

