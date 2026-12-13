using System.Runtime.InteropServices;
using System.Numerics;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

internal sealed partial class Shelf {
 [StructLayout(LayoutKind.Sequential)]struct DispatcherOptions {public int size,thread,apartment;}
 [DllImport("CoreMessaging.dll")]static extern int CreateDispatcherQueueController(DispatcherOptions options,out IntPtr controller);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int AttachTarget(IntPtr self,IntPtr hwnd,int top,out IntPtr target);
 IntPtr queue;
 Compositor? compositor;
 DesktopWindowTarget? surfaceTarget;
 ContainerVisual? canvas;
 SpriteVisual? backdrop,tint;
 CompositionColorBrush? paint;
 bool hasBlur;
 CompositionRoundedRectangleGeometry? geometry;
 void UpdateBackdrop(){
  if(!IsHandleCreated||Width<2||Height<2||corner==0)return;
  if(compositor==null){
   if(Windows.System.DispatcherQueue.GetForCurrentThread()==null)
    Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new(){size=12,thread=2,apartment=2},out queue));
   compositor=new Compositor();
   FormClosed+=(_,_)=>{surfaceTarget?.Dispose();compositor.Dispose();if(queue!=0)Marshal.Release(queue);};
  }
  if(surfaceTarget==null){
   var id=new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
   IntPtr source=((IWinRTObject)compositor).NativeObject.ThisPtr;
   Marshal.ThrowExceptionForHR(Marshal.QueryInterface(source,in id,out var interop));
   try{
    var create=Marshal.GetDelegateForFunctionPointer<AttachTarget>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(interop),3*IntPtr.Size));
    Marshal.ThrowExceptionForHR(create(interop,Handle,0,out var raw));
    surfaceTarget=MarshalInspectable<DesktopWindowTarget>.FromAbi(raw);Marshal.Release(raw);
   }finally{Marshal.Release(interop);}
   int on=1;DwmSetWindowAttribute(Handle,17,ref on,4);
   canvas=compositor.CreateContainerVisual();
   tint=compositor.CreateSpriteVisual();
   paint=compositor.CreateColorBrush();tint.Brush=paint;
   backdrop=compositor.CreateSpriteVisual();
   geometry=compositor.CreateRoundedRectangleGeometry();
   canvas.Clip=compositor.CreateGeometricClip(geometry);
   hasBlur=OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
   if(hasBlur)backdrop.Brush=compositor.CreateHostBackdropBrush();
   canvas.Children.InsertAtBottom(backdrop);canvas.Children.InsertAtTop(tint);
   surfaceTarget.Root=canvas;
  }
  bool glass=design=="glass";
  backdrop!.IsVisible=glass&&hasBlur;
  (int a,int r,int g,int b)=theme switch{
   "light"=>(205,245,247,251),"gray"=>(198,62,64,69),_=>(194,30,31,37)};
  paint!.Color=Windows.UI.Color.FromArgb((byte)(glass&&hasBlur?a:255),(byte)r,(byte)g,(byte)b);
  canvas!.RelativeSizeAdjustment=Vector2.One;
  tint!.RelativeSizeAdjustment=backdrop!.RelativeSizeAdjustment=Vector2.One;
  geometry!.CornerRadius=new Vector2(corner);
  geometry.Offset=new Vector2(0,inset);
  geometry.Size=new Vector2(Width,Math.Max(1,Height-inset));
 }
}
