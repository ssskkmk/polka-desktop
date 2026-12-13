using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// A click-through layered window under the WebView host. Its hollow centre
// lets the acrylic sample actual background colours, including on dark themes.
internal sealed class Shadow(bool snow=false):NativeWindow,IDisposable {
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point origin,int key,ref uint blend,uint flags);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
 (Size,int,bool) stamp;
 const int padding=52;
 public void HideShadow(){if(Handle!=0)ShowWindow(Handle,0);}
 public void Place(Form owner,int radius,bool light,int inset){
  if(!owner.Visible||owner.IsDisposed||!owner.IsHandleCreated)return;
  if(Handle==0)CreateHandle(new CreateParams{Style=unchecked((int)0x80000000),ExStyle=0x080800A0});
  Point pos=new(owner.Left-padding,owner.Top+inset-padding);
  int cap=Math.Max(6,(int)Math.Round(8*owner.DeviceDpi/96d));
  if(snow)pos=new Point(owner.Left,owner.Top+inset-cap);
  var visibleSize=new Size(owner.Width,snow?cap:owner.Height-inset);
  if(visibleSize.Height<2)return;
  if(stamp!=(visibleSize,radius,light)){
   int w=owner.Width,h=visibleSize.Height,d=radius*2;
   Size size=snow?new Size(w,cap):new Size(w+2*padding,h+2*padding);
   using var image=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
   using(var g=Graphics.FromImage(image)){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    if(snow)DrawSnow(g,w,cap,radius);
    else{
    using var path=new GraphicsPath();
    path.AddArc(padding,padding,d,d,180,90);
    path.AddArc(padding+w-d,padding,d,d,270,90);
    path.AddArc(padding+w-d,padding+h-d,d,d,0,90);
    path.AddArc(padding,padding+h-d,d,d,90,90);
    path.CloseFigure();
    g.TranslateTransform(0,5);
    for(int i=38;i>=2;i-=2){
     using var pen=new Pen(Color.FromArgb((int)((light?6:10)*Math.Pow(1-i/40d,1.3))+1,5,8,15),2*i){LineJoin=LineJoin.Round};
     g.DrawPath(pen,path);
    }
    }

   }
   var dc=CreateCompatibleDC(0);var bmp=image.GetHbitmap(Color.FromArgb(0));var old=SelectObject(dc,bmp);
   try{
    Point origin=Point.Empty;uint blend=0x01ff0000;
    if(UpdateLayeredWindow(Handle,0,ref pos,ref size,dc,ref origin,0,ref blend,2))stamp=(visibleSize,radius,light);
   }finally{SelectObject(dc,old);DeleteObject(bmp);DeleteDC(dc);}
  }
  SetWindowPos(Handle,owner.Handle,pos.X,pos.Y,0,0,0x0051);
 }
 static void DrawSnow(Graphics g,int width,int h,int radius){
  float left=radius,right=width-radius,span=right-left;
  if(span<1)return;
  using var cap=new GraphicsPath();
  float edge=Math.Min(20,span*.07f);
  cap.AddBezier(left,h,left+edge*.2f,h*.52f,left+edge*.5f,h*.38f,left+edge,h*.35f);
  float last=h*.35f,x=left+edge;
  int n=Math.Max(3,(int)(span/68));
  for(int i=1;i<=n;i++){
   float next=left+edge+(span-2*edge)*i/n;
   float y=i==n?h*.35f:h*(.26f+.08f*MathF.Sin(i*2.7f)+.05f*MathF.Cos(i*1.1f));
   cap.AddBezier(x,last,x+(next-x)*.42f,last,next-(next-x)*.42f,y,next,y);
   last=y;x=next;
  }
  cap.AddBezier(x,last,right-edge*.45f,h*.38f,right-edge*.22f,h*.52f,right,h);
  cap.AddLine(right,h,left,h);cap.CloseFigure();
  using var fill=new LinearGradientBrush(new Point(0,0),new Point(0,h),Color.White,Color.FromArgb(179,202,225));
  fill.InterpolationColors=new ColorBlend{Positions=new[]{0f,.35f,.7f,1f},Colors=new[]{Color.White,Color.White,Color.FromArgb(233,244,253),Color.FromArgb(174,199,222)}};
  g.FillPath(fill,cap);
 }
 public void Dispose(){if(Handle!=0)DestroyHandle();}
}
