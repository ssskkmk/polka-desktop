using AttachBox;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using static AttachBox.Bridge;

internal sealed partial class Shelf:Form {
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 readonly Bridge bridge;
 readonly NativePaste paste;
 readonly Func<string,object> thumbnail;
 readonly bool test,trayOnly;
 readonly WebView2 web=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Transparent};
 readonly NotifyIcon tray=new(){Icon=SystemIcons.Application,Text="Полка файлов"};
 readonly Dictionary<int,JsonObject> shortcuts=new();
 IntPtr target;
 uint targetPid;
 bool expanded,ready,transferring;
 double scale=1;
 string placement="center";
 int opening;
 const string page="https://polka.invalid/panel.html";
 public Shelf(Bridge b,NativePaste p,Func<string,object> thumb,bool testing,bool background){
  trayOnly=background;
  bridge=b;paste=p;thumbnail=thumb;test=testing;
  Text="Полка файлов";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  StartPosition=FormStartPosition.Manual;TopMost=!test;BackColor=Color.FromArgb(43,45,48);
  if(test)Opacity=0;
  if(File.Exists(StateFile)){
   try{state=ReadState(StateFile);}
   catch(Exception e)when(e is JsonException or InvalidOperationException or FormatException or OverflowException){
    File.Copy(StateFile,StateFile+"."+Guid.NewGuid()+".broken");
    captureError="Не удалось прочитать историю. Копия повреждённого файла сохранена.";
   }
  }
  ResizePanel(Settings);Controls.Add(web);
  tray.ContextMenuStrip=new ContextMenuStrip();
  tray.ContextMenuStrip.Items.Add("Открыть полку",null,(_,_)=>OpenShelf());
  tray.ContextMenuStrip.Items.Add("Выход",null,(_,_)=>Close());
  tray.DoubleClick+=(_,_)=>OpenShelf();tray.Visible=!test;
  LocationChanged+=(_,_)=>SyncShadow();
  SizeChanged+=(_,_)=>SyncShadow();
  VisibleChanged+=(_,_)=>{SyncShadow();if(ready&&!IsDisposed&&!Disposing)Post(new{winterVisible=Visible});};
  FormClosed+=(_,_)=>{ready=false;motionId++;snowCap.Dispose();shadow.Dispose();};
  if(!test)Location=new Point(-16000,-16000);
  if(trayOnly)Shown+=(_,_)=>Hide();
  Shown+=Initialize;
  FormClosed+=(_,_)=>{tray.Visible=false;tray.Dispose();};
 }
 void Remember(){
  var h=GetForegroundWindow();GetWindowThreadProcessId(h,out var pid);
  if(pid!=Environment.ProcessId){target=h;targetPid=pid;}
 }
 void OpenShelf(){
  if(!ready||transferring)return;
  Remember();ResizePanel(new());EnterPanel();
 }
 object ResizePanel(JsonObject m){
  placement=Str(m,"placement",placement);scale=m["scale"]?.GetValue<double>()??scale;
  expanded=m["expanded"]?.GetValue<bool>()??expanded;
  var a=(target==0?Screen.FromPoint(Cursor.Position):Screen.FromHandle(target)).WorkingArea;bool side=placement!="center";
  var dpi=DeviceDpi/96d;int gap=(int)(12*dpi);
  var w=Math.Min((side?440:1120)*dpi,a.Width-2*gap);
  var h=Math.Min((side?840:560)*dpi,a.Height-2*gap);
  var effective=Math.Min(scale,Math.Min((a.Width-2*gap)/w,(a.Height-2*gap)/h));
  if(!side)effective=Math.Min(effective,(a.Height-2*gap)/(560*dpi));
  int width=(int)Math.Round(w*effective),height=(int)Math.Round((side?h:560*dpi)*effective);
  drawerHeight=side?0:height-(int)Math.Round(300*dpi*effective);
  if(!m.ContainsKey("expanded"))inset=expanded?0:drawerHeight;
  LayoutSurface(m,new Rectangle(placement=="left"?a.Left+gap:side?a.Right-width-gap:a.Left+(a.Width-width)/2,side?a.Top+(a.Height-height)/2:a.Bottom-height-gap,width,height),dpi*effective);
  return new{scale=effective};
 }
 void Post(object message)=>web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message));
 async void Initialize(object? sender,EventArgs args){
  try{
   var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Data,"WebView"));
   await web.EnsureCoreWebView2Async(env);
   var core=web.CoreWebView2;
   web.AllowExternalDrop=false;
   core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
   core.Settings.AreBrowserAcceleratorKeysEnabled=false;core.Settings.IsZoomControlEnabled=false;
   core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
   core.WebResourceRequested+=(_,e)=>{
    var uri=new Uri(e.Request.Uri);
    var file=Path.GetFileName(uri.AbsolutePath);
    var resource=uri.Host=="polka.invalid"?typeof(Shelf).Assembly.GetManifestResourceStream("ui."+file):null;
    if(resource==null){e.Response=env.CreateWebResourceResponse(null,404,"Not Found","");return;}
    string mime=Path.GetExtension(file) switch{
     ".html"=>"text/html; charset=utf-8",".js"=>"text/javascript; charset=utf-8",".css"=>"text/css; charset=utf-8",
     ".woff"=>"font/woff",".ttf"=>"font/ttf",_=>"application/octet-stream"};
    e.Response=env.CreateWebResourceResponse(resource,200,"OK","Content-Type: "+mime+"\r\nCache-Control: no-store");
   };
   core.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=page;
   core.NewWindowRequested+=(_,e)=>e.Handled=true;
   core.WebMessageReceived+=async (_,e)=>{
    if(e.Source!=page)return;
    int ticket=0;
    try{
     var m=JsonNode.Parse(e.WebMessageAsJson)!.AsObject();
     if(m["drawer"] is JsonValue frame){
      inset=(int)Math.Round(Math.Clamp(frame.GetValue<double>(),0,1)*drawerHeight);
      ClipWindow();
      if(inset==0||inset==drawerHeight)SyncShadow();else{shadow.HideShadow();SyncSnow();}
      return;
     }
     ticket=m["ticket"]!.GetValue<int>();
     var value=await Dispatch(m);Post(new{ticket,value});
    }catch(Exception ex){if(!IsDisposed)Post(new{ticket,error=ex.Message});}
   };
   var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   core.NavigationCompleted+=(_,e)=>done.TrySetResult(e.IsSuccess);
   core.Navigate(page);
   if(!await done.Task.WaitAsync(TimeSpan.FromSeconds(15)))throw new Exception("Панель не загрузилась.");
   ready=true;
   if(test){try{await Test();}finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(testKey,false);}Close();return;}
   try{RegisterOpening(Settings["shortcut"]?.AsObject()??new JsonObject{["alt"]=true,["code"]="KeyV"});}
   catch(Exception ex){Post(new{errorText=ex.Message});tray.ShowBalloonTip(4000,Text,ex.Message,ToolTipIcon.Warning);}
   RegisterTemplates();Hide();if(trayOnly)Post(new{winterVisible=false});if(!trayOnly){EnterPanel();Post(new{errorText="Для вставки откройте нужное поле и вызовите полку горячей клавишей."});}
   var timer=new System.Windows.Forms.Timer{Interval=30000};
   timer.Tick+=(_,_)=>{try{int n=Clips.Count;Prune();if(n!=Clips.Count){Save();if(Visible)Post(new{refresh=true});}}catch(Exception e)when(e is IOException or UnauthorizedAccessException){Post(new{errorText="Не удалось обновить историю. Проверьте доступ к папке."});}};
   timer.Start();FormClosed+=(_,_)=>timer.Dispose();
  }catch(Exception ex){
   if(test){File.WriteAllText("test-result.txt",ex.ToString());Environment.ExitCode=1;}
   else MessageBox.Show(ex is WebView2RuntimeNotFoundException?"Для запуска Полки установите Microsoft Edge WebView2 Runtime.":ex.Message,Text);
   Close();
  }
 }
 bool Register(int id,JsonObject s){
  uint mods=0x4000;
  if(s["ctrl"]?.GetValue<bool>()==true)mods|=2;
  if(s["alt"]?.GetValue<bool>()==true)mods|=1;
  if(s["shift"]?.GetValue<bool>()==true)mods|=4;
  if(s["meta"]?.GetValue<bool>()==true)mods|=8;
  string code=Str(s,"code");
  uint key=code.StartsWith("F")?111+uint.Parse(code[1..]):code[^1];
  return RegisterHotKey(Handle,id,mods,key);
 }
 void RegisterOpening(JsonObject s){
  int next=opening==1?2:1;
  if(!Register(next,s))throw new Exception("Сочетание занято. Выберите другое в настройках.");
  if(opening!=0)UnregisterHotKey(Handle,opening);opening=next;
 }
 void RegisterTemplates(){
  if(test)return;
  foreach(int id in shortcuts.Keys)UnregisterHotKey(Handle,id);
  shortcuts.Clear();int index=10;
  foreach(var node in Templates()){
   var row=node!.AsObject();
   if(row["shortcut"] is not JsonObject s)continue;
   if(Register(++index,s))shortcuts[index]=row;
   else tray.ShowBalloonTip(4000,Text,"Сочетание занято: "+Str(s,"label"),ToolTipIcon.Warning);
  }
 }
 protected override void WndProc(ref Message m){
  if(m.Msg!=0x312){base.WndProc(ref m);return;}
  Hotkey((int)m.WParam);
 }
 async void Hotkey(int id){
  if(transferring)return;
  if(id!=0&&id==opening){if(Visible&&GetForegroundWindow()==Handle)await Dismiss();else OpenShelf();}
  else if(shortcuts.TryGetValue(id,out var row)){
   Remember();
   try{await Transfer(row["files"]!.AsArray(),false);}
   catch(Exception ex){tray.ShowBalloonTip(4000,Text,ex.Message,ToolTipIcon.Warning);}
  }
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder buffer,int length);
 static bool IsFolder(IntPtr hwnd){
  var name=new System.Text.StringBuilder(128);
  GetClassName(hwnd,name,name.Capacity);
  return name.ToString() is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW";
 }
 static (string[] files,string text) CollectItems(JsonArray items,bool asFiles){
  var paths=new List<string>();var texts=new List<string>();long bytes=0;
  foreach(var node in items){
   var item=node!.AsObject();string path=Str(item,"path");
   if(!File.Exists(path))throw new IOException("Файл перемещён или удалён.");
   bytes+=new FileInfo(path).Length;if(bytes>256L*1024*1024)throw new Exception("Общий размер превышает 256 МБ.");
   if(!asFiles&&(Str(item,"contentKind")=="text"||Str(item,"kind")=="text"))texts.Add(File.ReadAllText(path));
   else paths.Add(path);
  }
  return (paths.ToArray(),string.Join(Environment.NewLine,texts));
 }
 async Task Transfer(JsonArray items,bool drag){
  if(test||transferring||items.Count is <1 or >100)throw new Exception("Выберите от 1 до 100 элементов.");
  transferring=true;
  try{
   var destination=target;
   var destinationPid=targetPid;
   var (paths,text)=CollectItems(items,drag);
   if(!drag&&paths.Length>0&&text.Length>0&&IsFolder(destination))
    (paths,text)=CollectItems(items,true);
   if(drag){
    var data=new DataObject();data.SetData(DataFormats.FileDrop,paths);
    web.DoDragDrop(data,DragDropEffects.Copy);return;
   }
   GetWindowThreadProcessId(destination,out var pid);
   if(destination==0||pid!=destinationPid||pid==Environment.ProcessId||pid==0)throw new Exception("Вызовите полку из нужного поля через горячую клавишу.");
   var active=GetForegroundWindow();
   if(active!=Handle&&active!=destination)throw new Exception("Активное окно изменилось. Повторите вызов полки.");
   await Dismiss();
   if(GetForegroundWindow()!=destination)SetForegroundWindow(destination);
   for(int i=0;i<15&&GetForegroundWindow()!=destination;i++)await Task.Delay(20);
   await Task.Delay(80);
   for(int i=0;i<70&&NativePaste.ModifiersDown()&&GetForegroundWindow()==destination;i++)await Task.Delay(20);
   await paste.InsertAsync(destination,paths,text);
  }catch{
   if(!Visible){
    if(GetForegroundWindow()==target)EnterPanel();
    else tray.ShowBalloonTip(4500,Text,"Окно сменилось. Проверьте черновик перед повторной вставкой.",ToolTipIcon.Warning);
   }
   throw;
  }
  finally{transferring=false;}
 }
}


