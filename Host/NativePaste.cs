using AttachBox;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Drawing.Imaging;
using System.Text;

// All methods run on the helper's STA message loop, including monitor reads.
// This makes internal clipboard writes invisible to the history monitor.
internal sealed class NativePaste : IDisposable
{
 public const string InternalFormat="ru.attachbox.internal-paste.v1";
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern IntPtr GetClipboardOwner();
 [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr owner);
 [DllImport("user32.dll")]static extern bool CloseClipboard();
 [DllImport("user32.dll")]static extern bool IsClipboardFormatAvailable(uint format);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterClipboardFormat(string name);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,INPUT[] inputs,int size);
 [StructLayout(LayoutKind.Sequential)]struct INPUT{public uint type;public UNION data;}
 [StructLayout(LayoutKind.Explicit)]struct UNION{[FieldOffset(0)]public KEYBDINPUT key;[FieldOffset(0)]public MOUSEINPUT mouse;}
 [StructLayout(LayoutKind.Sequential)]struct KEYBDINPUT{public ushort vk,scan;public uint flags,time;public UIntPtr extra;}
 [StructLayout(LayoutKind.Sequential)]struct MOUSEINPUT{public int x,y;public uint data,flags,time;public UIntPtr extra;}
 readonly ClipboardSequenceGuard sequences=new();readonly List<IDisposable> owned=new();
 string? session;IntPtr window;DataObject? previous;uint written;DateTime restoreAt,expires;bool sent;
 public bool IsOwnSequence(uint sequence)=>sequences.Contains(sequence);
 public bool IsInternalClipboardNative()=>IsClipboardFormatAvailable(RegisterClipboardFormat(InternalFormat))&&ClipboardOwnedByHelper();
 public bool IsInternalClipboard(IDataObject data){
  if(!data.GetDataPresent(InternalFormat,false))return false;return ClipboardOwnedByHelper();
 }
 bool ClipboardOwnedByHelper(){
  var owner=GetClipboardOwner();if(owner==IntPtr.Zero)return false;
  GetWindowThreadProcessId(owner,out uint pid);
  // A copied image may retain private metadata from another application.
  // The marker alone must never suppress a genuine new clipboard owner.
  try{using var process=Process.GetProcessById((int)pid);return string.Equals(process.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);}
  catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException){return false;}
 }

 public void AddFormats(DataObject data,string[] files,string text){
   var mime=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    [".jpg"]="image/jpeg",[".jpeg"]="image/jpeg",[".png"]="image/png",[".gif"]="image/gif",[".bmp"]="image/bmp",[".webp"]="image/webp"
   };
   if(files.Length>0 && (text.Length>0||files.Length>1) && files.All(f=>mime.ContainsKey(Path.GetExtension(f))) && files.Sum(f=>new FileInfo(f).Length)+Encoding.UTF8.GetByteCount(text)<=PastePayload.Limit){
    var images=files.Select(f=>new PasteImage(mime[Path.GetExtension(f)],File.ReadAllBytes(f))).ToList();
    data.SetData(DataFormats.Html,new PastePayload(text,images).Html());
   }
   if(files.Length>0)data.SetData(DataFormats.FileDrop,true,files);
   if(text.Length>0)data.SetText(text,TextDataFormat.UnicodeText);
   if(files.Length==1&&new[]{".jpg",".jpeg",".png",".bmp"}.Contains(Path.GetExtension(files[0]).ToLowerInvariant())){
    try{
     using var decoded=Image.FromFile(files[0]);
     if((long)decoded.Width*decoded.Height<=40000000){
      var bitmap=new Bitmap(decoded);owned.Add(bitmap);data.SetImage(bitmap);
      var png=new MemoryStream();bitmap.Save(png,ImageFormat.Png);png.Position=0;owned.Add(png);data.SetData("PNG",false,png);
     }
    }catch(Exception e)when(e is ArgumentException or OutOfMemoryException or ExternalException){}
   }
 }
 public static bool ModifiersDown()=>new[]{0x10,0x11,0x12,0x5B,0x5C}.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0);
 // A clipboard advertises alternative representations. Many editors choose
 // just one. Give the draft its own paste before attaching the media.
 internal DataObject[] Prepare(string[] files,string text){
  var result=new List<DataObject>(2);
  if(text.Length>0){
   var draft=new DataObject();AddFormats(draft,Array.Empty<string>(),text);result.Add(draft);
  }
  if(files.Length>0){
   var attachments=new DataObject();AddFormats(attachments,files,"");result.Add(attachments);
  }
  if(result.Count==0)throw new InvalidOperationException("Нет данных для вставки.");
  return result.ToArray();
 }
 public async Task InsertAsync(IntPtr target,string[] files,string text){
  Tick();
  if(session!=null)throw new InvalidOperationException("Дождитесь завершения предыдущей вставки.");
  window=target;
  if(window==0)throw new InvalidOperationException("Выберите поле и вызовите полку горячей клавишей.");
  CheckFocus();
  string id=Guid.NewGuid().ToString();session=id;written=0;sent=false;expires=DateTime.UtcNow.AddSeconds(15);
  bool partial=false;
  try{
   uint expected=GetClipboardSequenceNumber();
   var steps=Prepare(files,text);
   previous=Snapshot();
   for(int i=0;i<steps.Length;i++){
    if(i>0){
     partial=true;
     await Task.Delay(420);
    }
    if(session!=id||DateTime.UtcNow>=expires)throw new InvalidOperationException("Время вставки истекло.");
    CheckFocus();
    var data=steps[i];
    WriteMarker(data,"pending:"+id);
    var exclude=new MemoryStream(BitConverter.GetBytes(1));owned.Add(exclude);
    data.SetData("ExcludeClipboardContentFromMonitorProcessing",false,exclude);
    if(GetClipboardSequenceNumber()!=expected)throw new InvalidOperationException("Буфер обмена изменился.");
    Clipboard.SetDataObject(data,true,3,25);
    written=expected=GetClipboardSequenceNumber();sequences.Remember(written);
    // Give clipboard listeners a chance to release their read locks.
    await Task.Delay(65);
    for(int attempt=0;;attempt++){
     if(session!=id||GetClipboardSequenceNumber()!=expected)
      throw new InvalidOperationException("Буфер обмена изменился.");
     CheckFocus();
     if(OpenClipboard(IntPtr.Zero)){CloseClipboard();break;}
     if(attempt>=10)throw new InvalidOperationException("Буфер обмена занят. Повторите вставку.");
     await Task.Delay(25);
    }
    if(GetClipboardSequenceNumber()!=expected)throw new InvalidOperationException("Буфер обмена изменился.");
    CheckFocus();
    PasteKeys();
   }
   sent=true;restoreAt=DateTime.UtcNow.AddMilliseconds(1350);
  }catch(Exception ex){
   if(session==id)Restore();
   if(partial)throw new InvalidOperationException("Текст мог уже вставиться. Проверьте черновик и прикрепите файлы отдельно. "+ex.Message,ex);
   throw;
  }
 }
 static void PasteKeys(){
  var inputs=new[]{Key(0x11,false),Key(0x56,false),Key(0x56,true),Key(0x11,true)};
  if(SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<INPUT>())!=inputs.Length){
   SendInput(2,new[]{Key(0x56,true),Key(0x11,true)},Marshal.SizeOf<INPUT>());
   throw new InvalidOperationException("Windows не разрешила вставку. Запускайте целевую программу без прав администратора.");
  }
 }
 static INPUT Key(ushort vk,bool up)=>new(){type=1,data=new UNION{key=new KEYBDINPUT{vk=vk,flags=up?2u:0}}};
 void CheckFocus(){
  if(GetForegroundWindow()!=window)throw new InvalidOperationException("Окно сменилось. Вставка отменена.");
  foreach(int key in new[]{0x10,0x11,0x12,0x5B,0x5C})if((GetAsyncKeyState(key)&0x8000)!=0)throw new InvalidOperationException("Отпустите клавиши и повторите вставку.");
 }
 void WriteMarker(DataObject target,string value){var bytes=new MemoryStream(Encoding.UTF8.GetBytes(value));owned.Add(bytes);target.SetData(InternalFormat,false,bytes);}
 static string? ReadMarker(IDataObject? data){
  var value=data?.GetData(InternalFormat,false);if(value is string text)return text;
  if(value is not Stream stream)return null;
  long position=stream.CanSeek?stream.Position:0;
  try{if(stream.CanSeek)stream.Position=0;var bytes=new byte[128];int n=stream.Read(bytes,0,bytes.Length);return Encoding.UTF8.GetString(bytes,0,n).TrimEnd('\0');}
  finally{if(stream.CanSeek)stream.Position=position;}
 }
 DataObject Snapshot(){
  var result=new DataObject();var current=Clipboard.GetDataObject();if(current==null)return result;
  if(ReadMarker(current)?.StartsWith("pending:",StringComparison.Ordinal)==true)throw new InvalidOperationException("Дождитесь завершения предыдущей вставки.");
  foreach(var format in current.GetFormats(false)){
   if(format==InternalFormat||format=="ExcludeClipboardContentFromMonitorProcessing")continue;
   var value=current.GetData(format,false);if(value==null)continue;
   if(value is Stream stream){using var copy=new MemoryStream();long position=stream.CanSeek?stream.Position:0;try{if(stream.CanSeek)stream.Position=0;var block=new byte[81920];int length;while((length=stream.Read(block,0,block.Length))>0){if(copy.Length+length>64L*1024*1024)throw new InvalidOperationException("Текущий буфер слишком большой для безопасного восстановления.");copy.Write(block,0,length);}}finally{if(stream.CanSeek)stream.Position=position;}var memory=new MemoryStream(copy.ToArray());owned.Add(memory);value=memory;}
   else if(value is Image image){var bitmap=new Bitmap(image);owned.Add(bitmap);value=bitmap;}
   else if(value is string[] paths)value=paths.ToArray();
   else if(value is byte[] bytes)value=bytes.ToArray();
   else if(value is not string)throw new InvalidOperationException("Не удалось сохранить текущий формат буфера. Скопируйте текст и повторите.");
   result.SetData(format,false,value);
  }
  return result;
 }
 public void Tick(){if(session==null)return;if(sent&&DateTime.UtcNow>=restoreAt||DateTime.UtcNow>=expires)Restore();}
 void Restore(){
  bool complete=false;
  try{
   if(previous==null||written==0){complete=true;return;}
   bool own=ClipboardSequenceGuard.MayRestore(GetClipboardSequenceNumber(),written);
   if(!own){complete=true;return;} // Preserve a genuine newer user copy.
   WriteMarker(previous,"restored:"+session);
   var exclude=new MemoryStream(BitConverter.GetBytes(1));owned.Add(exclude);previous.SetData("ExcludeClipboardContentFromMonitorProcessing",false,exclude);
   if(GetClipboardSequenceNumber()!=written){complete=true;return;}
   Clipboard.SetDataObject(previous,true,3,25);sequences.Remember(GetClipboardSequenceNumber());complete=true;
  }catch(ExternalException){sent=true;restoreAt=DateTime.UtcNow.AddMilliseconds(200);}
  finally{if(complete){previous=null;session=null;sent=false;foreach(var value in owned)value.Dispose();owned.Clear();}}
 }
 public void Dispose(){Restore();foreach(var value in owned)value.Dispose();owned.Clear();}
}
