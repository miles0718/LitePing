using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Pt=System.Drawing.Point;
namespace LitePing {
 internal class Popups {
  readonly Options options;
  readonly Action onDrag;
  internal readonly List<Popup> Live=new List<Popup>();
  internal Popups(Options options,Action onDrag){this.options=options;this.onDrag=onDrag;}
  internal void Show(string key,string title,ImageSource icon,IntPtr target,int pid) {
   var old=Live.FirstOrDefault(x=>x.Key==key);
   if(old!=null)old.Close();
   if(Live.Count>=3)Live[0].Close();
   var item=new Popup(key,title,icon,target,pid,options.Seconds);
   item.Moved=delegate(int x,int y){
    options.Place=-1;options.X=x;options.Y=y;
    Live.Remove(item);Live.Insert(0,item);
    onDrag();Arrange();
   };
   item.Closed+=delegate{ Live.Remove(item); Arrange(); };
   Live.Add(item);
   item.SourceInitialized+=delegate{Arrange();};
   item.Show();Arrange();
  }
  internal void Arrange(){
   if(Live.Count==0)return;
   var first=Live[0];
   var scale=first.Scale;
   int width=(int)Math.Ceiling(first.Width*scale),height=(int)Math.Ceiling(first.Height*scale);
   int pad=(int)Math.Round(16*scale),gap=(int)Math.Round(5*scale);
   int place=options.Place;
   var bounds=(place<0 ? Forms.Screen.FromPoint(new Pt(options.X,options.Y)) : Forms.Screen.PrimaryScreen).WorkingArea;
   int right=Math.Max(bounds.Left,bounds.Right-width),bottom=Math.Max(bounds.Top,bounds.Bottom-height);
   int left=place<0?options.X:place%3==0?bounds.Left+pad:place%3==2?right-pad:bounds.Left+(bounds.Width-width)/2;
   int top=place<0?options.Y:place/3==0?bounds.Top+pad:place/3==2?bottom-pad:bounds.Top+(bounds.Height-height)/2;
   left=Math.Max(bounds.Left,Math.Min(right,left));
   top=Math.Max(bounds.Top,Math.Min(bottom,top));
   int step=height+gap;
   if(top+(Live.Count-1)*step>bottom)step=-step;
   if(step<0)top=Math.Max(top,Math.Min(bottom,bounds.Top+(Live.Count-1)*(-step)));
   for(int i=0;i<Live.Count;i++){
    var p=Live[i];
    if(p.Hwnd!=IntPtr.Zero && !p.Dragging){
     bool fromTop=top-bounds.Top<=height && step>0;
     p.Place(left,top+i*step,fromTop,i==0?bounds.Top:top+i*step);
    }
   }
  }
  internal void Clear(){foreach(var p in Live.ToArray())p.Close();}
 }
 internal class Popup: Window {
  internal string Key;
  internal Action<int,int> Moved;
  internal bool Dragging;
  internal double Scale=1;
  internal IntPtr Hwnd;
  internal readonly DispatcherTimer Timer=new DispatcherTimer();
  readonly TranslateTransform slide=new TranslateTransform();
  int destX,destY,clipTop;
  bool sliding,started,finished,closed;
  readonly DispatcherTimer entry=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
  readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
  double progress;
  internal void Place(int x,int y,bool fromTop,int boundary){
   destX=x;destY=y;clipTop=boundary;
   if(!started)sliding=fromTop;
   PositionFrame(progress);
  }
  // Clip at the work area edge, or below the preceding notification.
  // This keeps a top entry from crossing onto a monitor above this one.
  void PositionFrame(double progress){
   if(closed || Dragging || Hwnd==IntPtr.Zero)return;
   int y=destY;
   if(sliding && !finished){
    int start=clipTop-(int)Math.Ceiling(Height*Scale);
    y=start+(int)Math.Round((destY-start)*progress);
   }
   int windowY=Math.Max(clipTop,y);
   slide.Y=(y-windowY)/Scale;
   Native.RectI current;
   if(!Native.GetWindowRect(Hwnd,out current) || current.L!=destX || current.T!=windowY)
    Move(destX,windowY);
  }
  internal static SolidColorBrush Brush(string s){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));}
  internal void Move(int x,int y){Native.SetWindowPos(Hwnd,new IntPtr(-1),x,y,0,0,0x11);}
  internal Popup(string key,string title,ImageSource icon,IntPtr target,int pid,int seconds) {
   Key=key;Width=344;Height=86;WindowStyle=WindowStyle.None;AllowsTransparency=true;
   Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;
   ShowActivated=false;Left=-16000;Top=-16000;FontFamily=new FontFamily("Microsoft YaHei UI");
   UseLayoutRounding=true;Cursor=Cursors.Hand;
   SourceInitialized+=delegate{
    Hwnd=new WindowInteropHelper(this).Handle;
    Native.SetWindowLong(Hwnd,-20,Native.GetWindowLong(Hwnd,-20)|0x08000080);
    Scale=HwndSource.FromHwnd(Hwnd).CompositionTarget.TransformToDevice.M11;
   };
   var shell=new Border{Margin=new Thickness(7),CornerRadius=new CornerRadius(16),Background=Brush("#122839"),
    BorderBrush=Brush("#375363"),BorderThickness=new Thickness(1),
    Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,ShadowDepth=2,BlurRadius=10,Opacity=.28}};
   shell.RenderTransform=slide;
   shell.Opacity=0;
   Content=shell;
   var panel=new Grid{Margin=new Thickness(16,0,16,0)};shell.Child=panel;
   var badge=new Border{Width=40,Height=40,Background=Brush(icon==null?"#13554F":"#F5F8FB"),CornerRadius=new CornerRadius(11),
    VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
   if(icon==null)badge.Child=new TextBlock{Text="\uEA8F",FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=Brush("#75E7D1"),FontSize=21,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
   else badge.Child=new Image{Source=icon,Width=26,Height=26};
   panel.Children.Add(badge);
   var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(54,0,28,2)};
   copy.Children.Add(new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis});
   copy.Children.Add(new TextBlock{Text=target==IntPtr.Zero?"有新消息  ·  拖动可调整位置":"有新消息",Foreground=Brush("#C6D8E2"),FontSize=13,Margin=new Thickness(0,2,0,0)});
   panel.Children.Add(copy);
   var dot=new System.Windows.Shapes.Ellipse{Fill=Brush("#55E1BC"),Width=9,Height=9,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,4,0)};
   panel.Children.Add(dot);
   var bar=new Border{Height=2,Background=Brush("#55E1BC"),Margin=new Thickness(2,0,2,0),VerticalAlignment=VerticalAlignment.Bottom,RenderTransform=new ScaleTransform(1,1)};
   panel.Children.Add(bar);
   Timer.Interval=TimeSpan.FromSeconds(seconds);
   Timer.Tick+=delegate{ Timer.Stop();Close(); };
   Action restart=delegate{
    Timer.Stop();Timer.Start();
    bar.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1,0,TimeSpan.FromSeconds(seconds)));};
   Action finish=delegate{
    entry.Stop();elapsed.Stop();
    if(closed || finished)return;
    finished=true;progress=1;PositionFrame(1);restart();
   };
   entry.Tick+=delegate{
    double t=elapsed.Elapsed.TotalMilliseconds/320.0;
    if(t>=1){finish();return;}
    progress=t*(2-t);
    PositionFrame(progress);
   };
   Loaded+=delegate{
    if(started || closed)return;
    started=true;
    shell.Opacity=1;
    shell.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(120)));
    if(!sliding){finished=true;restart();return;}
    elapsed.Start();entry.Start();
   };
   Closed+=delegate{closed=true;Timer.Stop();entry.Stop();elapsed.Stop();};
   Pt start=new Pt();Native.RectI r=new Native.RectI();
   MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
    if(!finished)finish();
    if(!Native.GetCursorPos(out start)||!Native.GetWindowRect(Hwnd,out r))return;
    if(CaptureMouse()){Timer.Stop();Dragging=false;} e.Handled=true;
   };
   MouseMove+=delegate{
    if(!IsMouseCaptured)return;
    Pt p;if(!Native.GetCursorPos(out p))return;
    if(Math.Abs(p.X-start.X)+Math.Abs(p.Y-start.Y)>4)Dragging=true;
    if(Dragging)Move(r.L+p.X-start.X,r.T+p.Y-start.Y);
   };
   LostMouseCapture+=delegate{ if(IsVisible)restart(); };
   MouseLeftButtonUp+=delegate{
    if(!IsMouseCaptured)return;
    bool moved=Dragging; Dragging=false;ReleaseMouseCapture();
    if(moved){Native.RectI box;if(Native.GetWindowRect(Hwnd,out box))Moved(box.L,box.T);}
    else{Close();Native.Activate(target,pid);}
   };
   MouseRightButtonUp+=delegate{Close();};
  }
 }
}
