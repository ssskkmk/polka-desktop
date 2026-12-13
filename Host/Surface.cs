using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static AttachBox.Bridge;

internal sealed partial class Shelf {
 [StructLayout(LayoutKind.Sequential)]struct Margins {public int left,right,top,bottom;}
 [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref Margins m);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int size);
 [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int x,int y,int r,int b,int w,int h);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
 [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr h,IntPtr region,bool draw);
 [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint arg,out int result,uint flags);
 static bool Motion=>!SystemParametersInfo(0x1042,0,out int enabled,0)||enabled!=0;
 readonly Shadow shadow=new(),snowCap=new(true);
 void SyncSnow(){
  if(ready&&!test&&Visible&&Width==destination.Width&&Height==destination.Height&&(state["winter"]?.GetValue<bool>()??true))
   snowCap.Place(this,corner,false,inset);
  else snowCap.HideShadow();
 }


 void SyncShadow(){
  if(ready&&!test&&Visible&&Width==destination.Width&&Height==destination.Height)
   shadow.Place(this,corner,theme=="light",inset);
  else shadow.HideShadow();
  SyncSnow();
 }
 string design="glass",theme="dark";
 Rectangle destination;
 int motionId,corner;
 bool disappearing;
 int inset,drawerHeight;
 (int,int,int,int) lastClip;
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x00200000;return p;}
 }
 protected override void OnPaintBackground(PaintEventArgs e){

 }
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);lastClip=default;Surface();
 }
 protected override void OnSizeChanged(EventArgs e){
  base.OnSizeChanged(e);ClipWindow();
 }
 void ClipWindow(){
  if(!IsHandleCreated||Width<2||Height<2||corner==0||lastClip==(Width,Height,corner,inset))return;
  UpdateBackdrop();
  var clip=CreateRoundRectRgn(0,inset,Width+1,Height+1,corner*2,corner*2);
  if(SetWindowRgn(Handle,clip,true)==0)DeleteObject(clip);
  else lastClip=(Width,Height,corner,inset);
 }
 void Surface(){
  if(!IsHandleCreated)return;

  int dark=theme=="light"?0:1,material=1;
  var margins=new Margins{left=-1,right=-1,top=-1,bottom=-1};
  DwmExtendFrameIntoClientArea(Handle,ref margins);
  DwmSetWindowAttribute(Handle,20,ref dark,4);
  DwmSetWindowAttribute(Handle,38,ref material,4);
  UpdateBackdrop();
  ClipWindow();
 }
 void LayoutSurface(JsonObject m,Rectangle next,double zoom){
  string oldDesign=design,oldTheme=theme;
  design=Str(m,"design",design);theme=Str(m,"theme",theme);
  corner=(int)Math.Round((design=="glass"?22:8)*zoom);
  if(oldDesign!=design||oldTheme!=theme)Surface();
  ClipWindow();
  var previous=destination;destination=next;
  if(previous==next){SyncShadow();return;}
  ++motionId;disappearing=false;
  Bounds=next;
  if(ready&&Visible&&previous.Location!=next.Location&&!m.ContainsKey("expanded"))Post(new{enter=true});
 }
 Rectangle OffsetBounds(int distance){
  var box=destination;
  int delta=(int)Math.Round(distance*DeviceDpi/96d);
  box.Offset(placement=="center"?0:placement=="left"?-delta:delta,placement=="center"?delta:0);
  return box;
 }
 async Task Animate(Rectangle from,Rectangle to,int ms,bool exit){
  int token=++motionId;
  var watch=Stopwatch.StartNew();
  while(true){
   if(token!=motionId||IsDisposed||Disposing)return;
   double t=Math.Min(1,watch.Elapsed.TotalMilliseconds/(double)ms);
   double k=exit?t*t*(2-t):1-Math.Pow(1-t,3.4);
   int Mix(int a,int b)=>(int)Math.Round(a+(b-a)*k);
   Bounds=new Rectangle(Mix(from.X,to.X),Mix(from.Y,to.Y),Mix(from.Width,to.Width),Mix(from.Height,to.Height));
   if(t>=1)break;
   await Task.Delay(10);
  }

  if(exit){Hide();Bounds=destination;disappearing=false;}
 }
 void EnterPanel(){
  bool reverse=disappearing;
  ++motionId;disappearing=false;
  bool animate=Motion;
  if(!reverse)Bounds=animate?OffsetBounds(36):destination;
  Show();Activate();SetForegroundWindow(Handle);web.Focus();SyncShadow();
  Post(new{open=true,enter=true});
  if(animate)_=Animate(Bounds,destination,360,false);
 }
 Task Dismiss(bool quick=false){
  if(!Visible||disappearing)return Task.CompletedTask;
  if(!Motion){++motionId;Hide();Bounds=destination;return Task.CompletedTask;}
  disappearing=true;Post(new{leave=true,quick});
  return Animate(Bounds,OffsetBounds(quick?14:32),quick?135:225,true);
 }
}







