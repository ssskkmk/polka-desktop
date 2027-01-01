using AttachBox;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class Program
{
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 [DllImport("user32.dll")]static extern bool IsClipboardFormatAvailable(uint format);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterClipboardFormat(string name);
 public static string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PolkaDesktop");
 [STAThread]static void Main(string[] args)
 {
  ApplicationConfiguration.Initialize();
  bool test=args.Contains("--test"),trayOnly=args.Contains("--tray")&&!test;
  if(test)Data=Path.Combine(Path.GetTempPath(),"PolkaTest-"+Guid.NewGuid());
  using var single=new Mutex(true,test?Guid.NewGuid().ToString():"Local\\PolkaDesktop2",out bool first);
  if(!first){if(trayOnly)return;MessageBox.Show("Полка уже запущена. Откройте её из области уведомлений.");return;}
  Directory.CreateDirectory(Data);
  Environment.SetEnvironmentVariable("ATTACHBOX_DATA_DIR",Path.Combine(Data,"templates"));
  Environment.SetEnvironmentVariable("ATTACHBOX_CLIPBOARD_DIR",Path.Combine(Data,"clipboard"));
  var bridge=new Bridge();
  using var paste=new NativePaste();
  using var desktop=new Shelf(bridge,paste,Thumbnail,test,trayOnly);
  var protocol=desktop;
  uint? last=GetClipboardSequenceNumber(),pendingSequence=null;int failures=0,copies=0;var lastCleanup=DateTime.UtcNow;
  try{bridge.CleanCache();}catch(Exception){/* Requests report individual filesystem failures. */}
  void CleanPeriodically(){if(++copies%32!=0&&DateTime.UtcNow-lastCleanup<TimeSpan.FromMinutes(10))return;lastCleanup=DateTime.UtcNow;try{bridge.CleanCache();}catch(IOException){}catch(UnauthorizedAccessException){}}
  bool capturing=false;
  async void Poll(){
   try{paste.Tick();}catch(InvalidOperationException){return;}
   if(capturing)return;
   capturing=true;
   try{await CaptureAsync();}
   finally{capturing=false;}
  }
  async Task CaptureAsync(){
   uint seq=GetClipboardSequenceNumber();
   if(DateTime.UtcNow-lastCleanup>=TimeSpan.FromMinutes(1)){lastCleanup=DateTime.UtcNow;try{bridge.CleanCache();}catch(IOException){}catch(UnauthorizedAccessException){}}
   if(seq==last)return;
   if(pendingSequence!=seq){pendingSequence=seq;failures=0;ClipboardTrace.Write(seq,"observed");}
   if(paste.IsOwnSequence(seq)){last=seq;failures=0;return;}
   try{
    // Test internal ownership using a cheap native-format predicate first.
    if(paste.IsInternalClipboardNative()){last=seq;failures=0;ClipboardTrace.Write(seq,"internal_ignored");return;}
    if(IsClipboardFormatAvailable(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"))){last=seq;return;}using var nativeImage=ClipboardImages.ReadNative(seq,out bool imageOffered);
    if(nativeImage!=null){await SaveImage(nativeImage,seq);last=seq;failures=0;CleanPeriodically();return;}
    var data=Clipboard.GetDataObject();if(data==null){if(++failures>=12){last=seq;protocol.Send(new {clipboardError="Не удалось прочитать буфер. Скопируйте ещё раз.",seq});}return;}
    if(paste.IsInternalClipboard(data)){last=seq;failures=0;return;}
    if(data.GetDataPresent(DataFormats.FileDrop)&&data.GetData(DataFormats.FileDrop) is string[] paths){
     var generation=desktop.HistoryGeneration;
     var files=await Task.Run(()=>ReadFiles(bridge,paths));
     if(generation!=desktop.HistoryGeneration){last=seq;return;}

     ClipboardTrace.Write(seq,"files_sent",new {count=files.Length});protocol.Send(new {clips=files,seq});last=seq;failures=0;CleanPeriodically();return;
    }
    using var copiedImage=ClipboardImages.ReadManaged(data);
    if(copiedImage!=null){await SaveImage(copiedImage,seq);last=seq;failures=0;CleanPeriodically();return;}
    if(imageOffered)throw new ClipboardImageReadException("Изображение ещё не прочитано. Диагностика: clipboard-latest.json.");
    if(data.GetDataPresent(DataFormats.UnicodeText)&&data.GetData(DataFormats.UnicodeText) is string text&&!string.IsNullOrWhiteSpace(text))protocol.Send(new {clips=new[]{bridge.TextSnapshot(text)},seq});
    ClipboardTrace.Write(seq,"managed_scan_complete");last=seq;failures=0;CleanPeriodically();
   }catch(ClipboardImageReadException error){ClipboardTrace.Write(seq,"image_retry",new {attempt=failures+1,errorType=error.GetType().Name});if(++failures>=12){last=seq;failures=0;protocol.Send(new {clipboardError=error.Message,seq});}}
   catch(System.Runtime.InteropServices.ExternalException){ClipboardTrace.Write(seq,"clipboard_busy",new {attempt=failures+1});if(++failures>=12){last=seq;protocol.Send(new {clipboardError="Буфер обмена занят другим приложением. Скопируйте ещё раз.",seq});failures=0;}}
   catch(Exception error){ClipboardTrace.Write(seq,"capture_failed",new {errorType=error.GetType().Name});last=seq;failures=0;try{protocol.Send(new {clipboardError=error is InvalidOperationException?error.Message:"Не удалось сохранить буфер обмена. Проверьте доступ и свободное место.",seq});}catch{Application.Exit();}}
  }
  async Task SaveImage(Image image,uint seq){
   int generation=desktop.HistoryGeneration;
   using var buffer=await Task.Run(()=>EncodeImage(image));
   if(generation!=desktop.HistoryGeneration)return;
   var bytes=buffer.GetBuffer().AsSpan(0,(int)buffer.Length);
   string fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
   Directory.CreateDirectory(bridge.Cache);var path=Path.Combine(bridge.Cache,"Снимок-"+fingerprint+".png");
   var temporary=path+"."+Guid.NewGuid()+".tmp";
   try{File.WriteAllBytes(temporary,bytes);File.Move(temporary,path,true);}
   finally{if(File.Exists(temporary))File.Delete(temporary);}
   var row=bridge.Item(path)!;row["mime"]="image/png";protocol.Send(new {clips=new[]{row},seq});ClipboardTrace.Write(seq,"image_sent",new {bytes=bytes.Length});
  }
  using var timer=new System.Windows.Forms.Timer{Interval=350};timer.Tick+=(_,_)=>Poll();if(!test)timer.Start();Application.Run(desktop);
 }
 internal static Dictionary<string,object?>[] ReadFiles(Bridge bridge,string[] paths){
  var files=paths.Select(bridge.Item).OfType<Dictionary<string,object?>>().Take(301).ToArray();
  if(files.Length>300)throw new InvalidOperationException("Скопируйте не более 300 файлов за раз.");
  if(files.Length==0)throw new InvalidOperationException("В наборе нет доступных файлов.");
  return files;
 }
 internal static MemoryStream EncodeImage(Image image){
  var stream=new MemoryStream();
  try{image.Save(stream,ImageFormat.Png);return stream;}
  catch{stream.Dispose();throw;}
 }
 static object Thumbnail(string path)
 {
  using var source=Image.FromFile(path);
  if((long)source.Width*source.Height>40000000)throw new InvalidOperationException("Изображение слишком велико для предпросмотра.");
  double scale=Math.Min(1,Math.Min(120d/source.Width,90d/source.Height));
  using var target=new Bitmap(Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale)));
  using(var graphics=Graphics.FromImage(target)){graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;graphics.DrawImage(source,0,0,target.Width,target.Height);}
  using var stream=new MemoryStream();target.Save(stream,ImageFormat.Png);return new {data=Convert.ToBase64String(stream.ToArray())};
 }
}
